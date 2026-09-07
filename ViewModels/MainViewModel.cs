using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>One grid row (M1: entries are whole files; M2 adds template columns).</summary>
public sealed class EntryRowViewModel : ViewModelBase
{
    private EntryRowViewModel(GameEntry entry, string displayName)
    {
        Entry = entry;
        _displayName = displayName;
        _extension = entry.Extension;
        _origin = entry.Origin;
        _duplicateDisplay = DuplicateLabel(entry);
        _duplicateTooltip = entry.DuplicateSummary;
        _isShadowed = entry.IsShadowed;
        _isModified = entry.File.HasPendingEdits;
    }

    public GameEntry Entry { get; }

    private string _displayName;
    public string DisplayName { get => _displayName; private set => this.RaiseAndSetIfChanged(ref _displayName, value); }

    private string _extension;
    public string Extension { get => _extension; private set => this.RaiseAndSetIfChanged(ref _extension, value); }

    private string _origin;
    public string Origin { get => _origin; private set => this.RaiseAndSetIfChanged(ref _origin, value); }

    private string _duplicateDisplay;
    public string DuplicateDisplay { get => _duplicateDisplay; private set => this.RaiseAndSetIfChanged(ref _duplicateDisplay, value); }

    private string _duplicateTooltip;
    public string DuplicateTooltip { get => _duplicateTooltip; private set => this.RaiseAndSetIfChanged(ref _duplicateTooltip, value); }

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

    public static EntryRowViewModel Create(GameEntry entry, TemplateService templates, EnumDataService enums)
    {
        var row = new EntryRowViewModel(entry, DisplayNameFor(entry));

        var template = templates.FindForExtension(entry.Extension);
        if (template != null)
        {
            row._extension = entry.Extension;
            row.ApplyTemplateColumns(entry.File.Document, template, enums);
        }

        return row;
    }

    private void ApplyTemplateColumns(
        JediEdit.Models.Fa.FaDocument document, FormatTemplate template, EnumDataService enums)
    {
        var values = GridValueResolver.Resolve(document, template, enums);
        ClassLabel = values.GetValueOrDefault("MBClass", string.Empty);
        Model = values.GetValueOrDefault("model", string.Empty);
        Skin = values.GetValueOrDefault("skin", string.Empty);
        MaxHealth = values.GetValueOrDefault("maxhealth", string.Empty);
        MaxArmor = values.GetValueOrDefault("maxarmor", string.Empty);
        ForcePool = values.GetValueOrDefault("forcepool", string.Empty);
        WeaponsCount = values.GetValueOrDefault("weapons", string.Empty);
        PowerEstimate = values.GetValueOrDefault("powerEstimate", string.Empty);

        if (template.EntryNameField != null)
        {
            string? entryName = GridValueResolver.ResolveEntryName(document, template);
            if (!string.IsNullOrWhiteSpace(entryName))
            {
                DisplayName = ComposeDisplayName(entryName, Entry);
            }
        }
    }

    public void RefreshTemplateColumns(TemplateService templates, EnumDataService enums)
    {
        var template = templates.FindForExtension(Entry.Extension);
        if (template != null)
        {
            ApplyTemplateColumns(Entry.File.Document, template, enums);
        }
    }

    private static string DisplayNameFor(GameEntry entry)
    {
        return ComposeDisplayName(entry.DisplayName, entry);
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
        DisplayName = ComposeDisplayName(Entry.DisplayName, Entry);
        Origin = Entry.Origin;
        DuplicateDisplay = DuplicateLabel(Entry);
        DuplicateTooltip = Entry.DuplicateSummary;
        IsShadowed = Entry.IsShadowed;
        IsModified = Entry.File.HasPendingEdits;
    }

    private static string DuplicateLabel(GameEntry entry) => entry.DuplicateCount switch
    {
        1 => string.Empty,
        _ => entry.IsShadowed ? $"shadowed ({entry.DuplicateCount})" : $"winner ({entry.DuplicateCount})"
    };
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
}

public sealed class MainViewModel : ViewModelBase
{
    private readonly FileService _fileService = new();
    private readonly SaveService _saveService = new();
    private readonly TemplateService _templateService;
    private readonly List<ProfileSettings> _profiles = new();

