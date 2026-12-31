using System;
using System.Numerics;
using JediEdit.Services.Preview;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

internal sealed partial class OpenGlBackend
{
    private int _blur, _glowFramebuffer, _glowDepth, _mask, _horizontal;
    private int _glowWidth, _glowHeight;
    private (int Width, int Height)? _unavailableSize;
    public string? Warning { get; private set; }
    private static readonly Vector4[] ScreenTriangle =
    [
        new(-1, -1, 0, 1), Vector4.One, new(0, 0, 0, 1),
        new(3, -1, 0, 1), Vector4.One, new(2, 0, 0, 1),
        new(-1, 3, 0, 1), Vector4.One, new(0, 2, 0, 1)
    ];

    private void DrawGlow(in PreviewFrame frame)
    {
        // Replay depth and alpha tests in a smaller target so only visible emitters contribute.
        try
        {
            if (!EnsureGlowTargets(frame.Width, frame.Height))
            {
                Warning = $"{Warning} Glow buffer unavailable. Showing the base material.".Trim();
                return;
            }
            gl.BindFramebuffer(GL_FRAMEBUFFER, _glowFramebuffer);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, _mask, 0);
            gl.Viewport(0, 0, _glowWidth, _glowHeight);
            gl.DepthMask(1);
            gl.ClearColor(0, 0, 0, frame.Background.W);
            gl.Clear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
            DrawMaterials(frame, true);

            gl.Disable(GL_CULL_FACE);
            gl.Disable(GL_DEPTH_TEST);
            gl.Disable(Blend);
            gl.DepthMask(0);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, _horizontal, 0);
            gl.BindTexture(GL_TEXTURE_2D, _mask);
            gl.Uniform1i(_uniforms.Mode, 3);
            _uniform4f(_blur, _drawing.Glow == GlowDisplay.Soft ? 1f / _glowWidth : 0, 0, 1, 0);
            UploadVertices(ScreenTriangle);
            gl.DrawArrays(GL_TRIANGLES, 0, 3);
        }
        finally
        {
            gl.BindFramebuffer(GL_FRAMEBUFFER, Framebuffer);
            gl.Viewport(0, 0, frame.Width, frame.Height);
            var bg = frame.Background;
            gl.ClearColor(bg.X, bg.Y, bg.Z, bg.W);
        }

        gl.Enable(Blend);
        _blendFunc(1, 1);
        gl.BindTexture(GL_TEXTURE_2D, _horizontal);
        _uniform4f(_blur, 0, _drawing.Glow == GlowDisplay.Soft ? 1f / _glowHeight : 0, 0.65f, 0);
        gl.DrawArrays(GL_TRIANGLES, 0, 3);
    }

    private bool EnsureGlowTargets(int width, int height)
    {
        int w = Math.Clamp(width / 3, 1, 1024);
        int h = Math.Clamp(height / 3, 1, 1024);
        if (_glowWidth == w && _glowHeight == h) return true;
        if (_unavailableSize == (w, h)) return false;
        int error = gl.GetError();
        if (error != GL_NO_ERROR) throw new InvalidOperationException($"OpenGL error 0x{error:X}");
        ReleaseGlow();
        _glowWidth = w;
        _glowHeight = h;
        _glowFramebuffer = gl.GenFramebuffer();
        gl.BindFramebuffer(GL_FRAMEBUFFER, _glowFramebuffer);
        _glowDepth = gl.GenRenderbuffer();
        gl.BindRenderbuffer(GL_RENDERBUFFER, _glowDepth);
        gl.RenderbufferStorage(GL_RENDERBUFFER, GL_DEPTH_COMPONENT16, w, h);
        gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_RENDERBUFFER, _glowDepth);
        gl.BindRenderbuffer(GL_RENDERBUFFER, 0);
        _mask = CreateGlowTexture(w, h);
        _horizontal = CreateGlowTexture(w, h);
        gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, _mask, 0);
        int status = gl.CheckFramebufferStatus(GL_FRAMEBUFFER);
        if (gl.GetError() == GL_NO_ERROR && status == GL_FRAMEBUFFER_COMPLETE)
        {
            _unavailableSize = null;
            return true;
        }
        _unavailableSize = (w, h);
        ReleaseGlow();
        return false;
    }

    private int CreateGlowTexture(int width, int height)
    {
        int texture = gl.GenTexture();
        gl.BindTexture(GL_TEXTURE_2D, texture);
        gl.TexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, width, height, 0, GL_RGBA, GL_UNSIGNED_BYTE, IntPtr.Zero);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
        return texture;
    }

    private void ReleaseGlow()
    {
        if (_glowFramebuffer != 0) gl.DeleteFramebuffer(_glowFramebuffer);
        if (_glowDepth != 0) gl.DeleteRenderbuffer(_glowDepth);
        if (_mask != 0) gl.DeleteTexture(_mask);
        if (_horizontal != 0) gl.DeleteTexture(_horizontal);
        _glowFramebuffer = _glowDepth = _mask = _horizontal = _glowWidth = _glowHeight = 0;
    }
}
