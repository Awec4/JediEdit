using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Preview;

namespace JediEdit.Rendering;

public sealed record Md3Preview(ReadOnlyMemory<PreviewVertex> Vertices, string Summary, string Warnings)
{
    public static Md3Preview Create(Md3Model model, CancellationToken cancellation = default)
    {
        int count = model.Surfaces.Sum(s => s.Indices.Length);
        // Bound both the expanded triangle list and the backend's clip-space buffer.
        if (count > 3 * 524288)
            throw new InvalidDataException("Model exceeds the preview budget of 524288 triangles.");

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var surface in model.Surfaces)
        {
            cancellation.ThrowIfCancellationRequested();
            var pose = surface.Frames[0];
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
            foreach (var surface in model.Surfaces)
            {
                var pose = surface.Frames[0];
                foreach (int index in surface.Indices)
                {
                    if ((cursor & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                    var vertex = pose[index];
                    var p = (vertex.Position - center) * scale;
                    float diffuse = Math.Max(0, Vector3.Dot(light, vertex.Normal));
                    var color = new Vector3(0.83f, 0.9f, 1f) * (0.32f + 0.68f * diffuse);
                    vertices[cursor++] = new(new(p.X, p.Z, -p.Y), color, surface.TextureCoordinates[index]);
                }
            }
        }

        string geometry = count == 0 ? "No drawable triangles" :
            $"Surfaces {model.Surfaces.Length} · Vertices {model.Surfaces.Sum(s => s.TextureCoordinates.Length)} · Triangles {count / 3}";
        return new(vertices, $"{geometry} · Tags {model.Frames[0].Tags.Length} · Frame 1 of {model.Frames.Length}",
            string.Join(Environment.NewLine, model.CompatibilityWarnings));
    }
}
