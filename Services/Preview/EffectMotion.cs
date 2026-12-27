using System;
using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>One copy at a moment, in game units with Z up. <paramref name="End"/> is the other end of a line or
/// tail and <paramref name="Normal"/> the direction an oriented particle faces. <paramref name="Color"/> is not
/// limited to 1, because lights are not either. <paramref name="Shader"/> is an index into the primitive's list,
/// or -1.</summary>
public readonly record struct EffectSample(Vector3 Position, Vector3 End, Vector3 Normal, float Size, float Rotation,
    Vector3 Color, float Alpha, int Shader);

/// <summary>Finds where a copy is and how it looks. The effect starts at the origin and points up. The game adds
/// up its motion frame by frame. Here it is a function of time, so the frame rate does not matter.</summary>
public static class EffectMotion
{
    /// <summary>The preview has no surface that could end a traced line.</summary>
    public const float TraceLength = 256;

    // Every random value has its own channel, so editing one field leaves the others alone.
    private const int Turn = 0, Origin = 1, Origin2 = 4, Velocity = 7, Acceleration = 10, Gravity = 13, Radius = 14,
        Height = 15, Longitude = 16, Latitude = 17, Along = 18, Rotation = 19, RotationDelta = 20, ColorStart = 21,
        ColorEnd = 24, ColorParameter = 27, Alpha = 28, Size = 31, Length = 34, Shader = 37, Flicker = 64;

    public static EffectSample Sample(EffectPrimitive primitive, in EffectParticle particle, double milliseconds)
    {
        var random = new EffectRandom(particle.Seed);
        var flags = primitive.SpawnFlags;
        double life = particle.End - particle.Start;
        double age = Math.Clamp(milliseconds - particle.Start, 0, life);
        var axis = Axis.From(Vector3.UnitZ);
        if (flags.HasFlag(EffectSpawnFlags.RandRotAroundFwd)) axis = axis.Turned(random.Next(Turn) * MathF.Tau);

        bool relative = primitive.Flags.HasFlag(EffectFlags.Relative);
        var position = random.In(primitive.Origin, Origin);
        if (!relative && !flags.HasFlag(EffectSpawnFlags.CheapOrgCalc)) position = axis.Transform(position);
        if ((flags & (EffectSpawnFlags.OrgOnSphere | EffectSpawnFlags.OrgOnCylinder)) != 0)
        {
            var offset = Surface(primitive, flags, axis, random);
            position += offset;
            if (flags.HasFlag(EffectSpawnFlags.AxisFromSphere) && offset.LengthSquared() > 1e-12f)
                axis = flags.HasFlag(EffectSpawnFlags.OrgOnSphere)
                    ? Axis.From(Vector3.Normalize(offset)) : Axis.FromCylinder(Vector3.Normalize(offset));
        }

        var end = position;
        if (primitive.Type is EffectPrimitiveType.Particle or EffectPrimitiveType.OrientedParticle or EffectPrimitiveType.Tail)
        {
            var velocity = random.In(primitive.Velocity, Velocity);
            if (!relative && !flags.HasFlag(EffectSpawnFlags.AbsoluteVel)) velocity = axis.Transform(velocity);
            var acceleration = random.In(primitive.Acceleration, Acceleration);
            if (!relative && !flags.HasFlag(EffectSpawnFlags.AbsoluteAccel)) acceleration = axis.Transform(acceleration);
            acceleration.Z += random.In(primitive.Gravity, Gravity);
            if (particle.Late > 0)
            {
                // The game multiplies the second term by the speed too, not by the acceleration.
                float late = particle.Late * .001f;
                velocity += late * acceleration;
                position += (late + late * late * .5f) * velocity;
            }

            float seconds = (float)(age * .001);
            position += seconds * velocity + .5f * seconds * seconds * acceleration;
            end = position;
            if (primitive.Type == EffectPrimitiveType.Tail)
            {
                var direction = velocity + seconds * acceleration;
                float length = Value(primitive.Length, random, Length, 3);
                if (direction.LengthSquared() > 1e-12f) end -= length * Vector3.Normalize(direction);
            }
        }
        else if (primitive.Type == EffectPrimitiveType.Line)
        {
            var offset = random.In(primitive.Origin2, Origin2);
            if (!relative && !flags.HasFlag(EffectSpawnFlags.CheapOrg2Calc)) offset = axis.Transform(offset);
            end = !flags.HasFlag(EffectSpawnFlags.Org2FromTrace) ? offset
                : position + TraceLength * axis.Forward + (flags.HasFlag(EffectSpawnFlags.Org2IsOffset) ? offset : default);
        }

        var (color, alpha) = Paint();
        // The change slows down as the copy gets older.
        const double decay = .0007;
        double turned = random.In(primitive.RotationDelta, RotationDelta) * .01 * (1 - Math.Exp(-decay * age)) / decay;
        int count = primitive.Shaders.Length;
        return new(position, end, axis.Forward, Value(primitive.Size, random, Size, 2),
            random.In(primitive.Rotation, Rotation) + (float)turned, color, alpha,
            count == 0 ? -1 : Math.Min((int)(random.Next(Shader) * count), count - 1));

        (Vector3, float) Paint()
        {
            var rgb = primitive.Color;
            Vector3 first, last;
            if (flags.HasFlag(EffectSpawnFlags.RgbComponentInterpolation))
            {
                var fraction = new Vector3(random.Next(ColorStart));
                (first, last) = (rgb.Start.At(fraction), rgb.End.At(fraction));
            }
            else (first, last) = (random.In(rgb.Start, ColorStart), random.In(rgb.End, ColorEnd));

            float weight = Weight(rgb.Flags, random.In(rgb.Parameter, ColorParameter), age, life);
            if (rgb.Flags.HasFlag(EffectTransitionFlags.Random)) weight *= Frame(0);
            var result = Vector3.Lerp(last, first, weight);
            if (primitive.Type == EffectPrimitiveType.Light) return (result, 1);

            result = Vector3.Clamp(result, Vector3.Zero, Vector3.One);
            var fade = primitive.Alpha;
            float start = random.In(fade.Start, Alpha), finish = random.In(fade.End, Alpha + 1);
            weight = Weight(fade.Flags, random.In(fade.Parameter, Alpha + 2), age, life);
            float opacity = Math.Clamp(finish + weight * (start - finish), 0, 1);
            if (fade.Flags.HasFlag(EffectTransitionFlags.Random)) opacity *= Frame(1);
            // Without useAlpha the game darkens the colour and leaves the alpha of the vertices at 0.
            return primitive.Flags.HasFlag(EffectFlags.UseAlpha) ? (result, opacity) : (result * opacity, 0);
        }

        float Value(EffectTransition transition, EffectRandom source, int channel, int flicker)
        {
            float first = source.In(transition.Start, channel), last = source.In(transition.End, channel + 1);
            float weight = Weight(transition.Flags, source.In(transition.Parameter, channel + 2), age, life);
            if (transition.Flags.HasFlag(EffectTransitionFlags.Random)) weight *= Frame(flicker);
            return last + weight * (first - last);
        }

        // The game picks a new number every frame. A fixed step keeps samples repeatable.
        float Frame(int value) => random.Next(Flicker + (int)(milliseconds / EffectSimulator.StepMilliseconds) * 4 + value);
    }

