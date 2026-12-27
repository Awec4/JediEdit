using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.Views;

/// <summary>A primitive in the list of the preview. Its switches never reach the document.</summary>
public sealed class EffectComponent(EffectPrimitive primitive) : ReactiveObject
{
    private bool _isShown = true;
    private bool _isSolo;

    public string Label => primitive.Label;
    public string SoloName => $"Solo {primitive.Label}";
    public string Note { get; } = EffectMaterials.Limitations(primitive);
    public bool HasNote => Note.Length > 0;
    public bool CanShow => primitive.IsDrawn;

    public bool IsShown
    {
        get => _isShown && CanShow;
        set => this.RaiseAndSetIfChanged(ref _isShown, value);
    }

    public bool IsSolo
    {
        get => _isSolo;
        set => this.RaiseAndSetIfChanged(ref _isSolo, value);
    }
}

/// <summary>Plays an effect. Every control changes only this window.</summary>
public partial class EffectPreviewWindow : Window
{
    /// <summary>Empty time after the last copy, so that the end is visible before the effect starts again.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private PlaybackClock Clock => Viewport.Playback;
    private EffectPreview? _preview;
    private EffectMaterials? _materials;
    private EffectScene? _scene;
    private EffectComponent[] _components = [];
    private float _extent;
    private bool _updatingTimeline;
    private bool _updatingSolo;
    private CancellationTokenSource? _loading;

    public EffectPreviewWindow()
    {
        InitializeComponent();
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectedItem = Viewport.Target;
        RendererSelector.SelectionChanged += async (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            if (_preview != null) await LoadAsync();
        };
        Repeat.IsCheckedChanged += (_, _) => CreateScene();
        Seed.ValueChanged += (_, _) => CreateScene();
        Floor.IsCheckedChanged += (_, _) => UpdateVisible();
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
            _loading?.Cancel();
            timeout.Stop();
            _timer.Stop();
        };
    }

    /// <summary>Opens an effect. For the effect that is already open, this keeps hidden primitives, seed and time.</summary>
    public Task SetEffectAsync(EffectPreview preview)
    {
        bool refresh = _preview is { } last && last.Name == preview.Name && last.Profile == preview.Profile;
        var old = refresh ? _components.ToDictionary(c => c.Label) : [];
        _preview = preview;
        // The materials belong to the last effect. Until the new ones are loaded there is nothing to play.
        _materials = null;
        _scene = null;
        Title = $"JediEdit · {preview.Name}";
        foreach (var component in _components) component.PropertyChanged -= OnComponentChanged;
        _components = [.. preview.Effect.Primitives.Select(p => new EffectComponent(p)
        {
            IsShown = old.GetValueOrDefault(p.Label)?.IsShown != false || !old[p.Label].CanShow,
            IsSolo = old.GetValueOrDefault(p.Label)?.IsSolo == true
        })];
        foreach (var component in _components) component.PropertyChanged += OnComponentChanged;
        Components.ItemsSource = _components;
        Repeat.SetValue(ToolTip.TipProperty, $"Play the effect again every {preview.Effect.RepeatDelay} ms, as an effect that loops on a map");
        if (!refresh)
        {
            Seed.Value = 0;
            Repeat.IsChecked = false;
            Floor.IsChecked = preview.Effect.Primitives.Any(p => p.Type == EffectPrimitiveType.Light);
            Clock.Restart();
        }

        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        var (effect, profile) = (_preview!.Effect, _preview.Profile);
        _loading?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        Loading.IsVisible = true;
        Warnings.Text = "";
        try
        {
            var materials = EffectMaterials.PrepareAsync(effect, profile, Viewport.Target, loading.Token);
            var extent = Task.Run(() => EffectScene.FindExtent(effect), loading.Token);
            await Task.WhenAll(materials, extent);
            if (loading.IsCancellationRequested) return;
            (_materials, _extent) = (await materials, await extent);
            Warnings.Text = string.Join(Environment.NewLine, _materials.Warnings);
            CreateScene();
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!loading.IsCancellationRequested) Warnings.Text = $"Unable to load effect: {ex.Message}";
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                Loading.IsVisible = false;
            }
        }
    }

    private void CreateScene()
    {
        if (_preview == null || _materials == null) return;
        _scene = new(_preview.Effect, _materials, _extent, (int)(Seed.Value ?? 0), Repeat.IsChecked == true);
        var end = _scene.Duration + Rest;
        Clock.SetDuration(end < EffectSimulator.MaxDuration ? end : EffectSimulator.MaxDuration);
        Viewport.SetEffect(_scene);
        UpdateVisible();
    }

    private void OnComponentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_updatingSolo) return;
        if (sender is EffectComponent { IsSolo: true } solo && e.PropertyName == nameof(EffectComponent.IsSolo))
        {
            _updatingSolo = true;
            try
            {
                foreach (var other in _components.Where(c => c != solo)) other.IsSolo = false;
            }
            finally
            {
                _updatingSolo = false;
            }
        }

        UpdateVisible();
    }

    private void UpdateVisible()
    {
        if (_scene == null) return;
        var solo = _components.FirstOrDefault(c => c.IsSolo);
        for (int i = 0; i < _components.Length; i++)
            _scene.SetVisible(i, solo == null ? _components[i].IsShown : _components[i] == solo);
        _scene.ShowFloor = Floor.IsChecked == true;
        int drawn = _components.Count(c => c.CanShow);
        Info.Text = $"{Viewport.Target}   ·   Approximate preview   ·   " +
            (solo != null ? $"Only {solo.Label}" : $"{_components.Count(c => c.IsShown)} of {_components.Length} primitives shown") +
            (drawn < _components.Length ? $"   ·   {_components.Length - drawn} cannot be shown" : "");
        RefreshPlayback();
    }

    private void ConfigurePlayback()
    {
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
        double[] rates = [0.1, 0.25, 0.5, 1, 2];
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
            if (e.Property == IsVisibleProperty || e.Property == WindowStateProperty) UpdatePlaybackHost();
        };
        UpdatePlaybackHost();
    }

    private void UpdatePlaybackHost()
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
            Timeline.Maximum = Clock.Duration.TotalSeconds;
            Timeline.Value = Clock.Position.TotalSeconds;
        }
        finally
        {
            _updatingTimeline = false;
        }
        PlayPause.Content = Clock.IsPlaying ? "Pause" : "Play";
        TimeLabel.Text = $"{Clock.Position.TotalSeconds:0.00} / {Clock.Duration.TotalSeconds:0.00} s";
        _timer.IsEnabled = Clock.IsRunning;
        if (IsVisible && WindowState != WindowState.Minimized) Viewport.SamplePlayback(rotate: false);
    }

    private void Reset(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
}
