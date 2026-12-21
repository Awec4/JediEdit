using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class SettingsDialog : Window
{
    public SettingsDialog()
    {
        InitializeComponent();
        BrowseRootFolderButton.Click += OnBrowseRootFolder;
        AddProfileButton.Click += OnAddProfile;
        EditProfileButton.Click += OnEditProfile;
        MakeActiveButton.Click += (_, _) => ViewModel.MakeSelectedProfileActive();
        RemoveProfileButton.Click += (_, _) => ViewModel.RemoveSelectedProfile();
    }

    private SettingsDialogViewModel ViewModel => (SettingsDialogViewModel)DataContext!;

    private async void OnBrowseRootFolder(object? sender, RoutedEventArgs e)
    {
        string? folder = await InteractionHelper.PickFolderAsync("Pick the default game root folder");
        if (folder != null)
        {
            ViewModel.PickDefaultRootFolder(folder);
        }
    }

    private async void OnAddProfile(object? sender, RoutedEventArgs e)
    {
        var dialog = new ProfileDialog
        {
            DataContext = new ProfileDialogViewModel(null, ViewModel.DefaultRootFolder, ViewModel.SelectedDefaultKind)
        };
        var result = await dialog.ShowDialog<ProfileSettings?>(this);
        if (result != null)
        {
            ViewModel.AddProfile(result);
        }
    }

    private async void OnEditProfile(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedProfile == null)
        {
            return;
        }

        var item = ViewModel.SelectedProfile;
        var dialog = new ProfileDialog
        {
            DataContext = new ProfileDialogViewModel(item.Settings)
        };
        var result = await dialog.ShowDialog<ProfileSettings?>(this);
        if (result != null)
        {
            ViewModel.ReplaceSelectedProfile(result);
        }
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
