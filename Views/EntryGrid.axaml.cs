using System.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReactiveUI;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed class EntryColumnHeader(string id, string title) : ReactiveObject
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public override string ToString() => Title;

    private bool? _ascending;
    public bool? Ascending
    {
        get => _ascending;
        set
        {
            if (_ascending == value) return;
            _ascending = value;
            this.RaisePropertyChanged(nameof(Arrow));
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }

    public string Arrow => Ascending switch { true => "↑", false => "↓", null => "" };
    public string AccessibleName => Ascending is bool up
        ? $"{Title}, {(up ? "ascending" : "descending")}" : Title;
}

public partial class EntryGrid : UserControl
{
    /// <summary>Without a name, a screen reader reads a cell's control type instead.</summary>
    public static readonly FuncValueConverter<string?, string> CellName =
        new(text => string.IsNullOrEmpty(text) ? "empty" : text);

    private MainViewModel? _vm;
    private EntryRowViewModel? _firstVisible;

    // Resized widths (EDIT-01) are stored by file type and stable column id.
    private readonly Dictionary<string, DataGridColumn> _columns = new(StringComparer.OrdinalIgnoreCase);
    private string _widthBucket = "all";
    private ColumnDrag? _columnDrag;

    private sealed record ColumnDrag(DataGridColumn Column, IPointer Pointer, double StartX, double StartWidth)
    {
        public double? Width { get; set; }
    }

    public EntryGrid()
    {
        InitializeComponent();
        Statistics.Click += async (_, _) =>
        {
            if (_vm != null && TopLevel.GetTopLevel(this) is Window owner)
                await new StatisticsDialog(_vm, EntriesGrid.SelectedItems.OfType<EntryRowViewModel>()
                    .Select(r => r.Entry).ToArray()).ShowDialog(owner);
        };
        EntriesGrid.SelectionChanged += OnSelectionChanged;
        EntriesGrid.AddHandler(PointerPressedEvent, OnGridPointerPressed, RoutingStrategies.Tunnel);
        // Sorting is wired in XAML (Sorting="OnSorting"); subscribing here as well
        // ran the handler twice per click and inverted the direction toggle.
        DataContextChanged += (_, _) => HookViewModel();
        // The grid clamps its own header drags to the locked column bounds, so
        // edge drags are taken over before the headers see them.
        EntriesGrid.AddHandler(PointerPressedEvent, OnHeaderPressed, RoutingStrategies.Tunnel);
        EntriesGrid.AddHandler(PointerMovedEvent, OnHeaderMoved, RoutingStrategies.Tunnel);
        EntriesGrid.AddHandler(PointerReleasedEvent, OnHeaderReleased, RoutingStrategies.Tunnel);
        DetachedFromVisualTree += (_, _) => FinishColumnDrag();
    }

    public void FocusFilter()
    {
        FilterBox.Focus(NavigationMethod.Tab);
        FilterBox.SelectAll();
    }

    public void FocusList() => EntriesGrid.Focus(NavigationMethod.Tab);

    private void HookViewModel()
    {
        FinishColumnDrag();
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.ScrollToRowRequested -= OnScrollToRowRequested;
            _vm.RowsReplacing -= OnRowsReplacing;
            _vm.RowsReplaced -= OnRowsReplaced;
            _vm.RowsChecked -= OnRowsChecked;
        }

