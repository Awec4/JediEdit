using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One grid row (M1: entries are whole files; M2 adds template columns).</summary>
public sealed class EntryRowViewModel : ViewModelBase
{
    private readonly TextureLoader? _textures;
    private readonly VehicleDiagnostics? _vehicles;

    internal EntryRowViewModel(GameEntry entry, TextureLoader? textures, VehicleDiagnostics? vehicles)
    {
        Entry = entry;
        _vehicles = vehicles;
        _textures = textures;
        // _baseDisplayName holds the un-suffixed name; template entry names set it
        // later, and Refresh() must keep it instead of snapping back to the file name.
        _baseDisplayName = entry.DisplayName;
        _displayName = ComposeDisplayName(_baseDisplayName, entry);
        _extension = entry.Extension;
        _origin = entry.Origin;
        _duplicateDisplay = DuplicateLabel(entry);
        _isShadowed = entry.IsShadowed;
        _isModified = entry.File.HasPendingEdits;
    }

    public GameEntry Entry { get; }

    /// <summary>Tab id: the extension, or the file name for structured .dat
    /// files, whose templates and columns differ per file.</summary>
    public string FileTypeId => KnownFormats.HasStructuredDatForm(Entry.File.EntryPath)
        ? Path.GetFileName(Entry.File.EntryPath).ToLowerInvariant()
        : Extension;

    private string _baseDisplayName;
    private string _displayName;
    public string DisplayName { get => _displayName; private set => this.RaiseAndSetIfChanged(ref _displayName, value); }

    private string _extension;
    public string Extension { get => _extension; private set => this.RaiseAndSetIfChanged(ref _extension, value); }

    private string _origin;
    public string Origin { get => _origin; private set => this.RaiseAndSetIfChanged(ref _origin, value); }

    private string _duplicateDisplay;
    public string DuplicateDisplay { get => _duplicateDisplay; private set => this.RaiseAndSetIfChanged(ref _duplicateDisplay, value); }

    public string DuplicateTooltip => DuplicateDetails(Entry);
    public bool HasDuplicates => Entry.HasDuplicates;
    public bool HasConflict => Entry.HasConflict;
    public bool IsWinner => Entry.IsDuplicateWinner;

    private bool _isShadowed;
    public bool IsShadowed { get => _isShadowed; private set => this.RaiseAndSetIfChanged(ref _isShadowed, value); }

    private bool _isModified;
    public bool IsModified { get => _isModified; private set => this.RaiseAndSetIfChanged(ref _isModified, value); }

    // Template columns (populated when the entry format has a template).
    private string _classLabel = string.Empty;
    public string ClassLabel { get => _classLabel; private set => this.RaiseAndSetIfChanged(ref _classLabel, value); }

    private string _model = string.Empty;
    public string Model { get => _model; private set => this.RaiseAndSetIfChanged(ref _model, value); }

    private string _skin = string.Empty;
    public string Skin { get => _skin; private set => this.RaiseAndSetIfChanged(ref _skin, value); }

    private string _maxHealth = string.Empty;
    public string MaxHealth { get => _maxHealth; private set => this.RaiseAndSetIfChanged(ref _maxHealth, value); }

    private string _maxArmor = string.Empty;
    public string MaxArmor { get => _maxArmor; private set => this.RaiseAndSetIfChanged(ref _maxArmor, value); }

    private string _forcePool = string.Empty;
    public string ForcePool { get => _forcePool; private set => this.RaiseAndSetIfChanged(ref _forcePool, value); }

    private string _weaponsCount = string.Empty;
    public string WeaponsCount { get => _weaponsCount; private set => this.RaiseAndSetIfChanged(ref _weaponsCount, value); }

    private string _powerEstimate = string.Empty;
    public string PowerEstimate { get => _powerEstimate; private set => this.RaiseAndSetIfChanged(ref _powerEstimate, value); }

    /// <summary>
    /// All resolved template column values for the dynamic grid (M7); the
    /// dynamic DataGrid columns bind to GridValues[templateField].
    /// </summary>
    public EntryGridValues GridValues { get; } = new();

    private string _diagnosticsBadge = string.Empty;

    /// <summary>Diagnostics badge for the grid (M9): "N!" when the row has hard
    /// issues, "!" when warnings only, empty when clean.</summary>
    public string DiagnosticsBadge
    {
        get => _diagnosticsBadge;
        private set => this.RaiseAndSetIfChanged(ref _diagnosticsBadge, value);
    }

    /// <summary>The row as one phrase, including state the grid shows by color or badge.</summary>
    public string AccessibleName => string.Join(", ", new[]
    {
        DisplayName,
        Extension,
        IsModified ? "edited" : "",
        HasMajorIssue ? "major issue" : "",
        DiagnosticsBadge switch { "" => "", "!" => "warnings", "1!" => "1 error", var b => $"{b.TrimEnd('!')} errors" },
        DuplicateDisplay
    }.Where(part => part.Length > 0));

    public bool HasInformation { get; private set; }
    private bool _hasMajorIssue;

    /// <summary>True only when the entry would crash the game on load.</summary>
    public bool HasMajorIssue { get => _hasMajorIssue; private set => this.RaiseAndSetIfChanged(ref _hasMajorIssue, value); }

    private string _majorIssueTooltip = string.Empty;
    public string MajorIssueTooltip { get => _majorIssueTooltip; private set => this.RaiseAndSetIfChanged(ref _majorIssueTooltip, value); }

    /// <summary>Lower is worse, so the first click on Issues lists the worst rows first.</summary>
    public string IssueSortKey { get; private set; } = "0";

    /// <summary>Columns or issues still have to be computed by the background pass.</summary>
    internal bool NeedsColumns { get; set; }
    internal bool NeedsChecks { get; set; }
    internal bool IsPending => NeedsColumns || NeedsChecks;

    /// <summary><see cref="GameFile.Revision"/> the current values belong to.</summary>
    internal int Revision { get; private set; }

    // Shader issues include being shadowed, which other files decide.
    private string? _checkedShadow;
    private string? ShadowState => Entry.IsShadowed ? Entry.DuplicateSummary : null;

    public static EntryRowViewModel Create(GameEntry entry, TemplateService templates, EnumDataService enums,
        PowerProfile? power = null, TextureLoader? textures = null, VehicleDiagnostics? vehicles = null)
    {
        var row = new EntryRowViewModel(entry, textures, vehicles);
        row.RefreshTemplateColumns(templates, enums, power);
        return row;
    }

