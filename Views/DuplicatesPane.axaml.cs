using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class DuplicatesPane : UserControl
{
    public DuplicatesPane() => InitializeComponent();

    private async void OnWinner(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) await vm.GoToWinnerAsync();
    }

    private async void OnGoToFile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is Button { DataContext: DuplicateItem item })
            await vm.OpenEntryAsync(item.Row);
    }

    private async void OnShowInGrid(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { SelectedRow: { } row } vm)
            await vm.ShowRelatedAsync(row);
    }

    private async void OnCompare(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { SelectedRow: { } row } vm &&
            sender is Button { DataContext: DuplicateItem item } &&
            TopLevel.GetTopLevel(this) is Window owner)
        {
            var dialog = new ComparisonDialog(vm, row.Entry, item.Row.Entry);
            await dialog.ShowDialog(owner);
        }
    }
}
