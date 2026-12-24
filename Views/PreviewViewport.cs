using System;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

public sealed class PreviewViewport : Border
{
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
            var vertices = ShowDamage && Model?.IsVehicle == true ? Model.DamageVertices : Model?.Vertices;
            _session.SetModel(vertices ?? ReadOnlyMemory<PreviewVertex>.Empty,
                change.Property == ModelProperty && change.OldValue == null);
            if (change.Property == ModelProperty && change.OldValue == null && Model?.IsVehicle == true)
                _session.Camera.Reset(vehicle: true);
            _requestFrame();
        }
        if (change.Property == ShowTagsProperty || change.Property == ShowMuzzlesProperty)
            _overlay.InvalidateVisual();
    }

    private readonly PreviewSession _session = new(PrototypeMesh.Create());
    private readonly Action _requestFrame;
    private readonly VehicleOverlay _overlay;
    private Point _last;
    private bool _pan;

    public PreviewViewport()
    {
        var surface = new OpenGlPreviewSurface(_session) { IsHitTestVisible = false };
        Background = Brushes.Transparent;
        _overlay = new VehicleOverlay(this, _session.Camera) { IsHitTestVisible = false, ClipToBounds = true };
        Child = new Grid { Children = { surface, _overlay } };
        _requestFrame = () =>
        {
            surface.RequestNextFrameRendering();
            _overlay.InvalidateVisual();
        };
        _session.TargetChanged += _requestFrame;
    }

    public GameRenderer Target
    {
        get => _session.Target;
        set => _session.SelectTarget(value);
    }

    public PreviewSupport GameShading => _session.Material.GameShading;

    public void SetPreview(PreparedMaterial surface, PreviewShape shape, bool tile)
    {
        _session.SetPreview(surface, shape, tile);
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
        _session.Camera.Reset(Model?.IsVehicle == true);
        _requestFrame();
        Focus();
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
        if (pan) _session.Camera.Pan((float)delta.X, (float)delta.Y, (float)Bounds.Height);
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
