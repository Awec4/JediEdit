using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class Pk3ComparisonDialog : Window
{
    private readonly MainViewModel? _editor;
    private CancellationTokenSource? _operation;

    public Pk3ComparisonDialog()
    {
        InitializeComponent();
        Closing += (_, e) =>
        {
            if (_operation != null)
            {
                e.Cancel = true;
                ViewModel.Status = "Comparison in progress. Wait for it to finish or cancel it, then close.";
            }
        };
    }

    public Pk3ComparisonDialog(MainViewModel editor) : this()
    {
        _editor = editor;
        DataContext = new Pk3ComparisonViewModel(editor.Settings.FileLimits.TextBytes);
    }

    private Pk3ComparisonViewModel ViewModel => (Pk3ComparisonViewModel)DataContext!;

    internal static async Task OpenAsync(MainViewModel vm, Window owner) =>
        await new Pk3ComparisonDialog(vm).ShowDialog(owner);

    private async Task<string?> PickAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose PK3 archive",
            FileTypeFilter = [new FilePickerFileType("PK3") { Patterns = ["*.pk3", "*.PK3"] }]
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async void OnBrowseLeft(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (await PickAsync() is { } path) ViewModel.LeftPath = path;
    }

    private async void OnBrowseRight(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (await PickAsync() is { } path) ViewModel.RightPath = path;
    }

    private async void OnCompare(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_operation != null) return;
        using var operation = new CancellationTokenSource();
        _operation = operation;
        CancelWork.IsVisible = true;
        CompareButton.IsEnabled = false;
        try
        {
            await ViewModel.CompareAsync(operation.Token);
        }
        catch (OperationCanceledException)
        {
            // CompareAsync already reported the cancellation in Status.
        }
        catch (Exception ex)
        {
            ViewModel.Status = ex.Message;
        }
        finally
        {
            CancelWork.IsVisible = false;
            CompareButton.IsEnabled = true;
            _operation = null;
        }
    }

    private async void OnOpenText(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_editor == null || ViewModel.Selected is not { } row) return;
        try
        {
            var entries = await Task.Run(() => ViewModel.CreateTextEntries(row, CancellationToken.None));
            await new ComparisonDialog(_editor, entries.Left, entries.Right).ShowDialog(this);
        }
        catch (Exception ex)
        {
            ViewModel.Status = ex.Message;
        }
    }

    private void OnCancel(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => _operation?.Cancel();

    private void OnClose(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();
}
