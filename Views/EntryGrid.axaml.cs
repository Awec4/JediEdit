using System.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class EntryGrid : UserControl
{
    private MainViewModel? _vm;

    public EntryGrid()
    {
        InitializeComponent();
        EntriesGrid.SelectionChanged += OnSelectionChanged;
        // Sorting is wired in XAML (Sorting="OnSorting"); subscribing here as well
        // ran the handler twice per click and inverted the direction toggle.
        DataContextChanged += (_, _) => HookViewModel();
    }

    private void HookViewModel()
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.ScrollToRowRequested -= OnScrollToRowRequested;
        }

        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.ScrollToRowRequested += OnScrollToRowRequested;
        }

        RebuildColumns();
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
        // The column set changes when the active profile or the selected
        // filetype tab changes (both surface through ActiveGridColumns). Row
        // text is not available yet when the view first hooks the view model,
        // so rebuild once rows arrive to size columns from their content.
        if (e.PropertyName == nameof(MainViewModel.ActiveGridColumns) ||
            e.PropertyName == nameof(MainViewModel.ShowTypeColumn) ||
            (e.PropertyName == nameof(MainViewModel.HasVisibleRows) && _vm?.Rows.Count > 0))
        {
            RebuildColumns();
        }
    }

    /// <summary>
    /// Rebuilds the grid columns (M7): fixed infrastructure columns plus the
    /// selected filetype's template columns (bound through the row's
    /// GridValues value bag), replacing the hard-coded mbch-only columns.
    /// </summary>
    private void RebuildColumns()
    {
        EntriesGrid.Columns.Clear();
        EntriesGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Name",
            Binding = new Binding(nameof(EntryRowViewModel.DisplayName)),
            Width = new DataGridLength(1.4, DataGridLengthUnitType.Star),
            MinWidth = 140
        });

        string? activeExtension = _vm?.SelectedFileTypeTab?.Id;
        foreach (var column in _vm?.ActiveGridColumns ?? [])
        {
            string header = string.IsNullOrEmpty(column.Header) ? column.Field : column.Header;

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
                    if (activeExtension != null && activeExtension != "all" &&
                        !string.Equals(row.Extension, activeExtension, StringComparison.OrdinalIgnoreCase))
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
        DataGridTextColumn column = property == nameof(EntryRowViewModel.DuplicateDisplay)
            ? new DuplicateColumn() : new DataGridTextColumn();
        column.Header = header;
        column.Binding = new Binding(property);
        column.Width = new DataGridLength(width);
        column.MinWidth = width;
        column.MaxWidth = width;
        EntriesGrid.Columns.Add(column);
    }

    private sealed class DuplicateColumn : DataGridTextColumn
    {
        protected override Control GenerateElement(DataGridCell cell, object dataItem)
        {
            var element = base.GenerateElement(cell, dataItem);
            element.Bind(ToolTip.TipProperty, new Binding(nameof(EntryRowViewModel.DuplicateTooltip)));
            return element;
        }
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

    private string? _lastSortedProperty;
    private bool _lastAscending = true;

    private void OnSorting(object? sender, DataGridColumnEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        string header = e.Column.Header?.ToString() ?? string.Empty;

        // Template columns sort by their resolved field value; numeric formats
        // (number/count) compare numerically, everything else ordinally. The
        // infrastructure Name column wins over a template field also called name.
        var templateColumn = string.Equals(header, "Name", StringComparison.OrdinalIgnoreCase)
            ? null
            : vm.ActiveGridColumns.FirstOrDefault(c => c.Header == header);
        string property;
        string sortKey;
        if (templateColumn != null)
        {
            property = null!;
            sortKey = "field:" + templateColumn.Field;
        }
        else
        {
            property = header switch
            {
                "Name" => nameof(EntryRowViewModel.DisplayName),
                "Class" => nameof(EntryRowViewModel.ClassLabel),
                "Model" => nameof(EntryRowViewModel.Model),
                "Skin" => nameof(EntryRowViewModel.Skin),
                "HP" => nameof(EntryRowViewModel.MaxHealth),
                "Armor" => nameof(EntryRowViewModel.MaxArmor),
                "Force Pool" => nameof(EntryRowViewModel.ForcePool),
                "Weapons" => nameof(EntryRowViewModel.WeaponsCount),
                "Power" => nameof(EntryRowViewModel.PowerEstimate),
                "Type" => nameof(EntryRowViewModel.Extension),
                "Origin" => nameof(EntryRowViewModel.Origin),
                "Duplicates" => nameof(EntryRowViewModel.DuplicateDisplay),
                _ => null!
            };

            if (property == null)
            {
                return;
            }

            sortKey = "prop:" + property;
        }

        // Avalonia's DataGrid does not expose per-column sort direction here;
        // toggle direction when the same header is clicked twice.
        bool ascending = _lastSortedProperty != sortKey || !_lastAscending;
        _lastSortedProperty = sortKey;
        _lastAscending = ascending;

        var comparer = templateColumn != null
            ? EntryRowSort.CreateForGridValue(templateColumn.Field, IsNumericFormat(templateColumn.Format), ascending)
            : EntryRowSort.Create(property, ascending);

        vm.Resort(vm.Rows.OrderBy(r => r, comparer).ToList());

        // Note: DataGridColumn.SortDirection is not public in Avalonia 11.1, so
        // the header glyph is not settable here; the direction toggle still works.
        e.Handled = true;
    }

    private static bool IsNumericFormat(string format) =>
        format is "number" or "count";
}
