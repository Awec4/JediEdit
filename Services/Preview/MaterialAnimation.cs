using System;
using System.Collections.Generic;
using System.Numerics;

namespace JediEdit.Services.Preview;

public sealed record AnimatedMap(double FramesPerSecond, IReadOnlyList<string> Paths, bool OneShot)
{
    public int FrameAt(TimeSpan time)
    {
        double frame = Math.Floor(Math.Max(0, time.TotalSeconds) * FramesPerSecond);
        return OneShot ? (int)Math.Min(frame, Paths.Count - 1) : (int)(frame % Paths.Count);
    }
}

public enum WaveShape { Sin, Triangle, Square, Sawtooth, InverseSawtooth, Noise, Random }

public readonly record struct ShaderWave(WaveShape Shape, float Base, float Amplitude, float Phase, float Frequency)
{
    public double Cycle(double seconds) => Phase + seconds * Frequency;

    public float Evaluate(double seconds)
    {
        double cycle = Cycle(seconds);
        double t = cycle - Math.Floor(cycle);
        double value = Shape switch
        {
            WaveShape.Sin => Math.Sin(Math.Tau * t),
            WaveShape.Triangle => 1 - 4 * Math.Abs((t + 0.25) % 1 - 0.5),
            WaveShape.Square => t < 0.5 ? 1 : -1,
            WaveShape.Sawtooth => t,
            WaveShape.InverseSawtooth => 1 - t,
            WaveShape.Noise => Noise((seconds + Phase) * Frequency),
            WaveShape.Random => 1 + Noise(Math.Truncate(seconds * 1000 + Phase)) <= Frequency ? 1 : 0,
            _ => throw new ArgumentOutOfRangeException()
        };
        return (float)(Base + Amplitude * value);
    }

    // A fixed table makes noise repeatable when scrubbing on different platforms.
    private static readonly float[] NoiseTable = CreateNoise();

    private static float[] CreateNoise()
    {
        var random = new Random(1001);
        var values = new float[256];
        for (int i = 0; i < values.Length; i++) values[i] = random.NextSingle() * 2 - 1;
        return values;
    }

    private static double Noise(double time)
    {
        int index = (int)(Math.Floor(time) % 256) & 255;
        double fraction = time - Math.Floor(time);
        return NoiseTable[index] * (1 - fraction) + NoiseTable[(index + 1) & 255] * fraction;
    }
}

public enum ModifierKind { Transform, Scroll, Rotate, Stretch, Turbulence }

public readonly record struct TextureModifier(ModifierKind Kind, Matrix3x2 Matrix = default,
    Vector2 Speed = default, ShaderWave Wave = default)
{
    public SampledModifier Sample(double seconds)
    {
        var centre = new Vector2(0.5f);
        static float Fraction(double n) => (float)(n - Math.Floor(n));
        switch (Kind)
        {
            case ModifierKind.Scroll:
                return new(Matrix3x2.CreateTranslation(Fraction(seconds * Speed.X), Fraction(seconds * Speed.Y)));
            case ModifierKind.Rotate:
                return new(Matrix3x2.CreateRotation((float)(-seconds * Speed.X % 360 * Math.PI / 180), centre));
            case ModifierKind.Stretch:
                float scale = Wave.Evaluate(seconds);
                return new(MathF.Abs(scale) < 1e-6f ? Matrix3x2.Identity : Matrix3x2.CreateScale(1 / scale, centre));
            case ModifierKind.Turbulence:
                return new(Matrix3x2.Identity, Wave.Amplitude, Fraction(Wave.Cycle(seconds)));
            default:
                return new(Matrix);
        }
    }
}

public readonly record struct SampledModifier(Matrix3x2 Matrix, float Amplitude = 0, float Phase = 0)
{
    public Vector2 Apply(Vector2 uv, Vector3 position)
    {
        if (Amplitude == 0) return Vector2.Transform(uv, Matrix);
        return uv + Amplitude * new Vector2(
            MathF.Sin(MathF.Tau * (Phase + (position.X + position.Z) / 1024)),
            MathF.Sin(MathF.Tau * (Phase + position.Y / 1024)));
    }
}

public readonly record struct PassSample(TextureImage Image, Vector4 Tint, ReadOnlyMemory<SampledModifier> Modifiers)
{
    public Vector2 Transform(Vector2 uv, Vector3 position)
    {
        var result = uv;
        foreach (var modifier in Modifiers.Span) result = modifier.Apply(result, position);
        return float.IsFinite(result.X) && float.IsFinite(result.Y) ? result : uv;
    }
}
