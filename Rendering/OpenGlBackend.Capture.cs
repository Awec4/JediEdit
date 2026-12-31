using System;
using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

internal sealed partial class OpenGlBackend
{
    private delegate void ReadPixels(int x, int y, int width, int height, int format, int type, IntPtr buffer);

    internal byte[] Capture(PreviewFrame frame, bool transparent)
    {
        int w = frame.Width, h = frame.Height;
        if (w < 1 || h < 1 || (long)w * h > 32_000_000)
            throw new InvalidOperationException("Capture needs a visible viewport of at most 32 megapixels.");
        int previous = Framebuffer;
        int depth = 0, color = 0;
        Framebuffer = gl.GenFramebuffer();
        try
        {
            gl.BindFramebuffer(GL_FRAMEBUFFER, Framebuffer);
            depth = gl.GenRenderbuffer();
            gl.BindRenderbuffer(GL_RENDERBUFFER, depth);
            gl.RenderbufferStorage(GL_RENDERBUFFER, GL_DEPTH_COMPONENT16, w, h);
            gl.FramebufferRenderbuffer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_RENDERBUFFER, depth);
            color = CreateGlowTexture(w, h);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, color, 0);
            if (Framebuffer == 0 || gl.CheckFramebufferStatus(GL_FRAMEBUFFER) != GL_FRAMEBUFFER_COMPLETE)
                throw new InvalidOperationException("Offscreen rendering unavailable at this size.");

            var black = Read(transparent ? frame with { Background = new(0, 0, 0, 1) } : frame);
            var white = transparent ? Read(frame with { Background = Vector4.One }) : null;
            return Encode(w, h, black, white);
        }
        finally
        {
            gl.BindFramebuffer(GL_FRAMEBUFFER, previous);
            gl.BindRenderbuffer(GL_RENDERBUFFER, 0);
            gl.DeleteFramebuffer(Framebuffer);
            Framebuffer = previous;
            if (depth != 0) gl.DeleteRenderbuffer(depth);
            if (color != 0) gl.DeleteTexture(color);
        }
    }

    private byte[] Read(PreviewFrame frame)
    {
        Draw(frame);
        if (Warning != null) throw new InvalidOperationException(Warning);
        var pixels = GC.AllocateUninitializedArray<byte>(checked(frame.Width * frame.Height * 4), pinned: true);
        Function<ReadPixels>("glReadPixels")(0, 0, frame.Width, frame.Height, GL_RGBA, GL_UNSIGNED_BYTE,
            Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0));
        if (gl.GetError() != GL_NO_ERROR) throw new InvalidOperationException("Cannot read the offscreen frame.");
        return pixels;
    }

    internal static byte[] Encode(int width, int height, byte[] black, byte[]? white)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var output = bitmap.GetPixelSpan();
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = 4 * ((height - y - 1) * width + x);
            int j = 4 * (y * width + x);
            // Destination alpha belongs to the shader. Recover coverage from two opaque
            // backgrounds, retaining enough alpha to represent additive glow over black.
            int alpha = 255;
            if (white != null)
            {
                int transmission = 255;
                for (int c = 0; c < 3; c++)
                    transmission = Math.Min(transmission, white[i + c] - black[i + c]);
                alpha = 255 - Math.Max(0, transmission);
            }
            for (int c = 0; c < 3; c++)
                output[j + c] = alpha == 0 ? (byte)0 : (byte)((black[i + c] * 255 + alpha / 2) / alpha);
            output[j + 3] = (byte)alpha;
        }
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
