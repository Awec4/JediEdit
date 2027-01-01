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
using JediEdit.ViewModels;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

public sealed partial class PreviewViewport : Border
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
        _effects.Loop = effects.Continuous;
        _session.SampleEffects(TimeSpan.Zero, null);
        _effects.Restart();
        SampleEffects();
        UpdateAnimation();
        _requestFrame();
    }

    private void SampleEffects()
    {
        if (Model?.Effects is not { } effects) return;
        var sample = Model.CanPlay ? Timeline.Sample : default;
        _session.SampleEffects(_effects.Position, Model.EffectPlacement(effects.Blade, sample, Bones, children: _children),
            effects.Mount == null ? null : Model.EffectPlacement(0, sample, Bones, effects.Mount));
    }

    private void UpdateAnimation()
    {
        SyncSounds();
        if (Model == null)
        {
            _animationTimer.Stop();
            return;
        }
        bool visible = IsShown;
        _children.Suspend(!visible || HoldingReference);
        Timeline.SetSuspended(!visible);
        Secondary.SetSuspended(!visible);
        if (visible && Model.HasAnimation && AnimateMaterials && !(ShowDamage && Model.IsVehicle))
            Playback.Play();
        else Playback.Pause();
        _effects.SetSuspended(!visible);
        _motion?.Suspend(!visible || HoldingReference);
        _animationTimer.IsEnabled = _children.Running || Timeline.IsRunning || Secondary.IsRunning || Playback.IsRunning ||
            _effects.IsRunning || _motion?.Finishing == true || Inspector?.EventSounds.IsOpen(this) == true;
    }

    private bool IsShown => VisualRoot != null && IsEffectivelyVisible && _window?.WindowState != WindowState.Minimized;

    private void SyncSounds()
    {
        if (Inspector?.EventSounds is not { } sounds) return;
        bool live = IsShown && !HoldingReference && Model?.Motion?.Sounds.Length > 0;
        if (live && (Timeline.IsPlaying || Secondary.IsPlaying)) sounds.Start(this);
        // Only a clip that runs out may finish its sounds. A seek to the last frame is silent.
        else if (live && Timeline.AtEnd && Timeline.Position.Revision == _primaryRevision) sounds.Finish(this);
        else sounds.Silence(this);
    }

    private readonly AttachmentPlayback _children = new();
    private MotionPlayback? _motion;
    private GlmAnimation.Player? _glmPlayer;
    private bool _primaryPlaying;
    private int _primaryRevision;

    public void RefreshTimeline()
    {
        if (Model == null || !Model.CanPlay && Model.Items.IsEmpty) return;
        var sample = Timeline.Sample;
        int splitBone = -1;
        if (_pose.Length != Model.Vertices.Length) _pose = new PreviewVertex[Model.Vertices.Length];
        if (!Model.CanPlay) Model.Vertices.Span.CopyTo(_pose);
        else if (Model.Md3 is { } md3)
        {
            md3.WriteVertices(sample, _pose, includeAttachments: false);
            Markers = md3.Markers(sample);
        }
        else
        {
            var split = Inspector?.Split;
            if (split != null && Model.Clips.Contains(split.Clip))
            {
                var track = Inspector!.SecondaryTrack;
                bool changed = track.Active ? !Secondary.Queued : Secondary.Queued || Secondary.Clip != split.Clip;
                if (changed && track.Active) Secondary.SetQueue(track.Queue, track.Repeat);
                else if (changed) Secondary.Reset(Model.FrameCount, split.Clip);
                Secondary.Interpolate = Timeline.Interpolate;
                if (Secondary.Speed != Timeline.Speed) Secondary.Speed = Timeline.Speed;
                bool seek = changed ? Timeline.Frame != 0 : Timeline.Position.Revision != _primaryRevision;
                if (seek) Secondary.SeekTo(Timeline);
                if (!Timeline.IsPlaying && Secondary.IsPlaying) Secondary.Toggle();
                else if (Timeline.IsPlaying && !Secondary.IsPlaying && !Secondary.AtEnd && (changed || seek || !_primaryPlaying))
                    Secondary.Toggle();
                splitBone = split.Bone;
                _glmPlayer!.WriteVertices(sample, _pose, splitBone, Secondary.Sample, includeAttachments: false);
            }
            else
            {
                if (Secondary.IsPlaying) Secondary.Toggle();
                if (Secondary.Count != 0) Secondary.Reset(0);
                _glmPlayer!.WriteVertices(sample, _pose, includeAttachments: false);
            }
        }
        _children.Write(Model, sample, Bones, _pose);
        if (Inspector is { GripAnchor.Length: > 0 } inspector) inspector.GripReport = _children.Grips(inspector.GripAnchor);
        SyncSounds();
        _motion?.Update(Timeline, Secondary, splitBone, _pose, Inspector?.SnapFloor == true, _children);
        if (Inspector != null && _motion != null)
            foreach (var cue in _motion.Cues)
                Inspector.EventSounds.Cue($"{cue.Event.Clip.Name} frame {cue.Event.Frame - cue.Event.Clip.Start}", cue.Name,
                    cue.Reverse ? "silent in reverse" : "");
        _primaryPlaying = Timeline.IsPlaying;
        _primaryRevision = Timeline.Position.Revision;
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
        if (Inspector?.EventSounds is { } sounds && sounds.IsOpen(this))
        {
            sounds.Tick();
            if (!sounds.IsOpen(this)) UpdateAnimation();
        }
        if (_motion?.Finishing == true)
        {
            _motion.Tick(_children.Running);
            if (!_motion.Finishing) UpdateAnimation();
        }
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
        if (Timeline.IsRunning || _children.Running || Secondary.IsRunning)
        {
            Timeline.Tick();
            Secondary.Tick();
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

    public static readonly StyledProperty<ModelNode?> SelectedNodeProperty =
        AvaloniaProperty.Register<PreviewViewport, ModelNode?>(nameof(SelectedNode));
    public ModelNode? SelectedNode { get => GetValue(SelectedNodeProperty); set => SetValue(SelectedNodeProperty, value); }
    internal ModelHighlight? Highlight => SelectedNode is { } node
        ? Model?.Highlight(node, Timeline.Sample, Bones) : null;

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
        if (change.Property == HeatBoneProperty) UpdateBatches();
        if (change.Property == InspectorProperty)
        {
            if (change.OldValue is ModelPreviewViewModel old)
            {
                old.PropertyChanged -= InspectorChanged;
                old.EventSounds.Silence(this);
            }
            ConnectInspector();
        }
        if (change.Property == ModelProperty || (change.Property == ShowDamageProperty && Model?.IsVehicle == true))
        {
            if (change.Property == ModelProperty && (Model == null || change.OldValue is ModelPreviewScene oldScene && oldScene.ModelPath != Model.ModelPath))
                ClearReference();
            bool damage = ShowDamage && Model?.IsVehicle == true;
            var vertices = damage ? Model!.DamageVertices : Model?.Vertices;
            _session.Units = Model?.EffectScale ?? 1;
            _session.SetModel(vertices ?? ReadOnlyMemory<PreviewVertex>.Empty,
                change.Property == ModelProperty && change.OldValue == null);
            UpdateBatches();
            if (change.Property == ModelProperty)
            {
                bool playing = _effects.IsPlaying;
                _effects.Pause();
                _children.Configure(Model);
                _motion = Model?.Motion is { } motion ? new(Model, motion) : null;
                _session.SetModelEffects(Model?.Effects, _motion);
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
                    if (Model?.CanPlay == true && Inspector?.PrimaryTrack is { Active: true } track && track.Queue.All(Model.Clips.Contains))
                        Timeline.SetQueue(track.Queue, track.Repeat);
                    else Timeline.Reset(Model?.CanPlay == true ? Model.FrameCount : 0);
                    if (Model?.Items.IsEmpty == false || Model?.CanPlay == true && _motion != null) RefreshTimeline();
                    else TimelineChanged?.Invoke();
                }
                // Another game renderer changes the materials of the same mesh. Keep the time to compare them.
                if (change.OldValue is not ModelPreviewScene last || Model == null || !last.Vertices.Equals(Model.Vertices))
                    Playback.Seek(TimeSpan.Zero);
                if (Model?.HasAnimation == true) Playback.SetDuration(Model.MaterialDuration);
                _session.SetSample(Playback.Position, Matrix4x4.Identity);
                if (Model?.Effects is { } effects)
                {
                    if (!keepPose && Model.CanPlay) RefreshTimeline();
                    if (change.OldValue is ModelPreviewScene { Effects: { } old } prior &&
                        prior.Vertices.Equals(Model.Vertices) && old.Blade == effects.Blade && old.Mount == effects.Mount &&
                        old.Continuous == effects.Continuous && old.Mounted?.Effect.Name == effects.Mounted?.Effect.Name &&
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
            ConfigureDrawing();
            _requestFrame();
        }
        if (change.Property == LightYawProperty || change.Property == LightPitchProperty)
        {
            if (!HoldingReference) _session.SetLight(LightYaw, LightPitch);
            _requestFrame();
        }
        if (change.Property == AnimateMaterialsProperty)
            UpdateAnimation();
        if (change.Property == SelectedNodeProperty || change.Property == ShowTagsProperty || change.Property == ShowMuzzlesProperty)
            _overlay.InvalidateVisual();
    }

    private readonly PreviewSession _session = new(PrototypeMesh.Create());
    private readonly OpenGlPreviewSurface _surface;

    internal async Task<byte[]> CaptureAsync(bool overlays)
    {
        if (Model is { GlmMesh: not null, Skeleton: null } invalid)
            throw new InvalidDataException($"Cannot capture an unvalidated GLM animation. {invalid.Warnings}");
        var png = await _surface.CaptureAsync();
        if (!overlays || (Markers.IsEmpty && SelectedNode == null && Inspector == null)) return png;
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
        Child = new Grid { ClipToBounds = true, Children = { _surface, _overlay, _before, _divider, _caption } };
        ConfigureDivider();
        _requestFrame = () =>
        {
            if (Comparing) UpdateReference();
            _surface.RequestNextFrameRendering();
            _overlay.InvalidateVisual();
        };
        _session.TargetChanged += _requestFrame;
        _animationTimer.Tick += (_, _) => Animate();
        PropertyChanged += VisibilityChanged;
        AttachedToVisualTree += (_, _) =>
        {
            _window = VisualRoot as Window;
            ConnectInspector();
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
            _children.Suspend(true);
            Timeline.SetSuspended(true);
            Secondary.SetSuspended(true);
            if (Inspector != null)
            {
                Inspector.PropertyChanged -= InspectorChanged;
                Inspector.EventSounds.Silence(this);
            }
            _effects.SetSuspended(true);
            _motion?.Suspend(true);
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

    public void SetPreview(PreparedMaterial surface, PreviewShape shape, bool tile, bool synthetic = false)
    {
        _session.Units = 1;
        _session.SetPreview(surface, shape, tile, synthetic);
        _requestFrame();
    }

    public void SetPreview(PreparedMaterial surface, ReadOnlyMemory<PreviewVertex> vertices, float units = 1)
    {
        _session.Units = units;
        _session.SetPreview(surface, vertices);
        _requestFrame();
    }

    internal EffectScene? ActiveEffect { get; private set; }
    internal bool ShowGuides { get; set; }

    public void SetEffect(EffectScene effect)
    {
        ActiveEffect = effect;
        _session.SetEffect(effect);
        _requestFrame();
    }

    public PlaybackClock Playback { get; } = new(TimeSpan.FromSeconds(8));

    public void SamplePlayback(bool rotate = true)
    {
        float turns = (float)(Playback.Position / Playback.Duration);
        if (!HoldingReference || _samplingReference) _session.SetSample(Playback.Position, rotate ? Matrix4x4.CreateRotationY(turns * MathF.Tau) : Matrix4x4.Identity);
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
        if (Inspector != null) Inspector.Fov = 45;
        _session.Camera.Reset(Model?.IsVehicle == true);
        _requestFrame();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed && !point.Properties.IsRightButtonPressed) return;
        Focus();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && point.Properties.IsLeftButtonPressed)
        {
            Pick(point.Position);
            e.Handled = true;
            return;
        }
        if (HoldingReference) return;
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
        if (HoldingReference) return;
        _session.Camera.Zoom((float)e.Delta.Y);
        _requestFrame();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Model != null && e.KeyModifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.Space when HoldingReference: break;
                case Key.Space when Model.CanPlay: Timeline.Toggle(); RefreshTimeline(); break;
                case Key.W when Inspector != null: Inspector.Wireframe = !Inspector.Wireframe; break;
                case Key.R: ResetCamera(); break;
                case Key.S when Inspector != null: Inspector.Bypass = !Inspector.Bypass; break;
                default: goto camera;
            }
            e.Handled = true;
            return;
        }
        camera:
        if (HoldingReference && e.Key != Key.Home) return;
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
