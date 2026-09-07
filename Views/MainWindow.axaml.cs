using System.ComponentModel;
using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class MainWindow : Window
{
    private bool _forceClose;

    public MainWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_forceClose || DataContext is not MainViewModel vm)
        {
            return;
        }

        if (!vm.HasUnsavedChanges)
        {
            return;
        }

        // Cancel the close first, then confirm asynchronously: showing a modal
        // dialog while the close is in progress prevents the dialog from appearing.
        e.Cancel = true;
        bool discard = await vm.ConfirmCloseAsync();
        if (discard)
        {
            _forceClose = true;
            Close();
        }
    }
}