    private GameProfile? _activeProfile;
    private List<EntryRowViewModel> _allRows = new();
    private EntryRowViewModel? _selectedRow;
    private string? _extensionFilter;

    public MainViewModel() : this(null)
    {
    }

    public MainViewModel(string? templatesBaseDirectory)
    {
        string baseDir = templatesBaseDirectory ?? AppContext.BaseDirectory;
        _templateService = new TemplateService(
            Path.Combine(baseDir, "Templates", "formats"),
            new EnumDataService(Path.Combine(baseDir, "Templates", "enums")));

        _profiles.AddRange(ProfileStore.Load());

        NewProfileCommand = ReactiveCommand.CreateFromTask(NewProfileAsync);
        OpenPk3sCommand = ReactiveCommand.CreateFromTask(OpenPk3sAsync);
        OpenFilesCommand = ReactiveCommand.CreateFromTask(OpenFilesAsync);
        OpenFolderCommand = ReactiveCommand.CreateFromTask(OpenFolderAsync);
        SaveEntryCommand = ReactiveCommand.CreateFromTask(SaveSelectedAsync);
        OverwriteLooseCommand = ReactiveCommand.CreateFromTask(OverwriteSelectedAsync);
    }

    public ReactiveCommand<Unit, Unit> NewProfileCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenPk3sCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenFilesCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenFolderCommand { get; }
    public ReactiveCommand<Unit, Unit> SaveEntryCommand { get; }
    public ReactiveCommand<Unit, Unit> OverwriteLooseCommand { get; }

    public EditorViewModel Editor { get; } = new();

    public ObservableCollection<EntryRowViewModel> Rows { get; } = new();

    public ObservableCollection<string> ExtensionFilters { get; } = new() { "All" };

    public string? ExtensionFilter
    {
        get => _extensionFilter;
        set
        {
            this.RaiseAndSetIfChanged(ref _extensionFilter, value);
            ApplyFilter();
        }
    }

    public EntryRowViewModel? SelectedRow
    {
        get => _selectedRow;
        private set => this.RaiseAndSetIfChanged(ref _selectedRow, value);
    }