        _installingRows = false;
        _rowsAboveSelection = null;
        _mainSort = _relatedSort = null;
        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.ScrollToRowRequested += OnScrollToRowRequested;
            _vm.RowsReplacing += OnRowsReplacing;
            _vm.RowsReplaced += OnRowsReplaced;
            _vm.RowsChecked += OnRowsChecked;
        }

        RebuildColumns();
    }

    private EntryRowViewModel? FirstVisibleRow() =>
        EntriesGrid.GetVisualDescendants().OfType<DataGridRow>()
            .Where(r => r.IsVisible && r.Bounds.Bottom > 0)
            .OrderBy(r => r.Bounds.Y).FirstOrDefault()?.DataContext as EntryRowViewModel;

    private void ScrollToTop(EntryRowViewModel row)
    {
        // Approach from below so the row lands at the top of the viewport.
        EntriesGrid.ScrollIntoView(_vm!.Rows[^1], null);
        EntriesGrid.ScrollIntoView(row, null);
    }

    private bool _installingRows;

    /// <summary>Keeps the selected row at the same height when a rebuild replaces every row.</summary>
    private void OnRowsReplacing()
    {
        _installingRows = true;
        _rowsAboveSelection = null;
        if (_vm?.SelectedRow is not { } selected || FirstVisibleRow() is not { } first) return;
        int selectedIndex = _vm.Rows.IndexOf(selected);
        int firstIndex = _vm.Rows.IndexOf(first);
        if (selectedIndex < 0 || firstIndex < 0) return;
        _rowsAboveSelection = selectedIndex - firstIndex;
    }

    private int? _rowsAboveSelection;

    private void OnRowsReplaced()
    {
        _installingRows = false;
        if (_rowsAboveSelection is not { } above || _vm?.SelectedRow is not { } selected) return;
        int index = _vm.Rows.IndexOf(selected);
        if (index < 0) return;
        // Resolved now: a click may select another row before the scroll runs.
        var top = _vm.Rows[Math.Clamp(index - above, 0, _vm.Rows.Count - 1)];
        Dispatcher.UIThread.Post(() =>
        {
            if (_vm?.Rows.Contains(top) == true) ScrollToTop(top);
        }, DispatcherPriority.Background);
    }

    /// <summary>Restores a sort that the finished checks dropped, or that ran on
    /// issues which were not known yet.</summary>
    private void OnRowsChecked(bool sortDropped)
    {
        if (_vm is not { IsShowingRelated: false } vm || _mainSort is not { } sort) return;
        if (!sortDropped && !(vm.IsSorted && sort.Id == "issues")) return;
        try
        {
            OnRowsReplacing();
            SortBy(sort.Id, sort.Ascending);
        }
        finally
        {
            OnRowsReplaced();
        }
    }

    /// <summary>Runs before the click moves focus out of the raw editor. Applying
    /// the edit then would replace the rows under the click and lose it.</summary>
    private async void OnGridPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm is not { } vm || !e.GetCurrentPoint(EntriesGrid).Properties.IsLeftButtonPressed) return;
        var source = e.Source as Control;
        var gridRow = source as DataGridRow ?? source?.FindAncestorOfType<DataGridRow>();
        if (gridRow?.DataContext is not EntryRowViewModel clicked) return;
        var row = vm.ApplyEditorTextBeforeClick(clicked);
        if (row == null || row == clicked) return;
        e.Handled = true;
        EntriesGrid.Focus();
        await vm.TrySelectRowAsync(row);
    }

    private void OnScrollToRowRequested(EntryRowViewModel row)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_vm?.Rows.Contains(row) == true)
            {
                EntriesGrid.ScrollIntoView(row, null);
            }
        }, DispatcherPriority.Background);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsShowingRelated) && _vm?.IsShowingRelated == false)
        {
            var first = _firstVisible;
            _firstVisible = null;
            Dispatcher.UIThread.Post(() =>
            {
                if (_vm == null || _vm.IsShowingRelated || first == null || !_vm.Rows.Contains(first)) return;
                ScrollToTop(first);
            }, DispatcherPriority.Background);
        }
        if (e.PropertyName == nameof(MainViewModel.IsSorted)) UpdateSortLabel();
        // The column set changes when the active profile or the selected
        // filetype tab changes (both surface through ActiveGridColumns). Row
        // text is not available yet when the view first hooks the view model,
        // so rebuild once rows arrive to size columns from their content.
        // Tab notifications arrive before Rows has switched profiles.
        if (_installingRows && e.PropertyName != nameof(MainViewModel.HasVisibleRows)) return;
        if (e.PropertyName == nameof(MainViewModel.ActiveGridColumns) ||
            e.PropertyName == nameof(MainViewModel.ShowTypeColumn) ||
            (e.PropertyName == nameof(MainViewModel.HasVisibleRows) && (_installingRows || _vm?.Rows.Count > 0)))
        {
            RebuildColumns();
            EntriesGrid.SetCurrentValue(DataGrid.SelectedItemProperty, _vm?.SelectedRow);
        }
    }

    private async void OnDuplicateClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: EntryRowViewModel row }) return;
        if (row.SearchMatch != null && _vm is { SimilarAnchor: { } anchor } vm &&
            TopLevel.GetTopLevel(this) is Window owner)
            await new ComparisonDialog(vm, anchor.Entry, row.Entry).ShowDialog(owner);
        else await ShowRelatedAsync(row);
    }

    private void OnGridContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var source = e.Source as Control;
        var gridRow = source as DataGridRow ?? source?.FindAncestorOfType<DataGridRow>();
        var row = gridRow?.DataContext as EntryRowViewModel;
        bool fromKeyboard = !e.TryGetPosition(EntriesGrid, out _);
        if (row == null && fromKeyboard)
        {
            row = _vm?.SelectedRow;
            gridRow = EntriesGrid.GetVisualDescendants().OfType<DataGridRow>()
                .FirstOrDefault(r => r.IsVisible && r.DataContext == row);
        }
        if (row == null) return;
        var menu = new ContextMenu();
        if (fromKeyboard) menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        if (row.Extension == ".siege" && !row.Entry.File.IsUnavailable && _vm is { } maps)
        {
            var used = new MenuItem { Header = "Show files used by this map" };
            used.Click += async (_, _) =>
            {
                if (!maps.IsShowingRelated) _firstVisible = FirstVisibleRow();
                await maps.ShowMapFilesAsync(row);
            };
            menu.Items.Add(used);
        }
        if (row.HasDuplicates)
        {
            var related = new MenuItem { Header = "Show related files" };
            related.Click += async (_, _) => await ShowRelatedAsync(row);
            menu.Items.Add(related);
        }
        if (!row.Entry.File.IsUnavailable && row.Entry.File.IsTextContent && _vm is { } model)
        {
            var similar = new MenuItem { Header = "Show similar entries" };
            similar.Click += async (_, _) =>
            {
                if (!model.IsShowingRelated) _firstVisible = FirstVisibleRow();
                await model.ShowSimilarAsync(row);
            };
            menu.Items.Add(similar);
        }
        if (row.IsModified && _vm is { } vm && TopLevel.GetTopLevel(this) is Window owner)
        {
            var compare = new MenuItem { Header = "Compare changes" };
            compare.Click += async (_, _) =>
            {
                if (vm.SelectedRow == row) vm.CommitPendingEditorEdits();
                await new ComparisonDialog(vm, row.Entry.File).ShowDialog(owner);
            };
            menu.Items.Add(compare);
        }
        if (menu.Items.Count == 0) return;
        menu.Open(gridRow ?? (Control)EntriesGrid);
        e.Handled = true;
    }

    private async System.Threading.Tasks.Task ShowRelatedAsync(EntryRowViewModel row)
    {
        if (_vm == null) return;
        if (!_vm.IsShowingRelated)
        {
            _firstVisible = FirstVisibleRow();
        }
        await _vm.ShowRelatedAsync(row);
    }

    private async void OnClearRelated(object? sender, RoutedEventArgs e)
    {
        if (_vm != null) await _vm.ClearRelatedAsync();
    }

    /// <summary>
    /// Rebuilds the grid columns (M7): fixed infrastructure columns plus the
    /// selected filetype's template columns (bound through the row's
    /// GridValues value bag), replacing the hard-coded mbch-only columns.
    /// </summary>
    private void RebuildColumns()
    {
        FinishColumnDrag();
        if (_widthProfile != _vm?.GridProfile)
        {
            _widthProfile = _vm?.GridProfile;
            _textWidths.Clear();
            _measureProbe.Text = null;
        }
        _columns.Clear();
        _widthBucket = _vm?.SelectedFileTypeTab?.Id ?? "all";
        EntriesGrid.Columns.Clear();
        var nameColumn = new DataGridTemplateColumn
        {
            CellStyleClasses = { "name" },
            CellTemplate = (IDataTemplate)Resources["NameCell"]!,
            SortMemberPath = nameof(EntryRowViewModel.DisplayName),
            Width = new DataGridLength(1.4, DataGridLengthUnitType.Star),
            // Leave room for the "(winner)" and "(shadowed)" suffixes, which tell copies apart.
            MinWidth = MeasureColumnWidth("Name", row => row.DisplayName, 140, 220, _widthBucket),
            // The grid throws when a shown column's maximum changes from infinity.
            MaxWidth = MainViewModel.MaxColumnWidth
        };
        // A resized Name column is stored as pixels; until then it stays a
        // star column that fills the leftover space.
        if (_vm?.GridColumnWidth(_widthBucket, "name") is { } nameWidth)
        {
            ApplyPixelWidth(nameColumn, nameWidth);
        }

        AddColumn(nameColumn, "name", "Name");

        string? activeType = _vm?.SelectedFileTypeTab?.Id;
        foreach (var column in _vm?.ActiveGridColumns ?? [])
        {
            string header = ColumnHeader(column);

            // The infrastructure Name column already shows the entry name.
            if (string.Equals(header, "Name", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string columnId = $"field:{column.Field}";
            double width = _vm?.GridColumnWidth(_widthBucket, columnId) ??
                MeasureColumnWidth(header, row => row.GridValues[column.Field], 68, 300, activeType);
            var gridColumn = new DataGridTextColumn
            {
                Binding = new Binding($"GridValues[{column.Field}]")
            };
            ApplyPixelWidth(gridColumn, width);
            AddColumn(gridColumn, columnId, header);
        }

        if (_vm?.ShowTypeColumn != false)
        {
            AddMeasuredColumn("type", "Type", nameof(EntryRowViewModel.Extension), r => r.Extension, 52, 120);
        }

        AddMeasuredColumn("origin", "Origin", nameof(EntryRowViewModel.Origin), r => r.Origin, 80, 220);
        AddMeasuredColumn("duplicates", "Duplicates", nameof(EntryRowViewModel.DuplicateDisplay), r => r.DuplicateDisplay, 140, 320);
        AddMeasuredColumn("issues", "Issues", nameof(EntryRowViewModel.DiagnosticsBadge), r => r.DiagnosticsBadge, 60, 120);
        _layout = (_vm?.ActiveProfileSettings?.ColumnLayouts.GetValueOrDefault(_widthBucket) ?? new())
            .Resolve(_columns.Keys);
        foreach (var header in OrderedHeaders())
        {
            if (!_layout.Hidden.Contains(header.Id)) EntriesGrid.Columns.Add(_columns[header.Id]);
        }
        UpdateSortLabel();
    }

    private void AddMeasuredColumn(
        string columnId,
        string header,
        string property,
        Func<EntryRowViewModel, string> selector,
        double min,
        double max)
    {
        double width = _vm?.GridColumnWidth(_widthBucket, columnId) ?? MeasureColumnWidth(header, selector, min, max);
        DataGridColumn column = property == nameof(EntryRowViewModel.DuplicateDisplay)
            ? new DataGridTemplateColumn { CellStyleClasses = { "duplicates" }, CellTemplate = (IDataTemplate)Resources["DuplicateBadge"]! }
            : new DataGridTextColumn { Binding = new Binding(property) };
        // A template column has no binding to sort by and ignores header clicks without this.
        column.SortMemberPath = property;
        ApplyPixelWidth(column, width);
        AddColumn(column, columnId, header);
    }

    private void AddColumn(DataGridColumn column, string columnId, string title)
    {
        column.Header = new EntryColumnHeader(columnId, title);
        column.HeaderTemplate = (IDataTemplate)Resources["ColumnTitle"]!;
        _columns.TryAdd(columnId, column);
    }

    /// <summary>Sets a pixel width and locks both bounds to it (see
    /// MeasureColumnWidth).</summary>
    private static void ApplyPixelWidth(DataGridColumn column, double width)
    {
        // MinWidth must never exceed MaxWidth, so widen MaxWidth first
        // when growing and lower MinWidth first when shrinking.
        if (width >= column.MaxWidth)
        {
            column.MaxWidth = width;
            column.MinWidth = width;
        }
        else
        {
            column.MinWidth = width;
            column.MaxWidth = width;
        }

        column.Width = new DataGridLength(width);
    }

    /// <summary>Distance from a header edge that starts a resize, as in DataGrid.</summary>
    private const double ResizeEdge = 5;

    private void OnHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        var header = (e.Source as Visual)?.FindAncestorOfType<DataGridColumnHeader>(includeSelf: true);
        if (header == null || !e.GetCurrentPoint(header).Properties.IsLeftButtonPressed ||
            ColumnToResize(header, e.GetPosition(header).X) is not { } column)
        {
            return;
        }

        FinishColumnDrag();
        _columnDrag = new ColumnDrag(column, e.Pointer, e.GetPosition(EntriesGrid).X, column.ActualWidth);
        // Capturing the header keeps its resize cursor during the drag.
        e.Pointer.Capture(header);
        header.PointerCaptureLost += OnHeaderCaptureLost;
        e.Handled = true;
    }

    private void OnHeaderCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (sender is DataGridColumnHeader header) header.PointerCaptureLost -= OnHeaderCaptureLost;
        if (_columnDrag?.Pointer == e.Pointer) FinishColumnDrag();
    }

    /// <summary>The column whose edge is at <paramref name="x"/> in a header:
    /// its own at the right edge, the one before it at the left edge.</summary>
    private DataGridColumn? ColumnToResize(DataGridColumnHeader header, double x)
    {
        // Headers do not expose their column. Both lists are in display order;
        // the filler after the last column has no content.
        var headers = EntriesGrid.GetVisualDescendants().OfType<DataGridColumnHeader>()
            .Where(h => h.IsVisible && h.Content != null).OrderBy(h => h.Bounds.X).ToList();
        var columns = EntriesGrid.Columns.Where(c => c.IsVisible).OrderBy(c => c.DisplayIndex).ToList();
        if (headers.Count != columns.Count) return null;

        int index = headers.IndexOf(header);
        if (index < 0) return null;
        if (x >= header.Bounds.Width - ResizeEdge) return columns[index];
        return x <= ResizeEdge && index > 0 ? columns[index - 1] : null;
    }

    private void OnHeaderMoved(object? sender, PointerEventArgs e)
    {
        if (_columnDrag is not { } drag || drag.Pointer != e.Pointer) return;
        double delta = e.GetPosition(EntriesGrid).X - drag.StartX;
        // A click on the edge must not turn a star column into a fixed one.
        if (delta != 0 || drag.Width != null)
        {
            drag.Width = Math.Clamp(Math.Round(drag.StartWidth + delta),
                MainViewModel.MinColumnWidth, MainViewModel.MaxColumnWidth);
            ApplyPixelWidth(drag.Column, drag.Width.Value);
        }

        e.Handled = true;
    }

    private void OnHeaderReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_columnDrag is not { } drag || drag.Pointer != e.Pointer) return;
        FinishColumnDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>Ends a header drag and stores its width under the file type the
    /// columns were built for.</summary>
    private void FinishColumnDrag()
    {
        var drag = _columnDrag;
        _columnDrag = null;
        if (drag?.Width is { } width && drag.Column.Header is EntryColumnHeader header)
        {
            _vm?.SetGridColumnWidths([(_widthBucket, header.Id, width)]);
        }
    }

    private Models.Game.GameProfile? _widthProfile;
    internal IReadOnlyDictionary<string, double> MeasuredWidths => _textWidths;
    private readonly TextBlock _measureProbe = new() { FontSize = 13 };
    private readonly Dictionary<string, double> _textWidths = new(StringComparer.Ordinal);

    private double MeasureTextWidth(string? text, double limit)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        // Count only visible ASCII on one line. Combining marks, whitespace and
        // line breaks make a length-only shortcut unsafe.
        if (text.Length >= limit)
        {
            int visible = 0;
            foreach (char c in text)
            {
                if (c is < '!' or > '~') break;
                if (++visible >= limit) return limit;
            }
        }

        if (_textWidths.TryGetValue(text, out double cached))
        {
            return cached;
        }

        _measureProbe.Text = text;
        _measureProbe.Measure(Size.Infinity);
        double width = _measureProbe.DesiredSize.Width;
        _textWidths[text] = width;
        return width;
    }

    /// <summary>
    /// Avalonia's DataGrid shrinks pixel columns into the viewport down to
    /// MinWidth, so measure the actual text (with room for cell padding) and
    /// lock both Width and MinWidth to that value. The grid then scrolls
    /// horizontally instead of clipping values.
    /// </summary>
    private double MeasureColumnWidth(
        string header,
        Func<EntryRowViewModel, string> selector,
        double min,
        double max, string? activeType = null)
    {
        double width = Math.Clamp(MeasureTextWidth(header, max - 60) + 60, min, max);
        if (_vm != null)
        {
            foreach (var row in _vm.Rows)
            {
                if (width >= max) break;
                if (activeType != null && activeType != "all" &&
                    !string.Equals(row.FileTypeId, activeType, StringComparison.OrdinalIgnoreCase)) continue;
                width = Math.Max(width, MeasureTextWidth(selector(row), max - 38) + 38);
            }
        }

        return Math.Ceiling(Math.Min(width, max));
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        if (EntriesGrid.SelectedItem is not EntryRowViewModel row)
        {
            return;
        }

        bool accepted = await vm.TrySelectRowAsync(row);
        if (!accepted)
        {
            // Revert the grid to the previously selected row.
            EntriesGrid.SelectedItem = vm.SelectedRow;
        }
    }

    private (string Id, bool Ascending)? _mainSort;
    private (string Id, bool Ascending)? _relatedSort;
    private (string Id, bool Ascending)? CurrentSort =>
        _vm?.IsSorted != true ? null : _vm.IsShowingRelated ? _relatedSort : _mainSort;

    private void OnSorting(object? sender, DataGridColumnEventArgs e)
    {
        if (e.Column.Header is not EntryColumnHeader header) return;
        string id = header.Id;
        var current = CurrentSort;
        e.Handled = SortBy(id, current?.Id != id || current?.Ascending == false);
    }

    private bool SortBy(string id, bool ascending)
    {
        if (_vm is not { } vm) return false;

        var templateColumn = vm.ActiveGridColumns.FirstOrDefault(c => $"field:{c.Field}" == id);
        string? property = id switch
        {
            "name" => nameof(EntryRowViewModel.DisplayName),
            "type" => nameof(EntryRowViewModel.Extension),
            "origin" => nameof(EntryRowViewModel.Origin),
            "duplicates" => nameof(EntryRowViewModel.DuplicateDisplay),
            "issues" => nameof(EntryRowViewModel.IssueSortKey),
            _ => null
        };
        if (templateColumn == null && property == null)
        {
            return false;
        }

        if (vm.IsShowingRelated) _relatedSort = (id, ascending);
        else _mainSort = (id, ascending);

        var comparer = templateColumn != null
            ? EntryRowSort.CreateForGridValue(templateColumn.Field, IsNumericFormat(templateColumn.Format), ascending)
            : EntryRowSort.Create(property!, ascending);
        vm.Resort(vm.Rows.OrderBy(r => r, comparer).ToList());
        UpdateSortLabel();
        return true;
    }

    private static string ColumnHeader(GridColumnTemplate column) =>
        string.IsNullOrEmpty(column.Header) ? column.Field : column.Header;

    /// <summary>Column headers cannot take focus, so this menu is the keyboard
    /// route to sorting.</summary>
    private void OnSortMenu(object? sender, RoutedEventArgs e)
    {
        var current = CurrentSort;
        bool ascending = current?.Ascending ?? true;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var header in OrderedHeaders())
        {
            string title = _layout.Hidden.Contains(header.Id) ? $"{header.Title} (hidden)" : header.Title;
            AddItem(title, "column", current?.Id == header.Id, () => SortBy(header.Id, ascending));
        }

        menu.Items.Add(new Separator());
        string target = current?.Id ?? "name";
        AddItem("Ascending", "direction", ascending, () => SortBy(target, true));
        AddItem("Descending", "direction", !ascending, () => SortBy(target, false));
        menu.ShowAt(SortButton);

        void AddItem(string text, string group, bool isChecked, Action sort)
        {
            // A TextBlock keeps underscores in headers from becoming access keys.
            var item = new MenuItem
            {
                Header = new TextBlock { Text = text },
                ToggleType = MenuItemToggleType.Radio,
                GroupName = group,
                IsChecked = isChecked
            };
            AutomationProperties.SetName(item, text);
            item.Click += (_, _) => sort();
            menu.Items.Add(item);
        }
    }

    private void UpdateSortLabel()
    {
        var current = CurrentSort;
        string state = "not sorted";
        foreach (var header in OrderedHeaders())
        {
            header.Ascending = current?.Id == header.Id ? current?.Ascending : null;
            if (header.Ascending != null)
                state = header.AccessibleName + (_layout.Hidden.Contains(header.Id) ? ", hidden" : "");
        }
        AutomationProperties.SetName(SortButton, $"Sort by, {state}");
        ToolTip.SetTip(SortButton, state == "not sorted" ? "Not sorted" : $"Sorted by {state}");
    }

    private static bool IsNumericFormat(string format) =>
        format is "number" or "count" or "computed";
}
