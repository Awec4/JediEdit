using System;
using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>One copy at a moment, in game units with Z up. <paramref name="End"/> is the other end of a line,
/// tail or cylinder and <paramref name="Normal"/> the direction an oriented particle or decal faces.
/// <paramref name="Color"/> is not limited to 1, because lights are not either. <paramref name="Shader"/> is an
/// index into the primitive's list of shaders, or of models for an emitter, or -1.</summary>
public readonly record struct EffectSample(Vector3 Position, Vector3 End, Vector3 Normal, float Size, float Rotation,
    Vector3 Color, float Alpha, int Shader)
{
    /// <summary>Width of a cylinder at <see cref="Position"/>. <see cref="Size"/> is the width at the end.</summary>
    public float Size2 { get; init; }
    /// <summary>How a model is turned. It is not scaled.</summary>
    public EffectAxis Axis { get; init; }
}

/// <summary>Finds where a copy is and how it looks. The game adds up its motion frame by frame. Here it is a
/// function of time, so the frame rate does not matter.</summary>
public static class EffectMotion
{
    /// <summary>Length of a traced line that meets no surface.</summary>
    public const float TraceLength = 256;
    private const float GameTraceLength = 16384;

    // Every random value has its own channel, so editing one field leaves the others alone.
    private const int Turn = 0, Origin = 1, Origin2 = 4, Velocity = 7, Acceleration = 10, Gravity = 13, Radius = 14,
        Height = 15, Longitude = 16, Latitude = 17, Along = 18, Rotation = 19, RotationDelta = 20, ColorStart = 21,
        ColorEnd = 24, ColorParameter = 27, Alpha = 28, Size = 31, Length = 34, Shader = 37, Size2 = 38, Angle = 41,
        AngleDelta = 44, Bounce = 47, Density = 48, Variance = 49, DeathDirection = 50, Impact = 53, Death = 54,
        Emitted = 55, Emit = 56, Flicker = 64;

    /// <summary>Where a new copy starts, for an effect at <paramref name="origin"/> that faces along
    /// <paramref name="axis"/>.</summary>
    /// <param name="late">Milliseconds since the copy was due.</param>
    /// <param name="floor">Height of a surface that ends traced lines.</param>
    public static EffectPath Spawn(EffectPrimitive primitive, ulong seed, double start, long late, Vector3 origin,
        EffectAxis axis, float? floor = null, Plane[]? planes = null)
    {
        var random = new EffectRandom(seed);
        var flags = primitive.SpawnFlags;
        if (flags.HasFlag(EffectSpawnFlags.RandRotAroundFwd)) axis = axis.Turned(random.Next(Turn) * MathF.Tau);

        bool relative = primitive.Flags.HasFlag(EffectFlags.Relative);
        var position = random.In(primitive.Origin, Origin);
        if (!relative && !flags.HasFlag(EffectSpawnFlags.CheapOrgCalc)) position = axis.Transform(position);
        position += origin;
        if ((flags & (EffectSpawnFlags.OrgOnSphere | EffectSpawnFlags.OrgOnCylinder)) != 0)
        {
            var offset = Surface(primitive, flags, axis, random);
            position += offset;
            if (flags.HasFlag(EffectSpawnFlags.AxisFromSphere) && offset.LengthSquared() > 1e-12f)
                axis = flags.HasFlag(EffectSpawnFlags.OrgOnSphere)
                    ? EffectAxis.From(offset) : EffectAxis.FromCylinder(Vector3.Normalize(offset));
        }

        var path = new EffectPath(start, position, default, default, position, axis,
            random.In(primitive.Bounce, Bounce), primitive.Collides, false);
        if (primitive.Moves)
        {
            var velocity = random.In(primitive.Velocity, Velocity);
            if (!relative && !flags.HasFlag(EffectSpawnFlags.AbsoluteVel)) velocity = axis.Transform(velocity);
            var acceleration = random.In(primitive.Acceleration, Acceleration);
            if (!relative && !flags.HasFlag(EffectSpawnFlags.AbsoluteAccel)) acceleration = axis.Transform(acceleration);
            acceleration.Z += random.In(primitive.Gravity, Gravity);
            bool wind = flags.HasFlag(EffectSpawnFlags.AffectedByWind);
            bool paper = primitive.Flags.HasFlag(EffectFlags.PaperPhysics);
            // Solid paths use a constant crosswind to preserve exact plane intersections.
            if (wind && path.Solid) acceleration.X += 10;
            if (wind && !path.Solid || paper)
                path = path with { Drift = new(wind, paper, random.Next(65) * MathF.Tau) };
            if (late > 0)
            {
                // The game multiplies the second term by the speed too, not by the acceleration.
                float seconds = late * .001f;
                velocity += seconds * acceleration;
                position += (seconds + seconds * seconds * .5f) * velocity;
            }

            return path with { Position = position, Velocity = velocity, Acceleration = acceleration, Target = position };
        }

        var end = default(Vector3);
        if (primitive.Type is EffectPrimitiveType.Line or EffectPrimitiveType.Electricity)
        {
            end = random.In(primitive.Origin2, Origin2);
            if (!relative && !flags.HasFlag(EffectSpawnFlags.CheapOrg2Calc)) end = axis.Transform(end);
            if (!primitive.IsTraced) return path with { Target = origin + end };
            if (!flags.HasFlag(EffectSpawnFlags.Org2IsOffset)) end = default;
        }

        if (!primitive.IsTraced) return path;
        var far = position + GameTraceLength * axis.Forward + end;
        planes ??= floor is { } z ? [new(Vector3.UnitZ, -z)] : [];
        float nearest = 1;
        foreach (var plane in planes)
        {
            float from = Plane.DotCoordinate(plane, position), to = Plane.DotCoordinate(plane, far);
            if (from < 0 || to >= 0) continue;
            float fraction = from / (from - to);
            if (fraction >= nearest) continue;
            nearest = fraction;
            path = path with { Target = Vector3.Lerp(position, far, fraction), Hit = true, HitNormal = plane.Normal };
        }
        return path.Hit ? path : path with { Target = position + TraceLength * axis.Forward + end };
    }

