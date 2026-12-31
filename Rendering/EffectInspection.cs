using System;
using System.Collections.Generic;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

internal enum GuideKind { Origin, Direction, Path, Trace, Miss, Normal, Radius }
internal readonly record struct EffectGuide(GuideKind Kind, Vector3 From, Vector3 To);

public sealed partial class EffectScene
{
    private readonly EffectTimeline? _timeline;
    private long _omittedVertices;

    internal string Counts(TimeSpan time)
    {
        _simulator.Seek(time);
        long liveLimit = Dropped - _simulator.OverBudget - _simulator.QueueFull;
        return $"{_simulator.Live.Length} live · {Dropped} omitted" +
            (Dropped == 0 ? "" : $" (step {_simulator.OverBudget}, queue {_simulator.QueueFull}, live limit {liveLimit})") +
            (_simulator.Stopped == 0 ? "" : $" · {_simulator.Stopped} stopped at depth {EffectSimulator.MaxDepth}") +
            (_omittedVertices == 0 ? "" : $" · {_omittedVertices} vertices over frame limit");
    }

    internal List<EffectGuide> Guides(TimeSpan time)
    {
        var guides = new List<EffectGuide>();
        Vector3 Point(Vector3 p) => Display(p - _center) * _scale;
        void Segment(GuideKind kind, Vector3 from, Vector3 to) => guides.Add(new(kind, Point(from), Point(to)));
        void Normal(Vector3 p, Vector3 normal) => Segment(GuideKind.Normal, p, p + normal * (.32f / _scale));
        void Arc(EffectPath path, double end)
        {
            if (path.IsResting || end <= path.Start) return;
            var start = path.Position;
            for (int i = 1; i <= 12; i++)
            {
                var next = path.PositionAt(path.Start + (end - path.Start) * i / 12);
                Segment(GuideKind.Path, start, next);
                start = next;
            }
        }

        _simulator.Seek(time);
        double now = time.TotalMilliseconds;
        foreach (var copy in _simulator.Live)
        {
            var primitive = _primitives[copy.Primitive];
            if (_hidden[copy.Root]) continue;
            var detail = _timeline?.Detail(copy.Seed);
            var path = detail?.Copy.Path ?? copy.Path;
            var sample = EffectMotion.Sample(primitive, copy, now);
            Segment(GuideKind.Origin, path.Position, path.Position);
            Segment(GuideKind.Direction, path.Position, path.Position + path.Axis.Forward * (.25f / _scale));
            if (detail != null)
                foreach (var impact in detail.Collisions)
                {
                    if (impact.Time > now) break;
                    Arc(impact.Path, impact.Time);
                    Normal(impact.Position, impact.Normal);
                }
            Arc(copy.Path, now);
            if (primitive.IsTraced)
            {
                Segment(path.Hit ? GuideKind.Trace : GuideKind.Miss, path.Position, path.Target);
                if (path.Hit) Normal(path.Target, path.HitNormal);
            }
            if (primitive.Type == EffectPrimitiveType.Decal)
            {
                Segment(GuideKind.Trace, path.Position, sample.Position);
                Normal(sample.Position, sample.Normal);
            }
            if (primitive.Type == EffectPrimitiveType.Light)
                foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY })
                {
                    Vector3 Ring(float angle) => sample.Position +
                        (axis * MathF.Cos(angle) + Vector3.UnitZ * MathF.Sin(angle)) * sample.Size;
                    for (int i = 0; i < 32; i++) Segment(GuideKind.Radius, Ring(MathF.Tau * i / 32), Ring(MathF.Tau * (i + 1) / 32));
                }
        }
        return guides;
    }
}
