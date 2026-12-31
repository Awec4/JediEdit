using System;
using System.Collections.Immutable;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

public sealed class PreviewViewport : Border
{
    static PreviewViewport()
    {
        // Screen readers skip a Border, even though this one takes keyboard focus.
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<PreviewViewport>(AccessibilityView.Control);
        AutomationProperties.ControlTypeOverrideProperty.OverrideDefaultValue<PreviewViewport>(AutomationControlType.Image);
    }

    private readonly DispatcherTimer _animationTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private Window? _window;
    private Visual[] _ancestors = [];
    private PreviewVertex[] _pose = [];
    internal ImmutableArray<VehicleMarker> Markers { get; private set; } = [];
    public Md3Timeline Timeline { get; } = new();
    public event Action? TimelineChanged;
    public static readonly StyledProperty<bool> AnimateMaterialsProperty =
        AvaloniaProperty.Register<PreviewViewport, bool>(nameof(AnimateMaterials));
    public bool AnimateMaterials
    {
        get => GetValue(AnimateMaterialsProperty);
        set => SetValue(AnimateMaterialsProperty, value);
    }

    private readonly PlaybackClock _effects = new(TimeSpan.FromSeconds(1)) { Loop = false };

    internal void ReplayEffects()
    {
        if (Model?.Effects is not { } effects) return;
        _effects.SetDuration(effects.Duration);
        _effects.Restart();
        SampleEffects();
        UpdateAnimation();
        _requestFrame();
    }

    private void SampleEffects()
    {
        if (Model?.Effects is not { } effects) return;
        _session.SampleEffects(_effects.Position, Model.EffectPlacement(effects.Blade,
            Model.CanPlay ? Timeline.Sample : default, Model.CanPlay ? _glmPlayer?.Bones : null));
    }

    private void UpdateAnimation()
    {
        if (Model == null)
        {
            _animationTimer.Stop();
            return;
        }
        bool visible = VisualRoot != null && IsEffectivelyVisible && _window?.WindowState != WindowState.Minimized;
        Timeline.SetSuspended(!visible);
        if (visible && Model.HasAnimation && AnimateMaterials && !(ShowDamage && Model.IsVehicle))
            Playback.Play();
        else Playback.Pause();
        _effects.SetSuspended(!visible);
        _animationTimer.IsEnabled = Timeline.IsRunning || Playback.IsRunning || _effects.IsRunning;
    }

    private GlmAnimation.Player? _glmPlayer;

    public void RefreshTimeline()
    {
        if (Model?.CanPlay != true) return;
        var sample = Timeline.Sample;
        if (_pose.Length != Model.Vertices.Length) _pose = new PreviewVertex[Model.Vertices.Length];
        if (Model.Md3 is { } md3)
        {
            md3.WriteVertices(sample, _pose);
            Markers = md3.Markers(sample);
        }
        else _glmPlayer!.WriteVertices(sample, _pose);
        _session.SetPose(_pose);
        SampleEffects();
        TimelineChanged?.Invoke();
        UpdateAnimation();
        _requestFrame();
    }

