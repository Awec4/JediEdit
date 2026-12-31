using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services;
using JediEdit.Models.Game;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class AssetBrowserViewModel
{
    private bool _unusedOnly;
    private bool _includePlayers;
    private AssetRow[]? _unused;
    private int _modules;
    private int _skipped;

    private void LinkMapFiles()
    {
        var maps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in _all)
        {
            row.SetMapPartner(null);
            if (row.Deleted || row.IsRoot) continue;
            string path = row.GamePath;
            if (path.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".siege", StringComparison.OrdinalIgnoreCase))
                maps.TryAdd(path, path);
        }
        if (maps.Count == 0) return;
        foreach (var row in _all)
        {
            if (row.Deleted || row.IsRoot) continue;
            string path = row.GamePath;
            if (path.EndsWith(".bsp", StringComparison.OrdinalIgnoreCase))
                row.SetMapPartner(maps.GetValueOrDefault(path[..^4] + ".siege"));
            else if (path.EndsWith(".siege", StringComparison.OrdinalIgnoreCase))
                row.SetMapPartner(maps.GetValueOrDefault(path[..^6] + ".bsp"));
        }
    }

    public bool HasUsage => _unused != null;
    public bool UnusedOnly
    {
        get => _unusedOnly;
        set
        {
            this.RaiseAndSetIfChanged(ref _unusedOnly, value && HasUsage);
            ApplyFilter();
        }
    }

    public bool IncludePlayers
    {
        get => _includePlayers;
        set
        {
            if (_includePlayers == value) return;
            this.RaiseAndSetIfChanged(ref _includePlayers, value);
            ShowUsage();
        }
    }

    private void ClearUsage()
    {
        if (_unused == null) return;
        foreach (var row in _unused) row.SetUnused(false);
        _unused = null;
        this.RaisePropertyChanged(nameof(HasUsage));
        UnusedOnly = false;
    }

    internal string UsageWarning => !HasUsage || _skipped == 0 ? "" :
        $"Incomplete scan. Skipped {_skipped:N0} {(_skipped == 1 ? "input" : "inputs")}. References may be missing. ";

    private void ShowUsage()
    {
        if (_unused == null) return;
        foreach (var row in _unused)
            row.SetUnused(IncludePlayers || !row.GamePath.StartsWith("models/players/", StringComparison.OrdinalIgnoreCase));
        string coverage = _modules == 0 ? "No game modules found" : $"{_modules} game modules scanned";
        Status = UsageWarning + $"{_unused.Count(r => r.UsageIssue != null):N0} with 0 references. {coverage}. Check runtime uses before deleting.";
        ApplyFilter();
    }

    internal async Task FindUnusedAsync(CancellationToken token)
    {
        var requests = _all.Where(r => !r.IsRoot && !r.Deleted)
            .Select(r => new Request(r, r.Change, r.GamePath, 0)).ToArray();
        var profileText = new Dictionary<(string Source, int? Index), string?>();
        if (profile != null)
            foreach (var file in profile.Files.Where(f => f.HasPendingEdits || f.IsUnavailable))
                profileText[(file.SourcePk3Path ?? file.LoosePath!, file.ArchiveIndex)] = file.IsUnavailable ? null : file.CurrentText;

        var roots = requests.Select(r => r.Row.Member.Source).Distinct(ProfileSettings.PathComparer)
            .Select(Path.GetDirectoryName).Append(profile?.Settings.GameDirectory)
            .Concat(profile?.Assets.LooseRoots().Select(root => root.Path) ?? [])
            .OfType<string>().Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(ProfileSettings.PathComparer).ToArray();
        var usage = new AssetUsage(profile?.Kind, (fileLimits ?? FileSizeLimits.Default).TextBytes);
        int skipped = 0;
        var unused = await Task.Run(() =>
        {
            foreach (var group in requests.Where(r => usage.Reads(r.Path))
                         .GroupBy(r => r.Row.Member.Source, ProfileSettings.PathComparer))
            {
                token.ThrowIfCancellationRequested();
                int remaining = group.Count();
                try
                {
                    group.First().Row.Member.Stamp.Verify(group.Key);
                    using var source = group.Any(r => r.Edit?.Payload == null && r.Row.Member.Archived)
                        ? Open(group.Key) : null;
                    using var archive = source == null ? null : new ZipArchive(source, ZipArchiveMode.Read);
                    foreach (var request in group)
                    {
                        token.ThrowIfCancellationRequested();
                        try
                        {
                            if (request.Edit?.Payload == null && profileText.TryGetValue((group.Key, request.Row.Member.Index), out var text))
                            {
                                if (text == null) skipped++;
                                else usage.ReadText(request.Path, text, token);
                            }
                            else
                            {
                                using var input = OpenInput(request, archive);
                                usage.Read(request.Path, input, token);
                            }
                        }
                        catch (Exception ex) when (Unreadable(ex)) { skipped++; }
                        remaining--;
                    }
                }
                catch (Exception ex) when (Unreadable(ex)) { skipped += remaining; }
            }

            // Loose modules are usually beside the packages, outside the editable inventory.
            var loaded = requests.Select(r => r.Row.Member.Source).ToHashSet(ProfileSettings.PathComparer);
            foreach (string root in roots)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    foreach (string path in Directory.EnumerateFiles(root))
                    {
                        token.ThrowIfCancellationRequested();
                        if (loaded.Contains(path) || !AssetUsage.IsModule(Path.GetExtension(path).ToLowerInvariant())) continue;
                        try
                        {
                            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
                            using var input = Open(path);
                            usage.Read(path, input, token);
                        }
                        catch (Exception ex) when (Unreadable(ex)) { skipped++; }
                    }
                }
                catch (Exception ex) when (Unreadable(ex)) { skipped++; }
            }
            return requests.Where(r => r.Row.MapPartner == null && usage.IsUnused(r.Path)).Select(r => r.Row).ToArray();
        }, token);
        token.ThrowIfCancellationRequested();
        ClearUsage();
        _skipped = skipped;
        _modules = usage.Modules;
        _unused = unused;
        this.RaisePropertyChanged(nameof(HasUsage));
        if (FormatOnly) FormatOnly = false;
        this.RaiseAndSetIfChanged(ref _unusedOnly, true, nameof(UnusedOnly));
        ShowUsage();
    }
}