    public static EffectSample Sample(EffectPrimitive primitive, in EffectParticle particle, double milliseconds)
    {
        var random = new EffectRandom(particle.Seed);
        var flags = primitive.SpawnFlags;
        var path = particle.Path;
        // A mark on a surface keeps its first look.
        bool mark = primitive.Type == EffectPrimitiveType.Decal;
        double life = mark ? 0 : particle.End - particle.Start;
        double age = Math.Clamp(milliseconds - particle.Start, 0, life);
        double now = particle.Start + age;
        var position = path.PositionAt(now);
        var end = primitive.Moves ? position : path.Target;
        switch (primitive.Type)
        {
            case EffectPrimitiveType.Tail:
                var direction = path.VelocityAt(now);
                float length = Value(primitive.Length, random, Length, 3);
                if (direction.LengthSquared() > 1e-12f) end -= length * Vector3.Normalize(direction);
                break;
            case EffectPrimitiveType.Cylinder when !primitive.IsTraced:
                end = position + Value(primitive.Length, random, Length, 3) * path.Axis.Forward;
                break;
            case EffectPrimitiveType.Electricity when primitive.Flags.HasFlag(EffectFlags.UseBBox) && life > 0:
                // The game reads this flag as growing from the start to the end.
                end = Vector3.Lerp(position, end, (float)(age / life));
                break;
        }

        var (color, alpha) = Paint();
        // The change slows down as the copy gets older.
        const double decay = .0007;
        double turned = random.In(primitive.RotationDelta, RotationDelta) * .01 * (1 - Math.Exp(-decay * age)) / decay;
        bool emitter = primitive.Type == EffectPrimitiveType.Emitter;
        return new(position, end, path.Axis.Forward, Value(primitive.Size, random, Size, 2),
            random.In(primitive.Rotation, Rotation) + (float)turned + path.Tumble(now), color, alpha,
            Pick(emitter ? primitive.Models.Length : primitive.Shaders.Length, random, Shader))
        {
            Size2 = primitive.Type == EffectPrimitiveType.Cylinder ? Value(primitive.Size2, random, Size2, 4) : 0,
            Axis = emitter ? ModelAxis(primitive, particle, now) : path.Axis
        };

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

            float weight = Left(rgb.Flags, random.In(rgb.Parameter, ColorParameter));
            if (!mark && rgb.Flags.HasFlag(EffectTransitionFlags.Random)) weight *= Frame(0);
            var result = Vector3.Lerp(last, first, weight);
            if (primitive.Type == EffectPrimitiveType.Light) return (result, 1);

            result = Vector3.Clamp(result, Vector3.Zero, Vector3.One);
            var fade = primitive.Alpha;
            float start = random.In(fade.Start, Alpha), finish = random.In(fade.End, Alpha + 1);
            weight = Left(fade.Flags, random.In(fade.Parameter, Alpha + 2));
            float opacity = Math.Clamp(finish + weight * (start - finish), 0, 1);
            if (!mark && fade.Flags.HasFlag(EffectTransitionFlags.Random)) opacity *= Frame(1);
            // Without useAlpha the game darkens the colour and leaves the alpha of the vertices at 0.
            return mark || primitive.Flags.HasFlag(EffectFlags.UseAlpha) ? (result, opacity) : (result * opacity, 0);
        }

