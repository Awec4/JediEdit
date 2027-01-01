using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class AssetStatisticsDialog : Window
{
    private AssetStatisticsViewModel Model => (AssetStatisticsViewModel)DataContext!;

    public AssetStatisticsDialog()
    {
        InitializeComponent();
        Closed += (_, _) => (DataContext as AssetStatisticsViewModel)?.Cancel();
    }

    private void OnClearBaseline(object? sender, RoutedEventArgs e) => Model.LoadBaseline(null);

    private async void OnLoadBaseline(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Load statistics baseline" });
            if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) Model.LoadBaseline(path);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Model.Status = ex.Message;
        }
    }

    private async void OnSaveBaseline(object? sender, RoutedEventArgs e)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
                { Title = "Save new statistics baseline", SuggestedFileName = "baseline.json" });
            if (file?.TryGetLocalPath() is not { } path) return;
            Model.SaveBaseline(path);
            Model.Status = "Saved statistics baseline.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Model.Status = ex.Message;
        }
    }

    private async void OnChoose(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Choose loose candidate" });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) Model.Candidate = path;
    }

    private async void OnSelected(object? sender, RoutedEventArgs e) => await Model.ScanAsync(false);
    private async void OnFilter(object? sender, RoutedEventArgs e) => await Model.ScanAsync(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Model.Cancel();
    private void OnSource(object? sender, RoutedEventArgs e) => Close(Model.Selected?.Source);
    private void OnClose(object? sender, RoutedEventArgs e) => Close();
    private async void OnJson(object? sender, RoutedEventArgs e) => await Export("json");
    private async void OnCsv(object? sender, RoutedEventArgs e) => await Export("csv");

    private async Task Export(string extension)
    {
        if (Model.Report is not { } report) return;
        try
        {
            string text = await Task.Run(() => Encoding.UTF8.GetString(extension == "json" ? report.Json() : report.Csv()));
            if (await EditorExchange.Save(this, "asset-statistics", extension, text))
                Model.Status = "Exported asset statistics.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Model.Status = ex.Message;
        }
    }
}
