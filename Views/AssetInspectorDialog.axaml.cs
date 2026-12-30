using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using JediEdit.Services;

namespace JediEdit.Views;

public sealed partial class AssetInspectorDialog : Window
{
    private AssetInspector Asset => (AssetInspector)DataContext!;
    private CancellationTokenSource? _work;
    private long _page;
    private bool _closing;
    private bool _confirming;

    public AssetInspectorDialog()
    {
        InitializeComponent();
        Opened += async (_, _) =>
        {
            Heading.Text = $"{Asset.Path}  ·  {Asset.Length:N0} B";
            PageCount.Text = $"of {Asset.LastPage + 1:N0}";
            await ShowPageAsync(0);
        };
        Closing += async (_, e) =>
        {
            if (_closing) return;
            if (_work != null)
            {
                e.Cancel = true;
                _work.Cancel();
                return;
            }
            if (!Editor.IsVisible || Editor.Text == Asset.OriginalText) return;
            e.Cancel = true;
            if (_confirming) return;
            _confirming = true;
            _closing = await new ConfirmDialog { Title = "Asset text", Message = "Discard unstaged text edits?", Action = "Discard", IsDestructive = true }
                .ShowDialog<bool>(this);
            _confirming = false;
            if (_closing) Close();
        };
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_work != null) return;
        using var work = new CancellationTokenSource();
        _work = work;
        Navigation.IsEnabled = Edit.IsEnabled = Stage.IsEnabled = Editor.IsEnabled = false;
        Dismiss.Content = "Cancel operation";
        Status.Text = "Reading asset…";
        try { await action(work.Token); }
        catch (OperationCanceledException) { Status.Text = "Operation canceled."; }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            _work = null;
            PageNumber.Text = (_page + 1).ToString();
            Navigation.IsEnabled = Stage.IsEnabled = Editor.IsEnabled = true;
            Edit.IsEnabled = Asset.CanEdit;
            Dismiss.Content = "Close";
        }
    }

    private Task ShowPageAsync(long page) => RunAsync(async token =>
    {
        var asset = Asset;
        Hex.Text = await Task.Run(() => asset.Page(page, token), token);
        Hex.CaretIndex = 0;
        _page = page;
        Previous.IsEnabled = page > 0;
        Next.IsEnabled = page < Asset.LastPage;
        Status.Text = Asset.Hint;
    });

    private async void OnPrevious(object? sender, RoutedEventArgs e) => await ShowPageAsync(_page - 1);
    private async void OnNext(object? sender, RoutedEventArgs e) => await ShowPageAsync(_page + 1);
    private async void OnGo(object? sender, RoutedEventArgs e)
    {
        if (long.TryParse(PageNumber.Text, out long number) && number > 0 && number <= Asset.LastPage + 1)
            await ShowPageAsync(number - 1);
        else Status.Text = $"Enter a page from 1 to {Asset.LastPage + 1}.";
    }

    private void OnPageKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnGo(sender, e);
    }

    private async void OnEdit(object? sender, RoutedEventArgs e)
    {
        await RunAsync(async token =>
        {
            var asset = Asset;
            Editor.Text = await Task.Run(() => asset.ReadText(token), token);
            Navigation.IsVisible = Hex.IsVisible = Edit.IsVisible = false;
            Editor.IsVisible = Stage.IsVisible = true;
            Status.Text = Asset.Hint;
        });
        if (Editor.IsVisible) Editor.Focus();
    }

    private void OnStage(object? sender, RoutedEventArgs e)
    {
        try
        {
            Asset.StageText(Editor.Text ?? "");
            _closing = true;
            Close();
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
