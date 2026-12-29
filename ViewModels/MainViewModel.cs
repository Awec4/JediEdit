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
            () => ReplaceRowsAsync(_allRows, assetsChanged: false));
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
        OverwriteLooseCommand = ReactiveCommand.CreateFromTask(OverwriteSelectedAsync);
        OpenSettingsCommand = ReactiveCommand.CreateFromTask(OpenSettingsAsync);
        ApplyDiagnosticFixCommand = ReactiveCommand.Create<DiagnosticIssue>(ApplyDiagnosticFix);
        JumpToDiagnosticCommand = ReactiveCommand.Create<DiagnosticIssue>(issue => NavigateToDiagnostic(issue));
        OpenRelatedEntryCommand = ReactiveCommand.CreateFromTask<DiagnosticIssue>(OpenRelatedEntryAsync);
        OpenRelatedEntryCommand.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));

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
            this.RaisePropertyChanged(nameof(DiagnosticsCount));
            this.RaisePropertyChanged(nameof(HasDiagnostics));
            this.RaisePropertyChanged(nameof(ShowDiagnosticsTab));
        }
    }

    public string DiagnosticsCount
    {
        get
        {
            int info = _diagnosticIssues.Count(i => i.Severity == DiagnosticSeverity.Information);
            int issues = _diagnosticIssues.Count - info;
            return string.Join(" / ", new[] { issues > 0 ? $"{issues} issue(s)" : null, info > 0 ? $"{info} informational" : null }
                .Where(s => s != null));
        }
    }

    /// <summary>Diagnostics tab is only useful when there is something to show.</summary>
    public bool HasDiagnostics => _diagnosticIssues.Count > 0;

    public bool ShowDiagnosticsTab => HasDiagnostics;

    /// <summary>Presentational rows for the diagnostics pane.</summary>
    public ObservableCollection<DiagnosticIssueProxy> DiagnosticRows { get; } = new();

    /// <summary>Scans the selected file for problems (unknown/misspelled keys,
    /// duplicates, invalid values). Runs on selection, commit, raw edit, fix,
    /// revert and row rebuilds.</summary>
    private void RefreshDiagnostics(LoadErrorCheck.BlockIndex? index = null)
    {
        var row = _selectedRow;
        if (row == null)
        {
            DiagnosticIssues = [];
            DiagnosticRows.Clear();
            return;
        }

        var template = _templateService.FindForFile(row.Entry.File.EntryPath);
        if (template == null)
        {
            DiagnosticIssues = [];
            DiagnosticRows.Clear();
            return;
        }

        if (template.IsBlockEntries) index ??= new(row.Entry.File.Document, template);
        var block = index == null ? null : row.Entry.ResolveBlock(index.Blocks);
        var issues = row.ScanDiagnostics(template, ActiveEnums, block, index: index);
        DiagnosticIssues = issues;
        DiagnosticRows.Clear();
        foreach (var proxy in issues.Select(i => new DiagnosticIssueProxy(i)))
        {
            DiagnosticRows.Add(proxy);
        }
    }

    private void ApplyDiagnosticFix(DiagnosticIssue issue)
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

    private sealed class EntryRows : ObservableCollection<EntryRowViewModel>
    {
        public void ReplaceAll(IEnumerable<EntryRowViewModel> rows)
        {
            CheckReentrancy();
            Items.Clear();
            foreach (var row in rows) Items.Add(row);
            OnPropertyChanged(new(nameof(Count)));
            OnPropertyChanged(new("Item[]"));
            OnCollectionChanged(new(System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
        }
    }

    private readonly EntryRows _visibleRows = new();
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
        if (_templateService.FindForFile(file.EntryPath) is not { } template) return 0;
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
