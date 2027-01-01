using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class AssetRow(AssetMember member) : ViewModelBase
{
    public AssetMember Member { get; } = member;
    public string Priority { get; private set; } = "Only copy";
    internal bool Ambiguous { get; private set; }
    private GameFile? _stagedText;
    internal GameFile? StagedText => Change?.Payload is TextReplacement text
        ? _stagedText ??= new GameFile(text.Bytes, GamePath, null, null, 0) : null;
    internal AssetEdit? Change { get; private set; }
    public bool IsNew => Change?.IsNew == true;
    public bool Deleted => Change is { Destination: null };
    public bool IsRoot => Member.IsArchiveRoot && !IsNew;
    public string GamePath => Change?.Destination ?? (IsRoot ? "(Empty PK3)" : Member.GamePath);
    public string Origin => IsNew ? Path.GetFileName(Member.Source) : Member.Origin;
    public string SizeText => IsRoot || Deleted ? "—" : Change?.Payload is { } payload
        ? $"{payload.Length:N0} B" : Member.SizeText;
    /// <summary>Why the profile could not load this text member (AUD-07), if it knows.</summary>
    public string? LoadError { get; internal set; }

    public string? FormatWarning { get; private set; }
    public DiagnosticIssue? UsageIssue { get; private set; }
    internal string? MapPartner { get; private set; }

    internal void SetMapPartner(string? path)
    {
        if (MapPartner == path) return;
        MapPartner = path;
        this.RaisePropertyChanged(nameof(Details));
    }
    public string RowStatus => State + (FormatWarning == null ? "" : "\nCheck format") +
        (UsageIssue == null ? "" : "\nInfo · 0 refs");
    public string AccessibleDescription => Description + (FormatWarning == null ? "" : ", Check format") +
        (UsageIssue == null ? "" : ", Information, zero references");

    internal void SetUnused(bool unused)
    {
        if (unused == (UsageIssue != null)) return;
        UsageIssue = unused ? AssetUsage.Issue(GamePath) : null;
        this.RaisePropertyChanged(nameof(UsageIssue));
        this.RaisePropertyChanged(nameof(RowStatus));
        this.RaisePropertyChanged(nameof(AccessibleDescription));
        this.RaisePropertyChanged(nameof(Details));
    }

    internal bool MovieHeaderObserved { get; private set; }
    private string? _formatNote;

    internal void SetFormatWarning(string message, bool observed = false)
    {
        MovieHeaderObserved = observed;
        // A recognized movie header is information, not a format problem.
        FormatWarning = observed ? null : message;
        _formatNote = observed ? message : null;
        this.RaisePropertyChanged(nameof(RowStatus));
        this.RaisePropertyChanged(nameof(AccessibleDescription));
        this.RaisePropertyChanged(nameof(Details));
    }

    public string State => Change == null && LoadError != null ? "Not loaded" : Change switch
    {
        null => IsRoot ? "Empty" : Priority,
        { Destination: null } => "Delete",
        { DuplicatedFrom: not null } => "Duplicate",
        { IsNew: true } => "Add",
        _ when GamePath != Member.GamePath => "Move/rename",
        { Payload: TextReplacement } => "Edit text",
        { Payload: PngReplacement } => "Edit PNG",
        { Payload: BuildReplacement build } => build.Label,
        { Payload: ModelReplacement } => "Edit model",
        { Payload: SoundReplacement } => "Convert sound",
        _ => "Replace"
    };
    public string Description
    {
        get
        {
            string? from = Change?.DuplicatedFrom ??
                (!Member.IsArchiveRoot && GamePath != Member.GamePath ? Member.GamePath : null);
            string path = from == null ? GamePath : $"{from} → {GamePath}";
            return $"{State} {path}{PayloadSuffix}";
        }
    }

    /// <summary>Names new content when <see cref="State"/> tells only where the asset comes from or goes to.</summary>
    internal string PayloadSuffix =>
        Change?.Payload == null || !(IsNew || GamePath != Member.GamePath) ? "" : Change.Payload switch
        {
            TextReplacement => " (text edit)",
            PngReplacement => " (PNG edit)",
            BuildReplacement build => $" ({build.Label})",
            ModelReplacement => " (model edit)",
            SoundReplacement => " (converted sound)",
            _ => " (replacement)"
        };
    private string _priorityReason = "";
    public string Details => $"{Member.Source}  ·  {Priority}" + _priorityReason +
        (MapPartner == null ? "" : $"\nLinked map file: {MapPartner}") +
        (UsageIssue is { } issue ? $"\n{issue.Severity} {issue.Code} · {issue.Message} {issue.Suggestion}" : "") +
        ((FormatWarning ?? _formatNote) is { } format ? $"\n{format}" : "") +
        (LoadError == null ? "" : $"\nNot loaded: {LoadError}") +
        (Change == null ? "" : $"\n{Description}") + (Change?.Payload is { } file ?
        $"\n{(file is FileReplacement input ? input.Path : file is BuildReplacement build ? build.Label : file is PngReplacement ? "Edited PNG" : file is ModelReplacement ? "Edited model" : file is SoundReplacement ? "Converted sound" : "Edited text")}  ·  {file.Length:N0} B\nSHA-256: {file.Sha256}" : "");

    internal void SetChange(AssetEdit? change)
    {
        _stagedText = null;
        Change = change;
        MovieHeaderObserved = false;
        FormatWarning = null;
        _formatNote = null;
        this.RaisePropertyChanged(nameof(GamePath));
        this.RaisePropertyChanged(nameof(SizeText));
        this.RaisePropertyChanged(nameof(IsNew));
        this.RaisePropertyChanged(nameof(Deleted));
        this.RaisePropertyChanged(nameof(Description));
        this.RaisePropertyChanged(nameof(State));
        this.RaisePropertyChanged(nameof(RowStatus));
        this.RaisePropertyChanged(nameof(AccessibleDescription));
        this.RaisePropertyChanged(nameof(Details));
    }

    internal void SetPriority(string priority, bool ambiguous = false, string reason = "")
    {
        if (Priority == priority && Ambiguous == ambiguous && reason == _priorityReason) return;
        _priorityReason = reason;
        Ambiguous = ambiguous;
        Priority = priority;
        this.RaisePropertyChanged(nameof(Priority));
        this.RaisePropertyChanged(nameof(Description));
        this.RaisePropertyChanged(nameof(State));
        this.RaisePropertyChanged(nameof(RowStatus));
        this.RaisePropertyChanged(nameof(AccessibleDescription));
        this.RaisePropertyChanged(nameof(Details));
    }
}