    /// <summary>Takes over the values of the row this one replaces. The file must be unchanged.</summary>
    internal void CopyValues(EntryRowViewModel old, bool assetsChanged)
    {
        ApplyColumns(old._columns, old._entryName);
        ApplyIssues(old._issues);
        Revision = old.Revision;
        _checkedShadow = old._checkedShadow;
        NeedsColumns = old.NeedsColumns;
        NeedsChecks = old.NeedsChecks || Extension switch
        {
            ".shader" => assetsChanged || _checkedShadow != ShadowState,
            ".veh" => assetsChanged,
            _ => false
        };
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    /// <summary>Computes the row's values without changing the row, so a worker can call it.</summary>
    internal RowValues Compute(FaDocument document, List<FaBlockToken> blocks, FormatTemplate template,
        EnumDataService enums, PowerProfile? power, Func<string, AssetSource?>? resolveImage, bool columns, bool checks)
    {
        var block = template.IsBlockEntries ? Entry.ResolveBlock(blocks) : null;
        string? shadow = ShadowState;
        return new RowValues(
            columns ? GridValueResolver.Resolve(document, template, enums, power, block) : null,
            columns && (template.EntryNameField != null || template.EntryNameFields is { Count: > 0 })
                ? GridValueResolver.ResolveEntryName(document, template, block) : null,
            checks ? RowIssues.From(ScanDiagnostics(document, template, enums, block, resolveImage)) : null,
            shadow);
    }

    internal void Apply(RowValues values, int revision)
    {
        if (values.Columns != null)
        {
            ApplyColumns(values.Columns, values.EntryName);
            NeedsColumns = false;
        }

        if (values.Issues != null)
        {
            ApplyIssues(values.Issues);
            _checkedShadow = values.Shadow;
            NeedsChecks = false;
        }

        Revision = revision;
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    private IReadOnlyDictionary<string, string> _columns = new Dictionary<string, string>();
    private string? _entryName;
    private RowIssues _issues = RowIssues.None;

    private void ApplyColumns(IReadOnlyDictionary<string, string> values, string? entryName)
    {
        _columns = values;
        // Keep the well-known properties in sync (sorting/tests) AND publish
        // every template column through the dynamic value bag.
        ClassLabel = values.GetValueOrDefault("MBClass", string.Empty);
        Model = values.GetValueOrDefault("model", string.Empty);
        Skin = values.GetValueOrDefault("skin", string.Empty);
        MaxHealth = values.GetValueOrDefault("maxhealth", string.Empty);
        MaxArmor = values.GetValueOrDefault("maxarmor", string.Empty);
        ForcePool = values.GetValueOrDefault("forcepool", string.Empty);
        WeaponsCount = values.GetValueOrDefault("weapons", string.Empty);
        PowerEstimate = values.GetValueOrDefault("powerEstimate", string.Empty);
        GridValues.Replace(values);

        if (!string.IsNullOrWhiteSpace(entryName))
        {
            _entryName = entryName;
            _baseDisplayName = entryName;
            DisplayName = ComposeDisplayName(_baseDisplayName, Entry);
        }
    }

    private void ApplyIssues(RowIssues issues)
    {
        _issues = issues;
        HasInformation = issues.HasInformation;
        DiagnosticsBadge = issues.Badge;
        HasMajorIssue = issues.HasMajor;
        MajorIssueTooltip = issues.MajorTooltip;
        IssueSortKey = issues.SortKey;
    }

    /// <summary>Recomputes everything from the file's current document. Pass a scan probe
    /// as <paramref name="resolveImage"/> when refreshing many rows.</summary>
    public void RefreshTemplateColumns(TemplateService templates, EnumDataService enums, PowerProfile? power = null,
        Func<string, AssetSource?>? resolveImage = null)
    {
        var template = templates.FindForFile(Entry.File.EntryPath);
        if (template == null) return;
        var document = Entry.File.Document;
        Apply(Compute(document, GameEntry.TopLevelBlocks(document), template, enums, power, resolveImage,
            columns: true, checks: true), Entry.File.Revision);
    }

    internal IReadOnlyList<DiagnosticIssue> ScanDiagnostics(FormatTemplate template, EnumDataService enums,
        FaBlockToken? block) => ScanDiagnostics(Entry.File.Document, template, enums, block, null);

    private IReadOnlyList<DiagnosticIssue> ScanDiagnostics(FaDocument document, FormatTemplate template,
        EnumDataService enums, FaBlockToken? block, Func<string, AssetSource?>? resolveImage)
    {
        var issues = FileDiagnosticsService.Scan(document, template, enums, block);
        if (Entry.Extension == ".veh" && _vehicles != null && block != null)
            return issues.Concat(_vehicles.Scan(block)).ToList();
        if (Entry.Extension != ".shader" || _textures == null) return issues;
        return issues.Concat(ShaderDiagnostics.Scan(Entry, block, resolveImage ?? _textures.Resolve)).ToList();
    }

    private static string ComposeDisplayName(string baseName, GameEntry entry)
    {
        if (entry.IsDuplicateWinner)
        {
            return baseName + " (winner)";
        }

        return entry.IsShadowed ? baseName + " (shadowed)" : baseName;
    }

    public void Refresh()
    {
        // Keep the template-derived name; only refresh the duplicate suffix and
        // mutable flags (the old code reset DisplayName to the file name).
        DisplayName = ComposeDisplayName(_baseDisplayName, Entry);
        Origin = Entry.Origin;
        DuplicateDisplay = DuplicateLabel(Entry);
        this.RaisePropertyChanged(nameof(DuplicateTooltip));
        this.RaisePropertyChanged(nameof(HasDuplicates));
        this.RaisePropertyChanged(nameof(HasConflict));
        this.RaisePropertyChanged(nameof(IsWinner));
        IsShadowed = Entry.IsShadowed;
        IsModified = Entry.File.HasPendingEdits;
        this.RaisePropertyChanged(nameof(AccessibleName));
    }

    private static string DuplicateDetails(GameEntry entry) =>
        entry.LocationSummary.Length == 0 ? entry.DuplicateSummary :
        entry.DuplicateSummary.Length == 0 ? entry.LocationSummary :
        $"{entry.DuplicateSummary}\n{entry.LocationSummary}";

    private static string DuplicateLabel(GameEntry entry)
    {
        string contents = entry.IdenticalFileCount > 1
            ? $"{entry.IdenticalFileCount} identical"
            : string.Empty;
        if (entry.DuplicateCount == 1) return contents;

        string role = entry.IsShadowed ? "shadowed" : "winner";
        string label = entry.HasConflict ? $"{role} ({entry.DuplicateCount}) · conflict" : $"{role} ({entry.DuplicateCount})";
        return contents.Length == 0 ? label : $"{label} · {contents}";
    }
}

/// <summary>Computed row values; a null part was not requested.</summary>
internal sealed record RowValues(
    IReadOnlyDictionary<string, string>? Columns, string? EntryName, RowIssues? Issues, string? Shadow);

/// <summary>What the grid shows about a row's diagnostics.</summary>
internal sealed record RowIssues(string Badge, bool HasInformation, bool HasMajor, string MajorTooltip, string SortKey)
{
    public static readonly RowIssues None = new(string.Empty, false, false, string.Empty, "0");

    public static RowIssues From(IReadOnlyList<DiagnosticIssue> diagnostics)
    {
        if (diagnostics.Count == 0) return None;
        var issues = diagnostics.Where(i => i.Severity != DiagnosticSeverity.Information).ToList();
        int errors = issues.Count(i => i.Severity == DiagnosticSeverity.Error);
        var major = issues.Where(i => i.IsMajor).ToList();
        return new RowIssues(
            errors > 0 ? $"{errors}!" : issues.Count > 0 ? "!" : string.Empty,
            issues.Count < diagnostics.Count,
            major.Count > 0,
            string.Join("\n", major.Select(i => $"{i.Location}: {i.Message}")),
            (-(major.Count * 1_000_000_000L + errors * 100_000L + issues.Count - errors))
                .ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}

/// <summary>One filetype tab above the grid (M7): Id "all" or an extension.</summary>
public sealed record FileTypeTab(string Id, string Label, int Count)
{
    // Screen readers get the tab's name from here.
    public override string ToString() => $"{Label}, {Count}";
}

/// <summary>Minimal raw-text editor for M1 (template-driven forms land in M2).</summary>
public sealed class EditorViewModel : ViewModelBase
{
    private string? _text;
    private bool _isEnabled;

    public string? Text
    {
        get => _text;
        set => this.RaiseAndSetIfChanged(ref _text, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => this.RaiseAndSetIfChanged(ref _isEnabled, value);
    }

    /// <summary>Counts row selections. The raw view scrolls to the selected
    /// block once per selection, so edits never move the text being read.</summary>
    public int SelectionVersion { get; private set; }

    internal void NotifySelected()
    {
        SelectionVersion++;
        this.RaisePropertyChanged(nameof(SelectionVersion));
    }
}

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly FileService _fileService = new();
    private readonly SaveService _saveService = new();
    private readonly TemplateService _templateService;
    private EnumDataService ActiveEnums => _activeProfile is { } profile
        ? _templateService.Enums.ForGame(profile.Kind)
        : _templateService.Enums;
    private readonly Func<IReadOnlyList<ProfileSettings>, bool> _profileSaver;
    private readonly Func<AppSettings, bool> _settingsSaver;
    private readonly Func<string, string, Task> _notify;
    private readonly Func<string, string, bool, Task<string?>> _pickSaveTarget;
    private readonly Func<string, string, Task<bool>> _confirm;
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
        Func<string, string, bool, Task<string?>>? pickSaveTarget = null)
    {
        string baseDir = templatesBaseDirectory ?? AppContext.BaseDirectory;
        _templateService = new TemplateService(
            Path.Combine(baseDir, "Templates", "formats"),
            new EnumDataService(Path.Combine(baseDir, "Templates", "enums")));
        _profileSaver = profileSaver ?? ProfileStore.Save;
        _settingsSaver = settingsSaver ?? SettingsStore.Save;
        _confirm = confirm ?? InteractionHelper.ConfirmAsync;
        _notify = notify ?? InteractionHelper.NotifyAsync;
        _pickSaveTarget = pickSaveTarget ??
            ((title, suggestedName, isPk3) => InteractionHelper.SaveFileAsync(title, suggestedName, isPk3));
        _transientStatusLifetime = transientStatusLifetime ?? TimeSpan.FromSeconds(TransientStatusLifetimeSeconds);

        string? settingsProblem = null;
        string? profilesProblem = null;
        Settings = settings ?? SettingsStore.Load(out settingsProblem);
        NormalizePowerProfile();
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

        // Unhandled command exceptions previously crashed the app (no observer);
        // surface them in the status bar instead.
        foreach (var command in new[] { NewProfileCommand, OpenPk3sCommand, OpenFilesCommand, OpenFolderCommand, SaveEntryCommand, OverwriteLooseCommand, OpenSettingsCommand })
        {
            command.ThrownExceptions.Subscribe(ex => ShowTransientStatus($"Error: {ex.Message}"));
        }
    }

    /// <summary>Applies one diagnostics fix (M9); explicit user action only.</summary>
    public ReactiveCommand<DiagnosticIssue, RxVoid> ApplyDiagnosticFixCommand { get; }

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
    private void RefreshDiagnostics()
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

        var issues = row.ScanDiagnostics(
            template, ActiveEnums,
            template.IsBlockEntries ? row.Entry.ResolveBlock() : null);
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

        if (!FileDiagnosticsService.ApplyFix(row.Entry.File.Document, issue, null))
        {
            return;
        }

        row.Entry.File.MarkEdited();
        RefreshFileRows(row.Entry.File);
        _formGeneration++;
        IsFormLoading = false;
        Form = BuildFormCore(row.Entry, _activeProfile);
        Editor.IsEnabled = IsRawEditableFor(row);
        Editor.Text = row.Entry.File.RawDisplayText;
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

    public ModelPreviewViewModel ModelPreview { get; } = new();

    public EntryRowViewModel? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            this.RaiseAndSetIfChanged(ref _selectedRow, value);
            ModelPreview.SetContext(_activeProfile, value?.Entry);
            RefreshDuplicateDetails();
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

    /// <summary>One filetype tab above the grid (M7): Id "all" or an extension.</summary>
    public ObservableCollection<FileTypeTab> FileTypeTabs { get; } = new();

    private FileTypeTab? _selectedFileTypeTab;

    /// <summary>The selected filetype tab; switching it filters rows and swaps the
    /// dynamic grid columns for that filetype's template.</summary>
    public FileTypeTab? SelectedFileTypeTab
    {
        get => _selectedFileTypeTab;
        set
        {
            // Clearing the bound tab list makes the strip write back null.
            if (_replacingTabs || Equals(_selectedFileTypeTab, value))
            {
                return;
            }

            _selectedFileTypeTab = value;
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(ActiveGridColumns));
            this.RaisePropertyChanged(nameof(ShowTypeColumn));
            ApplyFilter();
        }
    }

    /// <summary>The Type column is redundant once a single filetype is selected.</summary>
    public bool ShowTypeColumn
    {
        get
        {
            bool tabSelected = _selectedFileTypeTab != null &&
                               !string.Equals(_selectedFileTypeTab.Id, "all", StringComparison.OrdinalIgnoreCase);
            bool extensionSelected = !string.IsNullOrEmpty(_extensionFilter) &&
                                     !string.Equals(_extensionFilter, "All", StringComparison.OrdinalIgnoreCase);
            return IsShowingRelated || (!tabSelected && !extensionSelected);
        }
    }

    private bool _replacingTabs;

    private void RebuildFileTypeTabs()
    {
        var counts = _allRows
            .GroupBy(r => r.FileTypeId, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        _replacingTabs = true;
        try
        {
            FileTypeTabs.Clear();
            FileTypeTabs.Add(new FileTypeTab("all", "All", _allRows.Count));
            foreach (var (ext, count) in counts)
            {
                FileTypeTabs.Add(new FileTypeTab(ext, ext, count));
            }
        }
        finally
        {
            _replacingTabs = false;
        }

        string selectedId = _selectedFileTypeTab?.Id ?? "all";
        _selectedFileTypeTab = FileTypeTabs.FirstOrDefault(t => t.Id == selectedId) ?? FileTypeTabs[0];
        this.RaisePropertyChanged(nameof(SelectedFileTypeTab));
        this.RaisePropertyChanged(nameof(ActiveGridColumns));
        this.RaisePropertyChanged(nameof(ShowTypeColumn));
    }

    /// <summary>Template grid columns for the filetype selected in the tab strip
    /// (M7); empty for "All" and for extensions without a template.</summary>
    public IReadOnlyList<GridColumnTemplate> ActiveGridColumns
    {
        get
        {
            string? ext = _selectedFileTypeTab?.Id;
            if (IsShowingRelated || ext == null || ext == "all")
            {
                return [];
            }

            return _templateService.FindForFile(ext)?.Grid.Columns ?? [];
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

    /// <summary>Creates a profile via the dialog (called from the ribbon).</summary>
    private async Task NewProfileAsync()
    {
        var settings = await InteractionHelper.ShowProfileDialogAsync(
            null, Settings.DefaultRootFolder, Settings.ParsedDefaultGameKind);
        if (settings == null)
        {
            return;
        }

        if (!await ConfirmProfileSwitchAsync())
        {
            return;
        }

        Profiles.Add(settings);
        SaveProfiles();

        await ActivateProfileAsync(settings);
    }

    private bool SaveProfiles()
    {
        if (_profileSaver(Profiles.ToList()))
        {
            return true;
        }

        ShowTransientStatus("Warning: could not save profiles.json - profile changes last for this session only.");
        return false;
    }

    private async Task OpenPk3sAsync()
    {
        if (IsBusy || !await EnsureProfileAsync()) return;
        if (await InteractionHelper.OpenPk3FilesAsync() is { } paths)
        {
            await OpenPathsAsync(paths, []);
        }
    }

    private async Task OpenFilesAsync()
    {
        if (IsBusy || !await EnsureProfileAsync()) return;
        if (await InteractionHelper.OpenFilesAsync() is { } paths)
        {
            await OpenPathsAsync([], paths);
        }
    }

    private async Task OpenFolderAsync()
    {
        if (IsBusy || !await EnsureProfileAsync()) return;
        string? folder = await InteractionHelper.PickFolderAsync("Open folder of text files");
        if (folder == null) return;

        var profile = _activeProfile;
        IsBusy = true;
        IReadOnlyList<string> paths;
        try
        {
            paths = await Task.Run(() => FileService.EnumerateLooseTextFiles(folder));
        }
        finally
        {
            IsBusy = false;
        }

        if (!ReferenceEquals(profile, _activeProfile)) return;
        if (paths.Count == 0)
        {
            StatusText = $"No text files found in {folder}";
            Announce(StatusText);
            return;
        }
        await OpenPathsAsync([], paths);
    }

    public async Task OpenPathsAsync(IEnumerable<string> archives, IEnumerable<string> looseFiles)
    {
        if (IsBusy || _activeProfile is not { } profile) return;

        var pk3Paths = ProfileSettings.UniquePaths(archives).ToList();
        var loosePaths = ProfileSettings.UniquePaths(looseFiles).ToList();
        var sources = pk3Paths.Concat(loosePaths).ToHashSet(ProfileSettings.PathComparer);
        if (sources.Count == 0) return;

        CommitPendingEditorEdits();
        IsBusy = true;
        try
        {
            var dirty = profile.Files.Where(file => file.HasPendingEdits &&
                (file.SourcePk3Path ?? file.LoosePath) is string path && sources.Contains(path)).ToList();
            if (dirty.Count > 0)
            {
                string names = string.Join("\n", dirty.Take(5).Select(file => file.SourceLocation));
                if (dirty.Count > 5) names += $"\n... and {dirty.Count - 5} more";
                if (!await _confirm("Unsaved changes",
                    $"Reloading will discard unsaved changes in {dirty.Count} file{(dirty.Count == 1 ? "" : "s")}:\n{names}\n\nDiscard changes and reload?") ||
                    !ReferenceEquals(profile, _activeProfile))
                {
                    return;
                }
            }

            var loadedArchives = new List<string>();
            var loadedLoose = new List<string>();
            await StopRowChecksAsync();
            var failures = await Task.Run(() =>
                LoadPaths(profile, pk3Paths, loosePaths, loadedArchives, loadedLoose));
            if (!ReferenceEquals(profile, _activeProfile)) return;

            if (loadedArchives.Count > 0 || loadedLoose.Count > 0)
            {
                profile.Settings.Pk3Paths.AddRange(loadedArchives);
                profile.Settings.LoosePaths.AddRange(loadedLoose);
                profile.Settings.NormalizePaths();
                SaveProfiles();
            }

            await ReplaceRowsAsync(_allRows, assetsChanged: true);
            if (loadedLoose.LastOrDefault(AssetIndex.IsPreviewModel) is { } model)
            {
                ModelPreview.Active = true;
                ModelPreview.Path = Path.GetFileName(model);
            }
            if (failures.Count > 0)
            {
                ShowTransientStatus($"Failed to open {failures.Count} source(s): {string.Join("; ", failures)}");
            }
        }
        finally
        {
            // Loading stopped the checks; an unexpected error must not leave rows unchecked.
            if (!IsCheckingRows) StartRowChecks();
            IsBusy = false;
        }
    }

    private async Task<bool> EnsureProfileAsync()
    {
        if (_activeProfile != null)
        {
            return true;
        }

        await NewProfileAsync();
        return _activeProfile != null;
    }

    public void SetActiveProfile(GameProfile profile)
    {
        _activeProfile = profile;
        SelectedRow = null;
        RebuildRows();
    }

    /// <summary>Picks the profile to restore at startup: the remembered
    /// LastProfileId when it still exists, otherwise the most recently
    /// activated profile, otherwise the last stored profile so a previous run
    /// always re-opens even if settings.json lost its pointer.</summary>
    private ProfileSettings? ResolveStartupProfile()
    {
        if (Settings.LastProfileId is Guid lastId)
        {
            var remembered = Profiles.FirstOrDefault(p => p.Id == lastId);
            if (remembered != null)
            {
                return remembered;
            }
        }

        var mostRecent = Profiles
            .Where(p => p.LastUsedUtc.HasValue)
            .OrderByDescending(p => p.LastUsedUtc!.Value)
            .FirstOrDefault();
        if (mostRecent != null)
        {
            return mostRecent;
        }

        return Profiles.Count > 0 ? Profiles[^1] : null;
    }

    private void RememberActiveProfile(ProfileSettings settings)
    {
        settings.LastUsedUtc = DateTime.UtcNow;
        if (Settings.LastProfileId == settings.Id)
        {
            return;
        }

        Settings.LastProfileId = settings.Id;
        SaveSettings();
        SaveProfiles();
    }

    /// <summary>Makes a stored profile active, loads its saved pk3/loose paths,
    /// and remembers it (M5). Synchronous helper used by tests and callers that
    /// already have an empty profile; UI flows use ActivateProfileAsync.</summary>
    public void ActivateProfile(ProfileSettings settings)
    {
        var profile = new GameProfile(settings);
        var failures = LoadProfileFiles(profile);
        SetActiveProfile(profile);
        RememberActiveProfile(settings);

        if (failures.Count > 0)
        {
            ShowTransientStatus($"Failed to load {failures.Count} profile path(s): {string.Join("; ", failures)}");
        }
    }

    /// <summary>Loads saved profile paths off the UI thread, then rebuilds rows
    /// and the form asynchronously.</summary>
    public async Task ActivateProfileAsync(ProfileSettings settings)
    {
        if (ReferenceEquals(settings, _activeProfile?.Settings) && _activeProfile.Files.Count > 0)
        {
            await OpenPathsAsync(settings.Pk3Paths, settings.LoosePaths);
            return;
        }

        var profile = new GameProfile(settings);
        _activeProfile = profile;
        SelectedRow = null;
        IsFormLoading = false;
        IsBusy = true;
        try
        {
            // Show the new profile shell immediately and drop the previous
            // profile's grid (its unsaved state was confirmed by the caller).
            RebuildRows();
            RememberActiveProfile(settings);

            var failures = await Task.Run(() => LoadProfileFiles(profile));
            if (!ReferenceEquals(profile, _activeProfile))
            {
                return;
            }

            await ReplaceRowsAsync(null, assetsChanged: true);
            if (failures.Count > 0)
            {
                ShowTransientStatus($"Failed to load {failures.Count} profile path(s): {string.Join("; ", failures)}");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool _startupInitialized;
    private readonly string _storeProblems;

    /// <summary>Called once by the app after the window opens: loads the saved
    /// pk3/loose paths of the auto-activated last profile in the background.</summary>
    public async Task InitializeAsync()
    {
        if (_startupInitialized)
        {
            return;
        }

        _startupInitialized = true;
        if (_storeProblems.Length > 0)
        {
            await _notify("Settings could not be read", _storeProblems);
        }

        var profile = _activeProfile;
        if (profile == null || profile.Files.Count > 0)
        {
            return;
        }

        var settings = profile.Settings;
        bool hasPaths = settings.Pk3Paths.Count > 0 || settings.LoosePaths.Count > 0;
        if (!hasPaths)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var failures = await Task.Run(() => LoadProfileFiles(profile));
            if (!ReferenceEquals(profile, _activeProfile))
            {
                return;
            }

            await ReplaceRowsAsync(null, assetsChanged: true);
            if (failures.Count > 0)
            {
                ShowTransientStatus($"Failed to load {failures.Count} profile path(s): {string.Join("; ", failures)}");
            }
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(profile, _activeProfile))
            {
                ShowTransientStatus($"Error loading profile: {ex.Message}");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private List<string> LoadProfileFiles(GameProfile profile) =>
        LoadPaths(profile, profile.Settings.Pk3Paths, profile.Settings.LoosePaths);

    private List<string> LoadPaths(GameProfile profile, IEnumerable<string> archives,
        IEnumerable<string> looseFiles, List<string>? loadedArchives = null, List<string>? loadedLoose = null)
    {
        var failures = new List<string>();
        profile.InstallTogether(() => LoadPathsCore(
            profile, archives, looseFiles, failures, loadedArchives, loadedLoose));
        return failures;
    }

    private void LoadPathsCore(GameProfile profile, IEnumerable<string> archives, IEnumerable<string> looseFiles,
        List<string> failures, List<string>? loadedArchives, List<string>? loadedLoose)
    {
        foreach (string path in archives)
        {
            try
            {
                _fileService.LoadPk3(profile, path);
                loadedArchives?.Add(path);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }

        var loosePaths = new List<string>();
        foreach (string path in looseFiles)
        {
            if (!File.Exists(path))
            {
                failures.Add($"{Path.GetFileName(path)}: file not found");
                continue;
            }

            loosePaths.Add(path);
        }

        if (loosePaths.Count > 0)
        {
            try
            {
                var loaded = _fileService.LoadLooseFiles(profile, loosePaths, failures);
                loadedLoose?.AddRange(loaded.Select(file => file.LoosePath!));
                loadedLoose?.AddRange(loosePaths.Where(p => AssetIndex.IsPreviewModel(p) ||
                    p.EndsWith(".skin", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failures.Add($"Loose files: {ex.Message}");
            }
        }
    }

    private async Task OpenSettingsAsync()
    {
        // The selected entry's document feeds the power editor's live preview (M11).
        var result = await InteractionHelper.ShowSettingsDialogAsync(
            Settings, Profiles, _activeProfile?.Settings, _selectedRow?.Entry.File.Document);
        if (result == null)
        {
            return;
        }

        bool switchingProfile = result.Value.ActiveProfile?.Id != _activeProfile?.Settings.Id;
        if (switchingProfile && !await ConfirmProfileSwitchAsync())
        {
            if (Application.Current != null)
            {
                ThemeManager.Apply(Application.Current, Settings.Theme);
                Application.Current.Resources["EditorFontSize"] = Settings.EditorFontSize;
            }

            ShowTransientStatus("Profile switch cancelled - settings changes were not applied.");
            return;
        }

        await ApplySettingsAsync(result.Value.Settings, result.Value.ActiveProfile, result.Value.Profiles);
    }

    /// <summary>Applies updated settings (theme, font, defaults, power profile,
    /// profile list) and persists them. Passing <paramref name="profiles"/> makes
    /// the profile list and its active selection authoritative (settings dialog);
    /// omitting it keeps the legacy two-argument behavior for callers that only
    /// update settings or switch to a non-null profile.</summary>
    public void ApplySettings(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles = null)
    {
        bool profileChanged = ApplySettingsState(updated, activeProfile, profiles);
        if (profileChanged)
        {
            if (activeProfile != null)
            {
                ActivateProfile(activeProfile);
            }
            else
            {
                ClearActiveProfile();
            }

            return;
        }

        RefreshRowsAfterSettings(activeProfile);
    }

    private async Task ApplySettingsAsync(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles = null)
    {
        bool profileChanged = ApplySettingsState(updated, activeProfile, profiles);
        if (profileChanged)
        {
            if (activeProfile != null)
            {
                await ActivateProfileAsync(activeProfile);
            }
            else
            {
                ClearActiveProfile();
            }

            return;
        }

        await StopRowChecksAsync();
        UpdateProfileSettings(activeProfile);
        // The power weights, game or game folder may differ, which can affect every row.
        foreach (var row in _allRows)
        {
            row.NeedsColumns = row.NeedsChecks = _templateService.FindForFile(row.Entry.File.EntryPath) != null;
        }

        StartRowChecks();
        UpdateStatus();
    }

    private bool ApplySettingsState(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles)
    {
        bool profilesProvided = profiles != null;
        if (profilesProvided)
        {
            Profiles.Clear();
            foreach (var profile in profiles!)
            {
                Profiles.Add(profile);
            }
        }

        bool sameActiveId = activeProfile != null &&
                            _activeProfile != null &&
                            activeProfile.Id == _activeProfile.Settings.Id;
        bool profileChanged = profilesProvided
            ? !sameActiveId
            : activeProfile != null && !sameActiveId;

        if (profilesProvided || activeProfile != null)
        {
            updated.LastProfileId = activeProfile?.Id;
            if (activeProfile != null)
            {
                activeProfile.LastUsedUtc = DateTime.UtcNow;
            }
        }

        Settings = updated;
        NormalizePowerProfile();
        SaveSettings();
        if (profilesProvided)
        {
            SaveProfiles();
        }

        if (Application.Current != null)
        {
            ThemeManager.Apply(Application.Current, Settings.Theme);
            Application.Current.Resources["EditorFontSize"] = Settings.EditorFontSize;
        }

        return profileChanged;
    }

    private void ClearActiveProfile()
    {
        _rowGeneration++;
        _formGeneration++;
        _activeProfile = null;
        SelectedRow = null;
        IsFormLoading = false;
        RebuildRows();
    }

    private void RefreshRowsAfterSettings(ProfileSettings? activeProfile)
    {
        CancelRowChecks();
        UpdateProfileSettings(activeProfile);
        // M11: the power profile may have changed without a profile switch;
        // recompute the grid's Power column for every row (visible or not).
        var resolveImage = _activeProfile?.Textures.CreateScanProbe();
        foreach (var row in _allRows)
        {
            row.RefreshTemplateColumns(_templateService, ActiveEnums, Power, resolveImage);
        }

        UpdateStatus();
    }

    /// <summary>Same profile, edited metadata (name/kind/folder): keep its loaded
    /// files and pending edits, but point it at the updated settings.</summary>
    private void UpdateProfileSettings(ProfileSettings? settings)
    {
        if (settings != null && _activeProfile != null && !ReferenceEquals(settings, _activeProfile.Settings))
        {
            _activeProfile.UpdateSettings(settings);
        }
    }

    private void SaveSettings()
    {
        if (!_settingsSaver(Settings))
        {
            ShowTransientStatus("Warning: could not save settings.json - settings last for this session only.");
        }
    }

    /// <summary>Recomputes and checks every row before returning. The app itself uses
    /// <see cref="RebuildChangedRows"/> and <see cref="ReplaceRowsAsync"/> for loaded profiles.</summary>
    public void RebuildRows() => RebuildRows(null);

    /// <summary>Synchronous rebuild after edits: only rows of edited files are recomputed.</summary>
    private void RebuildChangedRows() => RebuildRows(_allRows);

    private void RebuildRows(IReadOnlyList<EntryRowViewModel>? previous)
    {
        _rowGeneration++;
        _formGeneration++;
        CancelRowChecks();
        InstallRows(CreateRowViewModels(_activeProfile, Power, previous));
        StartRowChecks();
        IsFormLoading = false;
        Form = _selectedRow == null ? null : BuildFormCore(_selectedRow.Entry, _activeProfile);
    }

    /// <summary>Recomputes every row in the background and waits for their checks.</summary>
    public async Task RebuildRowsAsync()
    {
        await ReplaceRowsAsync(null, assetsChanged: true);
        await RowChecks;
    }

    /// <summary>Background rebuild used after loading files, so large profiles never
    /// block the UI thread. Rows of files unchanged since <paramref name="previous"/> are
    /// kept. Returns with the rows shown; <see cref="RowChecks"/> then adds their issues.</summary>
    private async Task ReplaceRowsAsync(IReadOnlyList<EntryRowViewModel>? previous, bool assetsChanged)
    {
        int rowGeneration = ++_rowGeneration;
        CancelRowChecks();
        var profile = _activeProfile;
        var power = Power;
        var rows = await Task.Run(() => CreateRowViewModels(profile, power, previous, assetsChanged, checkNow: false));
        if (rowGeneration != _rowGeneration || !ReferenceEquals(profile, _activeProfile))
        {
            return;
        }

        InstallRows(rows);
        StartRowChecks();
        if (_selectedRow == null)
        {
            _formGeneration++;
            IsFormLoading = false;
            Form = null;
            return;
        }

        var row = _selectedRow;
        var file = row.Entry.File;
        var entry = row.Entry;
        int formGeneration = ++_formGeneration;
        IsFormLoading = true;
        Form = null;
        Editor.IsEnabled = false;
        var form = await Task.Run(() => BuildFormCore(entry, profile));
        if (formGeneration != _formGeneration ||
            rowGeneration != _rowGeneration ||
            !ReferenceEquals(_selectedRow, row) ||
            !ReferenceEquals(row.Entry.File, file) ||
            !ReferenceEquals(profile, _activeProfile))
        {
            return;
        }

        Form = form;
        Editor.IsEnabled = IsRawEditableFor(row);
        IsFormLoading = false;
    }

    /// <summary>Raised before a rebuild replaces every row, so the grid can
    /// keep its scroll position.</summary>
    public event Action? RowsReplacing;

    /// <summary>Raised once a rebuild has installed its rows and selection.</summary>
    public event Action? RowsReplaced;

    private void InstallRows(List<EntryRowViewModel> rows)
    {
        RowsReplacing?.Invoke();
        ModelPreview.SetContext(_activeProfile, _selectedRow?.Entry, assetsChanged: true);
        EndRelatedView();
        _allRows = rows;

        ExtensionFilters.Clear();
        ExtensionFilters.Add("All");
        foreach (string ext in _allRows.Select(r => r.Extension).Distinct().OrderBy(e => e))
        {
            ExtensionFilters.Add(ext);
        }

        RebuildFileTypeTabs();
        ApplyFilter();
        Editor.Text = _selectedRow?.Entry.File.RawDisplayText;
        Editor.IsEnabled = IsRawEditableFor(_selectedRow);
        RefreshDiagnostics();
        RowsReplaced?.Invoke();
    }

    private IEnumerable<EntryRowViewModel> FilteredRows()
    {
        if (_relatedAnchor != null)
        {
            var anchor = _relatedAnchor;
            return _allRows.Where(r => r == anchor || anchor.Entry.IsRelatedTo(r.Entry));
        }

        IEnumerable<EntryRowViewModel> rows = _allRows;
        if (_selectedFileTypeTab != null && _selectedFileTypeTab.Id != "all")
        {
            rows = rows.Where(r => r.FileTypeId == _selectedFileTypeTab.Id);
        }

        if (!string.IsNullOrEmpty(_extensionFilter) && _extensionFilter != "All")
        {
            rows = rows.Where(r => r.Extension == _extensionFilter);
        }

        if (_filterText.Length > 0)
        {
            rows = rows.Where(r => r.DisplayName.Contains(_filterText, StringComparison.OrdinalIgnoreCase));
        }

        return _rowFilter == RowFilter.All ? rows : rows.Where(_rowFilter.Matches);
    }

    private void ApplyFilter()
    {
        if (!IsShowingRelated) _sortedRows = null;
        ReplaceVisibleRows(FilteredRows());
        if (IsShowingRelated) this.RaisePropertyChanged(nameof(RelatedTitle));

        // A filter can remove the selected row; keep the editors consistent with
        // the grid instead of showing a file that is no longer selected.
        if (_selectedRow != null && !Rows.Contains(_selectedRow))
        {
            var previous = _selectedRow.Entry;
            var candidates = Rows.Where(r => ReferenceEquals(r.Entry.File, previous.File)).ToList();
            // A refresh replaces the GameFile instance, even when its entry survives.
            if (candidates.Count == 0 && (previous.File.SourcePk3Path ?? previous.File.LoosePath) is string source)
            {
                candidates = Rows.Where(r => r.Entry.File.NormalizedPath == previous.File.NormalizedPath &&
                    ProfileSettings.PathComparer.Equals(source, r.Entry.File.SourcePk3Path ?? r.Entry.File.LoosePath)).ToList();
            }
            int previousIndex = _movedBlockIndex ?? previous.BlockIndex;
            var sameFile = candidates.FirstOrDefault(r => r.Entry.BlockIndex == previousIndex &&
                    r.Entry.BlockPath == previous.BlockPath)
                ?? (previous.DuplicateCount == 1 ? candidates.FirstOrDefault(r => r.Entry.BlockPath == previous.BlockPath) : null)
                ?? candidates.FirstOrDefault(r => r.Entry.BlockIndex == previousIndex)
                ?? candidates.FirstOrDefault();
            if (sameFile != null)
            {
                SelectedRow = sameFile;
            }
            else
            {
                SelectedRow = null;
                Editor.Text = null;
                Editor.IsEnabled = false;
                Form = null;
                RefreshDiagnostics();
            }
        }

        this.RaisePropertyChanged(nameof(HasVisibleRows));
        this.RaisePropertyChanged(nameof(EmptyGridMessage));
        UpdateStatus();
    }

    /// <summary>Whether the main list has a column sort; filtering clears it.</summary>
    public bool IsSorted => _sortedRows != null;

    /// <summary>Replaces the visible row order after a column sort.</summary>
    public void Resort(System.Collections.Generic.List<EntryRowViewModel> sortedRows)
    {
        if (!IsShowingRelated) _sortedRows = sortedRows;
        ReplaceVisibleRows(sortedRows);
    }

    private bool _replacingRows;

    private void ReplaceVisibleRows(IEnumerable<EntryRowViewModel> rows)
    {
        _replacingRows = true;
        try
        {
            _visibleRows.ReplaceAll(rows);
        }
        finally
        {
            _replacingRows = false;
        }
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

    /// <summary>
    /// Selects a grid row. Navigation never prompts (feature 1): pending edits
    /// stay on their files (persisting in memory) and the status bar tracks them.
    /// </summary>
    public Task<bool> TrySelectRowAsync(EntryRowViewModel? row)
    {
        // The grid selects its first row while its list is replaced; that is not
        // a choice by the user and must not override the row being restored.
        if (_replacingRows || ReferenceEquals(_selectedRow, row))
        {
            return Task.FromResult(true);
        }

        int selection = ++_formGeneration;
        SelectedRow = row;
        Editor.Text = row?.Entry.File.RawDisplayText;
        Editor.IsEnabled = false;
        Editor.NotifySelected();
        RefreshDiagnostics();
        UpdateStatus();
        if (row == null)
        {
            IsFormLoading = false;
            Form = null;
            return Task.FromResult(true);
        }

        var profile = _activeProfile;
        if (profile == null)
        {
            IsFormLoading = false;
            Form = null;
            Editor.IsEnabled = IsRawEditableFor(row);
            return Task.FromResult(true);
        }

        var file = row.Entry.File;
        IsFormLoading = true;
        Form = null;
        return BuildFormForSelectionAsync(row, file, profile, selection);
    }

    /// <summary>Where the selected block starts in the raw text; 0 for rows that
    /// stand for a whole file.</summary>
    public int SelectedRawOffset
    {
        get
        {
            var entry = _selectedRow?.Entry;
            return entry?.ResolveBlock() is { } block ? Math.Max(0, entry.File.Document.OffsetOf(block)) : 0;
        }
    }

    private async Task<bool> BuildFormForSelectionAsync(
        EntryRowViewModel row, GameFile file, GameProfile profile, int selection)
    {
        // Heavy form construction (hundreds of fields, enum/flag/level rows)
        // happens off the UI thread so selection stays responsive.
        var entry = row.Entry;
        var form = await Task.Run(() => BuildFormCore(entry, profile));
        if (selection != _formGeneration ||
            !ReferenceEquals(_selectedRow, row) ||
            !ReferenceEquals(row.Entry.File, file) ||
            !ReferenceEquals(_activeProfile, profile))
        {
            return false;
        }

        Form = form;
        Editor.IsEnabled = IsRawEditableFor(row);
        IsFormLoading = false;
        return true;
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

    public EntryFormViewModel? BuildForm(GameFile file) => BuildFormCore(file, _activeProfile);

    private EntryFormViewModel? BuildFormCore(GameEntry entry, GameProfile? profile) =>
        BuildFormCore(entry.File, profile, entry.ResolveBlock(), entry.BlockPath, entry.BlockIndex);

    private EntryFormViewModel? BuildFormCore(
        GameFile file, GameProfile? profile, FaBlockToken? targetBlock = null,
        string? blockPath = null, int blockIndex = -1)
    {
        var template = _templateService.FindForFile(file.EntryPath);
        if (template == null || profile == null)
        {
            return null;
        }

        return new EntryFormViewModel(
            file,
            template,
            _templateService.Enums,
            profile.Assets,
            () => OnFormChanged(file),
            profile.MapLinks,
            profile,
            OpenFileInFormAsync,
            targetBlock,
            blockPath,
            blockIndex);
    }

    /// <summary>Selects a loaded file's row and opens it in the form view,
    /// clearing filters that would hide it. Used by preview and Identity links.</summary>
    public async Task<bool> OpenFileInFormAsync(GameFile file)
    {
        var row = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, file))
                  ?? _allRows.FirstOrDefault(r =>
                      r.Entry.File.NormalizedPath.Equals(file.NormalizedPath, StringComparison.OrdinalIgnoreCase));
        return row != null && await OpenEntryAsync(row);
    }

    public async Task<bool> OpenEntryAsync(EntryRowViewModel row)
    {
        if (!_allRows.Contains(row))
        {
            return false;
        }

        if (!Rows.Contains(row))
        {
            EndRelatedView();
            if (_filterText.Length > 0)
            {
                FilterText = string.Empty;
            }

            if (!string.IsNullOrEmpty(_extensionFilter) && _extensionFilter != "All")
            {
                ExtensionFilter = "All";
            }

            SelectedRowFilter = RowFilter.All;

            if (_selectedFileTypeTab is { Id: not "all" })
            {
                var targetTab = FileTypeTabs.FirstOrDefault(t =>
                    t.Id.Equals(row.FileTypeId, StringComparison.OrdinalIgnoreCase));
                if (targetTab != null && !ReferenceEquals(targetTab, _selectedFileTypeTab))
                {
                    SelectedFileTypeTab = targetTab;
                }
            }

            if (!Rows.Contains(row))
            {
                ApplyFilter();
            }
        }

        bool selected = await TrySelectRowAsync(row);
        if (selected)
        {
            ScrollToRowRequested?.Invoke(row);
        }

        return selected;
    }

    /// <summary>Raised when navigation should scroll the grid to a row.</summary>
    public event Action<EntryRowViewModel>? ScrollToRowRequested;

    private void RefreshFileRows(GameFile file)
    {
        var previous = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, file));
        if (previous == null) return;
        int oldLength = previous.Entry.ComparedLength;
        int newLength = file.ComparisonBytes.Length;
        var related = _allRows.Where(r => r.Entry.ComparedLength == oldLength ||
            r.Entry.ComparedLength == newLength).ToList();
        var affected = DuplicateResolver.CompareContents(related.Select(r => r.Entry));
        _sortedRows = null;

        var resolveImage = _activeProfile?.Textures.CreateScanProbe();

        // Refresh every row backed by this file, not only the visible ones:
        // rows hidden by a filter otherwise keep a stale IsModified=false
        // and the status counts disagree with HasUnsavedChanges.
        foreach (var row in _allRows)
        {
            var entry = row.Entry;
            if (entry.ComparedLength != oldLength && entry.ComparedLength != newLength &&
                !(entry.PathGroup != null && affected.Contains(entry.PathGroup)) &&
                !(entry.MaterialGroup != null && affected.Contains(entry.MaterialGroup))) continue;
            if (ReferenceEquals(row.Entry.File, file))
                row.RefreshTemplateColumns(_templateService, ActiveEnums, Power, resolveImage);
            row.Refresh();
        }
        RefreshDuplicateDetails();
    }

    private void OnFormChanged(GameFile file)
    {
        RefreshFileRows(file);
        RefreshDiagnostics();

        // Keep the raw editor in sync: a later Raw->Form tab switch would
        // otherwise apply the stale editor text over these edits.
        if (SelectedRow != null && ReferenceEquals(SelectedRow.Entry.File, file))
        {
            Editor.Text = file.RawDisplayText;
        }

        RefreshFilteredMembership();
        UpdateStatus();
    }

    /// <summary>Template-driven form for the selected entry (null when the format has no template).</summary>
    private EntryFormViewModel? _form;
    public EntryFormViewModel? Form
    {
        get => _form;
        private set
        {
            this.RaiseAndSetIfChanged(ref _form, value);
            RaiseEditorState();
            UpdateDisplayedForm();
        }
    }

    private string _filterText = string.Empty;
    public string FilterText
    {
        get => _filterText;
        set
        {
            this.RaiseAndSetIfChanged(ref _filterText, value);
            ApplyFilter();
        }
    }

    /// <summary>Applies editor text (on focus loss): reparses and marks the file dirty.
    /// Rebuilds the form afterwards so its editors cannot overwrite this raw edit.</summary>
    public void ApplyEditorText(string? text)
    {
        var row = SelectedRow;
        var file = row?.Entry.File;
        if (file == null || text == null || !IsRawEditableFor(row))
        {
            return;
        }

        // Saving re-applies the editor text, so a stale copy would undo this edit.
        Editor.Text = text;
        if (text == file.CurrentText)
        {
            return;
        }

        var document = file.ParseText(text);
        bool blocksChanged = _templateService.FindForFile(file.EntryPath)?.IsBlockEntries == true &&
            !BlockKeys(file.Document).SequenceEqual(BlockKeys(document));
        int? movedIndex = blocksChanged ? MovedBlockIndex(file.Document, document, row!.Entry.BlockIndex) : null;
        file.ReplaceDocument(document);
        if (blocksChanged)
        {
            _movedBlockIndex = movedIndex;
            try
            {
                RebuildChangedRows();
            }
            finally
            {
                _movedBlockIndex = null;
            }

            WarnIfShadowed(SelectedRow);
            return;
        }
        RefreshFileRows(file);
        _formGeneration++;
        IsFormLoading = false;
        Form = BuildFormCore(row!.Entry, _activeProfile);
        Editor.IsEnabled = IsRawEditableFor(row);
        RefreshDiagnostics();
        WarnIfShadowed(row);
        RefreshFilteredMembership();
        UpdateStatus();
    }

    /// <summary>Applies pending raw text before a grid click is handled. The edit
    /// can replace every row, so this returns the row that now stands for the
    /// clicked one (the same instance when no rows were replaced).</summary>
    public EntryRowViewModel? ApplyEditorTextBeforeClick(EntryRowViewModel clicked)
    {
        var file = SelectedRow?.Entry.File;
        if (file == null || !IsRawEditableFor(SelectedRow)) return clicked;
        var before = file.Document;
        int generation = _rowGeneration;
        ApplyEditorText(Editor.Text);
        if (generation == _rowGeneration) return clicked;

        var entry = clicked.Entry;
        int index = ReferenceEquals(entry.File, file)
            ? MovedBlockIndex(before, file.Document, entry.BlockIndex) ?? entry.BlockIndex
            : entry.BlockIndex;
        return Rows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, entry.File) && r.Entry.BlockIndex == index)
            ?? SelectedRow;
    }

    private void WarnIfShadowed(EntryRowViewModel? row)
    {
        if (row?.Entry.IsShadowed == true)
        {
            ShowTransientStatus($"Warning: shadowed copy - the winning duplicate will be used by the game. ({row.Entry.DuplicateSummary})");
        }
    }

    /// <summary>Keys of the top-level blocks that decide which rows a file has.
    /// Anonymous blocks count too, because rows address blocks by position.</summary>
    private static IEnumerable<string> BlockKeys(FaDocument document) =>
        document.Tokens.OfType<FaBlockToken>().Select(b => b.Key);

    /// <summary>Where the selected block ends up after a raw edit that adds or
    /// removes blocks, found by matching the unchanged blocks around the edit.</summary>
    private static int? MovedBlockIndex(FaDocument before, FaDocument after, int index)
    {
        var old = before.Tokens.OfType<FaBlockToken>().Select(b => b.RawText).ToList();
        var edited = after.Tokens.OfType<FaBlockToken>().Select(b => b.RawText).ToList();
        if (index < 0 || index >= old.Count) return null;

        int limit = Math.Min(old.Count, edited.Count);
        int prefix = 0;
        while (prefix < limit && old[prefix] == edited[prefix]) prefix++;
        if (index < prefix) return index;

        int suffix = 0;
        while (suffix < limit - prefix && old[^(suffix + 1)] == edited[^(suffix + 1)]) suffix++;
        return index >= old.Count - suffix
            ? index + edited.Count - old.Count
            : Math.Min(index, Math.Max(0, edited.Count - 1));
    }

    private int? _movedBlockIndex;

    /// <summary>Refuses a save when any file it writes would crash the game or lose characters.</summary>
    private async Task<bool> RefuseUnsafeFilesAsync(IReadOnlyList<GameFile> files)
    {
        const int shown = 8;
        var problems = files
            .Select(f => (File: f, Template: _templateService.FindForFile(f.EntryPath)))
            .Where(f => f.Template != null)
            .SelectMany(f => LoadErrorCheck.Find(f.File.Document, f.Template!)
                .Select(i => $"{f.File.FileName} - {i.Field}: {i.Message}"))
            .Concat(files.Select(f => (File: f, Problem: f.UnsupportedCharacter()))
                .Where(f => f.Problem != null)
                .Select(f => $"{f.File.FileName} - {f.Problem}"))
            .ToList();
        if (problems.Count == 0)
        {
            return false;
        }

        string more = problems.Count > shown ? $"\n\n...and {problems.Count - shown} more." : string.Empty;
        await _notify(
            "Cannot save",
            "Fix these problems first. Nothing was saved.\n\n" + string.Join("\n\n", problems.Take(shown)) + more);
        return true;
    }

    private async Task SaveSelectedAsync()
    {
        // A shortcut saves without moving focus, so nothing has committed the
        // field being typed in. This can replace the rows; read them afterwards.
        CommitPendingEditorEdits();
        var file = SelectedRow?.Entry.File;
        if (file == null)
        {
            return;
        }

        // A new pk3 carries every edited file from its source archive.
        var filesToWrite = file.LoosePath != null
            ? [file]
            : _activeProfile!.Files
                .Where(f => string.Equals(f.SourcePk3Path, file.SourcePk3Path, StringComparison.OrdinalIgnoreCase) &&
                            (f.HasPendingEdits || ReferenceEquals(f, file)))
                .ToList();
        if (await RefuseUnsafeFilesAsync(filesToWrite))
        {
            return;
        }

        // Save-time gate (M9): warn when the file still has hard diagnostics.
        var errors = DiagnosticIssues.Where(i => i.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0 &&
            !await _confirm(
                "File has errors",
                $"The file has {errors.Count} validation error(s) (see the Diagnostics tab). Save anyway?"))
        {
            return;
        }

        if (file.LoosePath != null)
        {
            // Loose files: "Save as copy" is the default flow (feature 12).
            string stem = Path.GetFileNameWithoutExtension(file.FileName);
            string suggested = $"{stem}_edited{file.Extension}";
            string? target = await _pickSaveTarget("Save as copy", suggested, false);
            if (target == null)
            {
                return;
            }

            if (SaveService.IsOriginalPath(file, target))
            {
                await OverwriteAsync(file);
                return;
            }

            _saveService.SaveLooseAsCopy(file, target);
            ShowTransientStatus($"Saved copy: {target}");
        }
        else
        {
            string sourceName = Path.GetFileNameWithoutExtension(file.SourcePk3Path!);
            string suggested = $"{sourceName}_edited.pk3";
            string? target = await _pickSaveTarget("Save into new pk3", suggested, true);
            if (target == null)
            {
                return;
            }

            try
            {
                _saveService.SaveToNewPk3(file.SourcePk3Path!, target, filesToWrite);
                ShowTransientStatus($"Saved new pk3: {target}");
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException)
            {
                await _notify("Save failed", ex.Message);
            }
        }

        UpdateStatus();
    }

    private async Task OverwriteSelectedAsync()
    {
        CommitPendingEditorEdits();
        var file = SelectedRow?.Entry.File;
        if (file == null)
        {
            return;
        }

        if (file.LoosePath == null)
        {
            await _notify(
                "Overwrite",
                "Only loose files can be overwritten in place. Pk3-sourced files are always saved into a new pk3.");
            return;
        }

        if (await RefuseUnsafeFilesAsync([file]))
        {
            return;
        }

        await OverwriteAsync(file);
    }

    private async Task OverwriteAsync(GameFile file)
    {
        string question = await Task.Run(() => _saveService.CheckOriginal(file)) switch
        {
            OriginalFileState.Changed =>
                "Another program changed this file after JediEdit loaded it. Overwriting discards those changes. Overwrite anyway?",
            OriginalFileState.Missing =>
                "The original file no longer exists. It was moved or deleted after JediEdit loaded it. Overwriting creates it again. Continue?",
            OriginalFileState.Unreadable =>
                "The original file could not be read, so JediEdit cannot tell whether another program changed it. Overwrite anyway?",
            _ => "Overwrite the original file?"
        };
        if (!await _confirm("Overwrite original", $"{question}\n\n{file.LoosePath}"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => _saveService.OverwriteLoose(file));
            await ReplaceRowsAsync(_allRows, assetsChanged: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _notify("Save failed", ex.Message);
            return;
        }
        finally
        {
            IsBusy = false;
        }

        ShowTransientStatus($"Overwritten: {file.LoosePath}");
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
    /// Close-time confirmation. "Yes" discards all unsaved changes and allows the
    /// close; "No" cancels the close and activates the modified-only filter so the
    /// user can find and save the changed files (feature 1).
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        CommitPendingEditorEdits();
        if (!HasUnsavedChanges)
        {
            return true;
        }

        int count = _activeProfile!.Files.Count(f => f.HasPendingEdits);
        bool discard = await _confirm(
            "Unsaved changes",
            $"You have {count} unsaved file{(count == 1 ? string.Empty : "s")}. Discard changes and close the window?");

        if (discard)
        {
            RevertAllUnsavedChanges();
            return true;
        }

        if (IsShowingRelated) EndRelatedView();
        if (ChangedOnlyFilter) ApplyFilter();
        else ChangedOnlyFilter = true;
        return false;
    }
}
