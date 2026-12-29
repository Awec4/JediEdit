using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class BatchFixDialog : Window
{
    public BatchFixDialog()
    {
        InitializeComponent();
        VirtualTabOrder.Follow(FixList);
        // Closing during a batch stops it first, so the main window never shows
        // a file that is still being changed.
        Closing += async (_, e) =>
        {
            if (DataContext is not BatchFixDialogViewModel { IsApplying: true } vm) return;
            e.Cancel = true;
            vm.Cancel();
            await vm.Applying;
            Close();
        };
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