/// <param name="templates">Templates for the save load check on included text edits;
/// defaults to the bundled templates beside the app, as the main window loads them.</param>
/// <param name="countErrors">Ordinary diagnostic error count per file, used to confirm
/// before writing files with errors, as ordinary Save does. Without it (or without
/// <paramref name="confirm"/>) only the blocking load check runs.</param>
/// <param name="confirm">Asks whether to save despite ordinary validation errors.</param>
/// <param name="compare">Compares unsaved text with its original, by form fields where possible.</param>
/// <param name="hasEntry">Whether the main window has a row for a file, so that it can open it.</param>
public sealed partial class AssetBrowserViewModel(
    GameProfile? profile, AssetSource? initial = null,
    TemplateService? templates = null,
    Func<GameFile, int>? countErrors = null,
    Func<string, string, Task<bool>>? confirm = null,
    Func<GameFile, CancellationToken, FileComparison>? compare = null,
    Func<GameFile, bool>? hasEntry = null,
    FileSizeLimits? fileLimits = null,
    Action<IReadOnlyCollection<GameFile>>? refreshDocuments = null) : ViewModelBase
{
    private readonly TemplateService _templates = templates ?? TemplateService.Default.Value;

    private readonly List<AssetRow> _all = [];
    private readonly Dictionary<string, List<string>> _directories = new(ProfileSettings.PathComparer);
    private readonly Dictionary<string, int> _sourceOrder = new(ProfileSettings.PathComparer);
    private Task? _profileLoad;
    private string _filter = "";
    private ObservableCollection<AssetRow>? _selectedRows;
    private string _status = "";
    private bool _stagedOnly;

    public IReadOnlyList<AssetRow> Rows { get; private set; } = [];
    public bool HasChanges => _staged.Count != 0;
    public string Summary => $"{Rows.Count:N0} of {_all.Count:N0} rows   ·   {_staged.Count} staged";
    private readonly HashSet<AssetRow> _staged = [];
    public string Status
    {
        get => _status;
        set => this.RaiseAndSetIfChanged(ref _status, value);
    }

    public string Filter
    {
        get => _filter;
        set
        {
            value ??= "";
            if (_filter == value) return;
            this.RaiseAndSetIfChanged(ref _filter, value);
            CancelFilter();
            PendingFilter = DelayFilterAsync();
        }
    }

    private CancellationTokenSource? _filterDelay;
    internal Task PendingFilter { get; private set; } = Task.CompletedTask;

    private async Task DelayFilterAsync()
    {
        using var delay = new CancellationTokenSource();
        _filterDelay = delay;
        try
        {
            await Task.Delay(150, delay.Token);
        }
        catch (OperationCanceledException) when (delay.IsCancellationRequested)
        {
            return;
        }

        if (_filterDelay != delay) return;
        _filterDelay = null;
        try
        {
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Status = $"Filter failed: {ex.GetBaseException().Message}";
        }
    }

    internal void CancelFilter()
    {
        var delay = _filterDelay;
        _filterDelay = null;
        delay?.Cancel();
    }

    public bool StagedOnly
    {
        get => _stagedOnly;
        set { this.RaiseAndSetIfChanged(ref _stagedOnly, value); ApplyFilter(); }
    }

    public ObservableCollection<AssetRow> SelectedRows
    {
        get
        {
            if (_selectedRows != null) return _selectedRows;
            _selectedRows = [];
            _selectedRows.CollectionChanged += (_, _) =>
            {
                this.RaisePropertyChanged(nameof(Selected));
                UpdateActions();
            };
            return _selectedRows;
        }
    }

    public AssetRow? Selected
    {
        get => SelectedRows.FirstOrDefault();
        set
        {
            if (value == Selected && SelectedRows.Count <= 1)
            {
                UpdateActions();
                return;
            }
            SelectedRows.Clear();
            if (value != null) SelectedRows.Add(value);
        }
    }

    public bool CanExport => Selected is { IsNew: false, IsRoot: false };
    public bool CanInspect => Selected is { Deleted: false, IsRoot: false };
    public bool CanAdd => Selected?.Member.Archived == true;
    public bool CanReplace => Selected is { Ambiguous: false, Deleted: false, IsRoot: false } row &&
        (!AssetFormatCheck.IsCinematic(row.GamePath) || row.MovieHeaderObserved);
    public bool CanValidateModel => CanInspect && Selected!.GamePath.EndsWith(".glm", StringComparison.OrdinalIgnoreCase);
    public bool CanEditModel => CanReplace && Selected!.GamePath.EndsWith(".glm", StringComparison.OrdinalIgnoreCase);
    public bool CanEditPath => CanAdd && Selected is { Deleted: false, IsRoot: false };
    public bool CanDuplicate => CanEditPath && Selected is { Ambiguous: false };
    public bool CanRevert => Selected?.Change != null;
    public bool CanSave => Selected != null && ChangesFor(Selected.Member.Source).Any();
    public string SaveLabel => Selected?.Member.Archived == true ? "Save new PK3…" : "Save copy…";

    /// <summary>An underscore sorts after the dot of the original's extension and a hyphen before it,
    /// so only the underscore lets a new pk3 win over its source in the same folder.</summary>
    internal static string SuggestSaveName(string path) =>
        Path.GetFileNameWithoutExtension(path) + "_edited" + Path.GetExtension(path);

    private IEnumerable<AssetRow> ChangesFor(string path) =>
        _staged.Where(r => ProfileSettings.PathComparer.Equals(r.Member.Source, path));

    private void UpdateActions()
    {
        this.RaisePropertyChanged(nameof(CanExport));
        this.RaisePropertyChanged(nameof(CanInspect));
        this.RaisePropertyChanged(nameof(CanExplainUsage));
        this.RaisePropertyChanged(nameof(CanAdd));
        this.RaisePropertyChanged(nameof(CanEditPath));
        this.RaisePropertyChanged(nameof(CanReviewReferences));
        this.RaisePropertyChanged(nameof(CanFindSounds));
        this.RaisePropertyChanged(nameof(CanFindVariants));
        this.RaisePropertyChanged(nameof(CanConvertSound));
        this.RaisePropertyChanged(nameof(CanBundleSounds));
        this.RaisePropertyChanged(nameof(CanDuplicate));
        this.RaisePropertyChanged(nameof(CanReplace));
        this.RaisePropertyChanged(nameof(CanTranscode));
        this.RaisePropertyChanged(nameof(CanStageNavigation));
        this.RaisePropertyChanged(nameof(CanCompileScript));
        this.RaisePropertyChanged(nameof(CanLinkModule));
        this.RaisePropertyChanged(nameof(CanBuildSkeleton));
        this.RaisePropertyChanged(nameof(CanBuildMap));
        this.RaisePropertyChanged(nameof(CanValidateModel));
        this.RaisePropertyChanged(nameof(CanEditModel));
        this.RaisePropertyChanged(nameof(CanRevert));
        this.RaisePropertyChanged(nameof(CanUndoAsset));
        this.RaisePropertyChanged(nameof(CanRedoAsset));
        this.RaisePropertyChanged(nameof(CanSave));
        this.RaisePropertyChanged(nameof(SaveLabel));
    }

    private bool MatchesFilter(AssetRow row) =>
        row.GamePath.Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
        row.Member.GamePath.Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
        row.Member.Source.Contains(Filter, StringComparison.OrdinalIgnoreCase);

    private bool Visible(AssetRow row) => (!FormatOnly || row.FormatWarning != null) &&
        (!UnusedOnly || row.UsageIssue != null) &&
        (!StagedOnly || row.Change != null) &&
        (!row.IsRoot || !ChangesFor(row.Member.Source).Any()) && (Filter.Length == 0 || MatchesFilter(row));

    public void ApplyFilter()
    {
        CancelFilter();
        var selected = Selected;
        Rows = CategoryRows().ToArray();
        this.RaisePropertyChanged(nameof(Rows));
        this.RaisePropertyChanged(nameof(Summary));
        Selected = selected != null && Rows.Contains(selected) ? selected : Rows.FirstOrDefault();
    }

    public Task LoadAsync(CancellationToken token)
    {
        if (profile == null) return Task.CompletedTask;
        if (_profileLoad == null || _profileLoad.IsCanceled || _profileLoad.IsFaulted)
            _profileLoad = LoadProfileAsync(profile, token);
        else if (_profileLoad.IsCompletedSuccessfully && Category != AssetCategory.Any)
            ApplyFilter();
        return _profileLoad;
    }

    private async Task LoadProfileAsync(GameProfile source, CancellationToken token)
    {
        var loose = await Task.Run(() =>
        {
            source.Assets.Categories.WarmEffects(token);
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
        Add(source.ArchiveMembers.Concat(loose).Where(member => !existing.Contains(member.Source)), token);
        int missing = source.LooseSources.Count - loose.Count;
        if (missing > 0) Status = $"{missing} loose files are unavailable.";
    }

    /// <summary>Selects the asset this browser was opened for, once the inventory is loaded.</summary>
    public async Task SelectInitialAsync(CancellationToken token)
    {
        if (initial == null) return;
        string source = initial.ArchivePath ?? Path.GetFullPath(initial.LoosePath!);
        var row = Rows.FirstOrDefault(r => SameSource(r, source) &&
            (initial.ArchivePath == null || r.Member.Name == initial.EntryName));
        // The game also reads loose files from its folders that were never opened here.
        if (row != null) Selected = row;
        else if (initial.ArchivePath == null) await BrowseAsync(source, archive: false, token);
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
                members.Add(AssetMember.FromEntry(path, stamp, entry, i));
            }
            if (members.All(m => m.IsDirectory)) members.Add(AssetMember.ArchiveRoot(path, stamp));
            return members;
        }, token);
        AssetType = AllTypes;
        Filter = "";
        StagedOnly = false;
        FormatOnly = false;
        Add(items, token);
        Selected = Rows.FirstOrDefault(r => ProfileSettings.PathComparer.Equals(r.Member.Source, path));
        Status = Selected?.IsRoot == true ? "Empty PK3. Choose Add file to begin." :
            $"Opened {items.Count(m => !m.IsDirectory):N0} assets for this session.";
    }

    private readonly Dictionary<string, string> _loadErrorsByLoose = new(ProfileSettings.PathComparer);
    private readonly Dictionary<(string Source, int Index), string> _loadErrorsByArchive = [];
    private bool _loadErrorsKnown;

    // The profile's unavailable placeholders (AUD-07), by source. Learned once: the
    // browser inventory is a snapshot of the profile as loaded.
    private void LearnLoadErrors()
    {
        if (_loadErrorsKnown) return;
        _loadErrorsKnown = true;
        if (profile == null) return;
        foreach (var file in profile.Files.Where(f => f.IsUnavailable))
        {
            if (file.SourcePk3Path is { } source && file.ArchiveIndex is int index)
                _loadErrorsByArchive[(source, index)] = file.UnavailableReason!;
            else if (file.LoosePath is { } loose)
                _loadErrorsByLoose[loose] = file.UnavailableReason!;
        }
    }

    private void Add(IEnumerable<AssetMember> members, CancellationToken token)
    {
        ClearUsage();
        LearnLoadErrors();
        int first = _all.Count;
        foreach (var member in members)
        {
            _sourceOrder.TryAdd(member.Source, _sourceOrder.Count);
            if (!member.IsDirectory)
            {
                var row = new AssetRow(member);
                if (member.Index is int index && _loadErrorsByArchive.TryGetValue((member.Source, index), out var archivedError))
                    row.LoadError = archivedError;
                else if (!member.Archived && _loadErrorsByLoose.TryGetValue(member.Source, out var looseError))
                    row.LoadError = looseError;
                _all.Add(row);
                continue;
            }
            if (!_directories.TryGetValue(member.Source, out var paths))
                _directories[member.Source] = paths = [];
            paths.Add(member.GamePath);
        }
        CheckFormats(_all.Skip(first), token);
        RefreshInventory();
    }

    private bool _deferRefresh;

    private void RefreshInventory()
    {
        if (_deferRefresh) return;
        ResetCategoryCaches();
        LinkMapFiles();
        _all.Sort((a, b) =>
        {
            int result = StringComparer.OrdinalIgnoreCase.Compare(a.GamePath, b.GamePath);
            if (result != 0) return result;
            result = a.Deleted.CompareTo(b.Deleted);
            if (result != 0) return result;
            result = b.Member.PriorityAgainst(a.Member);
            if (result != 0) return result;
            result = _sourceOrder[a.Member.Source].CompareTo(_sourceOrder[b.Member.Source]);
            return result != 0 ? result : Nullable.Compare(a.Member.Index, b.Member.Index);
        });
        // Deleted rows stay visible for review but no longer compete for priority.
        for (int start = 0; start < _all.Count;)
        {
            var first = _all[start];
            if (first.Deleted || first.IsRoot)
            {
                first.SetPriority(first.Deleted ? "Omitted from output" : "Select Add to import a file");
                start++;
                continue;
            }
            int end = start + 1;
            while (end < _all.Count && !_all[end].Deleted && !_all[end].IsRoot &&
                   StringComparer.OrdinalIgnoreCase.Equals(first.GamePath, _all[end].GamePath)) end++;
            for (int i = start; i < end; i++)
            {
                string source = _all[i].Member.Source;
                bool duplicate = (i > start && SameSource(_all[i - 1], source)) ||
                    (i + 1 < end && SameSource(_all[i + 1], source));
                string detail = "";
                if (end > start + 1)
                {
                    first.Member.PriorityAgainst(_all[i == start ? start + 1 : i].Member, out var reason);
                    detail = $"\nWinner: {first.Member.Source}" +
                        (first.Member.Index is int index ? $" · #{index + 1}" : "") + $" · {reason}";
                    if (duplicate) detail += ". Repeated archive path. The last member wins within that archive.";
                }
                _all[i].SetPriority(duplicate ? "Ambiguous" : end == start + 1 ? "Only copy" :
                    i == start ? "Winner" : "Shadowed", duplicate, detail);
            }
            start = end;
        }
        ApplyFilter();
    }

    private static bool SameSource(AssetRow row, string source) =>
        ProfileSettings.PathComparer.Equals(row.Member.Source, source);

    private AssetRow EditableMember() => CanEditPath ? Selected! :
        throw new InvalidOperationException("Select an active PK3 member.");

    internal string ValidateDestination(string destination, bool moving) =>
        moving ? ResolveMove(EditableMember(), destination).Path : ValidatePath(Selected!.Member.Source, destination);

    private (string Path, bool Revert) ResolveMove(AssetRow row, string destination)
    {
        string path = destination.Replace('\\', '/');
        if (path == row.GamePath) return (path, false);
        if (!row.IsNew && path == row.Member.GamePath && row.Change?.Payload == null)
        {
            ValidateRevert(row);
            return (path, true);
        }
        return (ValidatePath(row.Member.Source, path, row), false);
    }

    private string ValidatePath(string source, string destination, AssetRow? except) =>
        ValidatePath(source, destination, except == null ? null : new HashSet<AssetRow> { except });

    private string ValidatePath(string source, string destination, IReadOnlySet<AssetRow>? except = null)
    {
        string path = ArchivePaths.Destination(destination);
        if (_directories.TryGetValue(source, out var folders))
        {
            string prefix = path + "/";
            if (folders.Any(folder => folder.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"A folder already occupies {path} in this PK3.");
        }
        var conflict = _all.FirstOrDefault(r => except?.Contains(r) != true && !r.Deleted && !r.IsRoot &&
            SameSource(r, source) && ArchivePaths.Conflicts(r.GamePath, path));
        if (conflict != null)
            throw new InvalidDataException($"Path conflicts with {conflict.GamePath} in this PK3.");
        return path;
    }

    public async Task AddAsync(string input, string destination, CancellationToken token)
    {
        if (!CanAdd) throw new InvalidOperationException("Select the destination PK3 first.");
        var member = Selected!.Member;
        string path = ValidatePath(member.Source, destination);
        var root = AssetMember.ArchiveRoot(member.Source, member.Stamp);
        var payload = await Task.Run(() => SaveService.Stage(root, input, token), token);
        Stage(new AssetRow(root), new AssetEdit(root, path, payload, IsNew: true));
    }

    public void Duplicate(string destination)
    {
        var row = EditableMember();
        if (!CanDuplicate) throw new InvalidDataException("Resolve duplicate member names before duplicating.");
        string path = ValidatePath(row.Member.Source, destination);
        Stage(new AssetRow(row.Member), new AssetEdit(row.Member, path, row.Change?.Payload,
            IsNew: true, DuplicatedFrom: row.GamePath));
    }

    public void RenameOrMove(string destination)
    {
        var row = EditableMember();
        var (path, revert) = ResolveMove(row, destination);
        if (path == row.GamePath) return;
        if (revert)
        {
            RevertRow(row);
            return;
        }
        Stage(row, row.Change is { } edit ? edit with { Destination = path } : new AssetEdit(row.Member, path));
    }

    public void Delete()
    {
        var row = EditableMember();
        if (row.IsNew)
        {
            Revert();
            return;
        }
        CheckTextConflict(row);
        Stage(row, new AssetEdit(row.Member, null));
    }

    private void Stage(AssetRow row, AssetEdit change, bool recording = true)
    {
        if (recording) Record(row, change);
        bool added = change.IsNew && !row.IsNew;
        bool structural = added || change.Destination != row.GamePath;
        ResetCategoryCaches();
        // Keep a corrected replacement selected so it can still be reviewed and saved.
        if (FormatOnly) FormatOnly = false;
        ClearUsage();
        row.SetChange(change);
        CheckFormats([row]);
        if (added) _all.Add(row);
        if (_staged.Add(row) && _staged.Count == 1) this.RaisePropertyChanged(nameof(HasChanges));
        // A staged shader edit can remove the last declaration matching the filter.
        if (HasCategories && !MatchesCategory(row))
        {
            Category = AssetCategory.Any;
            if (!MatchesCategory(row)) AssetType = AllTypes;
        }
        if (structural)
        {
            if (!MatchesFilter(row)) Filter = "";
            RefreshInventory();
            Selected = row;
        }
        else
        {
            // A runner edit can also change the category of its old and new targets.
            if (Category != AssetCategory.Any && SelectedType?.Id == "effect") ApplyFilter();
            this.RaisePropertyChanged(nameof(Summary));
            UpdateActions();
        }
        Status = $"{row.Description} staged. Save to a new file to apply changes.";
    }

    private bool HasTextConflict(AssetRow row) =>
        !row.IsNew && Dirty(row.Member).Any(f => !row.Member.Archived ||
            f.NormalizedPath.Equals(row.Member.GamePath, StringComparison.OrdinalIgnoreCase));

    private void CheckTextConflict(AssetRow row)
    {
        if (HasTextConflict(row))
            throw new InvalidOperationException("Resolve unsaved text edits to this member first.");
    }

    internal Func<GameFile, CancellationToken, FileComparison> Compare { get; } =
        compare ?? FileComparison.CompareOriginal;

    /// <summary>Decides where <b>Open in editor</b> leads for the selected row.</summary>
    public Task<AssetTarget> ChooseTargetAsync(CancellationToken token)
    {
        if (!CanInspect) throw new InvalidOperationException("Select an active asset.");
        var row = Selected!;
        bool changes = HasChanges;
        var file = profile?.Files.FirstOrDefault(f => f.ArchiveIndex == row.Member.Index &&
            ProfileSettings.PathComparer.Equals(f.SourcePk3Path ?? f.LoosePath, row.Member.Source));
        bool fileHasRow = file == null || hasEntry?.Invoke(file) != false;
        return Task.Run(() => AssetTarget.Choose(row, file, profile, changes, fileHasRow, token), token);
    }

    public Task<string> ValidateModelAsync(CancellationToken token)
    {
        if (!CanValidateModel) throw new InvalidOperationException("Select a GLM model.");
        var row = Selected!;
        string path = row.GamePath;
        var payload = row.Change?.Payload;
        var readAnimation = CaptureAnimations(token);
        return Task.Run(() =>
        {
            var bytes = SaveService.ReadMember(row.Member, payload, AssetResolver.MaxAssetBytes, token);
            return ModelValidation.Check(new AssetResolver(profile ?? new GameProfile(new ProfileSettings())),
                path, token, bytes, readAnimation).Summary;
        }, token);
    }

    private Func<string, byte[]?> CaptureAnimations(CancellationToken token)
    {
        // Inventory order already accounts for archive priority and loose-file add order.
        var removed = _staged.Where(r => !r.IsNew && (r.Deleted ||
            !r.GamePath.Equals(r.Member.GamePath, StringComparison.OrdinalIgnoreCase)))
            .Select(r => r.Member.GamePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var members = _all.Where(r => !r.IsRoot && !r.Deleted &&
            r.GamePath.EndsWith(".gla", StringComparison.OrdinalIgnoreCase))
            .Select(r => (r.GamePath, r.Member, r.Change?.Payload)).ToArray();
        return name =>
        {
            var winner = members.FirstOrDefault(m => m.GamePath.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (winner.Member != null)
                return SaveService.ReadMember(winner.Member, winner.Payload, AssetResolver.MaxAssetBytes, token);
            if (removed.Contains(name)) throw new FileNotFoundException($"GLA removed from output: {name}", name);
            return null;
        };
    }

    internal Task<VertexEditorViewModel> EditPositionsAsync(CancellationToken token)
    {
        if (!CanEditModel) throw new InvalidOperationException("Select a GLM model that can be replaced.");
        var row = Selected!;
        var expected = row.Change;
        string path = row.GamePath;
        var readAnimation = CaptureAnimations(token);
        return Task.Run(() =>
        {
            byte[] bytes = SaveService.ReadMember(row.Member, expected?.Payload, AssetResolver.MaxAssetBytes, token);
            var edit = new GlmPositionEdit(path, bytes, token);
            var assets = new AssetResolver(profile ?? new GameProfile(new ProfileSettings()));
            JediEdit.Models.Preview.GlaAnimation? animation = null;
            string? warning = null;
            try { animation = ModelValidation.ReadAnimation(edit.Mesh, assets, token, readAnimation); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                warning = "Bind pose only. " + ex.Message;
            }
            return new VertexEditorViewModel(edit, animation, warning, StageModel(row, expected));
        }, token);
    }

    /// <summary>Opens the selected vehicle model, with its staged bytes if there are any. The editor
    /// stages its result on the same row.</summary>
    public async Task<VehicleEditorViewModel> EditModelAsync(CancellationToken token)
    {
        if (!CanEditModel) throw new InvalidOperationException("Select a GLM model that can be replaced.");
        var row = Selected!;
        var expected = row.Change;
        string path = row.GamePath;
        var (bytes, model) = await Task.Run(() =>
        {
            byte[] member = SaveService.ReadMember(row.Member, expected?.Payload, AssetResolver.MaxAssetBytes, token);
            return (member, GlmReader.Read(member, token));
        }, token);
        if (!VehiclePose.HasExhaust(model) && !IsVehicleModel(path) && !IsVehicleModel(row.Member.GamePath))
            throw new InvalidOperationException(
                "Only vehicle models can be edited: the model needs an *exhaust1 tag or a loaded .veh file that names it.");
        var edit = await Task.Run(() => new VehicleModelEdit(profile, bytes, model, path, token), token);
        return new(edit, StageModel(row, expected));
    }

    private Action<byte[]> StageModel(AssetRow row, AssetEdit? expected) => bytes =>
    {
        if (Selected != row || !CanReplace || !ReferenceEquals(row.Change, expected))
            throw new InvalidOperationException("Asset changed. Reopen the model editor.");
        row.Member.Stamp.Verify(row.Member.Source);
        if (expected?.Payload is FileReplacement file) file.Stamp.Verify(file.Path);
        var payload = new ModelReplacement(bytes);
        Stage(row, expected is { } change ? change with { Payload = payload }
            : new AssetEdit(row.Member, row.GamePath, payload));
    };

    private bool IsVehicleModel(string path) => (profile?.Files ?? [])
        .Where(f => f.Extension == ".veh" && f.IsTextContent)
        .SelectMany(f => f.Document.Tokens.OfType<FaBlockToken>())
        .SelectMany(block => block.Children.OfType<FaKeyValueToken>())
        .Any(field => field.Key.Equals("model", StringComparison.OrdinalIgnoreCase) &&
            path.Equals($"models/players/{field.Value}/model.glm", StringComparison.OrdinalIgnoreCase));

    internal Services.Audio.SoundOptions Sounds { get; init; } = new();

    private bool HasStagedMapInputs()
    {
        var paths = MapBuildInputs.Select(p => p.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _staged.Any(r => paths.Contains(r.GamePath) || paths.Contains(r.Member.GamePath));
    }

    public bool CanBuildMap => CanAdd && CanReplace && !string.IsNullOrWhiteSpace(MapBuildTool) &&
        Selected!.GamePath.EndsWith(".map", StringComparison.OrdinalIgnoreCase);

    internal async Task BuildMapAsync(CancellationToken token,
        Func<System.Diagnostics.ProcessStartInfo, CancellationToken, Task<(int, string)>>? runner = null)
    {
        if (!CanBuildMap) throw new InvalidOperationException("Select an archived map and configure a compiler.");
        var row = Selected!;
        CheckTextConflict(row);
        var expected = row.Change;
        string source = row.Member.Source;
        string input = row.GamePath;
        using var inspector = Inspect();
        var bytes = await Task.Run(() => inspector.MapSource(token), token);
        var recipe = MapBuildRecipe.Create(MapBuildTool!, input, bytes);
        var target = _all.FirstOrDefault(r => SameSource(r, source) && !r.Deleted &&
            r.GamePath.Equals(recipe.Destination, StringComparison.OrdinalIgnoreCase));
        if (target is { Ambiguous: true } or { Change: not null })
            throw new InvalidDataException("Resolve duplicate or staged BSP first.");
        var destination = ValidatePath(source, target?.GamePath ?? recipe.Destination, target);
        void CheckCurrent()
        {
            token.ThrowIfCancellationRequested();
            if (Selected != row || !CanBuildMap || !ReferenceEquals(row.Change, expected) ||
                target != null && (!_all.Contains(target) || target.Change != null) ||
                HasStagedMapInputs())
                throw new InvalidDataException("Map, dependencies or destination changed.");
            CheckTextConflict(row);
            if (target != null) CheckTextConflict(target);
            ValidatePath(source, destination, target);
        }
        CheckCurrent();
        var (result, frozen) = await Task.Run(() => recipe.BuildAsync(bytes, MapBuildInputs, profile, token, runner), token);
        CheckCurrent();
        using var current = Inspect();
        var payload = await Task.Run(() =>
        {
            row.Member.Stamp.Verify(source);
            recipe.Validate(MapBuildRecipe.Create(MapBuildTool!, input, current.MapSource(token)), recipe.Output, result);
            return new BuildReplacement(result, "Build map", input, recipe.Revision) { MapRecipe = frozen };
        }, token);
        CheckCurrent();
        var member = target?.Member ?? AssetMember.ArchiveRoot(source, row.Member.Stamp);
        Stage(target ?? new AssetRow(member), new AssetEdit(member, destination, payload, IsNew: target == null));
    }

    internal string[] MapBuildInputs { get; init; } = [];
    internal string? MapBuildTool { get; init; }

    public AssetInspector Inspect()
    {
        if (!CanInspect) throw new InvalidOperationException("Select an active asset.");
        var row = Selected!;
        var expected = row.Change;
        return new(row.Member, expected, profile?.Kind, CanReplace && !HasTextConflict(row), fileLimits ?? FileSizeLimits.Default, change =>
        {
            if (Selected != row || !CanReplace || !ReferenceEquals(row.Change, expected))
                throw new InvalidOperationException("Asset changed. Reopen the inspector.");
            CheckTextConflict(row);
            if (change == null)
            {
                ValidateRevert(row);
                RevertRow(row);
            }
            else
            {
                if (change.Destination is { } path && path != row.GamePath)
                    ValidatePath(row.Member.Source, path, row);
                Stage(row, change);
            }
            expected = change;
        }) { Profile = profile, MapBuildTool = MapBuildTool, MapBuildInputs = MapBuildInputs, Sounds = Sounds, SoundCopies = SoundCopies(row) };
    }

    /// <summary>Every copy at the path of this row, each with its staged and its original bytes.</summary>
    private SoundCopy[] SoundCopies(AssetRow row)
    {
        return _all.Where(r => r != row && !r.Deleted && !r.IsRoot &&
                r.GamePath.Equals(row.GamePath, StringComparison.OrdinalIgnoreCase))
            .Prepend(row).SelectMany(Copies).ToArray();

        IEnumerable<SoundCopy> Copies(AssetRow r)
        {
            string role = r.Priority == "Only copy" ? "" : r.Priority;
            if (r.Change?.Payload is not { } payload)
            {
                yield return Copy(r.Priority, null, false);
                yield break;
            }
            // An added file replaces nothing.
            bool hasOriginal = !r.IsNew || r.Change.DuplicatedFrom != null;
            yield return Copy(role.Length == 0 ? "Staged" : role + ", staged", payload, r == row && hasOriginal && CanReplace);
            if (hasOriginal) yield return Copy(role.Length == 0 ? "Original" : role + ", original", null, false);

            SoundCopy Copy(string label, AssetReplacement? bytes, bool discardable) => new($"{label} · {r.Origin}",
                bytes is FileReplacement file ? file.Path : r.Member.Source,
                token => SaveService.ReadMember(r.Member, bytes, AssetResolver.MaxAssetBytes, token), discardable);
        }
    }

    public async Task ReplaceAsync(string path, CancellationToken token)
    {
        var row = Selected ?? throw new InvalidOperationException("Select an asset to replace.");
        if (row.Ambiguous) throw new InvalidDataException("Duplicate member names. Export by index instead.");
        if (!CanReplace) throw new InvalidOperationException("Select an active asset to replace.");
        CheckTextConflict(row);
        var expected = row.Change;
        string target = row.GamePath;
        var game = profile?.Kind;
        var change = await Task.Run(() =>
        {
            var payload = SaveService.Stage(row.Member, path, token);
            if (AssetFormatCheck.IsCinematic(target))
                AssetFormatCheck.CheckReplacement(target, path, game, payload, token);
            return payload;
        }, token);
        token.ThrowIfCancellationRequested();
        if (Selected != row || !CanReplace || !ReferenceEquals(row.Change, expected) || profile?.Kind != game)
            throw new InvalidOperationException("Asset changed. Select the asset again.");
        CheckTextConflict(row);
        Stage(row, row.Change is { } edit ? edit with { Payload = change } : new AssetEdit(row.Member, row.GamePath, change));
    }

    private IEnumerable<GameFile> Dirty(AssetMember member) => (profile?.Files ?? []).Where(f =>
        f.HasPendingEdits && ProfileSettings.PathComparer.Equals(f.SourcePk3Path ?? f.LoosePath, member.Source));

    public void Revert()
    {
        if (Selected is not { Change: not null } row) return;
        ValidateRevert(row);
        RevertRow(row);
    }

    private void ValidateRevert(AssetRow row, IReadOnlySet<AssetRow>? group = null)
    {
        // Undo can restore a pre-existing conflict, but must not collide with a newly staged path.
        if (!row.IsNew && (row.Deleted || row.GamePath != row.Member.GamePath) &&
            ChangesFor(row.Member.Source).Any(other => other != row && group?.Contains(other) != true && !other.Deleted &&
                (other.IsNew || other.GamePath != other.Member.GamePath) &&
                ArchivePaths.Conflicts(other.GamePath, row.Member.GamePath)))
            throw new InvalidDataException($"Free {row.Member.GamePath} first or revert the entire source.");
    }

    private void RevertRow(AssetRow row, bool recording = true)
    {
        if (recording) Record(row, null);
        ClearChanges([row]);
        if (recording && !Rows.Contains(row) && Rows.FirstOrDefault(r => SameSource(r, row.Member.Source)) is { } sibling)
            Selected = sibling;
        Status = "Asset changes reverted." + ReferenceWarning(row);
    }

    public void RevertSource()
    {
        if (!CanSave) return;
        string warning = ReferenceWarning(source: Selected!.Member.Source);
        _histories.Remove(Selected!.Member.Source);
        ClearChanges(ChangesFor(Selected!.Member.Source).ToArray());
        Status = "All staged changes for this source reverted." + warning;
    }

    private bool _showSaveProgress;
    public bool ShowSaveProgress
    {
        get => _showSaveProgress;
        private set => this.RaiseAndSetIfChanged(ref _showSaveProgress, value);
    }

    private int _saveProgressPercent;
    public int SaveProgressPercent
    {
        get => _saveProgressPercent;
        private set => this.RaiseAndSetIfChanged(ref _saveProgressPercent, value);
    }

    internal void ApplySaveProgress(ArchiveProgress progress) =>
        SaveProgressPercent = progress.BytesTotal > 0
            ? (int)Math.Min(100, progress.BytesDone * 100 / progress.BytesTotal)
            : 0;

    public async Task SaveAsync(string target, CancellationToken token, IProgress<ArchiveProgress>? progress = null)
    {
        var rows = ChangesFor(Selected!.Member.Source).ToArray();
        var changes = rows.Select(r => r.Change!).ToArray();
        foreach (var change in changes)
            if (change.Payload is BuildReplacement { Module: { } link } && change.Destination != null &&
                (profile?.Settings.Id != link.ProfileId || profile.Kind.ToString() != link.Game || change.Destination != link.Module))
                throw new InvalidDataException("Linked module destination or profile changed.");
        // Validate the exact pending documents going into this output, as ordinary Save
        // does: refuse load-blocking problems outright, confirm ordinary errors. A
        // refusal or a declined confirmation leaves the output unwritten and every
        // staged change and dirty document in place for correction and retry.
        var write = SaveService.PrepareAssets(changes, profile?.Files ?? [], target, token, _templates,
            out var included, progress);
        if (countErrors is { } count && confirm is { } ask)
        {
            var errors = included.Select(f => (File: f, Count: count(f))).Where(f => f.Count > 0).ToList();
            if (errors.Count > 0 && !await ask(
                    "Files have errors",
                    "Validation errors in the text edits going into the new file:\n\n" +
                    SavePreflight.FormatErrorCounts(errors) +
                    "\n\nSave anyway?"))
                throw new InvalidOperationException(
                    "Save canceled. Nothing was saved; staged changes and text edits are unchanged.");
        }

        ShowSaveProgress = progress != null;
        try
        {
            var recipes = changes.Where(c => c.Destination != null).Select(c => c.Payload)
                .OfType<BuildReplacement>().Select(b => b.MapRecipe).OfType<MapBuildRecipe>().ToArray();
            if (recipes.Length > 0 && HasStagedMapInputs())
                throw new InvalidDataException("Resolve staged map dependencies and rebuild the BSP.");
            await Task.Run(() =>
            {
                foreach (var recipe in recipes)
                    if (recipe.WithInputs(MapBuildInputs, profile, token) != recipe)
                        throw new InvalidDataException($"Dependencies changed. Rebuild {recipe.Destination}.");
                write();
            }, token);
        }
        finally
        {
            ShowSaveProgress = false;
        }

        _histories.Remove(rows[0].Member.Source);
        ClearChanges(rows);
        Status = $"Saved {target}. Original sources and editor text are unchanged.";
    }

    private void ClearChanges(IEnumerable<AssetRow> rows)
    {
        ClearUsage();
        var restored = new List<AssetRow>();
        foreach (var row in rows)
        {
            if (row.IsNew)
            {
                _all.Remove(row);
                row.SetChange(null);
            }
            else
            {
                row.SetChange(null);
                restored.Add(row);
            }
            _staged.Remove(row);
        }
        CheckFormats(restored);
        if (!HasChanges) this.RaisePropertyChanged(nameof(HasChanges));
        RefreshInventory();
    }

    public async Task ExportAsync(string target, CancellationToken token, IProgress<ArchiveProgress>? progress = null)
    {
        if (!CanExport) throw new InvalidOperationException("Select an original member to export.");
        var member = Selected!.Member;
        ShowSaveProgress = progress != null;
        try
        {
            await Task.Run(() => SaveService.ExportOriginal(member, target, token, progress), token);
        }
        finally
        {
            ShowSaveProgress = false;
        }

        Status = $"Exported original to {target}";
    }
}
