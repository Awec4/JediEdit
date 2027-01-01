using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed record RowFilter(string Label, Func<EntryRowViewModel, bool> Matches)
{
    public static readonly RowFilter All = new("All files", _ => true);
    public static readonly RowFilter Changed = new("Changed only", r => r.IsModified);
    public static readonly RowFilter Information = new("Information", r => r.HasInformation);
    public static readonly RowFilter MajorIssues = new("Major issues", r => r.HasMajorIssue);
    public static readonly RowFilter Duplicates = new("All duplicates", r => r.HasDuplicates);
    public static readonly RowFilter Equivalent = new("Equivalent contents", r => r.Similarities.Any(m => m.Equivalent));
    public static readonly RowFilter Near = new("Near duplicates", r => r.Similarities.Any(m => !m.Equivalent));
    public static readonly RowFilter Identical = new("Identical contents", r => r.Entry.IdenticalFileCount > 1);
    public static readonly RowFilter Overrides = new("Overrides", r => r.Entry.DuplicateCount > 1);
    public static readonly RowFilter Conflicts = new("Conflicting overrides", r => r.HasConflict);
    public static readonly RowFilter Winners = new("Winners only", r => r.IsWinner);
    public static readonly RowFilter Shadowed = new("Shadowed only", r => r.IsShadowed);
    public static readonly RowFilter Unique = new("Unique files", r => !r.HasDuplicates);

    public override string ToString() => Label;
}

public sealed partial class MainViewModel
{
    public IReadOnlyList<RowFilter> RowFilters { get; } =
    [
        RowFilter.All, RowFilter.Changed, RowFilter.MajorIssues, RowFilter.Information, RowFilter.Duplicates, RowFilter.Identical,
        RowFilter.Equivalent, RowFilter.Near, RowFilter.Overrides, RowFilter.Conflicts, RowFilter.Winners, RowFilter.Shadowed, RowFilter.Unique
    ];

    private RowFilter _rowFilter = RowFilter.All;
    public RowFilter SelectedRowFilter
    {
        get => _rowFilter;
        set
        {
            if (value == null || value == _rowFilter) return;
            EndRelatedView();
            this.RaiseAndSetIfChanged(ref _rowFilter, value);
            this.RaisePropertyChanged(nameof(ShowSimilarityThreshold));
            this.RaisePropertyChanged(nameof(ChangedOnlyFilter));
            ChangeFilter();
        }
    }

    public bool ChangedOnlyFilter
    {
        get => _rowFilter == RowFilter.Changed;
        set => SelectedRowFilter = value ? RowFilter.Changed : RowFilter.All;
    }

    private int _duplicateRowCount;
    public int DuplicateRowCount
    {
        get => _duplicateRowCount;
        private set => this.RaiseAndSetIfChanged(ref _duplicateRowCount, value);
    }

    public IReadOnlyList<GridValueFilter> MoreFilters { get; }
    private GridValueFilter ClassFilter => MoreFilters[0];
    private GridValueFilter ModelFilter => MoreFilters[1];
    private GridValueFilter OriginFilter => MoreFilters[2];
    private GridValueFilter MapFilter => MoreFilters[3];

    private readonly Dictionary<GameFile, string> _origins = new();
    private readonly Dictionary<string, GameFile> _maps = new(StringComparer.OrdinalIgnoreCase);
    // Rechecking issues and duplicates must not evict a row whose class or model just changed.
    private HashSet<EntryRowViewModel>? _valueMatches;

