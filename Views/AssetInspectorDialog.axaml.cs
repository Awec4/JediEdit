using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Interactivity;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class AssetInspectorDialog : Window
{
    private AssetInspector Asset => (AssetInspector)DataContext!;
    private CancellationTokenSource? _work;
    private long _page;
    private bool _closing;
    private bool _confirming;
    private Bitmap? _bitmap;
    private string? _imageInfo;
    private SoundComparisonViewModel? _sounds;
    private SoundWaveformViewModel? _waveform;
    private readonly DispatcherTimer _soundTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };

    public AssetInspectorDialog()
    {
        InitializeComponent();
        TransformValues.TextChanged += (_, _) =>
        {
            if (_candidate == null || _original == null) return;
            _candidate = null;
            StagePng.IsEnabled = false;
            Display(_original);
        };
        Opened += async (_, _) =>
        {
            ShowSize();
            await RunAsync(async token =>
            {
                await LoadPageAsync(0, token);
                var asset = Asset;
                if (asset.SupportsSound && asset.SoundCopies.Count > 0) ShowSound(asset);
                if (!asset.SupportsImage) return;
                var image = await Task.Run(() => asset.ReadImage(token), token);
                token.ThrowIfCancellationRequested();
                _original = image;
                TransformValues.Text = $"0 0 {image.Width} {image.Height} {image.Width} {image.Height} 100";
                Display(image);
                Views.IsVisible = true;
                ShowImage(true);
            });
        };
        Closed += (_, _) =>
        {
            _bitmap?.Dispose();
            _soundTimer.Stop();
            _waveform?.Dispose();
            _sounds?.Dispose();
        };
        _soundTimer.Tick += (_, _) => _sounds?.Player.Tick();
        // A sound must not go on from a window that nobody can see.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && WindowState == WindowState.Minimized ||
                e.Property == IsVisibleProperty && !IsVisible) _sounds?.Player.Stop();
        };
        Closing += async (_, e) =>
        {
            if (_work != null)
            {
                e.Cancel = true;
                _closing = true;
                _work.Cancel();
                return;
            }
            if (_closing) return;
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

    private void ShowSound(AssetInspector asset)
    {
        _sounds = new SoundComparisonViewModel(asset.SoundCopies, asset.Sounds);
        var player = _sounds.Player;
        player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SoundPlayerViewModel.IsPlaying)) _soundTimer.IsEnabled = player.IsPlaying;
        };
        Sound.DataContext = _sounds;
        WaveformPanel.DataContext = _waveform = new(_sounds);
        Waveform.Player = player;
        Sound.IsVisible = true;
        // The buttons below must stay reachable.
        MinHeight = 600;
    }

    private async void OnDiscardSound(object? sender, RoutedEventArgs e)
    {
        if (_work != null || _sounds is not { CanDiscard: true } sounds) return;
        try
        {
            string path = Asset.Path;
            try { Asset.DiscardReplacement(); }
            catch (AssetHistoryLimitException limit)
            {
                if (!await AssetBrowserDialog.ConfirmHistoryAsync(this, limit)) return;
                // Continuing stages the change without returning here, so the open view is out of date.
                Close();
                return;
            }
            // Changing format also changes the path and the set of comparable copies.
            if (Asset.Path != path)
            {
                Close();
                return;
            }
            // The original always follows its staged version.
            int staged = sounds.Copies.IndexOf(sounds.Copies.Single(c => c.Discardable));
            sounds.Remove(sounds.Copies[staged], sounds.Copies[staged + 1]);
            PlaySound.Focus();
            ShowSize();
            await ShowPageAsync(0);
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private void ShowSize()
    {
        Heading.Text = $"{Asset.Path}  ·  {Asset.Length:N0} B";
        PageCount.Text = $"of {Asset.LastPage + 1:N0}";
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => _waveform?.ZoomIn();
    private void OnZoomOut(object? sender, RoutedEventArgs e) => _waveform?.ZoomOut();
    private void OnZoomSelection(object? sender, RoutedEventArgs e) => _waveform?.ShowSelection();
    private void OnZoomAll(object? sender, RoutedEventArgs e) => _waveform?.ShowAll();
    private void OnPlaySound(object? sender, RoutedEventArgs e) => _sounds?.Player.Toggle();

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (_work != null) return;
        using var work = new CancellationTokenSource();
        _work = work;
        Views.IsEnabled = Navigation.IsEnabled = Edit.IsEnabled = Stage.IsEnabled = Editor.IsEnabled = false;
        Dismiss.Content = "Cancel operation";
        Status.Text = "Reading asset…";
        try { await action(work.Token); }
        catch (OperationCanceledException) { Status.Text = "Operation canceled."; }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            _work = null;
            PageNumber.Text = (_page + 1).ToString();
            Views.IsEnabled = Navigation.IsEnabled = Stage.IsEnabled = Editor.IsEnabled = true;
            Edit.IsEnabled = Asset.CanEdit;
            Dismiss.Content = "Close";
            if (_closing) Close();
        }
    }

    private InspectorImage? _original, _candidate;

    private void Display(InspectorImage image)
    {
        _bitmap?.Dispose();
        var pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
        try
        {
            _bitmap = new Bitmap(PixelFormat.Rgba8888, AlphaFormat.Unpremul,
                pin.AddrOfPinnedObject(), new(image.Width, image.Height), new(96, 96), image.Width * 4);
        }
        finally { pin.Free(); }
        _imageInfo = $"{image.Width} × {image.Height} px · {(image.Transparent ? "Transparency" : "Opaque")}";
        Preview.Source = _bitmap;
        Status.Text = _imageInfo;
    }

    private void OnPreviewPng(object? sender, RoutedEventArgs e)
    {
        try
        {
            StagePng.IsEnabled = false;
            _candidate = null;
            string[] values = (TransformValues.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (values.Length != 7) throw new FormatException("Enter seven integers.");
            var n = Array.ConvertAll(values, int.Parse);
            if (_original is { } original && n[0] == 0 && n[1] == 0 &&
                n[2] == original.Width && n[3] == original.Height && n[4] == n[2] && n[5] == n[3] && n[6] == 100)
            {
                Display(original);
                Status.Text = "No change to preview.";
                return;
            }
            _candidate = AssetInspector.Transform(_original!, n[0], n[1], n[2], n[3], n[4], n[5], n[6]);
            Display(_candidate);
            StagePng.IsEnabled = true;
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private void OnResetPng(object? sender, RoutedEventArgs e)
    {
        if (_original is not { } image) return;
        _candidate = null;
        StagePng.IsEnabled = false;
        TransformValues.Text = $"0 0 {image.Width} {image.Height} {image.Width} {image.Height} 100";
        Display(image);
    }

    private void OnStagePng(object? sender, RoutedEventArgs e)
    {
        if (_candidate == null) return;
        try { Asset.StagePng(_candidate); Close(); }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private void ShowImage(bool image)
    {
        PngTools.IsVisible = image && Asset.CanEditPng;
        Zoom.IsVisible = CanvasScroll.IsVisible = image;
        Navigation.IsVisible = Hex.IsVisible = Edit.IsVisible = !image;
        Status.Text = image ? _imageInfo : Asset.Hint;
    }

    private void OnImage(object? sender, RoutedEventArgs e) => ShowImage(true);
    private void OnHex(object? sender, RoutedEventArgs e) => ShowImage(false);
    private void OnFit(object? sender, RoutedEventArgs e) => SetZoom(true);
    private void OnActualSize(object? sender, RoutedEventArgs e) => SetZoom(false);

    private void SetZoom(bool fit)
    {
        CanvasScroll.HorizontalScrollBarVisibility = CanvasScroll.VerticalScrollBarVisibility =
            fit ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        Preview.Stretch = fit ? Stretch.Uniform : Stretch.None;
        CanvasScroll.Offset = default;
    }

    private Task ShowPageAsync(long page) => RunAsync(token => LoadPageAsync(page, token));

    private async Task LoadPageAsync(long page, CancellationToken token)
    {
        var asset = Asset;
        Hex.Text = await Task.Run(() => asset.Page(page, token), token);
        Hex.CaretIndex = 0;
        _page = page;
        Previous.IsEnabled = page > 0;
        Next.IsEnabled = page < Asset.LastPage;
        Status.Text = Asset.Hint;
    }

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
            Views.IsVisible = Navigation.IsVisible = Hex.IsVisible = Edit.IsVisible = false;
            Editor.IsVisible = Stage.IsVisible = true;
            Status.Text = Asset.Hint;
        });
        if (Editor.IsVisible) Editor.Focus();
    }

    private async void OnStage(object? sender, RoutedEventArgs e)
    {
        try
        {
            try { Asset.StageText(Editor.Text ?? ""); }
            catch (AssetHistoryLimitException limit)
            {
                if (!await AssetBrowserDialog.ConfirmHistoryAsync(this, limit)) return;
            }
            _closing = true;
            Close();
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        if (_work != null) _work.Cancel();
        else Close();
    }
}
