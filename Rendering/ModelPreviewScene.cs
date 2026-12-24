using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Preview;

namespace JediEdit.Rendering;

public sealed record ModelPreviewScene(ReadOnlyMemory<PreviewVertex> Vertices, string Summary, string Warnings)
{
    private readonly record struct Mesh(ImmutableArray<int> Indices, ImmutableArray<MeshVertex> Vertices,
        ImmutableArray<Vector2> TextureCoordinates);

    public static ModelPreviewScene Create(Md3Model model, CancellationToken cancellation = default) =>
        Build(model.Surfaces.Select(s => new Mesh(s.Indices, s.Frames[0], s.TextureCoordinates)).ToArray(),
            $"Tags {model.Frames[0].Tags.Length} · Frame 1 of {model.Frames.Length}",
            string.Join(Environment.NewLine, model.CompatibilityWarnings), cancellation);

    public static ModelPreviewScene Create(GlmModel model, CancellationToken cancellation = default) =>
        Build(model.Surfaces.Where(s => s.VisibleByDefault)
                .Select(s => new Mesh(s.Indices, s.Vertices, s.TextureCoordinates)).ToArray(),
            $"Bind pose · LOD 0 · Bones {model.BoneCount} · Bolts {model.Surfaces.Count(s => s.IsBolt)} · {model.GlaPath}",
            string.Join(Environment.NewLine, model.Warnings), cancellation, ghoul2: true);

    private static ModelPreviewScene Build(Mesh[] meshes, string details, string warnings,
        CancellationToken cancellation, bool ghoul2 = false)
    {
        int count = meshes.Sum(s => s.Indices.Length);
        // Bound both the expanded triangle list and the backend's clip-space buffer.
        if (count > 3 * 524288)
            throw new InvalidDataException("Model exceeds the preview budget of 524288 triangles.");

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var surface in meshes)
        {
            cancellation.ThrowIfCancellationRequested();
            var pose = surface.Vertices;
            foreach (int index in surface.Indices)
            {
                min = Vector3.Min(min, pose[index].Position);
                max = Vector3.Max(max, pose[index].Position);
            }
        }

        var vertices = new PreviewVertex[count];
        if (count > 0)
        {
            var center = (min + max) * 0.5f;
            float scale = 3f / Math.Max(Vector3.Distance(min, max), 0.001f);
            var light = Vector3.Normalize(new Vector3(-1, -2, 3));
            int cursor = 0;
            foreach (var surface in meshes)
            {
                var pose = surface.Vertices;
                foreach (int index in surface.Indices)
                {
                    if ((cursor & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                    var vertex = pose[index];
                    var p = (vertex.Position - center) * scale;
                    var normal = vertex.Normal;
                    // Ghoul2's root matrix rotates the authored mesh 90 degrees about Z.
                    if (ghoul2)
                    {
                        p = new(-p.Y, p.X, p.Z);
                        normal = new(-normal.Y, normal.X, normal.Z);
                    }
                    float diffuse = Math.Max(0, Vector3.Dot(light, normal));
                    var color = new Vector3(0.83f, 0.9f, 1f) * (0.32f + 0.68f * diffuse);
                    vertices[cursor++] = new(new(p.X, p.Z, -p.Y), color, surface.TextureCoordinates[index]);
                }
            }
        }

        string geometry = count == 0 ? "No drawable triangles" :
            $"Surfaces {meshes.Length} · Vertices {meshes.Sum(s => s.Vertices.Length)} · Triangles {count / 3}";
        return new(vertices, $"{geometry} · {details}", warnings);
    }
}