    private void LoadFilterValues()
    {
        _origins.Clear();
        _maps.Clear();
        foreach (var group in _allRows.Select(r => r.Entry.File).Distinct()
                     .GroupBy(f => f.OriginDescription, StringComparer.OrdinalIgnoreCase))
        {
            bool ambiguous = group.Select(f => f.SourcePk3Path ?? f.LoosePath).Distinct(ProfileSettings.PathComparer).Skip(1).Any();
            foreach (var file in group)
                _origins[file] = ambiguous ? file.SourcePk3Path ?? file.LoosePath ?? group.Key : group.Key;
        }
        foreach (var group in _allRows.Where(r => r.Extension == ".siege" && !r.IsShadowed)
                     .GroupBy(r => EntryPaths.Stem(r.Entry.File.EntryPath), StringComparer.OrdinalIgnoreCase))
            foreach (var row in group)
                _maps[group.Count() == 1 ? group.Key : row.Entry.File.EntryPath] = row.Entry.File;

        foreach (var filter in MoreFilters) filter.Reload();
    }

    private MapFiles MapDependencies(GameFile map) => _activeProfile!.MapLinks.FilesForMap(map,
        _allRows.Where(r => r.ClassAliases != null).Select(r => (r.Entry.File, r.ClassAliases!)));

    private void ChangeFilter()
    {
        CheckThemeMembers();
        MapFiles? files = null;
        if (MapFilter.Selected is { } map && _activeProfile != null)
            files = MapDependencies(_maps[map]);

        bool Matches(EntryRowViewModel row)
        {
            var file = row.Entry.File;
            return ClassFilter.Matches(row.ClassLabel) && ModelFilter.Matches(row.Model) &&
                OriginFilter.Matches(_origins[file]) &&
                (files == null || file == files.Map || files.Teams.Contains(file) || files.Classes.Contains(file));
        }

        _valueMatches = MoreFilters.Any(f => f.Selected != null) ? _allRows.Where(Matches).ToHashSet() : null;
        ApplyFilter();
    }

    public IEnumerable<ActiveFilter> ActiveFilters
    {
        get
        {
            if (_selectedFileTypeTab is { Id: not "all" } tab)
                yield return new(tab.Label, () => SelectedFileTypeTab = FileTypeTabs.First());
            if (!string.IsNullOrEmpty(_extensionFilter) && _extensionFilter != "All")
                yield return new(_extensionFilter, () => ExtensionFilter = "All");
            if (_filterText.Length > 0) yield return new($"Name: {_filterText}", () => FilterText = "");
            if (_activeTheme != null) yield return new(_activeTheme.ToString(), ClearEntryTheme);
            if (_rowFilter != RowFilter.All) yield return new(_rowFilter.Label, () => SelectedRowFilter = RowFilter.All);
            if (_selectedCategory != AssetCategory.Any) yield return new(_selectedCategory.Label, () => SelectedCategory = AssetCategory.Any);
            foreach (var filter in MoreFilters)
                if (filter.Selected != null) yield return new($"{filter.Label}: {filter.Selected}", filter.Remove);
        }
    }

    public bool HasActiveFilters => ActiveFilters.Any();

    public void ClearFilters() => ResetFilters(RowFilter.All);
    public void ShowAllDuplicates() => ResetFilters(RowFilter.Duplicates);

    private void ResetFilters(RowFilter filter, FileTypeTab? tab = null)
    {
        _activeTheme = null;
        ThemeMessage = "";
        foreach (var value in MoreFilters) value.Reset();
        EndRelatedView();
        _filterText = string.Empty;
        _extensionFilter = "All";
        _selectedFileTypeTab = tab ?? FileTypeTabs.FirstOrDefault();
        _selectedCategory = AssetCategory.Any;
        this.RaisePropertyChanged(nameof(SelectedCategory));
        this.RaisePropertyChanged(nameof(ActiveGridColumns));
        this.RaisePropertyChanged(nameof(ShowTypeColumn));
        UpdateCategories();
        _rowFilter = filter;
        this.RaisePropertyChanged(nameof(ShowSimilarityThreshold));
        this.RaisePropertyChanged(nameof(FilterText));
        this.RaisePropertyChanged(nameof(ExtensionFilter));
        this.RaisePropertyChanged(nameof(SelectedFileTypeTab));
        this.RaisePropertyChanged(nameof(SelectedRowFilter));
        this.RaisePropertyChanged(nameof(ChangedOnlyFilter));
        ChangeFilter();
    }

