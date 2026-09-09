using System.ComponentModel;
using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Data;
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
        }

        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }

        RebuildColumns();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The column set changes when the active profile or the selected
        // filetype tab changes (both surface through ActiveGridColumns).
        if (e.PropertyName == nameof(MainViewModel.ActiveGridColumns))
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
            Width = new DataGridLength(2, DataGridLengthUnitType.Star)
        });

        foreach (var column in _vm?.ActiveGridColumns ?? [])
        {
            EntriesGrid.Columns.Add(new DataGridTextColumn
            {
                Header = string.IsNullOrEmpty(column.Header) ? column.Field : column.Header,
                Binding = new Binding($"GridValues[{column.Field}]"),
                Width = new DataGridLength(1, DataGridLengthUnitType.SizeToHeader)
            });
        }

        EntriesGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Type",
            Binding = new Binding(nameof(EntryRowViewModel.Extension)),
            Width = new DataGridLength(0, DataGridLengthUnitType.SizeToHeader)
        });
        EntriesGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Origin",
            Binding = new Binding(nameof(EntryRowViewModel.Origin)),
            Width = new DataGridLength(1.5, DataGridLengthUnitType.Star)
        });
        EntriesGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Duplicates",
            Binding = new Binding(nameof(EntryRowViewModel.DuplicateDisplay)),
            Width = new DataGridLength(0, DataGridLengthUnitType.SizeToHeader)
        });
        EntriesGrid.Columns.Add(new DataGridTextColumn
        {
            Header = "Issues",
            Binding = new Binding(nameof(EntryRowViewModel.DiagnosticsBadge)),
            Width = new DataGridLength(0, DataGridLengthUnitType.SizeToHeader)
        });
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
        // (number/count) compare numerically, everything else ordinally.
        var templateColumn = vm.ActiveGridColumns.FirstOrDefault(c => c.Header == header);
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
