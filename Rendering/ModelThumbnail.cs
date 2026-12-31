using System;
using System.IO;
using System.Numerics;
using JediEdit.Services.Preview;
using SkiaSharp;

namespace JediEdit.Rendering;

// Headless geometry preview. The desktop renderer requires an active OpenGL context.
internal static class ModelThumbnail
{
    private const int Size = 512;

    internal static byte[] Render(byte[] bytes, bool glm)
    {
        var scene = glm ? ModelPreviewScene.Create(ModelValidation.ReadMesh("GLM thumbnail", bytes, 0, default, strict: false))
                        : ModelPreviewScene.Create(Md3Reader.Read(bytes));
        var vertices = scene.Vertices.Span;
        if (vertices.IsEmpty) throw new InvalidDataException("No visible model surfaces.");
        var view = Matrix4x4.CreateRotationY(-0.58f) * Matrix4x4.CreateRotationX(0.28f);
        Vector3 Project(Vector3 p) => Vector3.Transform(p, view) * new Vector3(152, -152, 1)
            + new Vector3(Size / 2, Size / 2, 0);

        var pixels = new int[Size * Size];
        var depth = new float[pixels.Length];
        Array.Fill(pixels, unchecked((int)0xff17212c));
        Array.Fill(depth, float.NegativeInfinity);
        long budget = 120_000_000;
        for (int i = 0; i < vertices.Length; i += 3)
        {
            var a = Project(vertices[i].Position);
            var b = Project(vertices[i + 1].Position);
            var c = Project(vertices[i + 2].Position);
            var min = Vector3.Max(Vector3.Zero, Vector3.Min(a, Vector3.Min(b, c)));
            var max = Vector3.Min(new Vector3(Size - 1), Vector3.Max(a, Vector3.Max(b, c)));
            var ab = b - a;
            var ac = c - a;
            float area = ab.X * ac.Y - ab.Y * ac.X;
            if (Math.Abs(area) < 0.001f) continue;
            budget -= ((int)max.X - (int)min.X + 1L) * ((int)max.Y - (int)min.Y + 1L);
            if (budget < 0) throw new InvalidDataException("Model exceeds thumbnail rendering budget.");

            var normal = Vector3.Normalize(Vector3.Cross(ab, ac) * new Vector3(152, 152, 1));
            if (normal.Z < 0) normal = -normal;
            float light = Math.Max(0, Vector3.Dot(normal, new Vector3(-0.4f, -0.6f, 0.68f)));
            int shade = 65 + (int)(155 * light);
            int color = unchecked((int)0xff000000) | (shade << 16) | ((shade + 15) << 8) | (shade + 28);
            for (int y = (int)min.Y; y <= max.Y; y++)
            for (int x = (int)min.X; x <= max.X; x++)
            {
                float u = ((x - a.X) * ac.Y - (y - a.Y) * ac.X) / area;
                float v = ((y - a.Y) * ab.X - (x - a.X) * ab.Y) / area;
                if (u < 0 || v < 0 || u + v > 1) continue;
                float z = a.Z + u * ab.Z + v * ac.Z;
                int index = y * Size + x;
                if (z <= depth[index]) continue;
                depth[index] = z;
                pixels[index] = color;
            }
        }
        using var bitmap = new SKBitmap(Size, Size, SKColorType.Bgra8888, SKAlphaType.Opaque);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
