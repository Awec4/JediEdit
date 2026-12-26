using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    private CompiledMaterial? _material;
    private MaterialPreview? _preview;
    private bool _openingPreview;
    private PreparedMaterial? _prepared;
    private CancellationTokenSource? _loading;
    private int _displayedFrame = -1;

    public ViewportWindow()
    {
        InitializeComponent();
        ShapeSelector.ItemsSource = Enum.GetValues<PreviewShape>();
        ShapeSelector.SelectedItem = PreviewShape.Plane;
        ShapeSelector.SelectionChanged += (_, _) => UpdateShape();
        Tile.IsCheckedChanged += (_, _) => UpdateShape();
        Turntable.IsCheckedChanged += (_, _) => RefreshPlayback();
        PassSelector.SelectionChanged += (_, _) => UpdateShape();
        Solo.IsCheckedChanged += (_, _) => UpdateShape();
        Glow.IsCheckedChanged += (_, _) => UpdateShape();
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectionChanged += async (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            UpdateTargetInfo();
            if (_openingPreview || _preview is not { } preview || preview.For(target).Material == _material) return;
            int pass = PassSelector.SelectedIndex;
            int stage = _material != null && pass >= 0 ? _material.Passes[pass].Stage : preview.Stage;
            await SetMaterialAsync(preview.For(target).Material, preview.Textures, stage);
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
            _loading?.Cancel();
            timeout.Stop();
            _timer.Stop();
        };
    }

    private void UpdateTargetInfo()
    {
        if (_material == null)
        {
            TargetInfo.Text = $"{Viewport.Target} shading   ·   {Viewport.GameShading} on the vertex-colour test scene";
            return;
        }
        int count = _material.Passes.Count;
        string display = Solo.IsChecked == true ? "Solo stage"
            : count == 1 ? "1 pass" : $"{count} passes in shader order";
        string support = string.IsNullOrEmpty(Warnings.Text) ? "Approximate preview" : "Partial preview";
        TargetInfo.Text = $"{Viewport.Target}   ·   {support}   ·   {display}";
        if (_material.Passes.Any(p => p.Lighting != null)) TargetInfo.Text += "   ·   Experimental lighting";
        if (_material.Faces == VisibleFaces.Back && ShapeSelector.SelectedItem is PreviewShape.Plane)
            TargetInfo.Text += "   ·   Orbit behind the plane to see its back face.";
        if (_preview?.For(Viewport.Target) is { } version)
            TargetInfo.Text += $"{Environment.NewLine}{version.Source}" + (version.Note.Length == 0 ? "" : $"   ·   {version.Note}");
    }

    /// <summary>Opens the selected definition, in a renderer that reads its file if the current one does not.</summary>
    public Task SetPreviewAsync(MaterialPreview preview)
    {
        _preview = preview;
        if (!preview.For(Viewport.Target).IsSelected)
        {
            _openingPreview = true;
            try { RendererSelector.SelectedItem = preview.OwnTarget; }
            finally { _openingPreview = false; }
        }
        return SetMaterialAsync(preview.For(Viewport.Target).Material, preview.Textures, preview.Stage);
    }

    private async Task SetMaterialAsync(CompiledMaterial material, TextureLoader textures, int stage)
    {
        if (material.Passes.Count == 0) throw new ArgumentException("A texture pass is required.", nameof(material));
        Title = $"JediEdit · {material.Name}";
        MinWidth = 520;
        MinHeight = 520;
        if (_material == null)
            Turntable.IsChecked = !material.Passes.Any(p => p.Animation != null || p.RgbWave != null ||
                p.AlphaWave != null || !p.Modifiers.IsEmpty);
        _material = material;
        Clock.SetDuration(material.Duration);
        _loading?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        _prepared = null;
        Glow.IsVisible = material.Passes.Any(p => p.Glow);
        LightPanel.IsVisible = material.Passes.Any(p => p.Lighting != null);
        LightingInputs.IsVisible = false;
        Solo.IsChecked = false;
        MaterialPanel.IsVisible = true;
        UpdateTargetInfo();
        PassSelector.SelectedIndex = -1;
        PassSelector.ItemsSource = material.Passes.Select(p => p.Label).ToArray();
        PassSelector.SelectedIndex = material.Passes.Select((p, i) => (p.Stage, Index: i))
            .FirstOrDefault(p => p.Stage == stage).Index;
        Warnings.Text = string.Join(Environment.NewLine, _material.Diagnostics);
        RefreshPlayback();
        Loading.IsVisible = true;
        try
        {
            var prepared = await Task.Run(() => MaterialCompiler.Prepare(material, textures, loading.Token));
            if (loading.IsCancellationRequested) return;
            _prepared = prepared;
            var issues = prepared.Passes.ToArray().Where(p => p.Diagnostic != null)
                .Select(p => $"Stage {p.Definition.Stage}: {p.Diagnostic}");
            Warnings.Text = string.Join(Environment.NewLine, material.Diagnostics.Concat(issues).Distinct());
            UpdateShape();
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!loading.IsCancellationRequested) Warnings.Text = $"Unable to load material: {ex.Message}";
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

    private void UpdateShape()
    {
        int index = PassSelector.SelectedIndex;
        if (_material == null || index < 0 || index >= _material.Passes.Count) return;
        _displayedFrame = -1;
        Glow.IsEnabled = Solo.IsChecked != true || _material.Passes[index].Glow;
        UpdateImagePath();
        UpdateTargetInfo();
        if (_prepared != null && ShapeSelector.SelectedItem is PreviewShape shape)
        {
            LightingInputs.Text = _prepared.Passes.Span[index].Lighting?.Summary;
            LightingInputs.IsVisible = !string.IsNullOrEmpty(LightingInputs.Text);
            var surface = Solo.IsChecked == true ? _prepared.Solo(index) : _prepared;
            if (Glow.IsChecked != true) surface = surface with { GlowEnabled = false };
            Viewport.SetPreview(surface, shape, Tile.IsChecked == true);
        }
    }

    private void UpdateImagePath()
    {
        int index = PassSelector.SelectedIndex;
        if (_material == null || index < 0 || index >= _material.Passes.Count) return;
        var pass = _material.Passes[index];
        int frame = pass.Animation?.FrameAt(Clock.Position) ?? 0;
        if (frame == _displayedFrame) return;
        _displayedFrame = frame;
        string path = pass.Animation == null ? pass.Path
            : $"Frame {frame + 1}/{pass.Animation.Paths.Count}   ·   {pass.Animation.Paths[frame]}";
        ImagePath.Text = path;
        ImagePath.SetValue(ToolTip.TipProperty, path);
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
        UpdateImagePath();
        if (IsVisible && WindowState != WindowState.Minimized)
            Viewport.SamplePlayback(_material == null || Turntable.IsChecked == true);
    }

    private void Reset(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
}
