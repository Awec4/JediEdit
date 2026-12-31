using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

/// <summary>Shows a material on a test shape. Every control changes only the preview.</summary>
public partial class MaterialPlayer : UserControl
{
    private PlaybackClock Clock => Viewport.Playback;
    private CompiledMaterial? _material;
    /// <summary>The last material that was asked for. A refresh is only displayed once its images are ready.</summary>
    private MaterialPreview? _requested;
    private MaterialPreview? _preview;
    /// <summary>What the user picked. A material that this renderer reads from another file opens in its own one.</summary>
    private GameRenderer _chosenTarget;
    private bool _turntableChosen;
    private bool _settingTurntable;
    private bool _openingPreview;
    private PreparedMaterial? _prepared;
    private CancellationTokenSource? _loading;
    private readonly HashSet<int> _muted = [];
    private int _displayedFrame = -1;

    public MaterialPlayer()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Options.MaxHeight = Math.Clamp(e.NewSize.Height - 210, 60, Math.Max(60, e.NewSize.Height * .5));
        ShapeSelector.ItemsSource = new object[] { PreviewShape.Plane, PreviewShape.Sphere, PreviewShape.Cube, "Model" };
        ShapeSelector.SelectedItem = PreviewShape.Plane;
        ShapeSelector.SelectionChanged += (_, _) =>
        {
            _hit = null;
            ModelPanel.IsVisible = ShapeSelector.SelectedItem is string;
            Tile.IsEnabled = !ModelPanel.IsVisible;
            if (ModelPanel.IsVisible) GeometryPath.ItemsSource = _requested?.Profile?.Assets.GetModelPaths();
            UpdateShape();
        };
        GeometryPath.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutoCompleteBox.TextProperty) GeometryLoading = LoadGeometryAsync();
        };
        Tile.IsCheckedChanged += (_, _) => { _hit = null; UpdateShape(); };
        Turntable.IsCheckedChanged += (_, _) =>
        {
            _turntableChosen |= !_settingTurntable;
            Playback.Refresh();
        };
        PassSelector.SelectionChanged += (_, _) => UpdateShape();
        Solo.IsCheckedChanged += (_, _) =>
        {
            if (Solo.IsChecked == true) Through.IsChecked = false;
            PassList.IsEnabled = Solo.IsChecked != true;
            UpdateShape();
        };
        Through.IsCheckedChanged += (_, _) =>
        {
            if (Through.IsChecked == true) Solo.IsChecked = false;
            UpdateShape();
        };
        Glow.IsCheckedChanged += (_, _) => UpdateShape();
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectionChanged += async (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            UpdateTargetInfo();
            if (_openingPreview) return;
            _chosenTarget = target;
            if (_requested is not { } preview || preview.For(target).Material == _material) return;
            await SetMaterialAsync(preview, SelectedStage ?? preview.Stage, keepPicture: false);
        };
        RendererSelector.SelectedItem = Viewport.Target;
        _chosenTarget = Viewport.Target;
        InputChannel.ItemsSource = Enum.GetValues<StageInput>();
        InputChannel.SelectedIndex = 0;
        InputChannel.SelectionChanged += (_, _) => UpdateShape();
        GridOverlay.IsCheckedChanged += (_, _) => UpdateShape();
        Synthetic.IsCheckedChanged += (_, _) => UpdateShape();
        Viewport.ComparisonChanged += () => UpdateMapButtons();
        PreviousMap.Click += (_, _) => StepMap(-1);
        NextMap.Click += (_, _) => StepMap(1);
        Viewport.Picked += hit => { _hit = hit; UpdateCoordinates(); };
        Playback.Refreshed += () =>
        {
            UpdateImagePath();
            UpdateCoordinates();
        };
        Playback.Attach(Viewport, Status, [0.25, 0.5, 1, 1.5, 2, 4], 0.1, () => Turntable.IsChecked == true);
    }

    internal event Action<PreviewWarning[]>? WarningsChanged;

    public void FocusView() => Viewport.Focus();
    private CancellationTokenSource? _geometryRequest;
    private ReadOnlyMemory<PreviewVertex> _geometry;
    private float _geometryScale = 1;
    internal Task GeometryLoading { get; private set; } = Task.CompletedTask;

    public void CancelLoading()
    {
        _loading?.Cancel();
        _geometryRequest?.Cancel();
    }

    private async Task LoadGeometryAsync()
    {
        _geometryRequest?.Cancel();
        _hit = null;
        _geometry = default;
        UpdateShape();
        string path = GeometryPath.Text?.Trim() ?? "";
        GeometryStatus.Text = "Choose a model to apply this material to all visible surfaces.";
        if (_requested?.Profile is not { } profile || !AssetIndex.IsPreviewModel(path)) return;
        using var request = new CancellationTokenSource();
        _geometryRequest = request;
        GeometryStatus.Text = "Loading model…";
        try
        {
            var scene = await Task.Run(() => ModelPreviewScene.ShaderGeometry(new(profile), path, request.Token), request.Token);
            if (request.IsCancellationRequested) return;
            _geometryScale = scene.EffectScale;
            _geometry = scene.Vertices;
            GeometryStatus.Text = scene.Vertices.IsEmpty ? "No drawable triangles." : "First pose · All visible surfaces";
            UpdateShape();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) GeometryStatus.Text = $"Cannot preview model. {ex.Message}";
        }
        finally
        {
            if (_geometryRequest == request) _geometryRequest = null;
        }
    }

    private int? SelectedStage => _material != null && PassSelector.SelectedIndex is >= 0 and var pass && pass < _material.Passes.Count
        ? _material.Passes[pass].Stage : null;

    private void UpdateTargetInfo()
    {
        if (_material == null) return;
        int count = _material.Passes.Count;
        string display = Solo.IsChecked == true ? "Solo stage"
            : Through.IsChecked == true ? $"Through stage {SelectedStage}"
            : count == 1 ? "1 pass" : $"{count} passes in shader order";
        if (Solo.IsChecked != true && _muted.Count > 0) display += $" · {_muted.Count} muted";
        string support = string.IsNullOrEmpty(Warnings.Text) ? "Approximate preview" : "Partial preview";
        TargetInfo.Text = $"{Viewport.Target}   ·   {support}   ·   {display}";
        if (_material.Passes.Any(p => p.Lighting != null)) TargetInfo.Text += "   ·   Experimental lighting";
        if (_material.Faces == VisibleFaces.Back && ShapeSelector.SelectedItem is PreviewShape.Plane)
            TargetInfo.Text += "   ·   Orbit behind the plane to see its back face.";
        if (_preview?.For(Viewport.Target) is { } version)
            TargetInfo.Text += $"{Environment.NewLine}{version.Source}" + (version.Note.Length == 0 ? "" : $"   ·   {version.Note}");
    }

    /// <summary>Opens the selected definition, in a renderer that reads its file if the chosen one does not. A new
    /// version of the material that is already open keeps the renderer, stage, Solo and time.</summary>
    public Task SetPreviewAsync(MaterialPreview preview)
    {
        var last = _requested;
        _requested = preview;
        if (last?.Profile != preview.Profile || last?.Source != preview.Source) Viewport.ClearReference();
        if (last?.Profile != preview.Profile)
        {
            _geometryRequest?.Cancel();
            _geometry = default;
            GeometryPath.CategorySource = Services.AssetCategorySource.For(preview.Profile?.Assets, "modelPath");
            GeometryPath.Text = "";
            GeometryPath.ItemsSource = ModelPanel.IsVisible ? preview.Profile?.Assets.GetModelPaths() : null;
            UpdateShape();
        }
        if (last is { Source: { } source } old && source == preview.Source && old.Textures == preview.Textures)
            return SetMaterialAsync(preview, (old.Stage == preview.Stage ? SelectedStage : null) ?? preview.Stage,
                keepPicture: _prepared != null);

        _openingPreview = true;
        try { RendererSelector.SelectedItem = preview.For(_chosenTarget).IsSelected ? _chosenTarget : preview.OwnTarget; }
        finally { _openingPreview = false; }
        Clock.Seek(TimeSpan.Zero);
        return SetMaterialAsync(preview, preview.Stage, keepPicture: false);
    }

    private void Display(MaterialPreview preview, CompiledMaterial material, int stage)
    {
        _preview = preview;
        if (!_turntableChosen)
        {
            _settingTurntable = true;
            Turntable.IsChecked = material.Bulges.IsEmpty && !material.Passes.Any(p => p.Animation != null || p.RgbWave != null ||
                p.AlphaWave != null || !p.Modifiers.IsEmpty);
            _settingTurntable = false;
        }
        _material = material;
        _muted.RemoveWhere(n => !material.Passes.Any(p => p.Stage == n));
        PassList.Children.Clear();
        int order = 0;
        foreach (var pass in material.Passes)
        {
            var mute = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = $"Mute pass {++order} · Stage {pass.Stage} · {pass.Blend.Source} / {pass.Blend.Destination}" +
                        $" · Depth {pass.Depth} · Write {(pass.WriteDepth ? "on" : "off")}",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                IsChecked = _muted.Contains(pass.Stage)
            };
            Avalonia.Automation.AutomationProperties.SetName(mute, $"Mute stage {pass.Stage}");
            mute.IsCheckedChanged += (_, _) =>
            {
                if (mute.IsChecked == true) _muted.Add(pass.Stage);
                else _muted.Remove(pass.Stage);
                UpdateShape();
            };
            PassList.Children.Add(mute);
        }
        _prepared = null;
        Playback.SetDuration(material.Duration);
        Glow.IsVisible = material.Passes.Any(p => p.Glow);
        LightPanel.IsVisible = material.Passes.Any(p => p.Lighting != null);
        LightingInputs.IsVisible = false;
        MaterialPanel.IsVisible = true;
        PassSelector.SelectedIndex = -1;
        PassSelector.ItemsSource = material.Passes.Select(p => p.Label).ToArray();
        PassSelector.SelectedIndex = material.Passes.Select((p, i) => (p.Stage, Index: i))
            .FirstOrDefault(p => p.Stage == stage).Index;
        Warnings.Text = string.Join(Environment.NewLine, material.Diagnostics);
        UpdateTargetInfo();
        Playback.Refresh();
    }

    private async Task SetMaterialAsync(MaterialPreview preview, int stage, bool keepPicture)
    {
        var material = preview.For(Viewport.Target).Material;
        var textures = preview.Textures;
        _loading?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        try
        {
            if (material.Passes.Count == 0)
            {
                _preview = preview;
                _material = null;
                _prepared = null;
                PassSelector.ItemsSource = null;
                PassList.Children.Clear();
                MaterialPanel.IsVisible = Playback.IsVisible = Viewport.IsVisible = false;
                TargetInfo.Text = $"{Viewport.Target} · No supported texture stages.";
                Warnings.Text = string.Join(Environment.NewLine, material.Diagnostics);
                WarningsChanged?.Invoke(preview.For(Viewport.Target).Stages.Where(s => s.Message.Length > 0).ToArray());
                return;
            }
            Playback.IsVisible = Viewport.IsVisible = true;
            if (!keepPicture)
            {
                Solo.IsChecked = Through.IsChecked = false;
                _muted.Clear();
                Display(preview, material, stage);
            }
            Loading.IsVisible = !keepPicture;
            var prepared = await Task.Run(() => MaterialCompiler.Prepare(material, textures, loading.Token));
            if (loading.IsCancellationRequested) return;
            if (keepPicture)
            {
                bool solo = Solo.IsChecked == true && material.Passes.Any(p => p.Stage == stage);
                Display(preview, material, stage);
                Solo.IsChecked = solo;
            }
            _prepared = prepared;
            var issues = prepared.Passes.ToArray().Where(p => p.Diagnostic != null)
                .Select(p => $"Stage {p.Definition.Stage}: {p.Diagnostic}");
            Warnings.Text = string.Join(Environment.NewLine, material.Diagnostics.Concat(issues).Distinct());
            var stages = preview.For(Viewport.Target).Stages;
            var links = stages.Where(s => s.Message.Length > 0).ToList();
            foreach (var pass in prepared.Passes.Span)
                if (pass.Diagnostic != null && stages.ElementAtOrDefault(pass.Definition.Stage - 1) is { } source)
                    links.Add(source with { Message = pass.Diagnostic });
            WarningsChanged?.Invoke(links.ToArray());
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

    private TriangleHit? _hit;
    private StageInput Channel => InputChannel.SelectedItem is StageInput selected ? selected : StageInput.Composite;

    private void UpdateMapButtons() => PreviousMap.IsEnabled = NextMap.IsEnabled =
        !Viewport.HoldingReference && SelectedStage != null && _material!.Passes[PassSelector.SelectedIndex].Animation != null;

    private void StepMap(int direction)
    {
        if (SelectedStage == null || _material!.Passes[PassSelector.SelectedIndex].Animation is not { } map) return;
        int frame = map.FrameAt(Clock.Position) + direction;
        int count = map.Paths.Count;
        frame = map.OneShot ? Math.Clamp(frame, 0, count - 1) : (frame + count) % count;
        Clock.Pause();
        Clock.Seek(TimeSpan.FromTicks((long)Math.Ceiling(frame * TimeSpan.TicksPerSecond / map.FramesPerSecond)));
        Playback.Refresh();
    }

    private void UpdateCoordinates()
    {
        if (_prepared == null || SelectedStage == null) return;
        var pass = _prepared.Passes.Span[PassSelector.SelectedIndex];
        var unsupported = _material!.StageDiagnostics.TryGetValue(pass.Definition.Stage, out var notes)
            && notes.Any(n => n.Contains("base UVs", StringComparison.Ordinal));
        string note = unsupported ? "Unsupported coordinate source · using base UVs. " : "";
        string label = "Ctrl+click a triangle to inspect its UVs.";
        if (_hit is { } pick)
        {
            var uv = pass.Sample(Clock.Position).Transform(pick.UV, pick.Position);
            var addressed = StageInspection.Address(uv, pass.Definition.Address);
            label = $"Base ({pick.UV.X:F3}, {pick.UV.Y:F3}) → ({uv.X:F3}, {uv.Y:F3}) · {pass.Definition.Address} ({addressed.X:F3}, {addressed.Y:F3})";
        }
        Coordinates.Text = note + label;
    }

    private void UpdateShape()
    {
        int index = PassSelector.SelectedIndex;
        if (_material == null || index < 0 || index >= _material.Passes.Count) return;
        UpdateMapButtons();
        _displayedFrame = -1;
        Glow.IsEnabled = Solo.IsChecked != true || _material.Passes[index].Glow;
        UpdateImagePath();
        UpdateCoordinates();
        UpdateTargetInfo();
        if (_prepared != null)
        {
            LightingInputs.Text = _prepared.Passes.Span[index].Lighting?.Summary;
            LightingInputs.IsVisible = !string.IsNullOrEmpty(LightingInputs.Text);
            var surface = Solo.IsChecked == true ? _prepared.Solo(index) :
                _prepared.Composite(Through.IsChecked == true ? index : null, _muted);
            if (Glow.IsChecked != true) surface = surface with { GlowEnabled = false };
            var selected = _prepared.Passes.Span[index];
            var channel = Channel == StageInput.Composite ? null : StageInspection.Extract(selected, Channel, Clock.Position);
            surface = StageInspection.Inspect(surface, selected, channel, GridOverlay.IsChecked == true, Synthetic.IsChecked == true);
            if (ShapeSelector.SelectedItem is PreviewShape shape)
                Viewport.SetPreview(surface, shape, Tile.IsChecked == true, Synthetic.IsChecked == true);
            else Viewport.SetPreview(surface, _geometry, _geometryScale);
        }
    }

    private void UpdateImagePath()
    {
        int index = PassSelector.SelectedIndex;
        if (_material == null || index < 0 || index >= _material.Passes.Count) return;
        var pass = _material.Passes[index];
        int frame = pass.Animation?.FrameAt(Clock.Position) ?? 0;
        if (frame == _displayedFrame) return;
        if (_displayedFrame >= 0 && Channel is >= StageInput.RGB and <= StageInput.Alpha)
        {
            UpdateShape();
            return;
        }
        _displayedFrame = frame;
        string path = pass.Animation == null ? pass.Path
            : $"Frame {frame + 1}/{pass.Animation.Paths.Count}   ·   {pass.Animation.Paths[frame]}";
        ImagePath.Text = path;
        ImagePath.SetValue(ToolTip.TipProperty, path);
    }

    private void RestoreComposite(object? sender, RoutedEventArgs e)
    {
        Solo.IsChecked = Through.IsChecked = false;
        foreach (var mute in PassList.Children.OfType<CheckBox>()) mute.IsChecked = false;
    }

    private void Reset(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
}