    private EntryRowViewModel? _relatedAnchor;
    private bool _showMap;
    private string _mapTitle = "";
    private EntryRowViewModel? _returnSelection;
    private List<EntryRowViewModel>? _sortedRows;
    public bool IsShowingRelated => _relatedAnchor != null;
    public string RelatedTitle => _relatedAnchor == null ? string.Empty :
        _showMap ? _mapTitle :
        _similarRows != null ? $"Similar to {_relatedAnchor.Entry.DisplayName}  ·  {Rows.Count - 1} matches" :
        $"Related to {_relatedAnchor.Entry.DisplayName}  ·  {Rows.Count} entries";

    private IEnumerable<EntryRowViewModel> FilesUsedByMap(GameFile map)
    {
        var files = MapDependencies(map);
        _mapTitle = $"Map {files.Map.EntryPath} · Teams ({files.Teams.Count}) · Classes ({files.Classes.Count})";
        if (files.MissingTeams.Count > 0) _mapTitle += $" · Missing teams: {string.Join(", ", files.MissingTeams)}";
        if (files.MissingClasses.Count > 0) _mapTitle += $" · Missing classes: {string.Join(", ", files.MissingClasses)}";
        return _allRows.Where(r => r.Entry.File == files.Map)
            .Concat(_allRows.Where(r => files.Teams.Contains(r.Entry.File)))
            .Concat(_allRows.Where(r => files.Classes.Contains(r.Entry.File)));
    }

    public Task ShowMapFilesAsync(EntryRowViewModel row) => ShowRelatedAsync(row, true);
    public Task ShowRelatedAsync(EntryRowViewModel row) => ShowRelatedAsync(row, false);

    private async Task ShowRelatedAsync(EntryRowViewModel row, bool map)
    {
        if (!Rows.Contains(row) || (map ? row.Extension != ".siege" || row.Entry.File.IsUnavailable ||
            _activeProfile == null : !row.HasDuplicates)) return;
        if (map) CommitPendingEditorEdits();
        ClearSearchMatches();
        if (!IsShowingRelated) _returnSelection = SelectedRow ?? row;
        _relatedAnchor = row;
        _showMap = map;
        this.RaisePropertyChanged(nameof(IsShowingRelated));
        ApplyFilter();
        var target = map ? Rows.First() : row;
        await TrySelectRowAsync(target);
        if (_relatedAnchor == row) ScrollToRowRequested?.Invoke(target);
    }

    public async Task ClearRelatedAsync()
    {
        if (!IsShowingRelated) return;
        var selection = _returnSelection;
        EndRelatedView();
        if (_sortedRows != null)
        {
            Resort(_sortedRows);
            this.RaisePropertyChanged(nameof(HasVisibleRows));
        }
        else ApplyFilter();
        if (selection != null && Rows.Contains(selection)) await TrySelectRowAsync(selection);
    }

    private void EndRelatedView()
    {
        ClearSearchMatches();
        if (!IsShowingRelated) return;
        _relatedAnchor = null;
        _showMap = false;
        _returnSelection = null;
        this.RaisePropertyChanged(nameof(IsShowingRelated));
        this.RaisePropertyChanged(nameof(RelatedTitle));
    }

    private void RefreshFilteredMembership()
    {
        CheckThemeMembers();
        // A file fixed under Major issues stays listed and selected so it can be saved.
        if (_activeTheme == null && !IsShowingRelated && SelectedCategory == AssetCategory.Any &&
            (_rowFilter == RowFilter.All || _rowFilter == RowFilter.Changed || _rowFilter == RowFilter.MajorIssues)) return;
        if (!Rows.SequenceEqual(FilteredRows())) ApplyFilter();
    }
}
