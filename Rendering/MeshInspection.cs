using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed record TriangleAtlas(int First, Vector2[] Corners, TextureImage Image, string Path)
{
    public string Caption => $"{Path} · " + string.Join("   ", Corners.Select((p, i) => $"{i + 1} ({p.X:0.###}, {p.Y:0.###})"));
    public bool Missing => ReferenceEquals(Image, TextureLoader.Missing);
}

internal readonly record struct MeshEdge(int A, int B, int Uses);
internal sealed record MeshCheck(string Name, MeshEdge[] Edges)
{
    public override string ToString() => Edges.Length == 0 ? $"{Name} · closed" :
        $"{Name} · {Edges.Count(e => e.Uses == 1)} open · {Edges.Count(e => e.Uses != 1)} non-manifold or reversed · unsuitable for shadow volumes";

    // Weld coincident positions for this diagnostic only. UV seams often duplicate vertices.
    internal static MeshCheck Check(string name, ReadOnlySpan<PreviewVertex> vertices, int first = 0)
    {
        var ids = new Dictionary<Vector3, int>();
        var edges = new Dictionary<(int A, int B), (int Count, int Direction)>();
        for (int i = 0; i < vertices.Length; i++)
        {
            int j = i % 3 == 2 ? i - 2 : i + 1;
            var a = vertices[i].Position;
            var b = vertices[j].Position;
            ids.TryAdd(a, first + i);
            ids.TryAdd(b, first + j);
            int from = ids[a], to = ids[b];
            var key = (Math.Min(from, to), Math.Max(from, to));
            var old = edges.GetValueOrDefault(key);
            edges[key] = (old.Count + 1, old.Direction + (from < to ? 1 : -1));
        }
        return new(name, [.. edges.Where(e => e.Value.Count != 2 || e.Value.Direction != 0 || e.Key.A == e.Key.B)
            .Select(e => new MeshEdge(e.Key.A, e.Key.B, e.Value.Count))]);
    }
}

public sealed partial record ModelPreviewScene
{
    // A linear ramp gives the same colour at a shared weight whether it is
    // stored on a vertex or interpolated across a triangle by the GPU.
    internal static Vector3 WeightColour(float weight) =>
        Vector3.Lerp(new Vector3(32, 48, 160), new Vector3(255, 224, 64), Math.Clamp(weight, 0, 1)) / 255;

    internal Vector3[] WeightColours(int bone)
    {
        var colours = new Vector3[BladeRange.First];
        foreach (var surface in Surfaces)
        {
            if (surface.Index < 0) continue;
            for (int i = 0; i < surface.Count; i++)
                colours[surface.First + i] = WeightColour(Influence(surface.Index, surface.Indices[i], bone));
        }
        return colours;
    }

    internal static readonly PreparedMaterial VertexPaint = new(VisibleFaces.Both, new[]
    {
        new PreparedPass(new(1, "$whiteimage", TextureAddress.Repeat, TextureUsage.SrgbColor)
            { Rgb = ColourSource.Vertex }, MaterialCompiler.NeutralFallback, null)
    });

    internal ModelPreviewScene OverrideShader(IReadOnlySet<int> indices, string shader) =>
        this with { Surfaces = Surfaces.Select(s => indices.Contains(s.Index) ? s with { Shader = shader } : s).ToImmutableArray() };

    internal MeshCheck[] CheckEdges() => Surfaces.Select(s => MeshCheck.Check(s.Name,
        Vertices.Span.Slice(s.First, s.Count), s.First)).ToArray();

    internal bool Affected(int surface, int vertex, int bone, double threshold) =>
        Influence(surface, vertex, bone) is > 0 and var weight && weight >= (float)threshold;

    internal float Influence(int surface, int vertex, int bone)
    {
        if (GlmMesh == null || (uint)surface >= GlmMesh.Surfaces.Length) return 0;
        float total = 0;
        foreach (var weight in GlmMesh.Surfaces[surface].Weights[vertex])
            if (weight.BoneIndex == bone) total += weight.Weight;
        return total;
    }

    internal TriangleAtlas? Atlas(int first, TimeSpan time)
    {
        foreach (var batch in Batches.Span)
        {
            if (first < batch.First || first + 3 > batch.First + batch.Count || batch.Material.Passes.IsEmpty) continue;
            var pass = batch.Material.Passes.Span[0];
            foreach (var p in batch.Material.Passes.Span)
                if (!p.Definition.Path.StartsWith('$')) { pass = p; break; }
            var def = pass.Definition;
            string path = def.Animation is { } anim ? anim.Paths[anim.FrameAt(time)] : def.Path;
            return new(first, [.. Vertices.Slice(first, 3).ToArray().Select(v => v.UV)], pass.Sample(time).Image, path);
        }
        return null;
    }
}