    /// <summary>How much of the start value is left.</summary>
    public static float Weight(EffectTransitionFlags flags, float parameter, double age, double life)
    {
        if (life <= 0) return 1;
        bool linear = flags.HasFlag(EffectTransitionFlags.Linear);
        double weight = linear ? 1 - age / life : 1;
        double turn = parameter * .01 * life;
        switch (flags & EffectTransitionFlags.Clamp)
        {
            case EffectTransitionFlags.Nonlinear:
                Mix(age > turn && life != turn ? 1 - (age - turn) / (life - turn) : 1);
                break;
            case EffectTransitionFlags.Clamp:
                Mix(age < turn ? (turn - age) / turn : 0);
                break;
            case EffectTransitionFlags.Wave:
                weight *= Math.Cos(age * parameter * Math.PI * .001);
                break;
        }

        return (float)weight;

        void Mix(double other) => weight = linear ? (weight + other) * .5 : other;
    }

    /// <summary>A random point on the sphere or cylinder around the origin.</summary>
    private static Vector3 Surface(EffectPrimitive primitive, EffectSpawnFlags flags, in Axis axis, EffectRandom random)
    {
        float radius = random.In(primitive.Radius, Radius), height = random.In(primitive.Height, Height);
        float turn = random.Next(Longitude) * MathF.Tau;
        if (flags.HasFlag(EffectSpawnFlags.OrgOnSphere))
        {
            var (sin, cos) = MathF.SinCos(random.Next(Latitude) * MathF.PI);
            return new(MathF.Sin(turn) * radius * sin, MathF.Cos(turn) * radius * sin, cos * height);
        }

        return axis.Turned(turn).Right * radius + (random.Next(Along) - .5f) * height * axis.Forward;
    }

    /// <summary>The game's axis: forward and two directions across it.</summary>
    internal readonly record struct Axis(Vector3 Forward, Vector3 Right, Vector3 Up)
    {
        public static Axis From(Vector3 forward)
        {
            var right = new Vector3(forward.Z, -forward.X, forward.Y);
            right = Vector3.Normalize(right - Vector3.Dot(right, forward) * forward);
            return new(forward, right, Vector3.Cross(right, forward));
        }

        public Vector3 Transform(Vector3 v) => v.X * Forward + v.Y * Right + v.Z * Up;

        /// <summary>Other directions than <see cref="From"/>. The game leaves them shorter than 1 on a slope.</summary>
        public static Axis FromCylinder(Vector3 forward)
        {
            var right = Vector3.Cross(forward.Z == 1 ? Vector3.UnitY : Vector3.UnitZ, forward);
            return new(forward, right, Vector3.Cross(forward, right));
        }

        /// <summary>For randRotAroundFwd. As in the game, up then points the other way than in <see cref="From"/>.</summary>
        public Axis Turned(float angle)
        {
            var right = Vector3.Transform(Right, Quaternion.CreateFromAxisAngle(Forward, angle));
            return new(Forward, right, Vector3.Cross(Forward, right));
        }
    }
}
