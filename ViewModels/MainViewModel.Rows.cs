using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Builds, filters and refreshes the grid rows, file type tabs and columns.</summary>
public sealed partial class MainViewModel
{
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
            UpdateCategories();
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(ActiveGridColumns));
            this.RaisePropertyChanged(nameof(ShowTypeColumn));
            ChangeFilter();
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
        UpdateCategories();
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

            if (ext == ".bot") return _templateService.Templates.FirstOrDefault(t => t.Format == "bot")?.Grid.Columns ?? [];
            return _templateService.FindForFile(ext, _activeProfile?.Kind)?.Grid.Columns ?? [];
        }
    }

    /// <summary>Recomputes and checks every row before returning. The app itself uses
    /// <see cref="RebuildChangedRows"/> and <see cref="ReplaceRowsAsync"/> for loaded profiles.</summary>
    public void RebuildRows() => RebuildRows(null);

    /// <summary>Synchronous rebuild after edits: only rows of edited files are recomputed.</summary>
    private void RebuildChangedRows() => RebuildRows(_allRows);

    /// <summary>Rebuilds rows keeping the moved block's selection: the index
    /// is consumed while rows are replaced and cleared afterwards.</summary>
    private void RebuildChangedRows(int? movedBlockIndex)
    {
        _movedBlockIndex = movedBlockIndex;
        try
        {
            RebuildChangedRows();
        }
        finally
        {
            _movedBlockIndex = null;
        }
    }

    private void RebuildRows(IReadOnlyList<EntryRowViewModel>? previous)
    {
        this.RaisePropertyChanged(nameof(ActiveProfileSettings));
        _rowGeneration++;
        _formGeneration++;
        CancelRowChecks();
        // Checking the changed rows already replaces the profile's snapshot.
        var effects = _activeProfile?.LastEffects;
        InstallRows(CreateRowViewModels(_activeProfile, Settings, previous));
        if (previous != null) RefreshDependentEffects(effects, _activeProfile?.Textures.CreateScanProbe());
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
        var power = Settings;
        var effects = profile?.LastEffects;
        var rows = await Task.Run(() =>
        {
            if (assetsChanged) profile?.Assets.Categories.WarmEffects();
            return CreateRowViewModels(profile, power, previous, assetsChanged, checkNow: false);
        });
        if (rowGeneration != _rowGeneration || !ReferenceEquals(profile, _activeProfile))
        {
            return;
        }

        InstallRows(rows);
        // New assets make every effect wait for its checks anyway.
        if (previous != null && !assetsChanged) MarkDependentEffects(effects);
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
        bool IsStale() => formGeneration != _formGeneration ||
            rowGeneration != _rowGeneration ||
            !ReferenceEquals(_selectedRow, row) ||
            !ReferenceEquals(row.Entry.File, file) ||
            !ReferenceEquals(profile, _activeProfile);

        var form = await BuildCurrentFormAsync(entry, profile, IsStale);
        if (IsStale())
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

    /// <summary>Ends the replacement scope, including when a rebuild fails.</summary>
    public event Action? RowsReplaced;

    private void WithRowReplacement(Action replace)
    {
        try
        {
            RowsReplacing?.Invoke();
            replace();
        }
        finally
        {
            RowsReplaced?.Invoke();
        }
    }

    private void InstallRows(List<EntryRowViewModel> rows) => WithRowReplacement(() =>
    {
        SelectionPreview.SetContext(_activeProfile, _selectedRow?.Entry, assetsChanged: true);
        EndRelatedView();
        _allRows = rows;
        var rowFiles = rows.Select(r => r.Entry.File).Distinct().ToHashSet();
        PruneUnhookedFiles(rowFiles);
        foreach (var file in rowFiles)
        {
            HookUndoHistory(file);
        }

        RefreshUndoState();

        ExtensionFilters.Clear();
        ExtensionFilters.Add("All");
        foreach (string ext in _allRows.Select(r => r.Extension).Distinct().OrderBy(e => e))
        {
            ExtensionFilters.Add(ext);
        }

        RebuildFileTypeTabs();
        LoadFilterValues();
        ChangeFilter();
        Editor.Text = _selectedRow?.Entry.File.RawDisplayText;
        RefreshAnimationRanges();
        Editor.IsEnabled = IsRawEditableFor(_selectedRow);
        RefreshDiagnostics();
    });

    private AssetCategory _selectedCategory = AssetCategory.Any;
    public IReadOnlyList<AssetCategory>? RowCategories { get; private set; }
    public bool HasRowCategories => RowCategories != null;
    public AssetCategory SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (value == null || value == _selectedCategory) return;
            this.RaiseAndSetIfChanged(ref _selectedCategory, value);
            ChangeFilter();
        }
    }

    private void UpdateCategories()
    {
        var options = _templateService.Categories.ForExtension(_selectedFileTypeTab?.Id)?.Options;
        if (RowCategories == options) return;
        RowCategories = options;
        _selectedCategory = AssetCategory.Any;
        this.RaisePropertyChanged(nameof(RowCategories));
        this.RaisePropertyChanged(nameof(HasRowCategories));
        this.RaisePropertyChanged(nameof(SelectedCategory));
    }

    private IEnumerable<EntryRowViewModel> FilteredRows()
    {
        if (_similarRows != null) return _similarRows;
        if (_relatedAnchor != null)
        {
            var anchor = _relatedAnchor;
            if (_showMap) return FilesUsedByMap(anchor.Entry.File);
            var similar = anchor.Similarities.Select(m => m.Entry).ToHashSet();
            return _allRows.Where(r => r == anchor || anchor.Entry.IsRelatedTo(r.Entry) || similar.Contains(r.Entry));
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

        if (HasRowCategories && SelectedCategory != AssetCategory.Any && _activeProfile != null)
        {
            var categories = _activeProfile.Assets.Categories;
            rows = rows.Where(r => SelectedCategory.Matches(r.Entry.File.IsMaterialFile
                ? categories.Shader(r.Entry.BlockPath ?? "")
                : categories.Effect(AssetReferences.EffectName(r.Entry.File))));
        }

        if (_activeTheme != null) rows = rows.Where(row => _activeTheme.Matches(row.Entry));
        if (_valueMatches != null) rows = rows.Where(_valueMatches.Contains);
        return _rowFilter == RowFilter.All ? rows : rows.Where(_rowFilter.Matches);
    }

    private void ApplyFilter()
    {
        this.RaisePropertyChanged(nameof(ActiveFilters));
        this.RaisePropertyChanged(nameof(HasActiveFilters));
        if (IsShowingRelated) IsSorted = false;
        else SetSortedRows(null);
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
                RefreshAnimationRanges();
                Editor.IsEnabled = false;
                Form = null;
                RefreshDiagnostics();
            }
        }

        this.RaisePropertyChanged(nameof(HasVisibleRows));
        this.RaisePropertyChanged(nameof(HasNoProfile));
        this.RaisePropertyChanged(nameof(EmptyGridMessage));
        UpdateStatus();
    }

    // Related files can have their own visible sort while _sortedRows preserves the main list.
    private bool _isSorted;
    public bool IsSorted
    {
        get => _isSorted;
        private set => this.RaiseAndSetIfChanged(ref _isSorted, value);
    }

    private void SetSortedRows(List<EntryRowViewModel>? rows)
    {
        _sortedRows = rows;
        IsSorted = rows != null;
    }

    /// <summary>Replaces the visible row order after a column sort.</summary>
    public void Resort(System.Collections.Generic.List<EntryRowViewModel> sortedRows)
    {
        if (IsShowingRelated) IsSorted = true;
        else SetSortedRows(sortedRows);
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

    private void RefreshFileRows(GameFile file, int editedBlock = -1, LoadErrorCheck.BlockIndex? index = null)
    {
        RefreshFileRowValues(file, editedBlock, index);
        LinkedFileDiagnostics.RefreshAfterEdit(_allRows, file);
        // Edited and dependent rows carry fresh stored issues now (AUD-01).
        RefreshProfileDiagnosticIssues();
    }

    /// <summary>As <see cref="RefreshFileRows"/>, but leaves the whole-profile list to a
    /// caller that refreshes several files.</summary>
    private void RefreshFileRowValues(GameFile file, int editedBlock = -1, LoadErrorCheck.BlockIndex? index = null)
    {
        _searchCancellation?.Cancel();
        var previous = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, file));
        if (previous == null) return;
        int oldLength = previous.Entry.ComparedLength;
        int newLength = file.ComparisonBytes.Length;
        var related = _allRows.Where(r => r.Entry.ComparedLength == oldLength ||
            r.Entry.ComparedLength == newLength).ToList();
        var affected = DuplicateResolver.CompareContents(related.Select(r => r.Entry));
        SetSortedRows(null);

        var resolveImage = _activeProfile?.Textures.CreateScanProbe();

        if (WeaponCatalog.IsSource(file) && _activeProfile is { } active)
        {
            var weapons = active.Weapons;
            foreach (var row in _allRows.Where(r => r.Extension == ".wpn"))
            {
                row.Entry.Weapons = weapons;
                if (row.Entry.File != file)
                    row.RefreshTemplateColumns(_templateService, ActiveEnums, Settings.ForFormat(row.Extension), resolveImage);
            }
            if (file.Extension == ".wpn") editedBlock = -1;
            Form?.UpdateWeaponNotes(weapons);
        }

        // Other files decide whether a weapon has an item.
        if (WeaponItems.IsSource(file))
        {
            foreach (var row in _allRows.Where(r => r.Extension == ".wpn"))
                row.RefreshTemplateColumns(_templateService, ActiveEnums, Settings.ForFormat(row.Extension), resolveImage);
        }

        if (file.IsMaterialFile && _activeProfile is { } profile)
            RefreshRendererNotes(profile, file, editedBlock, resolveImage);
        if (file.IsMaterialFile || EffectDependencies.IsSource(file)) RefreshDependentEffects(_activeProfile?.LastEffects, resolveImage);

        var template = _templateService.FindForFile(file.EntryPath, _activeProfile?.Kind);
        if (template != null) index ??= new(file.Document, template);
        // Refresh every row backed by this file, not only the visible ones:
        // rows hidden by a filter otherwise keep a stale IsModified=false
        // and the status counts disagree with HasUnsavedChanges.
        foreach (var row in _allRows)
        {
            var entry = row.Entry;
            if (entry.ComparedLength != oldLength && entry.ComparedLength != newLength &&
                !(entry.PathGroup != null && affected.Contains(entry.PathGroup)) &&
                !(entry.MaterialGroup != null && affected.Contains(entry.MaterialGroup)) &&
                !(entry.Rend2Group != null && affected.Contains(entry.Rend2Group))) continue;
            if (entry.File == file && template != null && index != null)
            {
                if (editedBlock >= 0 && entry.BlockIndex != editedBlock && row.TryReuseBlock(index))
                {
                    // The first edit changes the modified flag on siblings. Only copies
                    // with duplicate metadata also need their badges and tooltips refreshed.
                    if (!entry.HasDuplicates && row.DuplicateDisplay.Length == 0)
                        continue;
                }
                else
                {
                    row.Apply(row.Compute(file.Document, index, template, ActiveEnums, Settings.ForFormat(row.Extension), resolveImage,
                        columns: true, checks: true), file.Revision);
                }
            }
            row.Refresh();
        }
        RefreshDuplicateDetails();
        ScheduleSimilarityScan();
        RefreshReferences();
    }

    /// <summary>Checks the effects again that need an edited effect or material. Rows that still wait for the
    /// background checks keep waiting. Pass the snapshot from before the edit.</summary>
    private void RefreshDependentEffects(EffectDependencies? before, Func<string, AssetSource?>? resolveImage)
    {
        foreach (var row in DependentEffects(before))
            row.RefreshTemplateColumns(_templateService, ActiveEnums, Settings.ForFormat(row.Extension), resolveImage);
    }

    /// <summary>Leaves the same effects to the background checks.</summary>
    private void MarkDependentEffects(EffectDependencies? before)
    {
        foreach (var row in DependentEffects(before)) row.NeedsChecks = true;
    }

    private List<EntryRowViewModel> DependentEffects(EffectDependencies? before)
    {
        if (before == null || _activeProfile is not { } profile ||
            !_allRows.Exists(r => EffectDependencies.IsSource(r.Entry.File))) return [];
        var affected = profile.Effects(_templateService).AffectedSince(before);
        return _allRows.Where(r => !r.NeedsChecks && affected.Contains(r.Entry.File)).ToList();
    }

    /// <summary>The other renderer's definitions of the edited materials compare themselves with this file.</summary>
    private void RefreshRendererNotes(GameProfile profile, GameFile file, int editedBlock,
        Func<string, AssetSource?>? resolveImage)
    {
        var rows = _allRows.Where(r => r.Entry.File.IsMaterialFile).ToList();
        if (!rows.Exists(r => r.Extension == ".mtr")) return;
        // Form edits leave material names and the replacement file's coverage intact.
        // Only the edited definition and its other-renderer counterpart can differ.
        bool Edited(GameEntry entry) => entry.File == file && (editedBlock < 0 || entry.BlockIndex == editedBlock);
        var names = rows.Where(r => Edited(r.Entry) && r.Entry.BlockPath != null)
            .Select(r => ShaderResolver.Normalize(r.Entry.BlockPath!)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (row.Entry.File == file)
            {
                if (!Edited(row.Entry)) continue;
            }
            else if (row.Entry.BlockPath == null || !names.Contains(ShaderResolver.Normalize(row.Entry.BlockPath))) continue;
            string? before = row.ShadowState;
            row.Entry.RendererNotes = profile.Shaders.CompareRenderers(row.Entry);
            // The caller refreshes the rows of the edited file.
            if (row.Entry.File != file && row.ShadowState != before)
                row.RefreshTemplateColumns(_templateService, ActiveEnums, Settings.ForFormat(row.Extension), resolveImage);
        }
    }

    private string _filterText = string.Empty;
    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            this.RaiseAndSetIfChanged(ref _filterText, value);
            ChangeFilter();
        }
    }
}
