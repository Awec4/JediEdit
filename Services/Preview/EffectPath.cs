using System;
using System.Numerics;

namespace JediEdit.Services.Preview;

/// <summary>Where a copy is since <paramref name="Start"/>, in milliseconds. A bounce begins a new path.</summary>
/// <param name="Target">The other end of a line, or of a traced cylinder.</param>
/// <param name="Bounce">Speed kept by the next bounce, or how jagged electricity is.</param>
/// <param name="Solid">Whether surfaces still stop it.</param>
/// <param name="Hit">Whether <paramref name="Target"/> is on a surface.</param>
public readonly record struct EffectPath(double Start, Vector3 Position, Vector3 Velocity, Vector3 Acceleration,
    Vector3 Target, EffectAxis Axis, float Bounce, bool Solid, bool Hit)
{
    internal Vector3 HitNormal { get; init; }
    internal ParticleDrift Drift { get; init; }
    public bool IsResting => Drift == default && Velocity == default && Acceleration == default;

    public Vector3 PositionAt(double milliseconds)
    {
        float seconds = Seconds(milliseconds);
        return Position + seconds * Velocity + .5f * seconds * seconds * Acceleration + Drift.At(seconds).Offset;
    }

    internal float Tumble(double milliseconds) => Drift.At(Seconds(milliseconds)).Angle;
    public Vector3 VelocityAt(double milliseconds) => Velocity + Seconds(milliseconds) * Acceleration;

    private float Seconds(double milliseconds) => (float)(Math.Max(0, milliseconds - Start) * .001);

    /// <summary>When it reaches this height from above, or null. It is above the height at the start.</summary>
    public double? FallTime(float height) => FallTime(new Plane(Vector3.UnitZ, -height));
    internal double? FallTime(Plane plane)
    {
        double drop = Plane.DotCoordinate(plane, Position);
        double speed = Vector3.Dot(plane.Normal, Velocity), gain = .5 * Vector3.Dot(plane.Normal, Acceleration);
        // drop + speed t + gain t² = 0, written so that small gains stay exact.
        double root = speed * speed - 4 * gain * drop;
        // An object resting on the plane under inward acceleration hits immediately.
        if (drop == 0 && speed == 0 && gain < 0) return Start;
        if (root <= 0) return null;
        root = Math.Sqrt(root);
        double seconds;
        if (speed < 0) seconds = 2 * drop / (root - speed);
        else if (gain < 0) seconds = (speed + root) / (-2 * gain);
        else return null;
        return double.IsFinite(seconds) ? Start + seconds * 1000 : null;
    }

    public EffectPath StoppedAt(double milliseconds, Vector3 position) =>
        this with { Start = milliseconds, Position = position, Velocity = default, Acceleration = default, Drift = default, Solid = false };
}
