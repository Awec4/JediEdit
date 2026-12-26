using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class ReferencesPane : UserControl
{
    public ReferencesPane() => InitializeComponent();

    private async void OnGoToFile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is Button { DataContext: ReferenceItem item })
            await vm.OpenEntryAsync(item.Row);
    }
}
