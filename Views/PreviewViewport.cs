using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using JediEdit.Rendering;

namespace JediEdit.Views;

public sealed class PreviewViewport : OpenGlControlBase
{
    private readonly OrbitCamera _camera = new();
    private PrototypeRenderer? _renderer;
    private Point _last;
    private bool _pan;
    private string? _backend;

    public event Action<string>? StatusChanged;

    public void ResetCamera()
    {
        _camera.Reset();
        RequestNextFrameRendering();
        Focus();
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try
        {
            _renderer = new PrototypeRenderer();
            _renderer.Initialize(gl, GlVersion);
            _backend = gl.GetString(GlConsts.GL_VERSION);
        }
        catch (Exception ex)
        {
            Fail(gl, ex);
        }
    }

    protected override void OnOpenGlRender(GlInterface gl, int framebuffer)
    {
        if (_renderer == null) return;
        var pixels = PixelSize.FromSize(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        if (pixels.Width < 1 || pixels.Height < 1) return;
        try
        {
            _renderer.Draw(gl, framebuffer, pixels.Width, pixels.Height, _camera);
            StatusChanged?.Invoke($"{_backend}   ·   {pixels.Width} × {pixels.Height} px");
        }
        catch (Exception ex)
        {
            Fail(gl, ex);
        }
    }

    private void Fail(GlInterface gl, Exception ex)
    {
        OnOpenGlDeinit(gl);
        StatusChanged?.Invoke($"Preview unavailable. {ex.Message}");
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _renderer?.Release(gl);
        _renderer = null;
    }

    protected override void OnOpenGlLost()
    {
        _renderer = null;
        StatusChanged?.Invoke("Graphics context lost. Waiting for recovery.");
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
        if (pan) _camera.Pan((float)delta.X, (float)delta.Y, (float)Bounds.Height);
        else _camera.Orbit((float)delta.X, (float)delta.Y);
        RequestNextFrameRendering();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Pointer.Captured == this) e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        _camera.Zoom((float)e.Delta.Y);
        RequestNextFrameRendering();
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
            case Key.Add or Key.OemPlus: _camera.Zoom(1); break;
            case Key.Subtract or Key.OemMinus: _camera.Zoom(-1); break;
            case Key.Home: ResetCamera(); break;
            default: return;
        }

        RequestNextFrameRendering();
        e.Handled = true;
    }
}
