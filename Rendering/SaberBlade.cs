using System;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public readonly record struct SaberBlade(float Length, float Radius, Vector3 Color);

internal sealed record BladeRig(ImmutableArray<BladeRig.Binding> Bindings, bool Ghoul2)
{
    internal sealed record Binding(SaberBlade Blade, int Tag, GlmSurface? Bolt, int Number);
    private const int Sides = 12;
    internal const int VertexCount = Sides * 12;
    internal int Count => Bindings.Length * VertexCount;

    // The two cap centres in the first side survive all parent and child transforms.
    internal static BladeSweep Segment(ReadOnlySpan<PreviewVertex> vertices, float floor) =>
        new(vertices[0].Position, vertices[11].Position, floor);

    internal static BladeRig Resolve(ImmutableArray<SaberBlade> blades, Md3Model? md3,
        ImmutableArray<GlmSurface> bolts, Matrix4x4[]? bones, ref string warnings)
    {
        var bindings = ImmutableArray.CreateBuilder<Binding>();
        for (int i = 0; i < blades.Length; i++)
        {
            var blade = blades[i];
            if (!(blade.Length > 0 && blade.Radius > 0) || !float.IsFinite(blade.Length + blade.Radius)) continue;
            string prefix = md3 == null ? "*" : "tag_";
            string name = $"{prefix}blade{i + 1}";
            string[] candidates = i == 0 ? [name, prefix + "blade", prefix + "flash"] : [name];
            Binding? binding = null;
            foreach (string candidate in candidates)
            {
                if (md3 != null)
                {
                    var tags = md3.Frames[0].Tags;
                    int index = Enumerable.Range(0, tags.Length).FirstOrDefault(j =>
                        tags[j].Name.Equals(candidate, StringComparison.OrdinalIgnoreCase), -1);
                    if (index < 0 || !(tags[index].AxisX.LengthSquared() > 1e-10f)) continue;
                    binding = new(blade, index, null, i + 1);
                }
                else
                {
                    var bolt = bolts.FirstOrDefault(b => b.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase));
                    if (bolt == null || VehiclePose.Bolt(bolt, bones) == null) continue;
                    binding = new(blade, -1, bolt, i + 1);
                }
                break;
            }
            if (binding != null) bindings.Add(binding);
            else warnings = (warnings + Environment.NewLine + $"Missing or invalid {name} for blade {i + 1}.").Trim();
        }
        return new(bindings.ToImmutable(), md3 == null);
    }

    // MD3 tags use local X. Ghoul2 blade bolts point along negative local Y.
    private Vector3 Forward(Md3Tag tag) => Ghoul2 ? -tag.AxisY : Vector3.Normalize(tag.AxisX);

    internal void Fit(Md3Model? model, Matrix4x4[]? bones, Action<Vector3> include)
    {
        foreach (var binding in Bindings)
        {
            void Add(Md3Tag tag)
            {
                var direction = Forward(tag);
                if (!float.IsFinite(direction.X)) return;
                var tip = tag.Origin + direction * binding.Blade.Length;
                var margin = new Vector3(binding.Blade.Radius);
                include(Vector3.Min(tag.Origin, tip) - margin);
                include(Vector3.Max(tag.Origin, tip) + margin);
            }
            if (model != null)
                foreach (var frame in model.Frames) Add(frame.Tags[binding.Tag]);
            else if (VehiclePose.Bolt(binding.Bolt!, bones) is { } bolt) Add(bolt);
        }
    }

    internal void Write(Md3Animation? model, Md3Sample sample, Matrix4x4[]? bones,
        Vector3 center, float scale, Span<PreviewVertex> output)
    {
        foreach (var binding in Bindings)
        {
            var tag = model != null ? model.Tag(sample, binding.Tag) : VehiclePose.Bolt(binding.Bolt!, bones);
            var vertices = output[..VertexCount];
            output = output[VertexCount..];
            var axis = tag.HasValue ? Forward(tag.Value) : Vector3.Zero;
            if (tag is not { } anchor || !float.IsFinite(axis.X))
            {
                vertices.Clear();
                continue;
            }
            var blade = binding.Blade;
            var u = Vector3.Normalize(Vector3.Cross(axis, Math.Abs(axis.Z) < .9f ? Vector3.UnitZ : Vector3.UnitX));
            var v = Vector3.Cross(axis, u);
            var length = axis * blade.Length;
            PreviewVertex Vertex(Vector3 offset)
            {
                var p = (anchor.Origin + offset - center) * scale;
                return new(Ghoul2 ? new(-p.Y, p.Z, -p.X) : new(p.X, p.Z, -p.Y), blade.Color, default);
            }

            var start = Vertex(default);
            var end = Vertex(length);
            var previous = Vertex(u * blade.Radius);
            var previousTip = Vertex(u * blade.Radius + length);
            int cursor = 0;
            for (int i = 1; i <= Sides; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / Sides);
                var offset = (cos * u + sin * v) * blade.Radius;
                var next = Vertex(offset);
                var nextTip = Vertex(offset + length);
                ReadOnlySpan<PreviewVertex> segment = [
                    start, next, previous,
                    previous, next, nextTip,
                    previous, nextTip, previousTip,
                    previousTip, nextTip, end
                ];
                segment.CopyTo(vertices[cursor..]);
                cursor += segment.Length;
                previous = next;
                previousTip = nextTip;
            }
        }
    }
}
