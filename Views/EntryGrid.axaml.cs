using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class EntryGrid : UserControl
{
    public EntryGrid()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        EntriesGrid.SelectionChanged += OnSelectionChanged;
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
}
