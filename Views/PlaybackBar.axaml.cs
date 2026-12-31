using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

/// <summary>Timeline and playback controls of a <see cref="PreviewViewport"/>. Playback waits while they are hidden.</summary>
public partial class PlaybackBar : UserControl
{
    private const string Starting = "Starting OpenGL…";

    public static readonly StyledProperty<object?> ExtraProperty =
        AvaloniaProperty.Register<PlaybackBar, object?>(nameof(Extra));

    /// <summary>More controls for the same row.</summary>
    public object? Extra { get => GetValue(ExtraProperty); set => SetValue(ExtraProperty, value); }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    // An unavailable graphics backend can prevent all GL callbacks.
    private readonly DispatcherTimer _timeout = new() { Interval = TimeSpan.FromSeconds(5) };
    private Visual[] _ancestors = [];
    private PreviewViewport? _viewport;
    private TextBlock? _status;
    private Func<bool> _rotate = () => false;
    private bool _updating;
    private bool _drawn;

    public event Action? Refreshed;
    private PlaybackClock Clock => _viewport!.Playback;

    public PlaybackBar()
    {
        InitializeComponent();
        SizeChanged += (_, e) => CameraHint.IsVisible = e.NewSize.Width >= 620;
    }

    public void Attach(PreviewViewport viewport, TextBlock status, double[] rates, double step, Func<bool> rotate)
    {
        (_viewport, _status, _rotate) = (viewport, status, rotate);
        viewport.ComparisonChanged += () =>
        {
            Timeline.IsEnabled = PlayPause.IsEnabled = RestartButton.IsEnabled =
                Speed.IsEnabled = Loop.IsEnabled = !viewport.HoldingReference;
            Refresh();
        };
        status.Text = Starting;
        viewport.StatusChanged += message =>
        {
            _drawn = true;
            _timeout.Stop();
            if (status.Text != message) status.Text = message;
        };
        _timeout.Tick += (_, _) =>
        {
            _timeout.Stop();
            status.Text = "No OpenGL frame yet. Check graphics support or reopen the preview.";
        };

        (Timeline.SmallChange, Timeline.LargeChange) = (step, step * 10);
        Timeline.ValueChanged += (_, _) =>
        {
            if (_updating) return;
            Clock.Seek(TimeSpan.FromSeconds(Timeline.Value));
            Refresh();
        };
        Loop.IsChecked = Clock.Loop;
        Loop.IsCheckedChanged += (_, _) =>
        {
            Clock.Loop = Loop.IsChecked == true;
            Refresh();
        };
        Speed.ItemsSource = Array.ConvertAll(rates, rate => $"{rate}×");
        Speed.SelectedIndex = Array.IndexOf(rates, Clock.Speed);
        Speed.SelectionChanged += (_, _) =>
        {
            if (Speed.SelectedIndex < 0) return;
            Clock.Speed = rates[Speed.SelectedIndex];
            Refresh();
        };
        _timer.Tick += (_, _) =>
        {
            Clock.Tick();
            Refresh();
        };
        UpdateHost();
    }

    private bool IsShown => this.IsAttachedToVisualTree() && IsEffectivelyVisible &&
        TopLevel.GetTopLevel(this) is not Window { WindowState: WindowState.Minimized };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ancestors = this.GetSelfAndVisualAncestors().ToArray();
        foreach (var ancestor in _ancestors) ancestor.PropertyChanged += HostChanged;
        UpdateHost();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        foreach (var ancestor in _ancestors) ancestor.PropertyChanged -= HostChanged;
        _ancestors = [];
        UpdateHost();
    }

    private void HostChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty) UpdateHost();
    }

    private void UpdateHost()
    {
        if (_viewport == null) return;
        bool shown = IsShown;
        Clock.SetSuspended(!shown);
        if (!shown) _timeout.Stop();
        else if (!_drawn && _status!.Text == Starting) _timeout.Start();
        Refresh();
    }

    private async void FreezeReference(object? sender, RoutedEventArgs e)
    {
        Capture.Flyout?.Hide();
        if (_viewport != null) await _viewport.FreezeReferenceAsync();
    }

    private void ClearReference(object? sender, RoutedEventArgs e)
    {
        Capture.Flyout?.Hide();
        _viewport?.ClearReference();
    }

    private async void SaveImage(object? sender, RoutedEventArgs e) => await CaptureImageAsync(false);
    private async void CopyImage(object? sender, RoutedEventArgs e) => await CaptureImageAsync(true);

    private async Task CaptureImageAsync(bool copy)
    {
        if (_viewport == null) return;
        Capture.Flyout?.Hide();
        Capture.IsEnabled = false;
        try
        {
            await MainView.CaptureImageAsync(_viewport, Extra == null ? "material" : "effect", copy,
                () => FreezeAsync(Clock, Refresh, () => _viewport.CaptureAsync(false)));
        }
        finally { Capture.IsEnabled = true; }
    }

    internal static async Task<byte[]> FreezeAsync(PlaybackClock clock, Action refresh, Func<Task<byte[]>> capture)
    {
        var position = clock.Position;
        bool playing = clock.IsPlaying;
        clock.Pause();
        clock.Seek(position);
        try
        {
            refresh();
            return await capture();
        }
        finally
        {
            if (playing && clock.Position == position) clock.Play();
            refresh();
        }
    }

    private void TogglePlayback(object? sender, RoutedEventArgs e)
    {
        if (Clock.IsPlaying) Clock.Pause();
        else Clock.Play();
        Refresh();
    }

    private void RestartPlayback(object? sender, RoutedEventArgs e)
    {
        Clock.Restart();
        Refresh();
    }

    /// <summary>Changes the length and keeps playing, also when the position is past the new end.</summary>
    public void SetDuration(TimeSpan duration)
    {
        bool playing = Clock.IsPlaying;
        Clock.SetDuration(duration);
        if (playing && !Clock.IsPlaying) Clock.Restart();
    }

    public void Refresh()
    {
        if (_viewport == null) return;
        _updating = true;
        try
        {
            Timeline.Maximum = Clock.Duration.TotalSeconds;
            Timeline.Value = Clock.Position.TotalSeconds;
        }
        finally
        {
            _updating = false;
        }

        PlayPause.Content = Clock.IsPlaying ? "Pause" : "Play";
        TimeLabel.Text = $"{Clock.Position.TotalSeconds:0.00} / {Clock.Duration.TotalSeconds:0.00} s";
        _timer.IsEnabled = Clock.IsRunning;
        Refreshed?.Invoke();
        if (IsShown) _viewport.SamplePlayback(_rotate());
    }
}
