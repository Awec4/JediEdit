using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class AssetRow(AssetMember member) : ViewModelBase
{
    public AssetMember Member { get; } = member;
    public string Priority { get; private set; } = "Only copy";
    internal bool Ambiguous { get; private set; }
    internal AssetReplacement? Change { get; private set; }
    public string State => Change == null ? Priority : "Staged";
    public string Details => $"{Member.Source}  ·  {Priority}" + (Change == null ? "" :
        $"\nReplacement: {Change.Path}  ·  {Change.Stamp.Length:N0} B\nSHA-256: {Change.Sha256}");

    internal void SetChange(AssetReplacement? change)
    {
        Change = change;
        this.RaisePropertyChanged(nameof(State));
        this.RaisePropertyChanged(nameof(Details));
    }

    internal void SetPriority(bool winner, bool ambiguous)
    {
        Ambiguous = ambiguous;
        Priority = ambiguous ? "Ambiguous" : winner ? "Winner" : "Shadowed";
        this.RaisePropertyChanged(nameof(Priority));
        this.RaisePropertyChanged(nameof(State));
        this.RaisePropertyChanged(nameof(Details));
    }
}

public sealed class AssetBrowserViewModel(GameProfile? profile) : ViewModelBase
{
    private readonly List<AssetRow> _all = [];
    private Task? _profileLoad;
    private string _filter = "";
    private AssetRow? _selected;
    private string _status = "";
    private bool _stagedOnly;

    public IReadOnlyList<AssetRow> Rows { get; private set; } = [];
    public bool HasChanges => _staged.Count != 0;
    public string Summary => $"{Rows.Count:N0} of {_all.Count:N0} assets   ·   {_staged.Count} staged";
    private readonly HashSet<AssetRow> _staged = [];
    public string Status
    {
        get => _status;
        set => this.RaiseAndSetIfChanged(ref _status, value);
    }

    public string Filter
    {
        get => _filter;
        set { this.RaiseAndSetIfChanged(ref _filter, value ?? ""); FilterRows(); }
    }

    public bool StagedOnly
    {
        get => _stagedOnly;
        set { this.RaiseAndSetIfChanged(ref _stagedOnly, value); FilterRows(); }
    }

    public AssetRow? Selected
    {
        get => _selected;
        set { this.RaiseAndSetIfChanged(ref _selected, value); UpdateActions(); }
    }

    public bool CanReplace => Selected is { Ambiguous: false };
    public bool CanRevert => Selected?.Change != null;
    public bool CanSave => Selected != null && ChangesFor(Selected.Member.Source).Any();
    public string SaveLabel => Selected?.Member.Archived == true ? "Save new PK3…" : "Save copy…";

    private IEnumerable<AssetRow> ChangesFor(string path) =>
        _staged.Where(r => ProfileSettings.PathComparer.Equals(r.Member.Source, path));

    private void UpdateActions()
    {
        this.RaisePropertyChanged(nameof(CanReplace));
        this.RaisePropertyChanged(nameof(CanRevert));
        this.RaisePropertyChanged(nameof(CanSave));
        this.RaisePropertyChanged(nameof(SaveLabel));
    }

    private void FilterRows()
    {
        var selected = Selected;
        Rows = _all.Where(r => (!StagedOnly || r.Change != null) &&
            (r.Member.GamePath.Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
             r.Member.Source.Contains(Filter, StringComparison.OrdinalIgnoreCase))).ToArray();
        this.RaisePropertyChanged(nameof(Rows));
        this.RaisePropertyChanged(nameof(Summary));
        Selected = selected != null && Rows.Contains(selected) ? selected : Rows.FirstOrDefault();
    }

    public Task LoadAsync(CancellationToken token)
    {
        if (profile == null) return Task.CompletedTask;
        if (_profileLoad == null || _profileLoad.IsCanceled || _profileLoad.IsFaulted)
            _profileLoad = LoadProfileAsync(profile, token);
        return _profileLoad;
    }

