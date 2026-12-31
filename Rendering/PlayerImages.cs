using System;
using System.IO;
using System.Linq;
using System.Numerics;
using JediEdit.Services.Preview;
using SkiaSharp;

namespace JediEdit.Rendering;

internal static class PlayerImages
{
    internal static string PortraitName(ModelPreviewScene scene)
    {
        if (scene is not { GlmMesh: not null, Skeleton: not null, Skin: { Path: { } path, Warning: null } } || path.Contains('|'))
            throw new InvalidDataException("Choose a single available skin for a skinned GLM.");
        ModelCapture.RequireMaterials(scene);
        return "icon_" + SkinName(path) + ".png";
    }

    internal static string SkinName(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));
        return stem.StartsWith("model_", StringComparison.OrdinalIgnoreCase) ? stem[6..] :
            stem.Equals("model", StringComparison.OrdinalIgnoreCase) ? "default" : stem;
    }

    internal static byte[] Crop(SKBitmap image, double x, double y, double size)
    {
        float side = Math.Max(1, Math.Min(image.Width, image.Height) * (float)Math.Clamp(size, .05, 1));
        float left = (image.Width - side) * (float)Math.Clamp(x, 0, 1);
        float top = (image.Height - side) * (float)Math.Clamp(y, 0, 1);
        using var surface = SKSurface.Create(new SKImageInfo(256, 256));
        surface.Canvas.Clear(SKColors.Transparent);
        using var source = SKImage.FromBitmap(image);
        surface.Canvas.DrawImage(source, new SKRect(left, top, left + side, top + side), new SKRect(0,0,256,256),
            new SKSamplingOptions(SKFilterMode.Linear));
        using var snapshot = surface.Snapshot();
        using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    internal static ModelPreviewScene Inspect(GlbInspection glb)
    {
        var positions = glb.Vertices.Select(v => GlbInspection.ZUp(v.Pose(glb.Joints))).ToArray();
        var min = positions.Aggregate(Vector3.Min);
        var max = positions.Aggregate(Vector3.Max);
        float scale = 3 / Math.Max(.0001f, Vector3.Distance(min, max));
        var center = (max + min) / 2;
        var vertices = new PreviewVertex[glb.Indices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            int index = glb.Indices[i];
            var point = (positions[index] - center) * scale;
            vertices[i] = new(new(point.X, point.Z, -point.Y), Vector3.One, glb.Vertices[index].UV);
        }
        var batches = glb.Parts.Select(part =>
        {
            var pass = new PreparedPass(new(1, "GLB base colour", TextureAddress.Repeat, TextureUsage.SrgbColor)
                { Tint = part.Material.Factor }, part.Material.Image ?? MaterialCompiler.NeutralFallback, null);
            return new MaterialBatch(part.FirstIndex, part.IndexCount, new(VisibleFaces.Both, new[] { pass }));
        }).ToArray();
        return new(vertices, "GLB", "") { Batches = batches, Scale = scale };
    }
}
