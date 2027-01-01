using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Views;

namespace JediEdit.ViewModels;

/// <summary>Answer to closing with unsaved changes. Closing the dialog itself cancels.</summary>
public enum CloseChoice
{
    Cancel,
    Discard,
    Save
}

/// <summary>File/folder pickers plus small modal dialogs, wired to the TopLevel.</summary>
public static class InteractionHelper
{
    public static Func<TopLevel?>? GetTopLevelProvider { get; set; }

    private static readonly IReadOnlyList<FilePickerFileType> Pk3Filter =
    [
        new FilePickerFileType("Quake 3 Pak")
        {
            Patterns = ["*.pk3"],
            MimeTypes = ["application/zip"]
        }
    ];

    private static readonly IReadOnlyList<FilePickerFileType> TextFilter =
    [
        new FilePickerFileType("Jedi Academy / MBII text")
        {
            Patterns = [
                "*.mbch", "*.mbtc", "*.npc", "*.veh", "*.sab", "*.jkb", "*.scl", "*.team",
                "*.siege", "*.wpn", "*.itm", "*.vwp", "*.efx", "*.shader", "*.mtr", "*.dat", "*.ent", "*.arena", "*.bot", "*.info", "*.icarus",
                "*.txt", "*.cfg"
            ],
            MimeTypes = ["text/plain"]
        }
    ];

    public static async Task<List<string>?> OpenPk3FilesAsync()
    {
        var files = await PickFilesAsync("Open pk3 archives", Pk3Filter);
        return files;
    }

    public static async Task<List<string>?> OpenFilesAsync()
    {
        var files = await PickFilesAsync("Open loose files",
            [.. TextFilter, new FilePickerFileType("Models and skins")
                { Patterns = ["*.md3", "*.MD3", "*.glm", "*.GLM", "*.skin", "*.SKIN"] },
                FilePickerFileTypes.All]);
        return files;
    }

    internal static MainViewModel? FindEditor(TopLevel? owner)
    {
        while (owner != null)
        {
            if (owner.DataContext is MainViewModel editor) return editor;
            owner = (owner as Window)?.Owner;
        }
        return null;
    }

    public static async Task<string?> SaveFileAsync(string title, string suggestedName, bool isPk3,
        TopLevel? owner = null, string? folder = null)
    {
        var topLevel = owner ?? GetTopLevelProvider?.Invoke();
        if (topLevel == null) return null;
        if (!Directory.Exists(folder)) folder = FindEditor(topLevel)?.ActiveProfileSettings?.LastExportFolder;
        if (!Directory.Exists(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (topLevel is Window window)
            return await DestinationEditor.ChooseAsync(window, title, folder, suggestedName, isPk3);

        var provider = topLevel.StorageProvider;
        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            SuggestedStartLocation = Directory.Exists(folder) ? await provider.TryGetFolderFromPathAsync(folder) : null,
            DefaultExtension = isPk3 ? "pk3" : Path.GetExtension(suggestedName).TrimStart('.'),
            FileTypeChoices = isPk3 ? Pk3Filter : TextFilter
        });
        return file?.TryGetLocalPath();
    }

    public static async Task<string?> PickFolderAsync(string title)
    {
        var topLevel = GetTopLevelProvider?.Invoke();
        if (topLevel?.StorageProvider == null)
        {
            return null;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });

        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    public static async Task<ProfileSettings?> ShowProfileDialogAsync(
        ProfileSettings? existing, string? defaultRootFolder = null, GameKind defaultKind = GameKind.JA)
    {
        var topLevel = GetTopLevelProvider?.Invoke();
        if (topLevel is Window owner)
        {
            var dialog = new ProfileDialog
            {
                DataContext = new ProfileDialogViewModel(existing, defaultRootFolder, defaultKind)
            };
            return await dialog.ShowDialog<ProfileSettings?>(owner);
        }

        return null;
    }

