using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using JediEdit.Rendering;

namespace JediEdit.Views;

internal sealed class OpenGlPreviewSurface(PreviewSession session) : OpenGlControlBase
{
    private OpenGlBackend? _backend;
    private TaskCompletionSource<byte[]>? _capture;

    private bool _transparent;
    internal async Task<byte[]> CaptureAsync(bool transparent = true)
    {
        if (_backend == null || !session.IsOpen || !IsEffectivelyVisible)
            throw new InvalidOperationException("Model rendering is unavailable.");
        if (_capture != null) throw new InvalidOperationException("Capture already in progress.");
        _transparent = transparent;
        var pending = _capture = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            RequestNextFrameRendering();
            return await pending.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { _capture = null; }
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _backend = new OpenGlBackend(gl, GlVersion);
        session.Open(_backend);
    }

    protected override void OnOpenGlRender(GlInterface gl, int framebuffer)
    {
        if (_backend == null) return;
        var pixels = CaptureSize(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        _backend.Framebuffer = framebuffer;
        if (_capture is { Task.IsCompleted: false } pending)
        {
            try
            {
                pending.TrySetResult(_backend.Capture(session.BuildFrame(pixels.Width, pixels.Height), _transparent));
            }
            catch (Exception ex) { pending.TrySetException(ex); }
        }
        session.Render(pixels.Width, pixels.Height);
    }

    internal static PixelSize CaptureSize(Size size, double scale) => PixelSize.FromSize(size, scale);

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        _capture?.TrySetCanceled();
        session.Close();
        _backend = null;
    }

    protected override void OnOpenGlLost()
    {
        _capture?.TrySetCanceled();
        session.DeviceLost();
        _backend = null;
    }
}
