using System;
using System.Numerics;

namespace JediEdit.Services.Preview;

// The first contact of a moving segment with a plane occurs at one of its
// ends. Test both paths, including a blade crossing entirely between samples.
internal readonly record struct BladeSweep(Vector3 Base, Vector3 Tip, float Floor)
{
    internal bool Valid => Vector3.DistanceSquared(Base, Tip) > 0;

    internal (Vector3 Point, float Fraction)? Contact(BladeSweep next)
    {
        if (!Valid || !next.Valid) return null;
        float a = Base.Y - Floor, b = Tip.Y - Floor;
        if (a > 0 && b == 0 && next.Tip.Y < next.Floor) return (Tip, 0);
        if (b > 0 && a == 0 && next.Base.Y < next.Floor) return (Base, 0);
        if (Math.Min(a, b) <= 0) return null;
        static float Crossing(float start, float end) =>
            start * end <= 0 ? start / (start - end) : float.PositiveInfinity;
        float root = Crossing(a, next.Base.Y - next.Floor);
        float tip = Crossing(b, next.Tip.Y - next.Floor);
        float t = Math.Min(root, tip);
        if (!float.IsFinite(t)) return null;
        return (root < tip ? Vector3.Lerp(Base, next.Base, t) : Vector3.Lerp(Tip, next.Tip, t), t);
    }
}
