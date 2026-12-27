using System;
using System.Numerics;

namespace JediEdit.Services.Preview;

/// <summary>The game's axis: forward and two directions across it. The parts are longer or shorter than 1 for
/// effects that come from a scaled model.</summary>
public readonly record struct EffectAxis(Vector3 Forward, Vector3 Right, Vector3 Up)
{
    public static EffectAxis From(Vector3 direction)
    {
        var forward = Unit(direction);
        var right = new Vector3(forward.Z, -forward.X, forward.Y);
        right = Vector3.Normalize(right - Vector3.Dot(right, forward) * forward);
        return new(forward, right, Vector3.Cross(right, forward));
    }

    /// <summary>Other directions than <see cref="From"/>. The game leaves them shorter than 1 on a slope.</summary>
    public static EffectAxis FromCylinder(Vector3 forward)
    {
        var right = Vector3.Cross(forward.Z == 1 ? Vector3.UnitY : Vector3.UnitZ, forward);
        return new(forward, right, Vector3.Cross(forward, right));
    }

    /// <summary>The axis of a model. Its second part points left.</summary>
    /// <param name="angles">Pitch, yaw and roll in degrees.</param>
    public static EffectAxis FromAngles(Vector3 angles)
    {
        var (sp, cp) = MathF.SinCos(angles.X * MathF.PI / 180);
        var (sy, cy) = MathF.SinCos(angles.Y * MathF.PI / 180);
        var (sr, cr) = MathF.SinCos(angles.Z * MathF.PI / 180);
        return new(new(cp * cy, cp * sy, -sp), new(sr * sp * cy - cr * sy, sr * sp * sy + cr * cy, sr * cp),
            new(cr * sp * cy + sr * sy, cr * sp * sy - sr * cy, cr * cp));
    }

    /// <summary>Pitch, yaw and roll of a direction.</summary>
    public static Vector3 Angles(Vector3 direction)
    {
        float across = new Vector2(direction.X, direction.Y).Length();
        return new(-MathF.Atan2(direction.Z, across) * 180 / MathF.PI,
            across == 0 ? 0 : MathF.Atan2(direction.Y, direction.X) * 180 / MathF.PI, 0);
    }

    public Vector3 Transform(Vector3 v) => v.X * Forward + v.Y * Right + v.Z * Up;

    public EffectAxis Scaled(float scale) => new(scale * Forward, scale * Right, scale * Up);

    /// <summary>For randRotAroundFwd. As in the game, up then points the other way than in <see cref="From"/>.</summary>
    public EffectAxis Turned(float angle)
    {
        var right = Vector3.Transform(Right, Quaternion.CreateFromAxisAngle(Unit(Forward), angle));
        return new(Forward, right, Vector3.Cross(Forward, right));
    }

    internal static Vector3 Unit(Vector3 v) => v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : Vector3.UnitZ;
}
