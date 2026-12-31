using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class ReferencesPane : UserControl
{
    public ReferencesPane() => InitializeComponent();

    private async void OnOccurrence(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is Button { DataContext: ReferenceOccurrence item })
            await vm.NavigateReferenceAsync(0, item);
    }
}
