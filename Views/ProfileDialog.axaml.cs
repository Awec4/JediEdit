using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class ProfileDialog : Window
{
    public ProfileDialog()
    {
        InitializeComponent();
        BrowseButton.Click += OnBrowse;
    }

    private ProfileDialogViewModel ViewModel => (ProfileDialogViewModel)DataContext!;

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        string? folder = await InteractionHelper.PickFolderAsync("Pick game folder (or any folder with pk3s)");
        if (folder != null)
        {
            ViewModel.GameDirectory = folder;
        }
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsValid)
        {
            // Inline validation error is shown via the VisibleValidationError
            // binding; keep the dialog open.
            ViewModel.MarkValidationAttempted();
            return;
        }

        Close(ViewModel.BuildSettings());
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }
}