    private string _statusText = "No profile loaded";
    public string StatusText
    {
        get => _statusText;
        private set => this.RaiseAndSetIfChanged(ref _statusText, value);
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

    private bool _changedOnlyFilter;
    public bool ChangedOnlyFilter
    {
        get => _changedOnlyFilter;
        set
        {
            // ApplyFilter must run on both directions of the toggle; gating it on
            // RaiseAndSetIfChanged's return value skips the uncheck (false).
            this.RaiseAndSetIfChanged(ref _changedOnlyFilter, value);
            ApplyFilter();
        }
    }

    /// <summary>Creates a profile via the dialog (called from the ribbon).</summary>
    private async Task NewProfileAsync()
    {
        var settings = await InteractionHelper.ShowProfileDialogAsync(null);
        if (settings == null)
        {
            return;
        }

        _profiles.Add(settings);
        ProfileStore.Save(_profiles);
        SetActiveProfile(new GameProfile(settings));
    }

    private async Task OpenPk3sAsync()
    {
        if (!await EnsureProfileAsync())
        {
            return;
        }

        var paths = await InteractionHelper.OpenPk3FilesAsync();
        if (paths == null)
        {
            return;
        }

        foreach (string path in paths)
        {
            _fileService.LoadPk3(_activeProfile!, path);
        }

        RebuildRows();
    }

    private async Task OpenFilesAsync()
    {
        if (!await EnsureProfileAsync())
        {
            return;
        }

        var paths = await InteractionHelper.OpenTextFilesAsync();
        if (paths == null)
        {
            return;
        }

        _fileService.LoadLooseFiles(_activeProfile!, paths);
        RebuildRows();
    }

    private async Task OpenFolderAsync()
    {
        if (!await EnsureProfileAsync())
        {
            return;
        }

        string? folder = await InteractionHelper.PickFolderAsync("Open folder of text files");
        if (folder == null)
        {
            return;
        }

        var paths = FileService.EnumerateLooseTextFiles(folder);
        if (paths.Count == 0)
        {
            StatusText = $"No text files found in {folder}";
            return;
        }

        _fileService.LoadLooseFiles(_activeProfile!, paths);
        RebuildRows();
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

    public void RebuildRows()
    {
        _allRows = _activeProfile?.BuildEntries()
            .Select(e => EntryRowViewModel.Create(e, _templateService, _templateService.Enums))
            .ToList() ?? new List<EntryRowViewModel>();

        ExtensionFilters.Clear();
        ExtensionFilters.Add("All");
        foreach (string ext in _allRows.Select(r => r.Extension).Distinct().OrderBy(e => e))
        {
            ExtensionFilters.Add(ext);
        }

        ApplyFilter();
        Form = _selectedRow == null ? null : BuildForm(_selectedRow.Entry.File);
    }

    private void ApplyFilter()
    {
        Rows.Clear();
        IEnumerable<EntryRowViewModel> rows = _allRows;
        if (!string.IsNullOrEmpty(_extensionFilter) && _extensionFilter != "All")
        {
            rows = rows.Where(r => r.Extension == _extensionFilter);
        }

        if (_filterText.Length > 0)
        {
            rows = rows.Where(r => r.DisplayName.Contains(_filterText, StringComparison.OrdinalIgnoreCase));
        }

        if (ChangedOnlyFilter)
        {
            rows = rows.Where(r => r.IsModified);
        }

        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        UpdateStatus();
    }

    /// <summary>Replaces the visible row order after a column sort.</summary>
    public void Resort(System.Collections.Generic.List<EntryRowViewModel> sortedRows)
    {
        Rows.Clear();
        foreach (var row in sortedRows)
        {
            Rows.Add(row);
        }
    }

    private void UpdateStatus()
    {
        int entries = _allRows.Count;
        int duplicates = _allRows.Count(r => r.Entry.DuplicateCount > 1);
        int modified = _allRows.Count(r => r.IsModified);
        string profile = _activeProfile != null ? $"{_activeProfile.Name} ({_activeProfile.Kind.DisplayName()})" : "none";
        StatusText = $"Profile: {profile} | Entries: {entries} | Duplicates: {duplicates} | Modified: {modified}";

        HasUnsavedFiles = modified > 0;
        UnsavedIndicator = modified > 0 ? $"You have {modified} unsaved file{(modified == 1 ? string.Empty : "s")}" : string.Empty;
    }

    /// <summary>
    /// Selects a grid row. Navigation never prompts (feature 1): pending edits
    /// stay on their files (persisting in memory) and the status bar tracks them.
    /// </summary>
    public Task<bool> TrySelectRowAsync(EntryRowViewModel? row)
    {
        if (ReferenceEquals(_selectedRow, row))
        {
            return Task.FromResult(true);
        }

        SelectedRow = row;
        Editor.Text = row?.Entry.File.CurrentText;
        Editor.IsEnabled = row != null;
        Form = row == null ? null : BuildForm(row.Entry.File);
        UpdateStatus();
        return Task.FromResult(true);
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

        RebuildRows();
        if (_selectedRow != null)
        {
            Editor.Text = _selectedRow.Entry.File.CurrentText;
            Form = BuildForm(_selectedRow.Entry.File);
        }
    }

    public bool HasUnsavedChanges => _activeProfile?.Files.Any(f => f.HasPendingEdits) == true;

    public EntryFormViewModel? BuildForm(GameFile file)
    {
        var template = _templateService.FindForExtension(file.Extension);
        if (template == null || _activeProfile == null)
        {
            return null;
        }

        return new EntryFormViewModel(
            file,
            template,
            _templateService.Enums,
            _activeProfile.Assets,
            () =>
            {
                foreach (var row in Rows.Where(r => ReferenceEquals(r.Entry.File, file)))
                {
                    row.RefreshTemplateColumns(_templateService, _templateService.Enums);
                    row.Refresh();
                }

                // Keep the raw editor in sync: a later Raw->Form tab switch would
                // otherwise apply the stale editor text over these edits.
                if (SelectedRow != null && ReferenceEquals(SelectedRow.Entry.File, file))
                {
                    Editor.Text = file.CurrentText;
                }

                UpdateStatus();
            });
    }

    /// <summary>Template-driven form for the selected entry (null when the format has no template).</summary>
    private EntryFormViewModel? _form;
    public EntryFormViewModel? Form
    {
        get => _form;
        private set => this.RaiseAndSetIfChanged(ref _form, value);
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
        var file = SelectedRow?.Entry.File;
        if (file == null || text == null || text == file.CurrentText)
        {
            return;
        }

        file.ReplaceDocument(FaParser.Parse(text));
        SelectedRow!.RefreshTemplateColumns(_templateService, _templateService.Enums);
        SelectedRow!.Refresh();
        Form = BuildForm(file);
        if (SelectedRow.Entry.IsShadowed)
        {
            StatusText = $"Warning: shadowed copy - the winning duplicate will be used by the game. ({SelectedRow.Entry.DuplicateSummary})";
            return;
        }

        UpdateStatus();
    }

    private async Task SaveSelectedAsync()
    {
        var file = SelectedRow?.Entry.File;
        if (file == null)
        {
            return;
        }

        if (file.LoosePath != null)
        {
            // Loose files: "Save as copy" is the default flow (feature 12).
            string stem = Path.GetFileNameWithoutExtension(file.FileName);
            string suggested = $"{stem}_edited{file.Extension}";
            string? target = await InteractionHelper.SaveFileAsync("Save as copy", suggested, isPk3: false);
            if (target == null)
            {
                return;
            }

            _saveService.SaveLooseAsCopy(file, target);
            StatusText = $"Saved copy: {target}";
        }
        else
        {
            string sourceName = Path.GetFileNameWithoutExtension(file.SourcePk3Path!);
            string suggested = $"{sourceName}_edited.pk3";
            string? target = await InteractionHelper.SaveFileAsync("Save into new pk3", suggested, isPk3: true);
            if (target == null)
            {
                return;
            }

            try
            {
                var editedInSamePk3 = _activeProfile!.Files
                    .Where(f => string.Equals(f.SourcePk3Path, file.SourcePk3Path, StringComparison.OrdinalIgnoreCase) &&
                                (f.HasPendingEdits || ReferenceEquals(f, file)))
                    .ToList();

                _saveService.SaveToNewPk3(file.SourcePk3Path!, target, editedInSamePk3);
                StatusText = $"Saved new pk3: {target}";
            }
            catch (InvalidOperationException ex)
            {
                await InteractionHelper.ConfirmAsync("Save failed", ex.Message);
            }
        }

        UpdateStatus();
    }

    private async Task OverwriteSelectedAsync()
    {
        var file = SelectedRow?.Entry.File;
        if (file == null)
        {
            return;
        }

        if (file.LoosePath == null)
        {
            await InteractionHelper.ConfirmAsync(
                "Overwrite",
                "Only loose files can be overwritten in place. Pk3-sourced files are always saved into a new pk3.");
            return;
        }

        bool confirmed = await InteractionHelper.ConfirmAsync(
            "Overwrite original",
            $"Overwrite the original file?\n\n{file.LoosePath}");
        if (!confirmed)
        {
            return;
        }

        _saveService.OverwriteLoose(file);
        RebuildRows();
        StatusText = $"Overwritten: {file.LoosePath}";
    }

    /// <summary>
    /// Close-time confirmation. "Yes" discards all unsaved changes and allows the
    /// close; "No" cancels the close and activates the modified-only filter so the
    /// user can find and save the changed files (feature 1).
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!HasUnsavedChanges)
        {
            return true;
        }

        int count = _activeProfile!.Files.Count(f => f.HasPendingEdits);
        bool discard = await InteractionHelper.ConfirmAsync(
            "Unsaved changes",
            $"You have {count} unsaved file{(count == 1 ? string.Empty : "s")}. Discard changes and close the window?");

        if (discard)
        {
            RevertAllUnsavedChanges();
            return true;
        }

        ChangedOnlyFilter = true;
        return false;
    }
}
