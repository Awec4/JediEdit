using System;
using System.Collections.Generic;
using System.Numerics;

namespace JediEdit.Services.Preview;

/// <summary>A straight piece of electricity. The sizes are half its width at both ends.</summary>
public readonly record struct BoltSegment(Vector3 Start, Vector3 End, float StartSize, float EndSize);

/// <summary>Breaks electricity into a jagged line, as the game's renderer does.</summary>
public static class EffectBolt
{
    /// <summary>The game draws nothing that is shorter than one stride.</summary>
    public const float Stride = 20;
    private const int MaxStrides = 512;

    /// <param name="seed">The same seed gives the same arc.</param>
    /// <param name="shimmer">Changes only the small jags, which the game picks anew in every frame.</param>
    public static void Build(Vector3 start, Vector3 end, float size, float chaos, bool tapered, ulong seed, ulong shimmer,
        List<BoltSegment> output)
    {
        float length = Vector3.Distance(start, end);
        // Also false for values that are not finite.
        if (!(length >= Stride && length < float.PositiveInfinity)) return;
        var axis = EffectAxis.From(end - start);
        float stride = Math.Max(Stride, length / MaxStrides);
        var random = new EffectRandom(seed);
        var jags = new EffectRandom(EffectRandom.Mix(seed) + shimmer);
        var drift = new Vector3(10);
        var last = start;
        float lastSize = size;
        for (int i = 0; ; i++)
        {
            float along = (i + 1) * stride;
            bool done = along + stride > length;
            float fraction = done ? 1 : along / length;
            // The drift adds up, but fades to nothing at the end.
            drift += axis.Transform(new(3 * Signed(random, 3 * i), 7 * chaos * Signed(random, 3 * i + 1),
                7 * chaos * Signed(random, 3 * i + 2)));
            var next = Vector3.Lerp(start + drift, end, fraction);
            float nextSize = tapered ? size * (1 - fraction * fraction) : size;
            Jag(next, last, nextSize, lastSize, jags, 6 * i, output);
            if (done) return;
            (last, lastSize) = (next, nextSize);
        }
    }

    private static float Signed(EffectRandom random, int channel) => 2 * random.Next(channel) - 1;

    /// <summary>Replaces a line with three that go back and forth across it.</summary>
    private static void Jag(Vector3 start, Vector3 end, float startSize, float endSize, EffectRandom random, int channel,
        List<BoltSegment> output)
    {
        var first = new Vector3(.66f + .1f * Signed(random, channel), .07f + .025f * Signed(random, channel + 1),
            .07f + .025f * Signed(random, channel + 2));
        var second = new Vector3(.33f + .1f * Signed(random, channel + 3), -first.Y + .02f * Signed(random, channel + 4),
            -first.Z + .02f * Signed(random, channel + 5));
        var axis = EffectAxis.From(end - start);
        float across = .7f * Vector3.Distance(start, end);
        var a = Point(first);
        var b = Point(second);
        float sizeA = startSize * .666f + endSize * .333f, sizeB = startSize * .333f + endSize * .666f;
        output.Add(new(start, a, startSize, sizeA));
        output.Add(new(b, a, sizeA, sizeB));
        output.Add(new(b, end, sizeB, endSize));

        Vector3 Point(Vector3 shape) => Vector3.Lerp(end, start, shape.X) + across * (shape.Y * axis.Right + shape.Z * axis.Up);
    }
}