    /// <summary>Shows the settings dialog; returns the edited settings, the
    /// updated profile list, and the selected active profile (null when
    /// cancelled). The selected entry's document feeds the power editor's live
    /// preview (M11).</summary>
    public static async Task<(AppSettings Settings, ProfileSettings? ActiveProfile, IReadOnlyList<ProfileSettings> Profiles)?> ShowSettingsDialogAsync(
        AppSettings settings, IReadOnlyList<ProfileSettings> profiles, ProfileSettings? activeProfile,
        Models.Fa.FaDocument? selectedEntry = null, Action<string>? reportError = null, string? extension = null,
        Models.Fa.FaBlockToken? targetBlock = null, Models.Game.AssetIndex? assets = null, WeaponCatalog? weapons = null)
    {
        var topLevel = GetTopLevelProvider?.Invoke();
        if (topLevel is not Window owner)
        {
            return null;
        }

        var dialogViewModel = new SettingsDialogViewModel(settings, profiles, activeProfile, selectedEntry, extension: extension, targetBlock: targetBlock, assets: assets, weapons: weapons);
        var dialog = new SettingsDialog { DataContext = dialogViewModel };
        bool confirmed = await dialog.ShowDialog<bool>(owner);
        if (!confirmed)
        {
            dialogViewModel.RevertPreview();
            if (dialogViewModel.ThemeError is { } error) reportError?.Invoke(error);
            return null;
        }

        var finalProfiles = dialogViewModel.BuildProfileList();
        return (dialogViewModel.BuildSettings(), dialogViewModel.SelectedActiveProfile, finalProfiles);
    }

    /// <summary>Shows the safe-fix batch preview (AUD-06); returns false when
    /// no window is available to show it in.</summary>
    public static async Task<bool> ShowBatchFixDialogAsync(BatchFixDialogViewModel viewModel)
    {
        var topLevel = GetTopLevelProvider?.Invoke();
        if (topLevel is not Window owner)
        {
            return false;
        }

        var dialog = new BatchFixDialog { DataContext = viewModel };
        await dialog.ShowDialog(owner);
        return true;
    }

    internal static Task<bool?> IncludeSubfoldersAsync(FolderScan scan) =>
        GetTopLevelProvider?.Invoke() is Window owner
            ? new FolderScopeDialog(scan).ShowDialog<bool?>(owner)
            : Task.FromResult<bool?>(null);

    public static async Task<bool> ConfirmAsync(string title, string message) =>
        GetTopLevelProvider?.Invoke() is Window owner &&
        await CreateConfirmation(title, message).ShowDialog<bool>(owner);

    /// <summary>The title names the action, so it labels the button too. One that starts with
    /// Discard loses edits, so Enter cancels.</summary>
    internal static ConfirmDialog CreateConfirmation(string title, string message) => new()
    {
        Title = title, Message = message, Action = title,
        IsDestructive = title.StartsWith("Discard", StringComparison.Ordinal)
    };

    public static async Task<CloseChoice> ConfirmCloseAsync(string title, string message) =>
        GetTopLevelProvider?.Invoke() is Window owner
            ? await new UnsavedChangesDialog { Title = title, Message = message }.ShowDialog<CloseChoice>(owner)
            : CloseChoice.Cancel;

    /// <summary>Shows a message with only an OK button.</summary>
    public static async Task NotifyAsync(string title, string message)
    {
        if (GetTopLevelProvider?.Invoke() is Window owner)
        {
            await new ConfirmDialog { Title = title, Message = message, IsNotice = true }.ShowDialog<bool>(owner);
        }
    }

    private static async Task<List<string>?> PickFilesAsync(
        string title, IReadOnlyList<FilePickerFileType> filter)
    {
        var topLevel = GetTopLevelProvider?.Invoke();
        if (topLevel?.StorageProvider == null)
        {
            return null;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = filter
        });

        var result = new List<string>();
        foreach (var file in files)
        {
            result.Add(file.Path.LocalPath);
        }

        return result;
    }
}
