using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using JediEdit.Rendering;

namespace JediEdit.Views;

internal sealed class OpenGlPreviewSurface(PreviewSession session) : OpenGlControlBase
{
    private OpenGlBackend? _backend;

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _backend = new OpenGlBackend(gl, GlVersion);
        session.Open(_backend);
    }

    protected override void OnOpenGlRender(GlInterface gl, int framebuffer)
    {
        if (_backend == null) return;
        var pixels = PixelSize.FromSize(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        _backend.Framebuffer = framebuffer;
        session.Render(pixels.Width, pixels.Height);
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        session.Close();
        _backend = null;
    }

    protected override void OnOpenGlLost()
    {
        session.DeviceLost();
        _backend = null;
    }
}
