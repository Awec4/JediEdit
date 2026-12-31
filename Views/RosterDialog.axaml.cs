using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class RosterDialog : Window
{
    public RosterDialog() => InitializeComponent();

    internal RosterDialog(RosterDraft draft) : this()
    {
        DataContext = draft;
        Opened += (_, _) => Browse.Focus();
        Browse.Click += async (_, _) =>
        {
            try
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Parent for the new roster folder" });
                if (folders.Count == 1 && folders[0].TryGetLocalPath() is { } path) draft.Parent = path;
            }
            catch (System.Exception ex) { draft.BrowseFailed(ex.Message); }
        };
        ShowPreview.Click += (_, _) => draft.Preview();
        CreateBatch.Click += async (_, _) =>
        {
            if (await draft.CreateAsync()) Close();
        };
        Dismiss.Click += (_, _) => Close();
    }

    private void RepeatPreset(object? sender, RoutedEventArgs e)
    {
        if (DataContext is RosterDraft draft && sender is Button { DataContext: RosterSlot slot }) draft.Repeat(slot);
    }

    private void RerollSlot(object? sender, RoutedEventArgs e)
    {
        if (DataContext is RosterDraft draft && sender is Button { DataContext: RosterSlot slot }) draft.Reroll(slot);
    }
}
