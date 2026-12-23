using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

public partial class ViewportWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private PlaybackClock Clock => Viewport.Playback;
    private bool _updatingTimeline;

    public ViewportWindow()
    {
        InitializeComponent();
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectionChanged += (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            TargetInfo.Text = $"{target} shading   ·   {Viewport.GameShading} on the vertex-colour test scene";
        };
        RendererSelector.SelectedItem = Viewport.Target;
        ConfigurePlayback();
        // An unavailable graphics backend can prevent all GL callbacks.
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timeout.Tick += (_, _) =>
        {
            timeout.Stop();
            Status.Text = "No OpenGL frame yet. Check graphics support or reopen the preview.";
        };
        Viewport.StatusChanged += message =>
        {
            timeout.Stop();
            if (Status.Text != message) Status.Text = message;
        };
        Opened += (_, _) =>
        {
            if (Status.Text == "Starting OpenGL…") timeout.Start();
            Viewport.Focus();
        };
        Closed += (_, _) =>
        {
            timeout.Stop();
            _timer.Stop();
        };
    }

    private void ConfigurePlayback()
    {
        Timeline.Maximum = Clock.Duration.TotalSeconds;
        Timeline.ValueChanged += (_, _) =>
        {
            if (_updatingTimeline) return;
            Clock.Seek(TimeSpan.FromSeconds(Timeline.Value));
            RefreshPlayback();
        };
        Loop.IsChecked = Clock.Loop;
        Loop.IsCheckedChanged += (_, _) =>
        {
            Clock.Loop = Loop.IsChecked == true;
            RefreshPlayback();
        };
        double[] rates = [0.25, 0.5, 1, 1.5, 2, 4];
        Speed.ItemsSource = Array.ConvertAll(rates, rate => $"{rate}×");
        Speed.SelectedIndex = Array.IndexOf(rates, Clock.Speed);
        Speed.SelectionChanged += (_, _) =>
        {
            if (Speed.SelectedIndex < 0) return;
            Clock.Speed = rates[Speed.SelectedIndex];
            RefreshPlayback();
        };
        _timer.Tick += (_, _) =>
        {
            Clock.Tick();
            RefreshPlayback();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty || e.Property == WindowStateProperty)
                UpdateVisibility();
        };
        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        Clock.SetSuspended(!IsVisible || WindowState == WindowState.Minimized);
        RefreshPlayback();
    }

    private void TogglePlayback(object? sender, RoutedEventArgs e)
    {
        if (Clock.IsPlaying) Clock.Pause();
        else Clock.Play();
        RefreshPlayback();
    }

    private void RestartPlayback(object? sender, RoutedEventArgs e)
    {
        Clock.Restart();
        RefreshPlayback();
    }

    private void RefreshPlayback()
    {
        _updatingTimeline = true;
        try
        {
            Timeline.Value = Clock.Position.TotalSeconds;
        }
        finally
        {
            _updatingTimeline = false;
        }
        PlayPause.Content = Clock.IsPlaying ? "Pause" : "Play";
        TimeLabel.Text = $"{Clock.Position.TotalSeconds:0.00} / {Clock.Duration.TotalSeconds:0.00} s";
        _timer.IsEnabled = Clock.IsRunning;
        if (IsVisible && WindowState != WindowState.Minimized) Viewport.SamplePlayback();
    }

    private void Reset(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
}
