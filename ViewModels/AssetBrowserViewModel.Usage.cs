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

public enum ScanOutcome { Scanned, Skipped, Failed }
public sealed record ScanInput(string Source, string Path, int? Member, ScanOutcome Outcome, string Reason)
{
    public string Description => $"{Outcome} · {Source}" + (Member is int i ? $" · #{i + 1} → {Path}" :
        Path == Source ? "" : $" → {Path}") +
        (Reason.Length == 0 ? "" : $" · {Reason}");
}

internal sealed record UsageProgress(string Source, string Path, int File, int Total, long Bytes);

public sealed partial class AssetBrowserViewModel
{
    internal IEnumerable<ProfileSettings> RuleProfiles { get; init; } = [];
    private AssetExclusion[] _rules = [];
    private bool _ignoreExclusions;
    public bool IgnoreExclusions
    {
        get => _ignoreExclusions;
        set
        {
            this.RaiseAndSetIfChanged(ref _ignoreExclusions, value);
            ShowUsage();
        }
    }

    private IEnumerable<AssetExclusion> ReadRules()
    {
        if (profile == null) yield break;
        foreach (var owner in RuleProfiles.Prepend(profile.Settings).DistinctBy(p => p.Id))
        {
            foreach (var rule in AssetExclusion.Parse(owner.AssetExclusions, owner.Name))
                if (owner.Id == profile.Settings.Id || rule.Shared) yield return rule;
        }
    }

    private AssetExclusion[] ActiveRules => IgnoreExclusions ? [] : _rules.Where(r => !r.Disabled).ToArray();

    internal UsageComparison ExclusionReview()
    {
        var lines = new List<string>();
        foreach (var rule in _rules)
        {
            var paths = _all.Where(r => !r.Deleted && !r.IsRoot && rule.Matcher.IsMatch(r.GamePath))
                .Select(r => r.GamePath).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
            lines.Add($"{(rule.Disabled || IgnoreExclusions ? "Disabled" : "Active")} · {rule.Description} · {paths.Length} matches");
            lines.AddRange(paths);
        }
        return new($"{_rules.Length} custom exclusions. Edit rules in the owning game profile.", lines);
    }

    private readonly UsageCache _cache = profile == null ? new() : UsageCache.For(profile);
    public int ReusedInputs { get; private set; }
    private Dictionary<string, RuntimeLoad> _loads = new(StringComparer.OrdinalIgnoreCase);
    public string RuntimeSummary => $"{_loads.Count} observed paths. Absence from a session cannot prove non-use.";

    internal async Task ImportLoadsAsync(string path, CancellationToken token)
    {
        var loads = await Task.Run(() =>
        {
            using var input = File.OpenRead(path);
            return RuntimeLoad.Read(input, Path.GetFileName(path), token);
        }, token);
        token.ThrowIfCancellationRequested();
        SetLoads(loads);
    }

    internal void ClearLoads() => SetLoads(new(StringComparer.OrdinalIgnoreCase));

    private void SetLoads(Dictionary<string, RuntimeLoad> loads)
    {
        _loads = loads;
        this.RaisePropertyChanged(nameof(RuntimeSummary));
        ShowUsage();
    }

    internal UsageComparison Observations() => new(RuntimeSummary,
        _loads.Values.OrderBy(l => l.Line).Select(l => l.Evidence).ToArray());

    internal Task<UsageComparison> ChainsAsync(CancellationToken token)
    {
        var usage = _usage ?? throw new InvalidOperationException("Run Find unused assets first.");
        var rules = ActiveRules;
        var loads = _loads;
        bool complete = _skipped == 0;
        var files = _all.Where(r => !r.Deleted && !r.IsRoot).Select(r => (r.GamePath, r.MapPartner)).ToArray();
        return Task.Run(() => UsageChains.Review(usage, files.Select(f => (f.GamePath,
            f.MapPartner != null || loads.ContainsKey(f.GamePath) || rules.Any(r => r.Matcher.IsMatch(f.GamePath)))),
            complete, token), token);
    }

