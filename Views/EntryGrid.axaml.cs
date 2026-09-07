using System.ComponentModel;
using System;
using System.Linq;
using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class EntryGrid : UserControl
{
    public EntryGrid()
    {
        InitializeComponent();
        EntriesGrid.SelectionChanged += OnSelectionChanged;
        EntriesGrid.Sorting += OnSorting;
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
        var property = header switch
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
            _ => null
        };

        if (property == null)
        {
            return;
        }

        var propertyInfo = typeof(EntryRowViewModel).GetProperty(property);
        if (propertyInfo == null)
        {
            return;
        }

        // Avalonia's DataGrid does not expose per-column sort direction here;
        // toggle direction when the same header is clicked twice.
        bool ascending = _lastSortedProperty != property || !_lastAscending;
        _lastSortedProperty = property;
        _lastAscending = ascending;

        var sorted = ascending
            ? vm.Rows.OrderBy(r => propertyInfo.GetValue(r) as string ?? string.Empty, StringComparer.CurrentCulture).ToList()
            : vm.Rows.OrderByDescending(r => propertyInfo.GetValue(r) as string ?? string.Empty, StringComparer.CurrentCulture).ToList();

        vm.Resort(sorted);
        e.Handled = true;
    }
}
