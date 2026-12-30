using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
            ApplyFilter();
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

    public void ShowAllDuplicates()
    {
        EndRelatedView();
        _filterText = string.Empty;
        _extensionFilter = "All";
        _selectedFileTypeTab = FileTypeTabs.FirstOrDefault();
        UpdateCategories();
        _rowFilter = RowFilter.Duplicates;
        this.RaisePropertyChanged(nameof(ShowSimilarityThreshold));
        this.RaisePropertyChanged(nameof(FilterText));
        this.RaisePropertyChanged(nameof(ExtensionFilter));
        this.RaisePropertyChanged(nameof(SelectedFileTypeTab));
        this.RaisePropertyChanged(nameof(SelectedRowFilter));
        this.RaisePropertyChanged(nameof(ChangedOnlyFilter));
        ApplyFilter();
    }

    private EntryRowViewModel? _relatedAnchor;
    private EntryRowViewModel? _returnSelection;
    private List<EntryRowViewModel>? _sortedRows;
    public bool IsShowingRelated => _relatedAnchor != null;
    public string RelatedTitle => _relatedAnchor == null ? string.Empty :
        _similarRows != null ? $"Similar to {_relatedAnchor.Entry.DisplayName}  ·  {Rows.Count - 1} matches" :
        $"Related to {_relatedAnchor.Entry.DisplayName}  ·  {Rows.Count} entries";

    public async Task ShowRelatedAsync(EntryRowViewModel row)
    {
        if (!row.HasDuplicates || !Rows.Contains(row)) return;
        ClearSearchMatches();
        if (!IsShowingRelated) _returnSelection = SelectedRow ?? row;
        _relatedAnchor = row;
        this.RaisePropertyChanged(nameof(IsShowingRelated));
        ApplyFilter();
        await TrySelectRowAsync(row);
        if (_relatedAnchor == row) ScrollToRowRequested?.Invoke(row);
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
        _returnSelection = null;
        this.RaisePropertyChanged(nameof(IsShowingRelated));
        this.RaisePropertyChanged(nameof(RelatedTitle));
    }

    private void RefreshFilteredMembership()
    {
        // A file fixed under Major issues stays listed and selected so it can be saved.
        if (!IsShowingRelated && SelectedCategory == AssetCategory.Any &&
            (_rowFilter == RowFilter.All || _rowFilter == RowFilter.Changed || _rowFilter == RowFilter.MajorIssues)) return;
        if (!Rows.SequenceEqual(FilteredRows())) ApplyFilter();
    }
}
