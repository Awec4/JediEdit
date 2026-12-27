using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

/// <summary>What the camera shows first, in game units: a point to look at and the distance to it.</summary>
public readonly record struct EffectView(Vector3 Center, float Distance)
{
    /// <summary>Part of the window that an effect fills.</summary>
    public const float Fill = .8f;

    private const float SmallestDistance = 1, LargestDistance = 32768;

    /// <summary>Shares of the time and copies that can be out of view, so that single stray ones do not shrink
    /// the rest.</summary>
    private const double Edge = .02, Rest = .05;

    /// <summary>A point of a copy with the size around it. The weight is how long it is visible.</summary>
    private readonly record struct Spot(Vector3 Position, float Size, double Weight);

    /// <summary>The view that lets every effect fill about the same part of a square window. Lights and flashes
    /// only count when there is nothing else.</summary>
    /// <param name="materials">Has the size of models.</param>
    public static EffectView Find(EffectDefinition effect, EffectMaterials? materials = null, EffectGround? ground = null)
    {
        const int samples = 4;
        // Marks stay for ever. They count like something that is visible this long.
        const long markLife = 1000;
        var primitives = effect.AllPrimitives;
        var simulator = new EffectSimulator(effect, ground: ground);
        var spots = new List<Spot>();
        var lights = new List<Spot>();
        for (var time = TimeSpan.Zero; time <= simulator.Duration; time += TimeSpan.FromMilliseconds(EffectSimulator.StepMilliseconds))
        {
            simulator.Seek(time);
            foreach (var particle in simulator.Live) Add(particle, (long)time.TotalMilliseconds);
        }

        if (spots.Count == 0) spots = lights;
        return spots.Count == 0 ? new(default, 100) : Frame(spots);

        // Each copy counts for as long as it is visible. Bounces are only known up to the current step, so its
        // samples are taken when their time comes.
        void Add(in EffectParticle particle, long now)
        {
            var primitive = primitives[particle.Primitive];
            if (!primitive.IsDrawn) return;
            bool light = primitive.Type is EffectPrimitiveType.Light or EffectPrimitiveType.Flash;
            long life = primitive.HasLife ? particle.End - particle.Start : 0;
            double weight = primitive.HasLife ? Math.Max(life, 1) : markLife;
            for (int i = 0; i <= samples; i++)
            {
                double at = particle.Start + (double)life * i / samples;
                if (at < now || at >= now + EffectSimulator.StepMilliseconds) continue;
                var sample = EffectMotion.Sample(primitive, particle, at);
                float size = Math.Abs(sample.Size) * (light ? .3f : 1);
                float near = primitive.Type == EffectPrimitiveType.Cylinder ? Math.Abs(sample.Size2) : size;
                if (primitive.Type == EffectPrimitiveType.Emitter)
                    near = size *= materials?.ModelOf(particle.Primitive, sample)?.Radius ?? 0;
                if (!float.IsFinite(sample.Position.LengthSquared() + sample.End.LengthSquared() + size + near)) continue;
                var list = light ? lights : spots;
                if (primitive.Type is EffectPrimitiveType.Cylinder or EffectPrimitiveType.Decal or EffectPrimitiveType.OrientedParticle)
                {
                    // These lie flat, so they are not equally large in every direction.
                    var (_, side, up) = EffectAxis.From(sample.Normal);
                    foreach (var direction in (ReadOnlySpan<Vector3>)[side, -side, up, -up])
                    {
                        list.Add(new(sample.Position + near * direction, 0, weight / 8));
                        list.Add(new(sample.End + size * direction, 0, weight / 8));
                    }
                }
                else
                {
                    list.Add(new(sample.Position, near, weight / 2));
                    list.Add(new(sample.End, size, weight / 2));
                }
            }
        }
    }

    private static EffectView Frame(List<Spot> spots)
    {
        var camera = new OrbitCamera();
        Vector3 right = EffectScene.Game(camera.Right), up = EffectScene.Game(camera.Up), back = EffectScene.Game(-camera.Forward);
        var center = Middle(right) * right + Middle(up) * up + Middle(back) * back;

        // How far away the camera has to be to have this point in its view.
        float slope = Fill * camera.HalfHeight(1);
        float distance = Share(spots.Select(spot =>
        {
            var offset = spot.Position - center;
            float across = Math.Max(Math.Abs(Vector3.Dot(offset, right)), Math.Abs(Vector3.Dot(offset, up)));
            return (Vector3.Dot(offset, back) + (across + spot.Size) / slope, spot.Weight);
        }), 1 - Rest);
        return new(center, Math.Clamp(distance, SmallestDistance, LargestDistance));

        float Middle(Vector3 axis) =>
            (Share(spots.Select(s => (Vector3.Dot(s.Position, axis) - s.Size, s.Weight)), Edge) +
             Share(spots.Select(s => (Vector3.Dot(s.Position, axis) + s.Size, s.Weight)), 1 - Edge)) / 2;
    }

    /// <summary>The value that this share of the weight does not exceed.</summary>
    private static float Share(IEnumerable<(float Value, double Weight)> values, double share)
    {
        var sorted = values.OrderBy(v => v.Value).ToList();
        double left = sorted.Sum(v => v.Weight) * share;
        foreach (var (value, weight) in sorted)
            if ((left -= weight) <= 0) return value;
        return sorted[^1].Value;
    }
}