    private bool _unusedOnly;
    private bool _includePlayers;
    private AssetRow[]? _unused;
    private AssetUsage? _usage;
    public bool CanExplainUsage => HasUsage && CanInspect;

    internal UsageComparison RegistrationReview()
    {
        var rows = _usage?.Registrations ?? [];
        int dynamicCount = rows.Count(r => r.Dynamic);
        int known = rows.Count(r => r.Library != null);
        return new($"{known} built-in, {rows.Count - dynamicCount - known} additional, {dynamicCount} dynamic lookups to review",
            rows.OrderByDescending(r => r.Dynamic).ThenBy(r => r.Library).ThenBy(r => r.Source)
                .ThenBy(r => r.Line).Select(r => r.Description).ToArray());
    }

    internal AssetExplanation ExplainUsage(AssetRow row)
    {
        return Explain(_usage ?? throw new InvalidOperationException("Run Find unused assets first."),
            row.GamePath, row.MapPartner, IncludePlayers, ActiveRules, _loads);
    }

    private static AssetExplanation Explain(AssetUsage usage, string path, string? partner, bool includePlayers,
        AssetExclusion[] exclusions, Dictionary<string, RuntimeLoad> loads)
    {
        var trace = usage.Explain(path);
        if (loads.TryGetValue(path, out var load)) trace.Uses.Add(load.Evidence);
        foreach (var rule in exclusions)
            if (rule.Matcher.IsMatch(path)) trace.Exclusions.Add(rule.Description);
        if (partner != null) trace.Exclusions.Add($"Paired map file · {partner}");
        if (!includePlayers && path.StartsWith("models/players/", StringComparison.OrdinalIgnoreCase))
            trace.Exclusions.Add("Player models are hidden by the scan filter.");
        return trace;
    }

