using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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

    private async void OnAddSource(object? sender, RoutedEventArgs e)
    {
        if (await InteractionHelper.PickFolderAsync("Choose C or C++ source directory") is { } folder)
            ViewModel.SourceDirectories = (ViewModel.SourceDirectories + Environment.NewLine + folder).Trim();
    }

    private async void OnAddModule(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Choose additional game module" });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            ViewModel.Modules = (ViewModel.Modules + Environment.NewLine + path).Trim();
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
