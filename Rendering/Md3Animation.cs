using System;
using System.Collections.Immutable;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

/// <summary>Visible surfaces in material range order, with one fit for all poses and tags.</summary>
public sealed class Md3Animation(ImmutableArray<Md3Frame> frames, ImmutableArray<Md3Surface> surfaces,
    Vector3 center, float scale)
{
    internal BladeRig? Blades { get; init; }
    internal ImmutableArray<Md3Tag> Tags => frames[0].Tags;
    internal ImmutableArray<Equipment> Attachments { get; init; } = [];
    internal Md3Animation Attach(ImmutableArray<Equipment> items) => new(frames, surfaces, center, scale) { Attachments = items, Blades = Blades };

    public void WriteVertices(Md3Sample sample, Span<PreviewVertex> output, bool includeAttachments = true)
    {
        int cursor = 0;
        foreach (var surface in surfaces)
        {
            var first = surface.Frames[sample.First];
            var second = surface.Frames[sample.Second];
            foreach (int index in surface.Indices)
            {
                var a = first[index];
                var b = second[index];
                var position = Vector3.Lerp(a.Position, b.Position, sample.Fraction);
                var normal = Vector3.Lerp(a.Normal, b.Normal, sample.Fraction);
                // Opposing normals cancel at the midpoint. Use the same perpendicular
                // in both directions, including the return interval of a two-pose loop.
                if (normal.LengthSquared() < 1e-10f)
                {
                    var axis = sample.First < sample.Second ? a.Normal : b.Normal;
                    normal = Vector3.Cross(axis, Math.Abs(axis.X) < .9f ? Vector3.UnitX : Vector3.UnitY);
                }
                output[cursor++] = ModelPreviewScene.LitVertex((position - center) * scale,
                    Vector3.Normalize(normal), surface.TextureCoordinates[index], out _);
            }
        }
        Blades?.Write(this, sample, null, center, scale, output[cursor..]);
        if (includeAttachments)
            foreach (var item in Attachments) item.Write(this, sample, null, center, scale, output);
    }

    public Md3Tag Tag(Md3Sample sample, int index)
    {
        var a = frames[sample.First].Tags[index];
        if (sample.Fraction == 0) return a;
        var b = frames[sample.Second].Tags[index];
        var rotation = Quaternion.Slerp(Rotation(a), Rotation(b), sample.Fraction);
        return new(a.Name, Vector3.Lerp(a.Origin, b.Origin, sample.Fraction),
            Vector3.Transform(Vector3.UnitX, rotation), Vector3.Transform(Vector3.UnitY, rotation),
            Vector3.Transform(Vector3.UnitZ, rotation));
    }

    private static Quaternion Rotation(Md3Tag tag)
    {
        var q = Quaternion.CreateFromRotationMatrix(tag.Transform);
        return float.IsFinite(q.LengthSquared()) && q.LengthSquared() > 0 ? Quaternion.Normalize(q) : Quaternion.Identity;
    }

    public ImmutableArray<VehicleMarker> Markers(Md3Sample sample)
    {
        var markers = ImmutableArray.CreateBuilder<VehicleMarker>(frames[sample.First].Tags.Length);
        for (int i = 0; i < markers.Capacity; i++)
        {
            var tag = Tag(sample, i);
            markers.Add(new(tag.Name, Display((tag.Origin - center) * scale), null, Display(tag.AxisX)));
        }
        return markers.MoveToImmutable();
    }

    private static Vector3 Display(Vector3 v) => new(v.X, v.Z, -v.Y);
}
