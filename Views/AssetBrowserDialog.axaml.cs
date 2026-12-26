using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class AssetBrowserDialog : Window
{
    private const string BusyClose = "Operation in progress. Wait for it to finish or choose Cancel operation, then close.";
    private AssetBrowserViewModel Browser => (AssetBrowserViewModel)DataContext!;
    private CancellationTokenSource? _operation;
    private bool _discard;
    private bool _confirming;

    public AssetBrowserDialog()
    {
        InitializeComponent();
        Opened += async (_, _) =>
        {
            await RunAsync("Reading asset inventory…", Browser.LoadAsync);
            Search.Focus();
        };
        Closing += async (_, e) =>
        {
            if (_discard) return;
            if (_operation != null)
            {
                e.Cancel = true;
                Browser.Status = BusyClose;
                return;
            }
            if (!Browser.HasChanges) return;
            e.Cancel = true;
            if (_confirming) return;
            _confirming = true;
            _discard = await ConfirmAsync("Discard all staged asset replacements?");
            _confirming = false;
            if (_discard) Close();
        };
    }

    private Task<bool> ConfirmAsync(string message) =>
        new ConfirmDialog { Title = "Assets", Message = message }.ShowDialog<bool>(this);

    private async Task RunAsync(string description, Func<CancellationToken, Task> work)
    {
        if (_operation != null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        Workspace.IsEnabled = false;
        CancelWork.IsVisible = true;
        Browser.Status = description;
        try
        {
            await work(operation.Token);
            if (Browser.Status == description || Browser.Status == BusyClose)
                Browser.Status = "Browse files for this session or select a profile asset. Save writes a new file per source.";
        }
        catch (OperationCanceledException) { Browser.Status = "Operation canceled."; }
        catch (Exception ex) { Browser.Status = ex.Message; }
        finally
        {
            CancelWork.IsVisible = false;
            Workspace.IsEnabled = true;
            _operation = null;
        }
    }

    private async Task<string?> PickAsync(string title, bool archive = false)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = archive ? [new FilePickerFileType("PK3") { Patterns = ["*.pk3", "*.PK3"] }] : [FilePickerFileTypes.All]
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task BrowseAsync(bool archive)
    {
        if (await PickAsync(archive ? "Browse PK3" : "Browse loose file", archive) is { } path)
            await RunAsync("Reading asset inventory…", token => Browser.BrowseAsync(path, archive, token));
    }

    private async void OnArchive(object? sender, RoutedEventArgs e) => await BrowseAsync(true);
    private async void OnLoose(object? sender, RoutedEventArgs e) => await BrowseAsync(false);

    private async void OnReplace(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanReplace) return;
        if (await PickAsync("Choose replacement bytes") is { } path)
            await RunAsync("Checking replacement…", token => Browser.ReplaceAsync(path, token));
    }

    private async Task SaveAsync(bool export)
    {
        if (Browser.Selected?.Member is not { } member) return;
        if (!export && !await ConfirmAsync(Browser.Review())) return;
        string name = Path.GetFileName(member.GamePath);
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "" or "." or "..") name = "asset.bin";
        string suggested = export ? name : member.Archived
            ? Path.GetFileNameWithoutExtension(member.Source) + "-edited.pk3"
            : Path.GetFileNameWithoutExtension(name) + "-edited" + Path.GetExtension(name);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = export ? "Export original to a new file" : "Save to a new file",
            SuggestedFileName = suggested,
            FileTypeChoices = [FilePickerFileTypes.All]
        });
        if (file?.TryGetLocalPath() is { } path)
            await RunAsync("Writing copy…", token => export ? Browser.ExportAsync(path, token) : Browser.SaveAsync(path, token));
    }

    private async void OnExport(object? sender, RoutedEventArgs e) => await SaveAsync(true);
    private async void OnSave(object? sender, RoutedEventArgs e) => await SaveAsync(false);
    private void OnRevert(object? sender, RoutedEventArgs e) => Browser.Revert();
    private void OnCancel(object? sender, RoutedEventArgs e) => _operation?.Cancel();
    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