    private void VisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty || e.Property == IsVisibleProperty) UpdateAnimation();
    }

    private void Animate()
    {
        if (_effects.IsRunning)
        {
            _effects.Tick();
            SampleEffects();
            if (!_effects.IsRunning) UpdateAnimation();
        }
        if (Playback.IsRunning)
        {
            Playback.Tick();
            _session.SetSample(Playback.Position, Matrix4x4.Identity);
        }
        if (Timeline.IsRunning)
        {
            Timeline.Tick();
            RefreshTimeline();
        }
        else _requestFrame();
    }

    public static readonly StyledProperty<ModelPreviewScene?> ModelProperty =
        AvaloniaProperty.Register<PreviewViewport, ModelPreviewScene?>(nameof(Model));

    public ModelPreviewScene? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    public static readonly StyledProperty<bool> ShowTagsProperty =
        AvaloniaProperty.Register<PreviewViewport, bool>(nameof(ShowTags));
    public static readonly StyledProperty<bool> ShowMuzzlesProperty =
        AvaloniaProperty.Register<PreviewViewport, bool>(nameof(ShowMuzzles));
    public static readonly StyledProperty<bool> ShowDamageProperty =
        AvaloniaProperty.Register<PreviewViewport, bool>(nameof(ShowDamage));
    public bool ShowTags { get => GetValue(ShowTagsProperty); set => SetValue(ShowTagsProperty, value); }
    public bool ShowMuzzles { get => GetValue(ShowMuzzlesProperty); set => SetValue(ShowMuzzlesProperty, value); }
    public bool ShowDamage { get => GetValue(ShowDamageProperty); set => SetValue(ShowDamageProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ModelProperty || (change.Property == ShowDamageProperty && Model?.IsVehicle == true))
        {
            bool damage = ShowDamage && Model?.IsVehicle == true;
            var vertices = damage ? Model!.DamageVertices : Model?.Vertices;
            _session.SetModel(vertices ?? ReadOnlyMemory<PreviewVertex>.Empty,
                change.Property == ModelProperty && change.OldValue == null,
                damage ? default : Model?.Batches ?? default);
            if (change.Property == ModelProperty)
            {
                bool playing = _effects.IsPlaying;
                _effects.Pause();
                _pose = [];
                Markers = Model?.Markers ?? [];
                _glmPlayer = Model?.Glm is { } glm ? new(glm) : null;
                // Equipment and skin reloads can replace the mesh while paused on a grip pose.
                bool keepPose = Model is { CanPlay: true, ModelPath: not null } current &&
                    change.OldValue is ModelPreviewScene previous && previous.ModelPath == current.ModelPath &&
                    previous.FrameCount == current.FrameCount && previous.Clips.SequenceEqual(current.Clips);
                if (keepPose)
                    RefreshTimeline();
                else
                {
                    Timeline.Reset(Model?.CanPlay == true ? Model.FrameCount : 0);
                    TimelineChanged?.Invoke();
                }
                // Another game renderer changes the materials of the same mesh. Keep the time to compare them.
                if (change.OldValue is not ModelPreviewScene last || Model == null || !last.Vertices.Equals(Model.Vertices))
                    Playback.Seek(TimeSpan.Zero);
                if (Model?.HasAnimation == true) Playback.SetDuration(Model.MaterialDuration);
                _session.SetSample(Playback.Position, Matrix4x4.Identity);
                if (Model?.Effects is { } effects)
                {
                    _session.SetModelEffects(effects);
                    if (!keepPose && Model.CanPlay) RefreshTimeline();
                    if (change.OldValue is ModelPreviewScene { Effects: { } old } prior &&
                        prior.Vertices.Equals(Model.Vertices) && old.Blade == effects.Blade &&
                        old.Burst?.Effect.Name == effects.Burst?.Effect.Name && old.Trail?.Effect.Name == effects.Trail?.Effect.Name)
                    {
                        _effects.SetDuration(effects.Duration);
                        if (playing) _effects.Play();
                        SampleEffects();
                    }
                    else ReplayEffects();
                }
            }
            UpdateAnimation();
            if (change.Property == ModelProperty && change.OldValue == null && Model?.IsVehicle == true)
                _session.Camera.Reset(vehicle: true);
            _requestFrame();
        }
        if (change.Property == LightYawProperty || change.Property == LightPitchProperty)
        {
            _session.SetLight(LightYaw, LightPitch);
            _requestFrame();
        }
        if (change.Property == AnimateMaterialsProperty)
            UpdateAnimation();
        if (change.Property == ShowTagsProperty || change.Property == ShowMuzzlesProperty)
            _overlay.InvalidateVisual();
    }

    private readonly PreviewSession _session = new(PrototypeMesh.Create());
    private readonly OpenGlPreviewSurface _surface;

    internal async Task<byte[]> CaptureAsync(bool overlays)
    {
        var png = await _surface.CaptureAsync();
        if (!overlays || Markers.IsEmpty) return png;
        using var source = new Bitmap(new MemoryStream(png));
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        using var result = new RenderTargetBitmap(source.PixelSize, new Vector(96 * scale, 96 * scale));
        using (var context = result.CreateDrawingContext())
        {
            context.DrawImage(source, new Rect(result.Size));
            _overlay.Render(context);
        }
        using var stream = new MemoryStream();
        result.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }
    private readonly Action _requestFrame;
    private readonly VehicleOverlay _overlay;
    private Point _last;
    private bool _pan;

    public PreviewViewport()
    {
        _surface = new OpenGlPreviewSurface(_session) { IsHitTestVisible = false };
        Background = Brushes.Transparent;
        _overlay = new VehicleOverlay(this, _session.Camera) { IsHitTestVisible = false, ClipToBounds = true };
        Child = new Grid { Children = { _surface, _overlay } };
        _requestFrame = () =>
        {
            _surface.RequestNextFrameRendering();
            _overlay.InvalidateVisual();
        };
        _session.TargetChanged += _requestFrame;
        _animationTimer.Tick += (_, _) => Animate();
        PropertyChanged += VisibilityChanged;
        AttachedToVisualTree += (_, _) =>
        {
            _window = VisualRoot as Window;
            _ancestors = this.GetVisualAncestors().ToArray();
            foreach (var ancestor in _ancestors) ancestor.PropertyChanged += VisibilityChanged;
            UpdateAnimation();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            foreach (var ancestor in _ancestors) ancestor.PropertyChanged -= VisibilityChanged;
            _ancestors = [];
            _window = null;
            _animationTimer.Stop();
            Timeline.SetSuspended(true);
            _effects.SetSuspended(true);
            if (Model == null) return;
            Playback.Pause();
        };
    }

    public static readonly StyledProperty<double> LightYawProperty =
        AvaloniaProperty.Register<PreviewViewport, double>(nameof(LightYaw), PreviewSession.DefaultLightYaw);
    public static readonly StyledProperty<double> LightPitchProperty =
        AvaloniaProperty.Register<PreviewViewport, double>(nameof(LightPitch), PreviewSession.DefaultLightPitch);
    public double LightYaw { get => GetValue(LightYawProperty); set => SetValue(LightYawProperty, value); }
    public double LightPitch { get => GetValue(LightPitchProperty); set => SetValue(LightPitchProperty, value); }

    public GameRenderer Target
    {
        get => _session.Target;
        set => _session.SelectTarget(value);
    }

    public void SetPreview(PreparedMaterial surface, PreviewShape shape, bool tile)
    {
        _session.SetPreview(surface, shape, tile);
        _requestFrame();
    }

    public void SetPreview(PreparedMaterial surface, ReadOnlyMemory<PreviewVertex> vertices)
    {
        _session.SetPreview(surface, vertices);
        _requestFrame();
    }

    public void SetEffect(EffectScene effect)
    {
        _session.SetEffect(effect);
        _requestFrame();
    }

    public PlaybackClock Playback { get; } = new(TimeSpan.FromSeconds(8));

    public void SamplePlayback(bool rotate = true)
    {
        float turns = (float)(Playback.Position / Playback.Duration);
        _session.SetSample(Playback.Position, rotate ? Matrix4x4.CreateRotationY(turns * MathF.Tau) : Matrix4x4.Identity);
        _requestFrame();
    }

    public event Action<string>? StatusChanged
    {
        add => _session.StatusChanged += value;
        remove => _session.StatusChanged -= value;
    }

    public void ResetCamera()
    {
        ResetView();
        Focus();
    }

    /// <summary>Resets the camera without taking the focus.</summary>
    public void ResetView()
    {
        _session.Camera.Reset(Model?.IsVehicle == true);
        _requestFrame();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed && !point.Properties.IsRightButtonPressed) return;
        Focus();
        _last = point.Position;
        _pan = point.Properties.IsRightButtonPressed;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.Pointer.Captured != this) return;
        var position = e.GetPosition(this);
        MoveCamera(position - _last, _pan);
        _last = position;
    }

    private void MoveCamera(Vector delta, bool pan)
    {
        if (pan) _session.Camera.Pan((float)delta.X, (float)delta.Y,
            (float)(_session.Camera.FitWidth ? Math.Min(Bounds.Width, Bounds.Height) : Bounds.Height));
        else _session.Camera.Orbit((float)delta.X, (float)delta.Y);
        _requestFrame();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Pointer.Captured == this) e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        _session.Camera.Zoom((float)e.Delta.Y);
        _requestFrame();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool pan = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Left: MoveCamera(new(-16, 0), pan); break;
            case Key.Right: MoveCamera(new(16, 0), pan); break;
            case Key.Up: MoveCamera(new(0, -16), pan); break;
            case Key.Down: MoveCamera(new(0, 16), pan); break;
            case Key.Add or Key.OemPlus: _session.Camera.Zoom(1); break;
            case Key.Subtract or Key.OemMinus: _session.Camera.Zoom(-1); break;
            case Key.Home: ResetCamera(); break;
            default: return;
        }

        _requestFrame();
        e.Handled = true;
    }
}