    internal Task<AssetUsageReport> UsageReportAsync(CancellationToken token)
    {
        var usage = _usage ?? throw new InvalidOperationException("Run Find unused assets first.");
        var exclusions = ActiveRules;
        var loads = _loads;
        var rules = new UsageRules(profile?.Kind.ToString() ?? "OpenJK", IncludePlayers,
            (fileLimits ?? FileSizeLimits.Default).TextBytes, UsageCache.Version)
        {
            CustomExclusions = string.Join("\n", exclusions.Select(r => r.Description)),
            SourceDirectories = string.Join("\n", profile?.Settings.AssetSourceDirectories ?? []),
            Modules = string.Join("\n", profile?.Settings.AssetModules ?? [])
        };
        var settings = profile?.Settings;
        string name = string.IsNullOrEmpty(settings?.Name) ? rules.Game : settings.Name;
        var id = settings?.Id;
        bool complete = _skipped == 0;
        var coverage = Coverage;
        var rows = _all.Where(r => !r.Deleted && !r.IsRoot).Select(r =>
            (r.Member.Source, Member: r.IsNew ? null : r.Member.Index, r.GamePath, r.MapPartner,
                Size: r.Change?.Payload?.Length ?? r.Member.Size, Flagged: r.UsageIssue != null)).ToArray();
        return Task.Run(() =>
        {
            var files = rows.OrderBy(r => r.Source, StringComparer.Ordinal).ThenBy(r => r.Member)
                .ThenBy(r => r.GamePath, StringComparer.Ordinal).Select(r =>
                {
                    token.ThrowIfCancellationRequested();
                    var trace = Explain(usage, r.GamePath, r.MapPartner, rules.IncludePlayers, exclusions, loads);
                    return new UsageFile(r.Source, r.Member, r.GamePath, r.Size, r.Flagged,
                        trace.Uses.Order(StringComparer.Ordinal).ToArray(), trace.Exclusions.ToArray());
                }).ToArray();
            var inputs = coverage.OrderBy(c => c.Source, StringComparer.Ordinal).ThenBy(c => c.Member)
                .ThenBy(c => c.Path, StringComparer.Ordinal)
                .Select(c => new UsageCoverage(c.Source, c.Member, c.Path, c.Outcome.ToString(), c.Reason)).ToArray();
            return new AssetUsageReport(1, id, name, rules, complete, files, inputs)
            {
                Observations = loads.Values.OrderBy(l => l.Line).ToArray(),
                Registrations = usage.Registrations.OrderBy(r => r.Source, StringComparer.Ordinal)
                    .ThenBy(r => r.Member).ThenBy(r => r.Line).ThenBy(r => r.Lookup, StringComparer.Ordinal).ToArray()
            };
        }, token);
    }
    private int _modules;
    private int _skipped;
    public IReadOnlyList<ScanInput> Coverage { get; private set; } = [];
    public bool CanRetryScan => HasUsage && _skipped > 0;
    public string ScanSummary => $"{Coverage.Count(i => i.Outcome == ScanOutcome.Scanned):N0} scanned · " +
        $"{Coverage.Count(i => i.Outcome == ScanOutcome.Skipped):N0} skipped · " +
        $"{Coverage.Count(i => i.Outcome == ScanOutcome.Failed):N0} failed · {ReusedInputs:N0} input reads avoided";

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
        _usage = null;
        this.RaisePropertyChanged(nameof(CanExplainUsage));
        Coverage = [];
        this.RaisePropertyChanged(nameof(CanRetryScan));
        this.RaisePropertyChanged(nameof(HasUsage));
        UnusedOnly = false;
    }

    internal string UsageWarning => !HasUsage || _skipped == 0 ? "" :
        $"Incomplete scan. Skipped {_skipped:N0} {(_skipped == 1 ? "input" : "inputs")}. References may be missing. ";

    private void ShowUsage()
    {
        if (_unused == null) return;
        var rules = ActiveRules;
        foreach (var row in _unused)
            row.SetUnused((IncludePlayers || !row.GamePath.StartsWith("models/players/", StringComparison.OrdinalIgnoreCase))
                && !_loads.ContainsKey(row.GamePath) && !rules.Any(r => r.Matcher.IsMatch(row.GamePath)));
        string coverage = _modules == 0 ? "No game modules found" : $"{_modules} game modules scanned";
        Status = UsageWarning + $"{_unused.Count(r => r.UsageIssue != null):N0} with 0 references. {coverage}. {ScanSummary}. Check runtime uses before deleting.";
        ApplyFilter();
    }

    internal async Task FindUnusedAsync(CancellationToken token, Action<UsageProgress>? progress = null, bool full = false)
    {
        var requests = _all.Where(r => !r.IsRoot && !r.Deleted)
            .Select(r => new Request(r, r.Change, r.GamePath, 0)).ToArray();
        var profileText = new Dictionary<(string Source, int? Index), string?>();
        if (profile != null)
            foreach (var file in profile.Files.Where(f => f.HasPendingEdits || f.IsUnavailable))
                profileText[(file.SourcePk3Path ?? file.LoosePath!, file.ArchiveIndex)] = file.IsUnavailable ? null : file.CurrentText;

        var loaded = requests.Select(r => r.Row.Member.Source).ToHashSet(ProfileSettings.PathComparer);
        var unavailable = profile?.LooseSources.Where(p => !loaded.Contains(p.Key)).ToArray() ?? [];
        var roots = loaded.Concat(unavailable.Select(p => p.Key))
            .Select(Path.GetDirectoryName).Append(profile?.Settings.GameDirectory)
            .Concat(profile?.Assets.LooseRoots().Select(root => root.Path) ?? [])
            .OfType<string>().Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(ProfileSettings.PathComparer).ToArray();
        var customRules = ReadRules().ToArray();
        var modules = profile?.Settings.AssetModules.ToArray() ?? [];
        var sourceRoots = profile?.Settings.AssetSourceDirectories.ToArray() ?? [];
        var cache = new UsageCache.Scan(_cache, full);
        var game = profile?.Kind;
        int limit = (fileLimits ?? FileSizeLimits.Default).TextBytes;
        var usage = new AssetUsage(game, limit);
        var pending = new AssetUsage(game, limit);
        var coverage = new List<ScanInput>();
        int skipped = 0;
        var unused = await Task.Run(() =>
        {
            void Scan(Stream source, string path, long length, uint? crc, Action<long> report)
            {
                using var input = new UsageInput(source, length, crc, report, token);
                pending.Read(path, input, token);
                input.Verify();
            }

            void Accept(UsageKey key, AssetUsage.References data)
            {
                bool ignored = (key.Mode == "module" || AssetUsage.IsModule(Path.GetExtension(key.Path).ToLowerInvariant()))
                    && data.Modules == 0;
                coverage.Add(new(key.Source, key.Path, key.Member, ignored ? ScanOutcome.Skipped : ScanOutcome.Scanned,
                    ignored ? "Module belongs to another game." : ""));
                usage.Merge(data, new(key.Source, key.Path, key.Member, data.Modules > 0));
            }

            // A loose file can have been absent when the browser first built its inventory.
            var inputs = requests.Where(r => usage.Reads(r.Path)).ToList();
            foreach (var (path, order) in unavailable)
            {
                token.ThrowIfCancellationRequested();
                if (!usage.Reads(path)) continue;
                loaded.Add(path);
                try
                {
                    var member = AssetMember.Loose(path, order);
                    inputs.Add(new(new AssetRow(member), null, member.GamePath, 0));
                }
                catch (Exception ex) when (Unreadable(ex))
                {
                    skipped++;
                    coverage.Add(new(path, path, null, ScanOutcome.Failed, ex.Message));
                }
            }
            foreach (var group in inputs.GroupBy(r => r.Row.Member.Source, ProfileSettings.PathComparer))
            {
                token.ThrowIfCancellationRequested();
                int done = 0, total = group.Count();
                try
                {
                    using var source = group.Any(r => r.Edit?.Payload == null && r.Row.Member.Archived)
                        ? Open(group.Key) : null;
                    using var archive = source == null ? null : new ZipArchive(source, ZipArchiveMode.Read);
                    foreach (var request in group)
                    {
                        token.ThrowIfCancellationRequested();
                        var member = request.Row.Member;
                        void Report(long bytes) => progress?.Invoke(new(group.Key, request.Path, done + 1, total, bytes));
                        Report(0);
                        pending.ResetInput();
                        try
                        {
                            member.Stamp.Verify(group.Key);
                            var key = new UsageKey(group.Key, request.Path, member.Index, member.Stamp, member.Crc,
                                "asset", game, limit);
                            bool edited = profileText.TryGetValue((group.Key, member.Index), out var text);
                            bool reusable = !edited && request.Edit == null;
                            var cached = reusable ? cache.Get(key) : null;
                            if (cached != null)
                            {
                                if (archive != null) SaveService.CheckMember(member, archive);
                            }
                            else if (request.Edit?.Payload == null && edited)
                            {
                                if (text == null) throw new InvalidDataException(request.Row.LoadError ?? "Text unavailable. Reload the profile.");
                                pending.ReadText(request.Path, text, token);
                            }
                            else
                            {
                                using var input = OpenInput(request, archive);
                                var payload = request.Edit?.Payload;
                                Scan(input, request.Path, payload?.Length ?? member.Size,
                                    member.Archived && payload == null ? member.Crc : null, Report);
                                if (payload is FileReplacement file) file.Stamp.Verify(file.Path);
                            }
                            member.Stamp.Verify(group.Key);
                            var data = cached ?? pending.Capture();
                            if (reusable && cached == null) cache.Put(key, data);
                            Accept(key, data);
                        }
                        catch (Exception ex) when (Unreadable(ex))
                        {
                            skipped++;
                            coverage.Add(new(group.Key, request.Path, member.Index,
                                ex is UsageLimitException ? ScanOutcome.Skipped : ScanOutcome.Failed,
                                ex.Message));
                        }
                        done++;
                    }
                }
                catch (Exception ex) when (Unreadable(ex))
                {
                    foreach (var request in group.Skip(done))
                    {
                        skipped++;
                        coverage.Add(new(group.Key, request.Path, request.Row.Member.Index, ScanOutcome.Failed, ex.Message));
                    }
                }
            }

            void Failed(string path, Exception ex)
            {
                skipped++;
                coverage.Add(new(path, path, null, ScanOutcome.Failed, ex.Message));
            }

            var sources = new HashSet<string>(ProfileSettings.PathComparer);
            var scannedModules = loaded.Where(path => AssetUsage.IsModule(Path.GetExtension(path).ToLowerInvariant()))
                .ToHashSet(ProfileSettings.PathComparer);
            void ReadExternal(string path, bool module)
            {
                token.ThrowIfCancellationRequested();
                if (!(module ? scannedModules : sources).Add(path)) return;
                void Report(long bytes) => progress?.Invoke(new(path, Path.GetFileName(path), 1, 1, bytes));
                Report(0);
                try
                {
                    if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    {
                        skipped++;
                        coverage.Add(new(path, path, null, ScanOutcome.Skipped, "Linked input excluded."));
                        return;
                    }
                    pending.ResetInput();
                    var stamp = AssetStamp.Read(path);
                    var key = new UsageKey(path, path, null, stamp, 0, module ? "module" : "source", game, limit);
                    if (cache.Get(key) is { } cached)
                    {
                        stamp.Verify(path);
                        Accept(key, cached);
                        return;
                    }
                    using var stream = Open(path);
                    using var input = new UsageInput(stream, stamp.Length, null, Report, token);
                    if (module) pending.ReadStrings(path, input, token, forceModule: true);
                    else pending.ReadSource(path, input, token);
                    input.Verify();
                    stamp.Verify(path);
                    var data = pending.Capture();
                    cache.Put(key, data);
                    Accept(key, data);
                }
                catch (Exception ex) when (Unreadable(ex)) { Failed(path, ex); }
            }

            // Loose modules are usually beside the packages, outside the editable inventory.
            foreach (string path in modules) ReadExternal(path, true);
            foreach (string root in roots)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    foreach (string path in Directory.EnumerateFiles(root))
                    {
                        token.ThrowIfCancellationRequested();
                        if (AssetUsage.IsModule(Path.GetExtension(path).ToLowerInvariant())) ReadExternal(path, true);
                    }
                }
                catch (Exception ex) when (Unreadable(ex)) { Failed(root, ex); }
            }

            var directories = new Stack<string>(sourceRoots);
            var visited = new HashSet<string>(ProfileSettings.PathComparer);
            while (directories.TryPop(out string? directory))
            {
                token.ThrowIfCancellationRequested();
                if (!visited.Add(directory)) continue;
                try
                {
                    if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                    {
                        skipped++;
                        coverage.Add(new(directory, directory, null, ScanOutcome.Skipped, "Linked directory excluded."));
                        continue;
                    }
                    foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        if (entry is DirectoryInfo) directories.Push(entry.FullName);
                        else if (entry.Extension.ToLowerInvariant() is ".c" or ".cpp" or ".cc" or ".cxx" or ".h" or ".hpp" or ".inl")
                            ReadExternal(entry.FullName, false);
                    }
                }
                catch (Exception ex) when (Unreadable(ex)) { Failed(directory, ex); }
            }
            return requests.Where(r => r.Row.MapPartner == null && usage.IsUnused(r.Path)).Select(r => r.Row).ToArray();
        }, token);
        token.ThrowIfCancellationRequested();
        ClearUsage();
        cache.Commit();
        ReusedInputs = cache.Hits;
        _skipped = skipped;
        _modules = usage.Modules;
        _usage = usage;
        _rules = customRules;
        _unused = unused;
        this.RaisePropertyChanged(nameof(CanExplainUsage));
        Coverage = coverage.OrderByDescending(i => i.Outcome).ToArray();
        this.RaisePropertyChanged(nameof(CanRetryScan));
        this.RaisePropertyChanged(nameof(Coverage));
        this.RaisePropertyChanged(nameof(ScanSummary));
        this.RaisePropertyChanged(nameof(HasUsage));
        if (FormatOnly) FormatOnly = false;
        this.RaiseAndSetIfChanged(ref _unusedOnly, true, nameof(UnusedOnly));
        ShowUsage();
    }
}
