using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly ProfileLoader _loader = new();
    private readonly TemplateService _templateService;
    private EnumDataService ActiveEnums => _activeProfile is { } profile
        ? _templateService.Enums.ForGame(profile.Kind)
        : _templateService.Enums;
    private readonly Func<IReadOnlyList<ProfileSettings>, bool> _profileSaver;
    private readonly Func<AppSettings, bool> _settingsSaver;
    private readonly Func<string, string, Task> _notify;
    private readonly SaveCoordinator _saves;
    private readonly Func<string, string, Task<bool>> _confirm;
    private readonly Func<string, string, Task<CloseChoice>> _confirmClose;
    private readonly TimeSpan _transientStatusLifetime;

    private GameProfile? _activeProfile;
    private List<EntryRowViewModel> _allRows = new();
    private EntryRowViewModel? _selectedRow;
    private string? _extensionFilter;
    private int _rowGeneration;
    private int _formGeneration;

    public MainViewModel() : this(null)
    {
    }

    public MainViewModel(
        string? templatesBaseDirectory,
        AppSettings? settings = null,
        IReadOnlyList<ProfileSettings>? profiles = null,
        Func<IReadOnlyList<ProfileSettings>, bool>? profileSaver = null,
        Func<string, string, Task<bool>>? confirm = null,
        TimeSpan? transientStatusLifetime = null,
        Func<AppSettings, bool>? settingsSaver = null,
        Func<string, string, Task>? notify = null,
        Func<string, string, bool, Task<string?>>? pickSaveTarget = null,
        Func<string, string, Task<CloseChoice>>? confirmClose = null)
    {
        ModelPreview = new() { CurrentEditors = () => (Editor, Form) };
        SelectionPreview = new(ModelPreview) { CurrentForm = () => Form };
        string baseDir = templatesBaseDirectory ?? AppContext.BaseDirectory;
        _templateService = new TemplateService(
            Path.Combine(baseDir, "Templates", "formats"),
            new EnumDataService(Path.Combine(baseDir, "Templates", "enums")));
        _references = new ReferenceIndex(_templateService);
        _profileSaver = profileSaver ?? ProfileStore.Save;
        _settingsSaver = settingsSaver ?? SettingsStore.Save;
        _confirm = confirm ?? InteractionHelper.ConfirmAsync;
        _confirmClose = confirmClose ?? InteractionHelper.ConfirmCloseAsync;
        _notify = notify ?? InteractionHelper.NotifyAsync;
        _saves = new SaveCoordinator(
            _templateService,
            _confirm,
            _notify,
            pickSaveTarget ??
                ((title, suggestedName, isPk3) => InteractionHelper.SaveFileAsync(title, suggestedName, isPk3)),
            CountErrors,
            RunSaveAsync,
            () => ReplaceRowsAsync(_allRows, assetsChanged: false),
            BeginArchiveSave,
            EndArchiveSave);
        _transientStatusLifetime = transientStatusLifetime ?? TimeSpan.FromSeconds(TransientStatusLifetimeSeconds);

        string? settingsProblem = null;
        string? profilesProblem = null;
        Settings = settings ?? SettingsStore.Load(out settingsProblem);
        NormalizePowerProfile();
        NormalizeGridColumnWidths();
        foreach (var p in profiles ?? ProfileStore.Load(out profilesProblem))
        {
            Profiles.Add(p);
        }

        _storeProblems = string.Join("\n\n", new[] { settingsProblem, profilesProblem }.OfType<string>());

        // Re-open the last profile shell immediately; saved file paths are
        // loaded asynchronously by InitializeAsync once the window is open.
        if (Settings.AutoLoadLastProfile)
        {
            var last = ResolveStartupProfile();
            if (last != null)
            {
                Settings.LastProfileId = last.Id;
                _activeProfile = new GameProfile(last);
                SelectedRow = null;
                RebuildRows();
            }
        }

        NewProfileCommand = ReactiveCommand.CreateFromTask(NewProfileAsync);
        OpenPk3sCommand = ReactiveCommand.CreateFromTask(OpenPk3sAsync);
        OpenFilesCommand = ReactiveCommand.CreateFromTask(OpenFilesAsync);
        OpenFolderCommand = ReactiveCommand.CreateFromTask(OpenFolderAsync);
        SaveEntryCommand = ReactiveCommand.CreateFromTask(SaveSelectedAsync);
        CancelSaveCommand = ReactiveCommand.Create(CancelCurrentSave);
        OverwriteLooseCommand = ReactiveCommand.CreateFromTask(OverwriteSelectedAsync);
        OpenSettingsCommand = ReactiveCommand.CreateFromTask(OpenSettingsAsync);
        ApplyDiagnosticFixCommand = ReactiveCommand.CreateFromTask<DiagnosticIssue>(ApplyDiagnosticFixAsync);
        JumpToDiagnosticCommand = ReactiveCommand.CreateFromTask<DiagnosticIssue>(NavigateToDiagnosticAsync);
        ApplyDiagnosticFixCommand.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));
        JumpToDiagnosticCommand.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));
        OpenRelatedEntryCommand = ReactiveCommand.CreateFromTask<DiagnosticIssue>(OpenRelatedEntryAsync);
        OpenRelatedEntryCommand.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));
        PreviewBatchFixesCommand = ReactiveCommand.CreateFromTask(PreviewBatchFixesAsync);
        UndoBatchFixCommand = ReactiveCommand.Create(() => { UndoLastBatchFix(); });
        PreviewBatchFixesCommand.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));
        UndoBatchFixCommand.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));

        // Unhandled command exceptions previously crashed the app (no observer);
        // surface them in the status bar instead.
        foreach (var command in new[] { NewProfileCommand, OpenPk3sCommand, OpenFilesCommand, OpenFolderCommand, SaveEntryCommand, OverwriteLooseCommand, OpenSettingsCommand })
        {
            command.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));
        }
    }

    /// <summary>Applies one diagnostics fix (M9); explicit user action only.</summary>
    public ReactiveCommand<DiagnosticIssue, RxVoid> ApplyDiagnosticFixCommand { get; }

    /// <summary>Selects the definition a diagnostic compares the entry with.</summary>
    public ReactiveCommand<DiagnosticIssue, RxVoid> OpenRelatedEntryCommand { get; }

    public async Task OpenRelatedEntryAsync(DiagnosticIssue issue)
    {
        if (issue.Related is not { } related) return;
        var row = _allRows.FirstOrDefault(r => ShaderResolver.IsSame(r.Entry, related));
        if (row != null) await OpenEntryAsync(row);
    }

    private IReadOnlyList<DiagnosticIssue> _diagnosticIssues = Array.Empty<DiagnosticIssue>();

    /// <summary>Diagnostics for the selected file (M9); empty when nothing is
    /// selected or the filetype has no template.</summary>
    public IReadOnlyList<DiagnosticIssue> DiagnosticIssues
    {
        get => _diagnosticIssues;
        private set
        {
            _diagnosticIssues = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(HasDiagnostics));
            this.RaisePropertyChanged(nameof(ShowDiagnosticsTab));
        }
    }

    /// <summary>Issues kept from the background row checks for the whole
    /// profile (AUD-01), deduplicated and capped at
    /// <see cref="MaxStoredDiagnosticIssues"/>; <see cref="DiagnosticsNotice"/>
    /// says when the oldest part of a larger set was dropped.</summary>
    internal const int MaxStoredDiagnosticIssues = 10_000;

    private IReadOnlyList<ProfileDiagnosticIssue> _profileDiagnosticIssues = Array.Empty<ProfileDiagnosticIssue>();
    private bool _diagnosticsTruncated;

    public IReadOnlyList<ProfileDiagnosticIssue> ProfileDiagnosticIssues
    {
        get => _profileDiagnosticIssues;
        private set
        {
            _profileDiagnosticIssues = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(HasDiagnostics));
            this.RaisePropertyChanged(nameof(ShowDiagnosticsTab));
        }
    }

    private DiagnosticScope _diagnosticScope = DiagnosticScope.SelectedFile;

    /// <summary>Scope switch of the Diagnostics pane (AUD-01). The pane keeps
    /// the selected-file list unless the user asks for the whole profile.</summary>
    public DiagnosticScope SelectedDiagnosticScope
    {
        get => _diagnosticScope;
        set
        {
            _diagnosticScope = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(IsSelectedFileDiagnostics));
            this.RaisePropertyChanged(nameof(IsWholeProfileDiagnostics));
            CaptureProfileDiagnosticIssues();
            RebuildDiagnosticRows();
        }
    }

    public bool IsSelectedFileDiagnostics
    {
        get => _diagnosticScope == DiagnosticScope.SelectedFile;
        // Radio buttons also report unchecking; only checking selects.
        set { if (value) SelectedDiagnosticScope = DiagnosticScope.SelectedFile; }
    }

    public bool IsWholeProfileDiagnostics
    {
        get => _diagnosticScope == DiagnosticScope.WholeProfile;
        set { if (value) SelectedDiagnosticScope = DiagnosticScope.WholeProfile; }
    }

    /// <summary>Severity options of the Diagnostics pane filter (AUD-01).</summary>
    public IReadOnlyList<DiagnosticSeverityFilter> DiagnosticSeverityFilters { get; } =
        Enum.GetValues<DiagnosticSeverityFilter>();

    private DiagnosticSeverityFilter _diagnosticSeverityFilter = DiagnosticSeverityFilter.All;

    public DiagnosticSeverityFilter DiagnosticSeverityFilter
    {
        get => _diagnosticSeverityFilter;
        set
        {
            _diagnosticSeverityFilter = value;
            this.RaisePropertyChanged();
            RebuildDiagnosticRows();
        }
    }

    private string _diagnosticFilterText = string.Empty;

    /// <summary>Text the Diagnostics pane filters locations, messages, codes
    /// and (in whole-profile scope) file names by (AUD-01).</summary>
    public string DiagnosticFilterText
    {
        get => _diagnosticFilterText;
        set
        {
            value ??= string.Empty;
            if (_diagnosticFilterText == value) return;
            _diagnosticFilterText = value;
            this.RaisePropertyChanged();
            RebuildDiagnosticRows();
        }
    }

    private int _shownDiagnosticIssues;
    private int _shownDiagnosticInfo;

    public string DiagnosticsCount
    {
        get
        {
            string? scope = _diagnosticScope == DiagnosticScope.WholeProfile ? " in whole profile" : null;
            return string.Join(" / ", new[] { _shownDiagnosticIssues > 0 ? $"{_shownDiagnosticIssues} issue(s){scope}" : null, _shownDiagnosticInfo > 0 ? $"{_shownDiagnosticInfo} informational" : null }
                .Where(s => s != null));
        }
    }

    /// <summary>Why the shown list may be incomplete (AUD-01): checks still
    /// running, the stored-issue limit reached, or nothing in the selected
    /// file while the profile has problems.</summary>
    public string DiagnosticsNotice
    {
        get
        {
            var parts = new List<string>();
            if (_diagnosticScope == DiagnosticScope.WholeProfile && IsCheckingRows)
            {
                parts.Add("Checks are still running, so this list is incomplete.");
            }

            if (_diagnosticsTruncated)
            {
                parts.Add($"Showing the first {MaxStoredDiagnosticIssues.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} problems; more were found.");
            }

            if (_diagnosticScope == DiagnosticScope.SelectedFile && _diagnosticIssues.Count == 0 &&
                _profileDiagnosticIssues.Count > 0)
            {
                parts.Add("No issues in the selected file. Switch to Whole profile to see all problems.");
            }

            return string.Join(" ", parts);
        }
    }

    public bool ShowDiagnosticsNotice => DiagnosticsNotice.Length > 0;

    /// <summary>Diagnostics of the active scope exist, before filtering.</summary>
    public bool HasDiagnostics => _diagnosticScope == DiagnosticScope.WholeProfile
        ? _profileDiagnosticIssues.Count > 0
        : _diagnosticIssues.Count > 0;

    /// <summary>The Diagnostics tab is shown when the selected file or the
    /// whole profile has problems, so its scope switch stays reachable
    /// (AUD-01).</summary>
    public bool ShowDiagnosticsTab => _diagnosticIssues.Count > 0 || _profileDiagnosticIssues.Count > 0;

    /// <summary>Presentational rows for the diagnostics pane.</summary>
    public ObservableCollection<DiagnosticIssueProxy> DiagnosticRows => _diagnosticRows;
    private readonly BulkCollection<DiagnosticIssueProxy> _diagnosticRows = new();

    /// <summary>Re-collects the stored profile issues from every row after a
    /// background pass, an edit refresh or a row rebuild. Rows replaced by a
    /// profile switch contribute nothing, so no stale result survives it. Every row of a
    /// file repeats its file-wide issues, which count once; equal problems of two
    /// entries or two lines are separate.</summary>
    private void CaptureProfileDiagnosticIssues()
    {
        var seen = new HashSet<(GameFile, int Block, int Occurrence, string, string, string, string?)>();
        var equal = new Dictionary<(string, string, string, string?), int>();
        var issues = new List<ProfileDiagnosticIssue>();
        bool truncated = false;
        foreach (var row in _allRows)
        {
            equal.Clear();
            foreach (var issue in row.StoredIssues)
            {
                // Rows can hold issues of different parses of the file, so positions
                // identify an occurrence and tokens do not.
                var key = (issue.Code, issue.Location, issue.Message, issue.Key);
                int occurrence = equal.GetValueOrDefault(key);
                equal[key] = occurrence + 1;
                bool fileWide = issue.TargetBlock == null && issue.Token == null && issue.Location.StartsWith('(');
                if (!seen.Add((row.Entry.File, fileWide ? -1 : row.Entry.BlockIndex, occurrence,
                        issue.Code, issue.Location, issue.Message, issue.Key)))
                {
                    continue;
                }

                if (issues.Count >= MaxStoredDiagnosticIssues)
                {
                    truncated = true;
                    break;
                }

                issues.Add(new ProfileDiagnosticIssue(row.Entry.File, row, issue, row.Entry.File.Revision, occurrence));
            }

            if (truncated)
            {
                break;
            }
        }

        if (truncated != _diagnosticsTruncated)
        {
            _diagnosticsTruncated = truncated;
            this.RaisePropertyChanged(nameof(DiagnosticsNotice));
            this.RaisePropertyChanged(nameof(ShowDiagnosticsNotice));
        }

        ProfileDiagnosticIssues = issues;
    }

    /// <summary>Captures the profile issues and rebuilds the pane rows.</summary>
    private void RefreshProfileDiagnosticIssues()
    {
        CaptureProfileDiagnosticIssues();
        RebuildDiagnosticRows();
    }

    private bool MatchesDiagnosticFilter(DiagnosticIssue issue, string? fileLabel = null)
    {
        bool severity = _diagnosticSeverityFilter switch
        {
            DiagnosticSeverityFilter.Errors => issue.Severity == DiagnosticSeverity.Error,
            DiagnosticSeverityFilter.Warnings => issue.Severity == DiagnosticSeverity.Warning,
            DiagnosticSeverityFilter.Information => issue.Severity == DiagnosticSeverity.Information,
            _ => true
        };
        if (!severity)
        {
            return false;
        }

        string text = _diagnosticFilterText.Trim();
        return text.Length == 0 ||
               issue.Location.Contains(text, StringComparison.OrdinalIgnoreCase) ||
               issue.Message.Contains(text, StringComparison.OrdinalIgnoreCase) ||
               issue.Code.Contains(text, StringComparison.OrdinalIgnoreCase) ||
               (fileLabel?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);
    }

    internal static string DiagnosticFileLabel(GameFile file) =>
        file.SourcePk3Path is { } pk3 ? $"{Path.GetFileName(pk3)} → {file.EntryPath}" : file.EntryPath;

    /// <summary>Rebuilds the pane rows for the active scope and filters
    /// (AUD-01). Whole-profile rows are grouped by file, in profile order.</summary>
    private void RebuildDiagnosticRows(bool force = false)
    {
        var rows = new List<DiagnosticIssueProxy>();
        _shownDiagnosticIssues = 0;
        _shownDiagnosticInfo = 0;
        if (_diagnosticScope == DiagnosticScope.SelectedFile)
        {
            foreach (var issue in _diagnosticIssues.Where(i => MatchesDiagnosticFilter(i)))
            {
                rows.Add(new DiagnosticIssueProxy(issue));
                CountShown(issue);
            }
        }
        else
        {
            foreach (var group in _profileDiagnosticIssues.GroupBy(p => p.File))
            {
                var shown = group.Where(p => MatchesDiagnosticFilter(p.Issue, DiagnosticFileLabel(p.File))).ToList();
                if (shown.Count == 0)
                {
                    continue;
                }

                var first = shown[0];
                rows.Add(new DiagnosticIssueProxy(first.Issue, first, DiagnosticFileLabel(first.File), isGroupHeader: true));
                foreach (var profile in shown)
                {
                    rows.Add(new DiagnosticIssueProxy(profile.Issue, profile, DiagnosticFileLabel(profile.File)));
                    CountShown(profile.Issue);
                }
            }
        }

        ShowDiagnosticRows(rows, force);
        this.RaisePropertyChanged(nameof(DiagnosticsCount));
        this.RaisePropertyChanged(nameof(DiagnosticsNotice));
        this.RaisePropertyChanged(nameof(ShowDiagnosticsNotice));
        this.RaisePropertyChanged(nameof(HasDiagnostics));
        return;

        void CountShown(DiagnosticIssue issue)
        {
            if (issue.Severity == DiagnosticSeverity.Information) _shownDiagnosticInfo++;
            else _shownDiagnosticIssues++;
        }
    }

    /// <summary>Puts new rows in the list. Edits and check batches mostly leave the list as
    /// it is or extend its end, so equal rows stay: focus and scroll position survive.</summary>
    private void ShowDiagnosticRows(List<DiagnosticIssueProxy> rows, bool force)
    {
        const int maxSingleChanges = 100;
        int limit = Math.Min(rows.Count, _diagnosticRows.Count);
        int start = 0;
        while (!force && start < limit && rows[start].ShowsSame(_diagnosticRows[start])) start++;
        int end = 0;
        while (!force && end < limit - start && rows[^(end + 1)].ShowsSame(_diagnosticRows[^(end + 1)])) end++;

        int removed = _diagnosticRows.Count - start - end;
        int added = rows.Count - start - end;
        if (force || removed + added > maxSingleChanges)
        {
            _diagnosticRows.ReplaceAll(rows);
            return;
        }

        for (int i = 0; i < removed; i++) _diagnosticRows.RemoveAt(start);
        for (int i = 0; i < added; i++) _diagnosticRows.Insert(start + i, rows[start + i]);
    }

    /// <summary>Checks the selected file again and recreates every pane row, for the
    /// moment the Diagnostics tab is shown (MainView).</summary>
    internal void ShowDiagnosticsPane()
    {
        RefreshDiagnostics();
        RebuildDiagnosticRows(force: true);
    }

    /// <summary>Scans the selected file for problems (unknown/misspelled keys,
    /// duplicates, invalid values). Runs on selection, commit, raw edit, fix,
    /// revert, row rebuilds and when the Diagnostics tab is shown.</summary>
    private void RefreshDiagnostics(LoadErrorCheck.BlockIndex? index = null)
    {
        var row = _selectedRow;
        if (row == null)
        {
            DiagnosticIssues = [];
            CaptureProfileDiagnosticIssues();
            RebuildDiagnosticRows();
            return;
        }

        var template = _templateService.FindForFile(row.Entry.File.EntryPath);
        if (template == null)
        {
            // A placeholder without a template still shows its load failure (AUD-07).
            DiagnosticIssues = row.Entry.File.IsUnavailable
                ? [FileService.UnavailableIssue(row.Entry.File)] : [];
            CaptureProfileDiagnosticIssues();
            RebuildDiagnosticRows();
            return;
        }

        if (template.IsBlockEntries) index ??= new(row.Entry.File.Document, template);
        var block = index == null ? null : row.Entry.ResolveBlock(index.Blocks);
        var issues = row.ScanDiagnostics(template, ActiveEnums, block, index: index);
        DiagnosticIssues = issues;
        CaptureProfileDiagnosticIssues();
        RebuildDiagnosticRows();
    }

    /// <summary>Applies one fix of the selected file (M9); explicit user action
    /// only. A whole-profile issue opens its entry and re-checks its file
    /// first, then applies the freshest matching issue (AUD-01).</summary>
    private async Task ApplyDiagnosticFixAsync(DiagnosticIssue issue)
    {
        if (FindProfileIssue(issue) is { } profile)
        {
            // Opening the selected entry is a no-op. Its stored issue still needs the
            // exchange below: the tokens can belong to a worker's copy of the document.
            var row = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, profile.File) &&
                            r.Entry.BlockIndex == profile.Row.Entry.BlockIndex &&
                            r.Entry.BlockPath == profile.Row.Entry.BlockPath)
                ?? _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, profile.File));
            if (row == null || !await OpenEntryAsync(row) || MatchFreshIssue(profile) is not { } fresh)
            {
                if (row != null)
                {
                    ShowTransientStatus($"{issue.Location} is no longer reported.");
                }

                return;
            }

            issue = fresh;
        }

        ApplyFixToSelected(issue);
    }

    private void ApplyFixToSelected(DiagnosticIssue issue)
    {
        var row = _selectedRow;
        if (row == null)
        {
            return;
        }

        using var documentLock = row.Entry.File.DocumentLock.EnterScope();
        if (!FileDiagnosticsService.ApplyFix(row.Entry.File.Document, issue, null))
        {
            return;
        }

        row.Entry.File.MarkEdited();
        RefreshFileRows(row.Entry.File);
        _diagnosticRawOffset = null;
        _formGeneration++;
        IsFormLoading = false;
        Form = BuildFormCore(row.Entry, _activeProfile);
        Editor.IsEnabled = IsRawEditableFor(row);
        Editor.Text = row.Entry.File.RawDisplayText;
        SelectionPreview.RefreshEditor();
        RefreshDiagnostics();
        RefreshFilteredMembership();
        UpdateStatus();
    }

    /// <summary>App-level settings (M5): theme, defaults, last profile.</summary>
    public AppSettings Settings { get; private set; }

    /// <summary>Active power-heuristic weights (M11). Normalized on load/apply;
    /// a null profile on a hand-built AppSettings self-heals to defaults.</summary>
    public PowerProfile Power
    {
        get
        {
            if (Settings.Power == null)
            {
                Settings.Power = new PowerProfile();
            }

            return Settings.Power;
        }
    }

    private void NormalizePowerProfile()
    {
        Settings.Power ??= new PowerProfile();
        Settings.Power.Normalize();
    }

    /// <summary>Known profiles; editable in the settings dialog (M5).</summary>
    public ObservableCollection<ProfileSettings> Profiles { get; } = new();

    public ProfileSettings? ActiveProfileSettings => _activeProfile?.Settings;
    internal GameProfile? GridProfile => _activeProfile;

    public ReactiveCommand<RxVoid, RxVoid> NewProfileCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenPk3sCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenFilesCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenFolderCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> SaveEntryCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> OverwriteLooseCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> OpenSettingsCommand { get; }

    public EditorViewModel Editor { get; } = new();

    /// <summary>A collection that replaces many items with one notification.</summary>
    private sealed class BulkCollection<T> : ObservableCollection<T>
    {
        public void ReplaceAll(IEnumerable<T> items)
        {
            CheckReentrancy();
            Items.Clear();
            foreach (var item in items) Items.Add(item);
            OnPropertyChanged(new(nameof(Count)));
            OnPropertyChanged(new("Item[]"));
            OnCollectionChanged(new(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
        }
    }

    private readonly BulkCollection<EntryRowViewModel> _visibleRows = new();
    public ObservableCollection<EntryRowViewModel> Rows => _visibleRows;

    /// <summary>True when the grid has at least one visible row (empty-state binding).</summary>
    public bool HasVisibleRows => Rows.Count > 0;

    /// <summary>Message shown over the grid when no rows are visible.</summary>
    public string EmptyGridMessage => _activeProfile == null
        ? "No profile loaded. Create a profile or open a pk3 archive to get started."
        : IsCheckingRows && IsIssueFilter
            ? "Checking files for issues. Matching entries appear when this is done."
            : "No entries match the current filters.";

    private string GeneralEditorEmptyHint
    {
        get
        {
            if (IsBusy || IsFormLoading)
            {
                return string.Empty;
            }

            if (_activeProfile == null)
            {
                return "Create a profile or open a pk3 archive to get started.";
            }

            if (_selectedRow == null)
            {
                return "Select an entry from the list to view and edit it.";
            }

            if (_selectedRow.Entry.File.UnavailableReason is { } unavailable)
            {
                return $"Text not loaded: {unavailable}. Repair or reload the source to edit it. " +
                    "Saving other files from the same archive copies this member unchanged.";
            }

            if (!_selectedRow.Entry.File.IsTextContent)
            {
                return "This file contains binary data and cannot be displayed as text.";
            }

            return string.Empty;
        }
    }

    private string FormEmptyHint
    {
        get
        {
            string hint = GeneralEditorEmptyHint;
            if (hint.Length > 0 || IsBusy || IsFormLoading || _selectedRow == null)
            {
                return hint;
            }

            if (_form != null)
            {
                return string.Empty;
            }

            return KnownFormats.AllowsRawEditing(_selectedRow.Entry.File.EntryPath)
                ? $"No structured form is available for {_selectedRow.Extension} files. Use the Raw tab to edit the text."
                : $"No structured form is available for {_selectedRow.Extension} files. The Raw tab shows the text read-only.";
        }
    }

    /// <summary>Guidance shown in the editor tabs when there is nothing to edit.</summary>
    public string EditorEmptyHint => FormEmptyHint;

    public bool ShowEditorEmptyHint => !IsBusy && EditorEmptyHint.Length > 0;

    /// <summary>Guidance shown in the raw editor; omits the no-structured-form notice.</summary>
    public string RawEditorEmptyHint => GeneralEditorEmptyHint;

    public bool ShowRawEditorEmptyHint => !IsBusy && RawEditorEmptyHint.Length > 0;

    /// <summary>Form tab is hidden for formats that never expose a form (.txt/.dat).</summary>
    public bool ShowFormTab => _selectedRow == null ||
        KnownFormats.HasForm(_selectedRow.Entry.File.EntryPath);

    /// <summary>True when the selected entry's raw text may be edited by hand.</summary>
    public bool IsRawEditable => IsRawEditableFor(_selectedRow);

    public string RawEditorHelpText => _selectedRow != null && !IsRawEditable
        ? "This file is read-only; raw text editing is disabled."
        : "Edits apply on focus loss and mark the file as modified.";

    private static bool IsRawEditableFor(EntryRowViewModel? row)
    {
        return row != null &&
               !row.Entry.File.IsUnavailable &&
               row.Entry.File.IsTextContent &&
               KnownFormats.AllowsRawEditing(row.Entry.File.EntryPath);
    }

    private void RaiseEditorState()
    {
        this.RaisePropertyChanged(nameof(EditorEmptyHint));
        this.RaisePropertyChanged(nameof(ShowEditorEmptyHint));
        this.RaisePropertyChanged(nameof(RawEditorEmptyHint));
        this.RaisePropertyChanged(nameof(ShowRawEditorEmptyHint));
        this.RaisePropertyChanged(nameof(ShowFormTab));
        this.RaisePropertyChanged(nameof(IsRawEditable));
        this.RaisePropertyChanged(nameof(RawEditorHelpText));
    }

    public ObservableCollection<string> ExtensionFilters { get; } = new() { "All" };

    public string? ExtensionFilter
    {
        get => _extensionFilter;
        set
        {
            this.RaiseAndSetIfChanged(ref _extensionFilter, value);
            this.RaisePropertyChanged(nameof(ShowTypeColumn));
            ApplyFilter();
        }
    }

    public ModelPreviewViewModel ModelPreview { get; }
    public SelectionPreviewViewModel SelectionPreview { get; }

    public EntryRowViewModel? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            this.RaiseAndSetIfChanged(ref _selectedRow, value);
            SelectionPreview.SetContext(_activeProfile, value?.Entry);
            RefreshDuplicateDetails();
            RefreshReferences();
            RaiseEditorState();
        }
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isBusy, value);
            RaiseEditorState();
        }
    }

    private bool _isFormLoading;
    public bool IsFormLoading
    {
        get => _isFormLoading;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isFormLoading, value);
            RaiseEditorState();
            UpdateDisplayedForm();
            int request = ++_formLoadingRequest;
            if (value) _ = ShowFormLoadingLaterAsync(request);
            else ShowFormLoading = false;
        }
    }

    private static readonly TimeSpan FormLoadingDelay = TimeSpan.FromMilliseconds(250);
    private int _formLoadingRequest;

    private bool _showFormLoading;

    /// <summary>True once reading an entry takes long enough to need a message.</summary>
    public bool ShowFormLoading
    {
        get => _showFormLoading;
        private set => this.RaiseAndSetIfChanged(ref _showFormLoading, value);
    }

    private async Task ShowFormLoadingLaterAsync(int request)
    {
        await Task.Delay(FormLoadingDelay);
        if (request == _formLoadingRequest) ShowFormLoading = true;
    }

    private EntryFormViewModel? _displayedForm;

    /// <summary>The form on screen. While the next entry loads this is still the previous
    /// form, so the pane does not flash empty; <see cref="Form"/> is already null then.</summary>
    public EntryFormViewModel? DisplayedForm
    {
        get => _displayedForm;
        private set => this.RaiseAndSetIfChanged(ref _displayedForm, value);
    }

    private void UpdateDisplayedForm()
    {
        if (_form != null || !_isFormLoading) DisplayedForm = _form;
    }

    private string _statusText = "No profile loaded";
    public string StatusText
    {
        get => _statusText;
        private set => this.RaiseAndSetIfChanged(ref _statusText, value);
    }

    private string _announcement = "";

    /// <summary>The current message for screen readers. Unlike <see cref="StatusText"/>
    /// it leaves out the profile summary, which would be read after every message.</summary>
    public string Announcement
    {
        get => _announcement;
        private set => this.RaiseAndSetIfChanged(ref _announcement, value);
    }

    // Only a different text is announced, but saving twice gives the same message.
    private void Announce(string message) =>
        Announcement = Announcement == message ? message + " " : message;

    private const double TransientStatusLifetimeSeconds = 10;

    private string? _transientStatus;
    private DateTime _transientStatusSetAtUtc;
    private CancellationTokenSource? _transientStatusCts;
    private int _transientStatusGeneration;

    /// <summary>
    /// Shows a message that survives the following UpdateStatus() calls (save
    /// confirmations, shadowed-copy warnings) until replaced or expired. The old
    /// code wrote these straight into StatusText and UpdateStatus immediately
    /// clobbered them. Expiration schedules its own refresh so the status bar
    /// reverts to the summary even when no further user action occurs.
    /// </summary>
    public void ShowTransientStatus(string message)
    {
        _transientStatus = message;
        _transientStatusSetAtUtc = DateTime.UtcNow;
        StatusText = message;
        Announce(message);

        _transientStatusCts?.Cancel();
        _transientStatusCts?.Dispose();
        var cts = new CancellationTokenSource();
        _transientStatusCts = cts;
        int generation = ++_transientStatusGeneration;
        _ = ExpireTransientStatusAsync(generation, cts.Token);
    }

    private async Task ExpireTransientStatusAsync(int generation, CancellationToken token)
    {
        try
        {
            await Task.Delay(_transientStatusLifetime, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested || generation != _transientStatusGeneration)
        {
            return;
        }

        void Expire()
        {
            if (generation != _transientStatusGeneration)
            {
                return;
            }

            _transientStatus = null;
            UpdateStatus();
        }

        if (Application.Current != null)
        {
            Dispatcher.UIThread.Post(Expire);
        }
        else
        {
            Expire();
        }
    }

    /// <summary>Bottom-bar indicator: "You have X unsaved files" (empty when clean).</summary>
    private string _unsavedIndicator = string.Empty;
    public string UnsavedIndicator
    {
        get => _unsavedIndicator;
        private set => this.RaiseAndSetIfChanged(ref _unsavedIndicator, value);
    }

    private bool _hasUnsavedFiles;
    public bool HasUnsavedFiles
    {
        get => _hasUnsavedFiles;
        private set => this.RaiseAndSetIfChanged(ref _hasUnsavedFiles, value);
    }

    private void UpdateStatus()
    {
        int entries = _allRows.Count;
        DuplicateRowCount = _allRows.Count(r => r.HasDuplicates);
        // One file can have many rows, so count files rather than rows.
        int modified = _allRows.Where(r => r.IsModified).Select(r => r.Entry.File).Distinct().Count();
        string kindName = _activeProfile?.Kind.DisplayName() ?? string.Empty;
        string profileLabel = _activeProfile == null
            ? "none"
            : string.Equals(_activeProfile.Name, kindName, StringComparison.OrdinalIgnoreCase)
                ? _activeProfile.Name
                : $"{_activeProfile.Name} ({kindName})";
        string summary = $"Profile: {profileLabel} | Entries: {entries} | Modified: {modified}";
        if (_checkedPercent is int percent) summary += $" | Checking for issues: {percent}%";

        if (_runningSaves > 0) summary += " | Saving…";

        // A fresh transient message (save confirmation, warning) wins over the
        // summary until it is replaced or expires.
        if (_transientStatus != null &&
            DateTime.UtcNow - _transientStatusSetAtUtc < _transientStatusLifetime)
        {
            StatusText = _transientStatus;
        }
        else
        {
            _transientStatus = null;
            StatusText = summary;
            Announcement = "";
        }

        HasUnsavedFiles = modified > 0;
        UnsavedIndicator = modified > 0 ? $"You have {modified} unsaved file{(modified == 1 ? string.Empty : "s")}" : string.Empty;
    }

    /// <summary>Discards every pending edit, restoring the original bytes.</summary>
    public void RevertAllUnsavedChanges()
    {
        if (_activeProfile == null)
        {
            return;
        }

        bool reverted = false;
        foreach (var file in _activeProfile.Files.Where(f => f.HasPendingEdits))
        {
            file.RevertToOriginal();
            reverted = true;
        }

        if (!reverted)
        {
            return;
        }

        RebuildChangedRows();
    }

    public bool HasUnsavedChanges => _activeProfile?.Files.Any(f => f.HasPendingEdits) == true;

    internal string PackagePath(GameFile file) => PackageBundle.GamePath(file, _activeProfile?.Settings);

    internal Task<PackageBundle> PreviewPackageAsync(GameFile file, string path, bool includeDependencies,
        CancellationToken cancellation = default)
    {
        if (cancellation.IsCancellationRequested) return Task.FromCanceled<PackageBundle>(cancellation);
        var profile = _activeProfile ?? throw new InvalidOperationException("Open a profile before exporting.");
        path = ArchivePaths.Destination(path);
        if (!Path.GetFileName(path).Equals(file.FileName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Choose the game folder for {file.FileName}. Keep the original filename.");
        var root = new GameFile(file.ToBytes(), path, "export.pk3", null, 0);
        return Task.Run(() => PackageBundle.Plan(profile, _templateService, [root], includeDependencies, cancellation), cancellation);
    }

    internal async Task ExportPackageAsync(PackageBundle preview)
    {
        if (await _saves.ExportPackageAsync(preview) is { } message)
        {
            ShowTransientStatus(message);
            UpdateStatus();
        }
    }

    private async Task SaveSelectedAsync()
    {
        // A shortcut saves without moving focus, so nothing has committed the
        // field being typed in. This can replace the rows; read them afterwards.
        CommitPendingEditorEdits();
        if (SelectedRow?.Entry.File is not { } file)
        {
            return;
        }

        if (await _saves.SaveAsync(file, _activeProfile?.Files ?? []) is { } message)
        {
            ShowTransientStatus(message);
            UpdateStatus();
        }
    }

    private async Task OverwriteSelectedAsync()
    {
        CommitPendingEditorEdits();
        if (SelectedRow?.Entry.File is { } file && await _saves.OverwriteAsync(file) is { } message)
        {
            ShowTransientStatus(message);
        }
    }

    /// <summary>Errors in every entry of the file, not only the selected one, because a
    /// save writes the whole file.</summary>
    private int CountErrors(GameFile file)
    {
        if (_templateService.FindForFile(file.EntryPath) is not { } template)
            return file.IsUnavailable ? 1 : 0;
        var index = template.IsBlockEntries ? new LoadErrorCheck.BlockIndex(file.Document, template) : null;
        var resolveImage = _activeProfile?.Textures.CreateScanProbe();
        IEnumerable<EntryRowViewModel> rows = _allRows.Where(r => ReferenceEquals(r.Entry.File, file));
        // Renamed and duplicated outputs have no grid rows in the source profile.
        if (_activeProfile is { } profile && !profile.Files.Contains(file))
        {
            List<GameEntry> entries = template.IsBlockEntries
                ? GameEntry.ForBlocks(file, includeEmpty: true, includeAnonymous: template.HasAnonymousEntries)
                : [new GameEntry(file)];
            rows = entries.Select(entry => new EntryRowViewModel(entry, profile.Textures, profile.Vehicles,
                profile.WeaponItems, () => profile.Effects(_templateService)));
        }

        // Entries of one file can report the same file-wide issue.
        return rows
            .SelectMany(r => r.ScanDiagnostics(template, ActiveEnums,
                index != null ? r.Entry.ResolveBlock(index.Blocks) : null, resolveImage, index))
            .Where(i => i.Severity == DiagnosticSeverity.Error)
            .Distinct()
            .Count();
    }

    private int _runningSaves;

    /// <summary>Completes, without ever failing, once no save is being written.</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    // Archive save progress and cancellation (AUD-03). The save coordinator opens one
    // session per pk3 write. The panes stay usable, so writes can overlap: the status
    // bar shows the newest one and returns to an earlier one when that ends.
    private readonly List<ArchiveSaveSession> _archiveSaves = [];
    private ArchiveSaveSession? CurrentArchiveSave => _archiveSaves.LastOrDefault();
    private bool _showSaveProgress;
    private bool _canCancelSave;

    public bool ShowSaveProgress
    {
        get => _showSaveProgress;
        private set => this.RaiseAndSetIfChanged(ref _showSaveProgress, value);
    }

    public bool CanCancelSave
    {
        get => _canCancelSave;
        private set => this.RaiseAndSetIfChanged(ref _canCancelSave, value);
    }

    public int SaveProgressPercent => CurrentArchiveSave?.Percent ?? 0;

    public string SaveProgressText => CurrentArchiveSave is { } save
        ? $"Saving… {save.Percent}% · {FormatBytes(save.Applied?.BytesDone ?? 0)} of {FormatBytes(save.Applied?.BytesTotal ?? 0)}"
        : string.Empty;

    /// <summary>Cancels the archive write shown in the status bar, if any. Once the finished file
    /// is being moved into place this does nothing.</summary>
    public ReactiveCommand<RxVoid, RxVoid> CancelSaveCommand { get; private set; } = null!;

    public void CancelCurrentSave() => CurrentArchiveSave?.Cancel();

    internal ArchiveSaveSession BeginArchiveSave()
    {
        var session = new ArchiveSaveSession(ReportSaveProgress);
        _archiveSaves.Add(session);
        RefreshSaveProgress();
        Announce("Saving PK3…");
        return session;
    }

    internal void EndArchiveSave(ArchiveSaveSession session, bool canceled)
    {
        _archiveSaves.Remove(session);
        session.Dispose();
        RefreshSaveProgress();
        if (canceled)
        {
            ShowTransientStatus("Save canceled. Nothing was saved; your edits are still in the editor.");
        }
    }

    private void RefreshSaveProgress()
    {
        ShowSaveProgress = CurrentArchiveSave != null;
        CanCancelSave = CurrentArchiveSave is { AllBytesWritten: false };
        this.RaisePropertyChanged(nameof(SaveProgressPercent));
        this.RaisePropertyChanged(nameof(SaveProgressText));
    }

    private void ReportSaveProgress(ArchiveSaveSession session, ArchiveProgress progress)
    {
        void Apply()
        {
            session.Applied = progress;
            if (session == CurrentArchiveSave) RefreshSaveProgress();
            SaveProgressForTests?.Invoke(progress);
        }

        if (Application.Current != null && !Dispatcher.UIThread.CheckAccess())
            Dispatcher.UIThread.Post(Apply);
        else
            Apply();
    }

    /// <summary>Test seam: runs on the UI thread for each applied progress report.</summary>
    internal Action<ArchiveProgress>? SaveProgressForTests;

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        >= 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes} B"
    };

    private async Task RunSaveAsync(Func<Task> work, bool lockPanes)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Saving = Task.WhenAll(Saving, done.Task);
        _runningSaves++;
        _transientStatus = null;
        UpdateStatus();
        if (lockPanes) IsBusy = true;
        try
        {
            await work();
        }
        finally
        {
            if (lockPanes) IsBusy = false;
            _runningSaves--;
            UpdateStatus();
            done.SetResult();
        }
    }

    /// <summary>Commits both pending form field edits and pending raw-editor
    /// text. Called before close checks and profile switches, since normal
    /// commits happen on focus loss and may not have run yet.</summary>
    public void CommitPendingEditorEdits()
    {
        Form?.Commit();
        ApplyEditorText(Editor.Text);
    }

    /// <summary>Confirms discarding unsaved edits before switching profiles.</summary>
    public async Task<bool> ConfirmProfileSwitchAsync()
    {
        CommitPendingEditorEdits();
        if (!HasUnsavedChanges)
        {
            return true;
        }

        int count = _activeProfile?.Files.Count(f => f.HasPendingEdits) ?? 0;
        return await _confirm(
            "Unsaved changes",
            $"You have {count} unsaved file{(count == 1 ? string.Empty : "s")}. Discard changes and switch profiles?");
    }

    /// <summary>
    /// Close-time confirmation. Saving every file or discarding the changes allows the
    /// close. Canceling, or a save that did not finish, keeps the window open and activates
    /// the modified-only filter so the user can find the changed files (feature 1).
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        CommitPendingEditorEdits();
        if (!HasUnsavedChanges)
        {
            return true;
        }

        int count = _activeProfile!.Files.Count(f => f.HasPendingEdits);
        var choice = await _confirmClose(
            "Unsaved changes",
            $"You have {count} unsaved file{(count == 1 ? string.Empty : "s")}. Save before closing the window?");

        if (choice == CloseChoice.Discard)
        {
            RevertAllUnsavedChanges();
            return true;
        }

        if (choice == CloseChoice.Save && await SaveAllAsync())
        {
            return true;
        }

        if (IsShowingRelated) EndRelatedView();
        if (ChangedOnlyFilter) ApplyFilter();
        else ChangedOnlyFilter = true;
        return false;
    }

    /// <summary>Saves every edited file the way Save does: once per pk3 and once per loose
    /// file. Stops at the first save that is canceled, refused or fails.</summary>
    private async Task<bool> SaveAllAsync()
    {
        var files = _activeProfile!.Files;
        // A saved copy leaves its file pending, so later edits are recognized by revision.
        var saved = files.Where(f => f.HasPendingEdits).ToDictionary(f => f, f => f.Revision);
        try
        {
            foreach (var file in SaveCoordinator.SaveRepresentatives(saved.Keys))
            {
                if (await _saves.SaveAsync(file, files) is not { } message) return false;
                ShowTransientStatus(message);
            }
        }
        catch (Exception ex)
        {
            // The window awaits this in an event handler, where an exception would end the app.
            ShowTransientStatus($"Error: {ex.Message}");
            return false;
        }

        // The panes stay usable while a pk3 is written.
        CommitPendingEditorEdits();
        if (!files.Any(f => f.HasPendingEdits && (!saved.TryGetValue(f, out int revision) || revision != f.Revision)))
        {
            return true;
        }

        ShowTransientStatus("Some files were edited while saving. Save them before closing.");
        return false;
    }
}