        float Value(EffectTransition transition, EffectRandom source, int channel, int flicker)
        {
            float first = source.In(transition.Start, channel), last = source.In(transition.End, channel + 1);
            float weight = Left(transition.Flags, source.In(transition.Parameter, channel + 2));
            if (!mark && transition.Flags.HasFlag(EffectTransitionFlags.Random)) weight *= Frame(flicker);
            return last + weight * (first - last);
        }

        float Left(EffectTransitionFlags transition, float parameter) => mark ? 1 : Weight(transition, parameter, age, life);

        // The game picks a new number every frame. A fixed step keeps samples repeatable.
        float Frame(int value) => random.Next(Flicker + (int)(milliseconds / EffectSimulator.StepMilliseconds) * 5 + value);
    }

    private static int Pick(int count, EffectRandom random, int channel) =>
        count == 0 ? -1 : Math.Min((int)(random.Next(channel) * count), count - 1);

    /// <summary>The turned axis of an emitter's model. It turns evenly and slows down once the model lies still.</summary>
    internal static EffectAxis ModelAxis(EffectPrimitive primitive, in EffectParticle particle, double milliseconds)
    {
        // The game keeps 70 % in every frame. This assumes 60 frames per second.
        const double decay = .3566749 * 60 / 1000;
        var random = new EffectRandom(particle.Seed);
        var path = particle.Path;
        double moving = milliseconds - particle.Start;
        if (path.IsResting)
        {
            moving = path.Start - particle.Start;
            moving += (1 - Math.Exp(-decay * Math.Max(0, milliseconds - path.Start))) / decay;
        }

        return EffectAxis.FromAngles(random.In(primitive.Angle, Angle) + EffectAxis.Angles(path.Axis.Forward) +
            (float)(moving * .01) * random.In(primitive.AngleDelta, AngleDelta));
    }

    /// <summary>Distance to the next effect that an emitter leaves behind.</summary>
    internal static float EmitDistance(EffectPrimitive primitive, ulong seed, int emitted)
    {
        var random = new EffectRandom(seed);
        float variance = random.In(primitive.Variance, Variance);
        return Math.Abs(random.In(primitive.Density, Density) +
            variance * (2 * new EffectRandom(EffectRandom.Mix(seed + Emitted)).Next(emitted) - 1));
    }

    // The game picks these when the copy spawns, so every bounce or step of a trail starts the same effect.
    internal static int PickEmit(int count, ulong seed) => Pick(count, new(seed), Emit);
    internal static int PickImpact(int count, ulong seed) => Pick(count, new(seed), Impact);
    internal static int PickDeath(int count, ulong seed) => Pick(count, new(seed), Death);

    /// <summary>A copy's last effect points in a random direction.</summary>
    internal static EffectAxis DeathAxis(ulong seed) =>
        EffectAxis.From(new EffectRandom(seed).In(new EffectVectorRange(-Vector3.One, Vector3.One), DeathDirection));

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
    private static Vector3 Surface(EffectPrimitive primitive, EffectSpawnFlags flags, in EffectAxis axis, EffectRandom random)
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
}
