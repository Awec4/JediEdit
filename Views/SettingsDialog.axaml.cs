using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using JediEdit.Services;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class SettingsDialog : Window
{
    public SettingsDialog()
    {
        InitializeComponent();
        PickImport = async () => (await StorageProvider.OpenFilePickerAsync(new() { Title = "Import theme JSON" }))
            .FirstOrDefault()?.TryGetLocalPath();
        PickExport = async name => (await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Export theme", SuggestedFileName = name, DefaultExtension = "json"
        }))?.TryGetLocalPath();
        Opened += (_, _) =>
        {
            if (DataContext is SettingsDialogViewModel { Appearance: { } signal } vm)
            {
                signal.Changed += OnAppearanceChanged;
                Closed += (_, _) => signal.Changed -= OnAppearanceChanged;
                vm.RefreshSystemTile();
            }
        };
        Gallery.AddHandler(KeyDownEvent, OnGalleryKey, RoutingStrategies.Tunnel);
        Gallery.SizeChanged += (_, _) => Gallery.ScrollIntoView(Gallery.SelectedIndex);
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

    internal Func<Task<string?>> PickImport { get; set; }
    internal Func<string, Task<string?>> PickExport { get; set; }

    private void OnAppearanceChanged(object? sender, PlatformColorValues values)
    {
        void Refresh()
        {
            if (!IsVisible) return;
            int index = Gallery.SelectedIndex;
            bool focused = Gallery.IsKeyboardFocusWithin;
            ViewModel.RefreshSystemTile();
            if (index < 0 || index == Gallery.SelectedIndex) return;
            Gallery.SetCurrentValue(ListBox.SelectedIndexProperty, index);
            Gallery.ScrollIntoView(index);
            if (focused) Gallery.ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
        }

        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh);
    }

    private void OnGalleryKey(object? sender, KeyEventArgs e)
    {
        if (Gallery.ItemCount == 0) return;
        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            int direction = e.Key is Key.Down or Key.Right ? 1 : -1;
            int index = Math.Clamp(Gallery.SelectedIndex + direction, 0, Gallery.ItemCount - 1);
            Gallery.SetCurrentValue(ListBox.SelectedIndexProperty, index);
            Gallery.ScrollIntoView(index);
            Gallery.ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
            e.Handled = true;
        }
        if (e.Key == Key.Space && Gallery.SelectedItem is ThemeTile tile)
        {
            ViewModel.ThemeId = tile.Theme.Id;
            e.Handled = true;
        }
    }

    private void OnTileTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Grid { DataContext: ThemeTile tile }) ViewModel.ThemeId = tile.Theme.Id;
    }

    private async Task Edit(ThemeFile file, bool offerCopy = false)
    {
        try
        {
            await new ThemeEditorDialog(ViewModel, new(file, ViewModel.ReduceDecoration), offerCopy).ShowDialog(this);
        }
        catch (Exception ex) { await Report($"Could not edit {file.Name}. {ex.Message}"); }
    }

    private async void OnNewTheme(object? sender, RoutedEventArgs e)
    {
        var source = ViewModel.CurrentFile;
        await Edit(source with { Id = Guid.NewGuid(), Name = "Copy of " + source.Name[..Math.Min(72, source.Name.Length)] });
    }

    private async void OnEditTheme(object? sender, RoutedEventArgs e) => await Edit(ViewModel.CurrentFile);
    private void OnReload(object? sender, RoutedEventArgs e) => ViewModel.ReloadThemes();

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        var file = ViewModel.CurrentFile;
        if (!await ConfirmThemeChange("Delete theme",
            $"Delete {file.Name} ({file.Id:D}.json)? Cancel in Settings cannot undo this.")) return;
        try { ViewModel.DeleteTheme(); }
        catch (Exception ex) { await Report(ex.Message); }
    }

    private Task<bool> ConfirmThemeChange(string title, string message) =>
        new ConfirmDialog { Title = title, Action = title, Message = message, IsDestructive = true }.ShowDialog<bool>(this);

    private Task Report(string message) =>
        new ConfirmDialog { Title = "Theme library", Message = message, IsNotice = true }.ShowDialog(this);

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        string? path = null;
        try
        {
            path = await PickImport();
            if (path == null) return;
            var file = ThemeLibrary.Read(path);
            await Edit(file, offerCopy: ViewModel.Library.Exists(file.Id));
        }
        catch (Exception ex) { await Report($"{Path.GetFileName(path)} — {ex.Message}"); }
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        var file = ViewModel.CurrentFile;
        try
        {
            if (await PickExport($"{file.Id:D}.json") is not { } path) return;
            bool replace = File.Exists(path);
            if (replace && !await ConfirmThemeChange("Replace file", $"Overwrite {path}?")) return;
            ViewModel.Library.Export(path, file, replace);
        }
        catch (Exception ex) { await Report(ex.Message); }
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
