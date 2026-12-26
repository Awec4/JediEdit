using System.Collections.Specialized;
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
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class EntryGrid : UserControl
{
    /// <summary>Without a name, a screen reader reads a cell's control type instead.</summary>
    public static readonly FuncValueConverter<string?, string> CellName =
        new(text => string.IsNullOrEmpty(text) ? "empty" : text);

    private MainViewModel? _vm;
    private EntryRowViewModel? _firstVisible;

    public EntryGrid()
    {
        InitializeComponent();
        EntriesGrid.SelectionChanged += OnSelectionChanged;
        EntriesGrid.AddHandler(PointerPressedEvent, OnGridPointerPressed, RoutingStrategies.Tunnel);
        // Sorting is wired in XAML (Sorting="OnSorting"); subscribing here as well
        // ran the handler twice per click and inverted the direction toggle.
        DataContextChanged += (_, _) => HookViewModel();
    }

    public void FocusFilter()
    {
        FilterBox.Focus(NavigationMethod.Tab);
        FilterBox.SelectAll();
    }

    public void FocusList() => EntriesGrid.Focus(NavigationMethod.Tab);

    private void HookViewModel()
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.ScrollToRowRequested -= OnScrollToRowRequested;
            _vm.RowsReplacing -= OnRowsReplacing;
            _vm.RowsReplaced -= OnRowsReplaced;
            _vm.RowsChecked -= OnRowsChecked;
            _vm.Rows.CollectionChanged -= OnRowsChanged;
        }

        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.ScrollToRowRequested += OnScrollToRowRequested;
            _vm.RowsReplacing += OnRowsReplacing;
            _vm.RowsReplaced += OnRowsReplaced;
            _vm.RowsChecked += OnRowsChecked;
            _vm.Rows.CollectionChanged += OnRowsChanged;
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

    /// <summary>Keeps the selected row at the same height in the list when a
    /// rebuild replaces every row object.</summary>
    private void OnRowsReplacing()
    {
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
        if (!sortDropped && !(vm.IsSorted && sort.Header == "Issues")) return;
        OnRowsReplacing();
        SortBy(sort.Header, sort.Ascending);
        OnRowsReplaced();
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
        // The column set changes when the active profile or the selected
        // filetype tab changes (both surface through ActiveGridColumns). Row
        // text is not available yet when the view first hooks the view model,
        // so rebuild once rows arrive to size columns from their content.
        if (e.PropertyName == nameof(MainViewModel.ActiveGridColumns) ||
            e.PropertyName == nameof(MainViewModel.ShowTypeColumn) ||
            (e.PropertyName == nameof(MainViewModel.HasVisibleRows) && _vm?.Rows.Count > 0))
        {
            RebuildColumns();
            EntriesGrid.SetCurrentValue(DataGrid.SelectedItemProperty, _vm?.SelectedRow);
        }
    }

    private async void OnDuplicateClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: EntryRowViewModel row }) await ShowRelatedAsync(row);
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
        if (row == null || (!row.HasDuplicates && !row.IsModified)) return;
        var menu = new ContextMenu();
        if (fromKeyboard) menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        if (row.HasDuplicates)
        {
            var related = new MenuItem { Header = "Show related files" };
            related.Click += async (_, _) => await ShowRelatedAsync(row);
            menu.Items.Add(related);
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
        EntriesGrid.Columns.Clear();
        EntriesGrid.Columns.Add(new DataGridTemplateColumn
        {
            CellStyleClasses = { "name" },
            Header = "Name",
            CellTemplate = (IDataTemplate)Resources["NameCell"]!,
            SortMemberPath = nameof(EntryRowViewModel.DisplayName),
            Width = new DataGridLength(1.4, DataGridLengthUnitType.Star),
            MinWidth = 140
        });

        string? activeType = _vm?.SelectedFileTypeTab?.Id;
        foreach (var column in _vm?.ActiveGridColumns ?? [])
        {
            string header = ColumnHeader(column);

            // The infrastructure Name column already shows the entry name.
            if (string.Equals(header, "Name", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            double width = Math.Clamp(MeasureTextWidth(header) + 44, 68, 300);
            if (_vm != null)
            {
                foreach (var row in _vm.Rows)
                {
                    if (activeType != null && activeType != "all" &&
                        !string.Equals(row.FileTypeId, activeType, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    width = Math.Max(width, MeasureTextWidth(row.GridValues[column.Field]) + 38);
                }
            }

            width = Math.Ceiling(Math.Clamp(width, 68, 300));

            EntriesGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding($"GridValues[{column.Field}]"),
                Width = new DataGridLength(width),
                MinWidth = width,
                MaxWidth = width
            });
        }

        if (_vm?.ShowTypeColumn != false)
        {
            AddMeasuredColumn("Type", nameof(EntryRowViewModel.Extension), r => r.Extension, 52, 120);
        }

        AddMeasuredColumn("Origin", nameof(EntryRowViewModel.Origin), r => r.Origin, 80, 220);
        AddMeasuredColumn("Duplicates", nameof(EntryRowViewModel.DuplicateDisplay), r => r.DuplicateDisplay, 84, 260);
        AddMeasuredColumn("Issues", nameof(EntryRowViewModel.DiagnosticsBadge), r => r.DiagnosticsBadge, 60, 120);
    }

    private void AddMeasuredColumn(
        string header,
        string property,
        Func<EntryRowViewModel, string> selector,
        double min,
        double max)
    {
        double width = MeasureColumnWidth(header, selector, min, max);
        DataGridColumn column = property == nameof(EntryRowViewModel.DuplicateDisplay)
            ? new DataGridTemplateColumn { CellStyleClasses = { "duplicates" }, CellTemplate = (IDataTemplate)Resources["DuplicateBadge"]! }
            : new DataGridTextColumn { Binding = new Binding(property) };
        column.Header = header;
        // A template column has no binding to sort by and ignores header clicks without this.
        column.SortMemberPath = property;
        column.Width = new DataGridLength(width);
        column.MinWidth = width;
        column.MaxWidth = width;
        EntriesGrid.Columns.Add(column);
    }

    private static readonly TextBlock MeasureProbe = new() { FontSize = 14 };
    private static readonly Dictionary<string, double> TextWidthCache = new(StringComparer.Ordinal);

    private static double MeasureTextWidth(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (TextWidthCache.TryGetValue(text, out double cached))
        {
            return cached;
        }

        MeasureProbe.Text = text;
        MeasureProbe.Measure(Size.Infinity);
        double width = MeasureProbe.DesiredSize.Width;
        TextWidthCache[text] = width;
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
        double max)
    {
        double width = Math.Clamp(MeasureTextWidth(header) + 44, min, max);
        if (_vm != null)
        {
            foreach (var row in _vm.Rows)
            {
                width = Math.Max(width, Math.Clamp(MeasureTextWidth(selector(row)) + 38, min, max));
            }
        }

        return Math.Ceiling(width);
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

    private string? _lastSortedHeader;
    private bool _lastAscending = true;
    private (string Header, bool Ascending)? _mainSort;

    private void OnSorting(object? sender, DataGridColumnEventArgs e)
    {
        // Avalonia's DataGrid does not expose per-column sort direction here;
        // toggle direction when the same header is clicked twice.
        string header = e.Column.Header?.ToString() ?? string.Empty;
        if (SortBy(header, _lastSortedHeader != header || !_lastAscending))
        {
            // Note: DataGridColumn.SortDirection is not public in Avalonia 11.1, so
            // the header glyph is not settable here; the direction toggle still works.
            e.Handled = true;
        }
    }

    private bool SortBy(string header, bool ascending)
    {
        if (_vm is not { } vm)
        {
            return false;
        }

        // Template columns sort by their resolved field value; numeric formats
        // (number/count/computed) compare numerically, everything else as text. The
        // infrastructure Name column wins over a template field also called name.
        var templateColumn = string.Equals(header, "Name", StringComparison.OrdinalIgnoreCase)
            ? null
            : vm.ActiveGridColumns.FirstOrDefault(c => ColumnHeader(c) == header);
        string? property = header switch
        {
            "Name" => nameof(EntryRowViewModel.DisplayName),
            "Type" => nameof(EntryRowViewModel.Extension),
            "Origin" => nameof(EntryRowViewModel.Origin),
            "Duplicates" => nameof(EntryRowViewModel.DuplicateDisplay),
            "Issues" => nameof(EntryRowViewModel.IssueSortKey),
            _ => null
        };
        if (templateColumn == null && property == null)
        {
            return false;
        }

        _lastSortedHeader = header;
        _lastAscending = ascending;
        if (!vm.IsShowingRelated)
        {
            _mainSort = (header, ascending);
        }

        var comparer = templateColumn != null
            ? EntryRowSort.CreateForGridValue(templateColumn.Field, IsNumericFormat(templateColumn.Format), ascending)
            : EntryRowSort.Create(property!, ascending);
        vm.Resort(vm.Rows.OrderBy(r => r, comparer).ToList());
        return true;
    }

    private static string ColumnHeader(GridColumnTemplate column) =>
        string.IsNullOrEmpty(column.Header) ? column.Field : column.Header;

    /// <summary>Column headers cannot take focus, so this menu is the keyboard
    /// route to sorting.</summary>
    private void OnSortMenu(object? sender, RoutedEventArgs e)
    {
        var current = _vm?.IsSorted == true ? _mainSort : null;
        bool ascending = current?.Ascending ?? true;
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var column in EntriesGrid.Columns)
        {
            string header = column.Header?.ToString() ?? string.Empty;
            AddItem(header, "column", current?.Header == header, () => SortBy(header, ascending));
        }

        menu.Items.Add(new Separator());
        string target = current?.Header ?? "Name";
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

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset) UpdateSortLabel();
    }

    private void UpdateSortLabel()
    {
        string state = _vm?.IsSorted == true && _mainSort is { } sort
            ? $"{sort.Header}, {(sort.Ascending ? "ascending" : "descending")}"
            : "not sorted";
        AutomationProperties.SetName(SortButton, $"Sort by, {state}");
        ToolTip.SetTip(SortButton, state == "not sorted" ? "Not sorted" : $"Sorted by {state}");
    }

    private static bool IsNumericFormat(string format) =>
        format is "number" or "count" or "computed";
}
