using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using JediEdit.Services.Preview;
using SkiaSharp;

namespace JediEdit.Rendering;

internal sealed record UvLayout(int First, int Count, int Width, int Height)
{
    internal static UvLayout Select(ModelPreviewScene scene, int surface, TimeSpan time)
    {
        var part = scene.Surfaces.FirstOrDefault(s => s.Index == surface && s.Owner == 0);
        if (surface < 0 || part.Count == 0) throw new InvalidDataException("Choose a visible body surface.");
        if (scene.Atlas(part.First, time) is not { Missing: false } atlas || atlas.Path.StartsWith('$'))
            throw new InvalidDataException("The selected surface has no usable texture atlas.");
        return new(part.First, part.Count, atlas.Image.Width, atlas.Image.Height);
    }

    internal byte[] Export(ReadOnlyMemory<PreviewVertex> vertices, bool svg)
    {
        if (Width < 1 || Height < 1 || (long)Width * Height > 16777216)
            throw new InvalidDataException("UV export is limited to 16 megapixels.");
        Vector2 Pixel(int i) => vertices.Span[First + i].UV * new Vector2(Width, Height);
        if (svg)
        {
            var text = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Width}\" height=\"{Height}\" viewBox=\"0 0 {Width} {Height}\"><path stroke=\"white\" fill=\"none\" d=\"");
            for (int i = 0; i < Count; i++)
            {
                var p = Pixel(i);
                text.Append(i % 3 == 0 ? 'M' : 'L').Append(p.X.ToString("R", CultureInfo.InvariantCulture))
                    .Append(' ').Append(p.Y.ToString("R", CultureInfo.InvariantCulture));
                if (i % 3 == 2) text.Append('Z');
            }
            return Encoding.UTF8.GetBytes(text.Append("\"/></svg>").ToString());
        }
        using var image = SKSurface.Create(new SKImageInfo(Width, Height));
        image.Canvas.Clear(SKColors.Transparent);
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true, StrokeWidth = 1 };
        for (int i = 0; i < Count; i++)
        {
            var a = Pixel(i);
            var b = Pixel(i % 3 == 2 ? i - 2 : i + 1);
            image.Canvas.DrawLine(a.X, a.Y, b.X, b.Y, ink);
        }
        using var snapshot = image.Snapshot();
        using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    internal static readonly PreparedMaterial Checker = new(VisibleFaces.Both, new[]
    {
        new PreparedPass(new(1, "UV checker", TextureAddress.Repeat, TextureUsage.SrgbColor)
            { Rgb = ColourSource.Vertex }, new(2, 2, new byte[] {
                255,255,255,255, 88,88,88,255, 88,88,88,255, 255,255,255,255 }), null)
    });

    internal void Paint(Span<PreviewVertex> vertices)
    {
        for (int i = First; i < First + Count; i += 3)
        {
            var colour = Stretch(vertices[i], vertices[i+1], vertices[i+2]);
            for (int j = i; j < i + 3; j++)
                vertices[j] = vertices[j] with { Color = colour,
                    UV = vertices[j].UV * new Vector2(Width, Height) * (12f / Math.Max(Width, Height)) };
        }
    }

    internal Vector3 Stretch(PreviewVertex a, PreviewVertex b, PreviewVertex c)
    {
        var ab = b.Position - a.Position;
        var ac = c.Position - a.Position;
        var pixels = new Vector2(Width, Height);
        var p = (b.UV - a.UV) * pixels;
        var q = (c.UV - a.UV) * pixels;
        var invalid = new Vector3(1, 0, 1);
        if (Math.Abs(p.X * q.Y - p.Y * q.X) < 1e-9f) return invalid;
        // The common UV determinant cancels in the ratio of the two singular values.
        var u = ab * q.Y - ac * p.Y;
        var v = ac * p.X - ab * q.X;
        float x = u.LengthSquared(), y = v.LengthSquared(), xy = Vector3.Dot(u, v);
        float delta = MathF.Sqrt((x - y) * (x - y) + 4 * xy * xy);
        if (!(x + y > delta)) return invalid;
        float ratio = MathF.Sqrt((x + y + delta) / (x + y - delta));
        var colour = Math.Abs(2 * xy) > Math.Abs(x - y) ? new Vector3(1, .7f, .1f)
            : x >= y ? new Vector3(1, .22f, .12f) : new Vector3(.1f, .65f, 1);
        return Vector3.Lerp(Vector3.One, colour, Math.Min(1, ratio - 1));
    }
}
