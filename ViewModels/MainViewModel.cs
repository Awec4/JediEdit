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

/// <summary>One grid row (M1: entries are whole files).</summary>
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

    public static EntryRowViewModel Create(GameEntry entry)
    {
        return new EntryRowViewModel(entry, DisplayNameFor(entry));
    }

    private static string DisplayNameFor(GameEntry entry)
    {
        if (entry.IsDuplicateWinner)
        {
            return entry.DisplayName + " (winner)";
        }

        return entry.IsShadowed ? entry.DisplayName + " (shadowed)" : entry.DisplayName;
    }

    public void Refresh()
    {
        DisplayName = DisplayNameFor(Entry);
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

    public MainViewModel()
    {
        string baseDir = AppContext.BaseDirectory;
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

    private void SetActiveProfile(GameProfile profile)
    {
        _activeProfile = profile;
        SelectedRow = null;
        RebuildRows();
    }

    public void RebuildRows()
    {
        FlushEditorIntoFile();

        _allRows = _activeProfile?.BuildEntries().Select(EntryRowViewModel.Create).ToList()
                   ?? new List<EntryRowViewModel>();

        ExtensionFilters.Clear();
        ExtensionFilters.Add("All");
        foreach (string ext in _allRows.Select(r => r.Extension).Distinct().OrderBy(e => e))
        {
            ExtensionFilters.Add(ext);
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Rows.Clear();
        IEnumerable<EntryRowViewModel> rows = _allRows;
        if (!string.IsNullOrEmpty(_extensionFilter) && _extensionFilter != "All")
        {
            rows = rows.Where(r => r.Extension == _extensionFilter);
        }

        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        UpdateStatus();
    }

    private void UpdateStatus()
    {
        int entries = _allRows.Count;
        int duplicates = _allRows.Count(r => r.Entry.DuplicateCount > 1);
        int modified = _allRows.Count(r => r.IsModified);
        string profile = _activeProfile != null ? $"{_activeProfile.Name} ({_activeProfile.Kind.DisplayName()})" : "none";
        StatusText = $"Profile: {profile} | Entries: {entries} | Duplicates: {duplicates} | Modified: {modified}";
    }

    /// <summary>Selects a grid row, prompting to discard pending edits when needed.</summary>
    public async Task<bool> TrySelectRowAsync(EntryRowViewModel? row)
    {
        if (ReferenceEquals(_selectedRow, row))
        {
            return true;
        }

        if (!await ConfirmDiscardChangesAsync("switch to another file"))
        {
            return false;
        }

        FlushEditorIntoFile();

        SelectedRow = row;
        Editor.Text = row?.Entry.File.CurrentText;
        Editor.IsEnabled = row != null;
        UpdateStatus();
        return true;
    }

    /// <summary>Applies editor text (on focus loss): reparses and marks the file dirty.</summary>
    public void ApplyEditorText(string? text)
    {
        var file = SelectedRow?.Entry.File;
        if (file == null || text == null || text == file.CurrentText)
        {
            return;
        }

        file.ReplaceDocument(FaParser.Parse(text));
        SelectedRow!.Refresh();
        if (SelectedRow.Entry.IsShadowed)
        {
            StatusText = $"Warning: shadowed copy - the winning duplicate will be used by the game. ({SelectedRow.Entry.DuplicateSummary})";
            return;
        }

        UpdateStatus();
    }

    private void FlushEditorIntoFile()
    {
        if (SelectedRow != null && Editor.Text != null)
        {
            var file = SelectedRow.Entry.File;
            if (Editor.Text != file.CurrentText)
            {
                file.ReplaceDocument(FaParser.Parse(Editor.Text));
                SelectedRow.Refresh();
            }
        }
    }

    private async Task SaveSelectedAsync()
    {
        FlushEditorIntoFile();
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
        FlushEditorIntoFile();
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

    public async Task<bool> ConfirmDiscardChangesAsync(string action)
    {
        if (_activeProfile == null || !_activeProfile.Files.Any(f => f.HasPendingEdits))
        {
            return true;
        }

        return await InteractionHelper.ConfirmAsync(
            "Unsaved changes",
            $"You have unsaved changes. Discard them and {action}?");
    }

    public async Task<bool> ConfirmCloseAsync() => await ConfirmDiscardChangesAsync("close the window");
}
