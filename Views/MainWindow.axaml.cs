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
        // Root the dialog provider here (window lifetime) instead of the Ribbon's
        // Loaded event: dialogs shown before the ribbon loaded silently no-oped.
        InteractionHelper.GetTopLevelProvider = () => this;
        Closing += OnClosing;
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_forceClose || DataContext is not MainViewModel vm)
        {
            return;
        }

        vm.CommitPendingEditorEdits();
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
            // Reset the latch: it only bypasses the confirmation for THIS close,
            // so a future close attempt re-confirms.
            _forceClose = false;
        }
    }
}
