using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class AssetCoverageDialog : Window
{
    private CancellationTokenSource? _operation;

    internal Func<FilePickerOpenOptions, Task<string?>> PickFile { get; set; }
    internal Func<string, string, Task<bool>> SaveReport { get; set; }

    public AssetCoverageDialog()
    {
        InitializeComponent();
        PickFile = async options => (await StorageProvider.OpenFilePickerAsync(options)).FirstOrDefault()?.TryGetLocalPath();
        SaveReport = (extension, text) => EditorExchange.Save(this, "asset-usage", extension, text);
        Closed += (_, _) => _operation?.Cancel();
        Opened += (_, _) =>
        {
            if (Inputs.ItemCount > 0) Inputs.SelectedIndex = 0;
            Inputs.ContainerFromIndex(0)?.Focus();
        };
    }

    private void OnRetry(object? sender, RoutedEventArgs e) => Close(true);
    private void OnClose(object? sender, RoutedEventArgs e) => Close(false);

    private void OnBack(object? sender, RoutedEventArgs e)
    {
        Inputs.IsVisible = true;
        Changes.IsVisible = Back.IsVisible = false;
        ReportMessage.Text = "Exports include all assets, evidence and full source paths.";
        Inputs.Focus();
    }

    private async void OnCsv(object? sender, RoutedEventArgs e) => await ReportAsync("csv");
    private async void OnJson(object? sender, RoutedEventArgs e) => await ReportAsync("json");
    private async void OnCompare(object? sender, RoutedEventArgs e) => await ReportAsync(null);
    private void OnExclusions(object? sender, RoutedEventArgs e) =>
        ShowComparison(((AssetBrowserViewModel)DataContext!).ExclusionReview());

    private void OnRegistrations(object? sender, RoutedEventArgs e) =>
        ShowComparison(((AssetBrowserViewModel)DataContext!).RegistrationReview());

    private AssetBrowserViewModel Browser => (AssetBrowserViewModel)DataContext!;

    private void OnObserved(object? sender, RoutedEventArgs e) => ShowComparison(Browser.Observations());
    private void OnClear(object? sender, RoutedEventArgs e)
    {
        Browser.ClearLoads();
        ShowComparison(Browser.Observations());
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        if (_operation != null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        var token = operation.Token;
        try
        {
            if (await PickFile(new() { Title = "Import filesystem access log" }) is not { } path) return;
            token.ThrowIfCancellationRequested();
            await Browser.ImportLoadsAsync(path, token);
            token.ThrowIfCancellationRequested();
            ShowComparison(Browser.Observations());
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            ReportMessage.Text = ex.Message;
        }
        finally { _operation = null; }
    }

    private async void OnChains(object? sender, RoutedEventArgs e)
    {
        if (_operation != null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        var token = operation.Token;
        try
        {
            ReportMessage.Text = "Tracing dependencies…";
            var result = await Browser.ChainsAsync(token);
            token.ThrowIfCancellationRequested();
            ShowComparison(result);
        }
        catch (OperationCanceledException) { }
        finally { _operation = null; }
    }

    private async Task ReportAsync(string? extension)
    {
        if (_operation != null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        var token = operation.Token;
        try
        {
            AssetUsageReport? baseline = null;
            if (extension == null)
            {
                var path = await PickFile(new()
                {
                    Title = "Compare with saved usage report",
                    FileTypeFilter = [new FilePickerFileType("JSON baseline") { Patterns = ["*.json"] }]
                });
                if (path == null) return;
                baseline = await Task.Run(() =>
                {
                    using var input = File.OpenRead(path);
                    return AssetUsageReport.Read(input);
                }, token);
            }
            ReportMessage.Text = "Preparing scan report…";
            var report = await ((AssetBrowserViewModel)DataContext!).UsageReportAsync(token);
            if (baseline != null)
            {
                var comparison = await Task.Run(() => report.Compare(baseline), token);
                token.ThrowIfCancellationRequested();
                ShowComparison(comparison);
                return;
            }
            string text = await Task.Run(() => extension == "csv" ? report.Csv() : report.Json(), token);
            token.ThrowIfCancellationRequested();
            ReportMessage.Text = await SaveReport(extension!, text)
                ? "Scan report saved." : "Export canceled.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            ReportMessage.Text = ex.Message;
        }
        finally { _operation = null; }
    }

    internal void ShowComparison(UsageComparison comparison)
    {
        ReportMessage.Text = comparison.Summary;
        Inputs.IsVisible = false;
        Changes.ItemsSource = comparison.Changes;
        Changes.IsVisible = Back.IsVisible = true;
        Changes.Focus();
    }
}
