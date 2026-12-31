using System;
using System.Collections.Generic;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

internal readonly record struct TriangleHit(int First, Vector2 UV, Vector3 Position)
{
    // Unproject the ray first. Interpolating in model space also handles perspective and seams.
    internal static TriangleHit? Pick(ReadOnlySpan<PreviewVertex> vertices, Matrix4x4 transform, Vector2 ndc,
        VisibleFaces faces = VisibleFaces.Both, bool clockwise = false, ReadOnlyMemory<MaterialBatch> batches = default)
    {
        if (!Matrix4x4.Invert(transform, out var inverse)) return null;
        Vector3 PointAt(float z)
        {
            var p = Vector4.Transform(new Vector4(ndc, z, 1), inverse);
            return new Vector3(p.X, p.Y, p.Z) / p.W;
        }
        var origin = PointAt(0);
        var ray = PointAt(1) - origin;
        TriangleHit? hit = null;
        float closest = 1;
        for (int range = 0; range < Math.Max(1, batches.Length); range++)
        {
            var batch = batches.IsEmpty ? default : batches.Span[range];
            int end = batches.IsEmpty ? vertices.Length : batch.First + batch.Count;
            var visible = batch.Material?.Faces ?? faces;
            for (int i = batch.First; i + 2 < end; i += 3)
            {
                var a = vertices[i];
                var b = vertices[i + 1];
                var c = vertices[i + 2];
                var ab = b.Position - a.Position;
                var ac = c.Position - a.Position;
                var p = Vector3.Cross(ray, ac);
                float det = Vector3.Dot(ab, p);
                if (Math.Abs(det) < 1e-10f || (visible != VisibleFaces.Both &&
                    (visible == VisibleFaces.Front) != ((det > 0) != clockwise))) continue;
                var offset = origin - a.Position;
                float u = Vector3.Dot(offset, p) / det;
                if (u < -1e-6f || u > 1.000001f) continue;
                var q = Vector3.Cross(offset, ab);
                float v = Vector3.Dot(ray, q) / det;
                if (v < -1e-6f || u + v > 1.000001f) continue;
                float t = Vector3.Dot(ac, q) / det;
                if (!(t >= 0 && t <= closest)) continue;
                closest = t;
                hit = new(i, a.UV * (1 - u - v) + b.UV * u + c.UV * v, origin + ray * t);
            }
        }
        return hit;
    }
}

public sealed partial record ModelPreviewScene
{
    internal Vector3 ToDisplay(Vector3 point)
    {
        var p = (point - Center) * Scale;
        return Md3 != null ? new(p.X, p.Z, -p.Y) : Display(p);
    }

    internal Vector3 Direction(Vector3 axis) => Md3 != null ? new(axis.X, axis.Z, -axis.Y) : Display(axis);

    internal (Vector3 Min, Vector3 Max, Vector3 Size)? Measure(ReadOnlySpan<PreviewVertex> vertices)
    {
        if (BladeRange.First == 0 || Scale <= 0) return null;
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var v in vertices[..BladeRange.First])
        {
            min = Vector3.Min(min, v.Position);
            max = Vector3.Max(max, v.Position);
        }
        var size = (max - min) / Scale;
        return (min, max, Md3 != null ? new(size.X, size.Z, size.Y) : new(size.Z, size.X, size.Y));
    }

    internal ReadOnlyMemory<MaterialBatch> ColourBatches(IReadOnlyDictionary<int, Vector4>? colours = null)
    {
        var result = Batches.ToArray();
        for (int i = 0; i < result.Length; i++)
        {
            var batch = result[i];
            var colour = colours?.GetValueOrDefault(batch.Owner, Vector4.One) ?? Vector4.One;
            var passes = batch.Material.Passes.ToArray();
            bool changed = false;
            for (int j = 0; j < passes.Length; j++)
            {
                var pass = passes[j].Definition;
                var tint = pass.Tint;
                if (pass.Rgb is ColourSource.Entity or ColourSource.InverseEntity or ColourSource.LitEntity)
                {
                    var c = pass.Rgb == ColourSource.InverseEntity ? Vector4.One - colour : colour;
                    tint = new(c.X, c.Y, c.Z, tint.W);
                    pass = pass with { Rgb = pass.Rgb == ColourSource.LitEntity && pass.Lighting == null
                        ? ColourSource.Vertex : ColourSource.Identity };
                }
                if (pass.Alpha is ColourSource.Entity or ColourSource.InverseEntity)
                {
                    tint.W = pass.Alpha == ColourSource.Entity ? colour.W : 1 - colour.W;
                    pass = pass with { Alpha = ColourSource.Identity };
                }
                if (ReferenceEquals(pass, passes[j].Definition)) continue;
                changed = true;
                passes[j] = passes[j] with { Definition = pass with { Tint = tint } };
            }
            if (changed) result[i] = batch with { Material = batch.Material with { Passes = passes } };
        }
        return result;
    }
}