    private async Task LoadProfileAsync(GameProfile source, CancellationToken token)
    {
        var loose = await Task.Run(() =>
        {
            var rows = new List<AssetMember>();
            foreach (var pair in source.LooseSources)
            {
                token.ThrowIfCancellationRequested();
                try { rows.Add(AssetMember.Loose(pair.Key, pair.Value)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // An unavailable loose source must not hide the remaining inventory.
                }
            }
            return rows;
        }, token);
        token.ThrowIfCancellationRequested();
        var existing = _all.Select(row => row.Member.Source).ToHashSet(ProfileSettings.PathComparer);
        Add(source.ArchiveMembers.Concat(loose).Where(member => !existing.Contains(member.Source)));
        if (loose.Count < source.LooseSources.Count)
            Status = $"{source.LooseSources.Count - loose.Count} loose files are unavailable.";
    }

    // A standalone source bypasses text parsing, including the editable text size limit.
    public async Task BrowseAsync(string path, bool archive, CancellationToken token)
    {
        path = Path.GetFullPath(path);
        if (_all.Any(r => ProfileSettings.PathComparer.Equals(r.Member.Source, path)))
            throw new InvalidOperationException("Source already loaded. Search for its path.");
        int order = _all.Select(r => r.Member.AddOrder).DefaultIfEmpty().Max() + 1;
        var items = await Task.Run(() =>
        {
            if (!archive) return new List<AssetMember> { AssetMember.Loose(path, order) };
            var stamp = AssetStamp.Read(path);
            using var zip = ZipFile.OpenRead(path);
            var members = new List<AssetMember>();
            for (int i = 0; i < zip.Entries.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var entry = zip.Entries[i];
                if (!entry.FullName.EndsWith('/') && !entry.FullName.EndsWith('\\'))
                    members.Add(AssetMember.FromEntry(path, stamp, entry, i));
            }
            return members;
        }, token);
        Filter = "";
        StagedOnly = false;
        Add(items);
        Selected = Rows.FirstOrDefault(r => ProfileSettings.PathComparer.Equals(r.Member.Source, path));
        Status = $"Opened {items.Count:N0} assets for this session.";
    }

    private void Add(IEnumerable<AssetMember> members)
    {
        _all.AddRange(members.Select(m => new AssetRow(m)));
        _all.Sort((a, b) =>
        {
            int result = StringComparer.OrdinalIgnoreCase.Compare(a.Member.GamePath, b.Member.GamePath);
            if (result != 0) return result;
            result = b.Member.PriorityAgainst(a.Member);
            if (result != 0) return result;
            result = ProfileSettings.PathComparer.Compare(a.Member.Source, b.Member.Source);
            return result != 0 ? result : Nullable.Compare(a.Member.Index, b.Member.Index);
        });
        // Equal paths and then equal sources are adjacent. Avoid allocating groups for
        // every unique texture and sound in a large archive.
        for (int start = 0; start < _all.Count;)
        {
            int end = start + 1;
            while (end < _all.Count && StringComparer.OrdinalIgnoreCase.Equals(
                _all[start].Member.GamePath, _all[end].Member.GamePath)) end++;
            if (end > start + 1)
            {
                for (int i = start; i < end; i++)
                {
                    string source = _all[i].Member.Source;
                    bool duplicate = (i > start && ProfileSettings.PathComparer.Equals(source, _all[i - 1].Member.Source)) ||
                        (i + 1 < end && ProfileSettings.PathComparer.Equals(source, _all[i + 1].Member.Source));
                    _all[i].SetPriority(i == start, duplicate);
                }
            }
            start = end;
        }
        FilterRows();
    }

    public async Task ReplaceAsync(string path, CancellationToken token)
    {
        var row = Selected ?? throw new InvalidOperationException("Select an asset to replace.");
        if (row.Ambiguous) throw new InvalidDataException("Duplicate member names. Export by index instead.");
        if (Dirty(row.Member).Any(f => !row.Member.Archived ||
                f.NormalizedPath.Equals(row.Member.GamePath, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Resolve unsaved text edits to this member before replacing it.");
        var change = await Task.Run(() => SaveService.Stage(row.Member, path, token), token);
        row.SetChange(change);
        if (_staged.Add(row) && _staged.Count == 1) this.RaisePropertyChanged(nameof(HasChanges));
        this.RaisePropertyChanged(nameof(Summary));
        UpdateActions();
        Status = "Replacement staged. Save to a new file to apply it.";
    }

    private IEnumerable<GameFile> Dirty(AssetMember member) => (profile?.Files ?? []).Where(f =>
        f.HasPendingEdits && ProfileSettings.PathComparer.Equals(f.SourcePk3Path ?? f.LoosePath, member.Source));

    public string Review()
    {
        var member = Selected!.Member;
        var names = ChangesFor(member.Source).Select(r => r.Member.GamePath)
            .Concat(Dirty(member).Select(f => f.EntryPath + " (text edit)")).ToArray();
        return $"Save {names.Length} changes from {member.Source} to a new file?\n\n" +
            string.Join("\n", names.Take(8)) + (names.Length > 8 ? $"\n… and {names.Length - 8} more" : "");
    }

    public void Revert()
    {
        if (Selected is not { Change: not null } row) return;
        ClearChanges([row]);
        Status = "Replacement removed.";
    }

    public async Task SaveAsync(string target, CancellationToken token)
    {
        var rows = ChangesFor(Selected!.Member.Source).ToArray();
        var write = SaveService.PrepareAssets(rows.Select(r => r.Change!).ToArray(), profile?.Files ?? [], target, token);
        await Task.Run(write, token);
        ClearChanges(rows);
        Status = $"Saved {target}. Original sources and editor text are unchanged.";
    }

    private void ClearChanges(IEnumerable<AssetRow> rows)
    {
        foreach (var row in rows)
        {
            row.SetChange(null);
            _staged.Remove(row);
        }
        if (!HasChanges) this.RaisePropertyChanged(nameof(HasChanges));
        FilterRows();
    }

    public async Task ExportAsync(string target, CancellationToken token)
    {
        var member = Selected!.Member;
        await Task.Run(() => SaveService.ExportOriginal(member, target, token), token);
        Status = $"Exported original to {target}";
    }
}
