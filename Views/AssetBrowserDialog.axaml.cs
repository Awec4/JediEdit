using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JediEdit.Models.Game;
using JediEdit.Services.Audio;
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
        Search.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter) return;
            Browser.ApplyFilter();
            e.Handled = true;
        };
        Closed += (_, _) => (DataContext as AssetBrowserViewModel)?.CancelBackgroundWork();
        Opened += async (_, _) =>
        {
            await RunAsync("Reading asset inventory…", async token =>
            {
                await Browser.LoadAsync(token);
                await Browser.SelectInitialAsync(token);
            });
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
            _discard = await ConfirmAsync("Discard", "Discard all staged asset changes?" + Browser.ReferenceWarning());
            _confirming = false;
            if (_discard) Close();
        };
    }

    /// <summary>Shows the browser, then opens in the main window what the user chose there.</summary>
    internal static async Task OpenAsync(MainViewModel vm, Window owner, AssetSource? source = null)
    {
        var dialog = new AssetBrowserDialog { DataContext = vm.CreateAssetBrowser(source) };
        if (await dialog.ShowDialog<AssetTarget?>(owner) is { } target) await vm.OpenAssetAsync(target);
    }

    private Task<bool> ConfirmAsync(string action, string message) =>
        new ConfirmDialog { Title = "Assets", Message = message, Action = action, IsDestructive = true }.ShowDialog<bool>(this);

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
            try { await work(operation.Token); }
            catch (AssetHistoryLimitException limit) { await ConfirmHistoryAsync(this, limit); }
            if (Browser.Status == description || Browser.Status == BusyClose)
                Browser.Status = "Browse files for this session or select a profile asset. Save writes a new file per source.";
        }
        catch (OperationCanceledException) { Browser.Status = Browser.UsageWarning + "Operation canceled."; }
        catch (Exception ex) { Browser.Status = ex.Message; }
        finally
        {
            CancelWork.IsVisible = false;
            Workspace.IsEnabled = true;
            _operation = null;
        }
    }

    private async void OnFindUnused(object? sender, RoutedEventArgs e) => await ScanUsage(false);
    private async void OnFullScan(object? sender, RoutedEventArgs e) => await ScanUsage(true);

    private Task ScanUsage(bool full) =>
        RunAsync("Checking incoming references…", token =>
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            return Browser.FindUnusedAsync(token, progress =>
            {
                if (timer.ElapsedMilliseconds < 100) return;
                timer.Restart();
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (_operation?.Token == token && !token.IsCancellationRequested)
                        Browser.Status = $"Scanning {progress.Source} · {progress.File}/{progress.Total} · {progress.Path} · {progress.Bytes:N0} B";
                });
            }, full);
        });

    private async void OnExplainUsage(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanExplainUsage || Browser.Selected is not { } row) return;
        var report = new UsageExplanationDialog
        {
            Title = $"Usage · {row.GamePath}",
            DataContext = Browser.UsageWarning + row.GamePath + "\n\n" + Browser.ExplainUsage(row)
        };
        await report.ShowDialog(this);
    }

    private async void OnCoverage(object? sender, RoutedEventArgs e)
    {
        if (await new AssetCoverageDialog { DataContext = Browser }.ShowDialog<bool>(this))
            OnFindUnused(sender, e);
    }

    private async void OnStatistics(object? sender, RoutedEventArgs e)
    {
        var dialog = new AssetStatisticsDialog { DataContext = Browser.Statistics() };
        if (await dialog.ShowDialog<AssetRow?>(this) is not { } row) return;
        Browser.Selected = row;
        AssetList.ScrollIntoView(row);
        AssetList.ContainerFromItem(row)?.Focus();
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

    private Task<string?> DestinationAsync(string action, string initial, bool moving = false)
    {
        var row = Browser.Selected!;
        string message = row.Member.Source + (row.IsRoot ? "" : $"\nSelected: {row.GamePath} ({row.Origin})");
        return new AssetActionDialog(action, message, initial, path => Browser.ValidateDestination(path, moving))
            .ShowDialog<string?>(this);
    }

    private async void OnAdd(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanAdd || await PickAsync("Add file to PK3") is not { } input) return;
        var row = Browser.Selected!;
        string folder = row.IsRoot ? "" : row.GamePath[..(row.GamePath.LastIndexOf('/') + 1)];
        if (await DestinationAsync("Add file", folder + Path.GetFileName(input)) is { } path)
            await RunAsync("Checking file…", token => Browser.AddAsync(input, path, token));
    }

    private async void OnDuplicate(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanDuplicate) return;
        string path = Browser.Selected!.GamePath;
        int dot = path.LastIndexOf('.');
        string suggested = path.Insert(dot > path.LastIndexOf('/') + 1 ? dot : path.Length, "-copy");
        if (await DestinationAsync("Duplicate", suggested) is { } destination)
            await TryEditAsync(() => Browser.Duplicate(destination));
    }

    private async void OnMove(object? sender, RoutedEventArgs e)
    {
        if (Browser.CanEditPath && await DestinationAsync("Rename / move", Browser.Selected!.GamePath, true) is { } path)
            await TryEditAsync(() => Browser.RenameOrMove(path));
    }

    private async void OnReferences(object? sender, RoutedEventArgs e)
    {
        RenameReview? review = null;
        await RunAsync("Checking loaded references…", async token => review = await Browser.ReviewReferencesAsync(token));
        if (review != null && await new RenameReviewDialog { DataContext = review }.ShowDialog<bool>(this))
            await TryEditAsync(() => Browser.ApplyReferences(review));
    }

    private async void OnSounds(object? sender, RoutedEventArgs e)
    {
        SoundReferencesViewModel? sounds = null;
        await RunAsync("Checking sound references…", async token => sounds = await Browser.FindSoundsAsync(token));
        if (sounds == null ||
            await new SoundReferencesDialog { DataContext = sounds }.ShowDialog<SoundItem?>(this) is not { Hit: { } hit }) return;
        // Leaving the browser would discard staged changes.
        if (Browser.HasChanges) Browser.Status = "Save or revert staged changes first.";
        else Close(new AssetTarget(AssetEditorKind.Text, "Opens in the main window.", hit.File) { Occurrence = hit });
    }

    private async void OnVariants(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanFindVariants) return;
        using var variants = Browser.FindVariants();
        await new SoundVariantsDialog { DataContext = variants }.ShowDialog(this);
    }

    private async void OnConvertSound(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanConvertSound) return;
        await RunAsync("Converting sound…", async _ =>
        {
            using var conversion = Browser.ConvertSound();
            if (await new SoundConversionDialog { DataContext = conversion.Review }.ShowDialog<bool>(this)) conversion.Stage();
        });
    }

    private async void OnBundleSounds(object? sender, RoutedEventArgs e)
    {
        SoundBundle? bundle = null;
        var first = Browser.Selected;
        await RunAsync("Collecting sounds and documents…", async token => bundle = await Browser.BundleSoundsAsync(token));
        if (bundle == null || !await new SoundBundleDialog(bundle).ShowDialog<bool>(this)) return;
        string? folder = InteractionHelper.FindEditor(this)?.ActiveProfileSettings?.LastExportFolder;
        if (await DestinationEditor.ChooseAsync(this, "Export sounds to a new PK3",
                Directory.Exists(folder) ? folder : Path.GetDirectoryName(first!.Member.Source)!, "sounds.pk3", true) is not { } path) return;
        await RunAsync("Writing sounds…", async token =>
        {
            await Browser.SaveSoundsAsync(bundle, path, token, CreateProgress());
            InteractionHelper.FindEditor(this)?.RememberExportFolder(Path.GetDirectoryName(path));
        });
    }

    private async void OnUndoReferences(object? sender, RoutedEventArgs e) => await TryEditAsync(Browser.UndoReferences);

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanEditPath) return;
        var row = Browser.Selected!;
        string message = $"Remove {row.GamePath} ({row.Origin}) from the new PK3?\n\n{row.Member.Source}\n\n" +
            "This discards any staged changes to that member. Other archives and references stay unchanged." +
            Browser.ReferenceWarning(row);
        if (await new AssetActionDialog("Delete", message) { IsDestructive = true }.ShowDialog<string?>(this) != null)
            await TryEditAsync(Browser.Delete);
    }

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanInspect) return;
        AssetTarget? target = null;
        await RunAsync("Checking asset…", async token => target = await Browser.ChooseTargetAsync(token));
        if (target == null) return;
        Browser.Status = target.Reason;
        if (target.Kind is AssetEditorKind.Text or AssetEditorKind.Model) Close(target);
        else if (target.Kind == AssetEditorKind.Inspector) await InspectAsync();
    }

    private async void OnValidateModel(object? sender, RoutedEventArgs e) =>
        await RunAsync("Validating model…", async token => Browser.Status = await Browser.ValidateModelAsync(token));

    private async void OnPositions(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanEditModel) return;
        VertexEditorViewModel? editor = null;
        await RunAsync("Reading model and animation…", async token => editor = await Browser.EditPositionsAsync(token));
        if (editor != null) await new VertexEditorWindow { DataContext = editor }.ShowDialog(this);
    }

    private async void OnEditModel(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanEditModel) return;
        VehicleEditorViewModel? editor = null;
        await RunAsync("Reading model…", async token => editor = await Browser.EditModelAsync(token));
        if (editor != null) await new VehicleEditorWindow { DataContext = editor }.ShowDialog(this);
    }

    private async void OnInspect(object? sender, RoutedEventArgs e) => await InspectAsync();

    private async Task InspectAsync()
    {
        if (!Browser.CanInspect) return;
        using var asset = Browser.Inspect();
        await new AssetInspectorDialog { DataContext = asset }.ShowDialog(this);
    }

    private async void OnTranscode(object? sender, RoutedEventArgs e)
    {
        if (await PickAsync("Choose local video to convert") is { } input)
            await RunAsync("Converting video...", token => Browser.TranscodeAsync(input, token));
    }

    private async void OnStageNavigation(object? sender, RoutedEventArgs e)
    {
        if (await PickAsync("Choose navigation output for the selected BSP") is { } path)
            await RunAsync("Checking navigation...", token => Browser.StageNavigationAsync(path, token));
    }

    private async void OnCompileScript(object? sender, RoutedEventArgs e)
    {
        await RunAsync("Compiling script...", token => Browser.CompileScriptAsync(token));
    }

    private async void OnExportBuildRecord(object? sender, RoutedEventArgs e)
    {
        if (Browser.Selected is not { } row) return;
        string? path = await DestinationEditor.ChooseAsync(this, "Export module build record",
            Path.GetDirectoryName(row.Member.Source)!, Path.GetFileName(row.GamePath) + ".json", false);
        if (path != null) await RunAsync("Exporting build record...", token => Browser.ExportBuildRecordAsync(path, token));
    }

    private async void OnLinkModule(object? sender, RoutedEventArgs e)
    {
        if (await PickAsync("Choose a module with its adjacent .json build record") is { } input)
            await RunAsync("Checking module...", token => Browser.LinkModuleAsync(input, token));
    }

    private async void OnBuildSkeleton(object? sender, RoutedEventArgs e)
    {
        await RunAsync("Building skeletal pair...", token => Browser.BuildSkeletonAsync(token));
    }

    private async void OnBuildMap(object? sender, RoutedEventArgs e) =>
        await RunAsync("Building BSP...", token => Browser.BuildMapAsync(token));

    private async void OnReplace(object? sender, RoutedEventArgs e)
    {
        if (!Browser.CanReplace) return;
        if (await PickAsync("Choose replacement bytes") is { } path)
            await RunAsync("Checking replacement…", token => Browser.ReplaceAsync(path, token));
    }

    private async Task SaveAsync(bool export)
    {
        if (Browser.Selected?.Member is not { } member) return;
        string name = Path.GetFileName(member.GamePath);
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "" or "." or "..") name = "asset.bin";
        string suggested = export ? name : AssetBrowserViewModel.SuggestSaveName(member.Archived ? member.Source : name);
        string? folder = InteractionHelper.FindEditor(this)?.ActiveProfileSettings?.LastExportFolder;
        string? path = await DestinationEditor.ChooseAsync(this,
            export ? "Export original to a new file" : "Save to a new file",
            Directory.Exists(folder) ? folder : Path.GetDirectoryName(member.Source) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            suggested, !export && member.Archived);
        if (path == null) return;
        if (export) await WriteCopyAsync(path, export: true);
        else await ReviewAndSaveAsync(path);
    }

    internal async Task ReviewAndSaveAsync(string path)
    {
        var review = new AssetReviewDialog(Browser.Review(path), Browser.Compare);
        if (await review.ShowDialog<bool>(this))
            await WriteCopyAsync(path, export: false);
        else Browser.Status = "Nothing was saved. Staged changes are unchanged.";
    }

    private Task WriteCopyAsync(string path, bool export) => RunAsync("Writing copy…", async token =>
    {
        if (export) await Browser.ExportAsync(path, token, CreateProgress());
        else await Browser.SaveAsync(path, token, CreateProgress());
        InteractionHelper.FindEditor(this)?.RememberExportFolder(Path.GetDirectoryName(path));
    });

    private IProgress<JediEdit.Services.ArchiveProgress> CreateProgress() =>
        new Progress<JediEdit.Services.ArchiveProgress>(p => Browser.ApplySaveProgress(p));

    private async void OnExport(object? sender, RoutedEventArgs e) => await SaveAsync(true);
    private async void OnSave(object? sender, RoutedEventArgs e) => await SaveAsync(false);
    internal static async Task<bool> ConfirmHistoryAsync(Window owner, AssetHistoryLimitException limit)
    {
        if (!await new ConfirmDialog { Title = "Asset history", Message = limit.Message, Action = "Continue",
            IsDestructive = true }.ShowDialog<bool>(owner)) return false;
        limit.Proceed();
        return true;
    }

    private async Task TryEditAsync(Action edit)
    {
        try
        {
            try { edit(); }
            catch (AssetHistoryLimitException limit) { await ConfirmHistoryAsync(this, limit); }
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Browser.Status = ex.Message;
        }
    }

    private async void OnUndo(object? sender, RoutedEventArgs e) => await TryEditAsync(Browser.UndoAsset);
    private async void OnRedo(object? sender, RoutedEventArgs e) => await TryEditAsync(Browser.RedoAsset);
    private async void OnRevert(object? sender, RoutedEventArgs e)
    {
        string warning = Browser.ReferenceWarning(Browser.Selected);
        if (warning.Length == 0 || await ConfirmAsync("Revert", "Revert the staged rename?" + warning))
            await TryEditAsync(Browser.Revert);
    }
    private async void OnRevertSource(object? sender, RoutedEventArgs e)
    {
        if (Browser.CanSave && await ConfirmAsync("Revert", $"Revert all staged asset changes for {Browser.Selected!.Member.Source}?" +
            Browser.ReferenceWarning(source: Browser.Selected.Member.Source)))
            Browser.RevertSource();
    }
    private void OnCancel(object? sender, RoutedEventArgs e) => _operation?.Cancel();
    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
