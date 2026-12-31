using System;
using System.Numerics;

namespace JediEdit.Services.Preview;

// A reproducible preview without map wind data. Sample fixed instants from the birth time,
// so skipping frames and seeking backwards both give the same flutter.
internal readonly record struct ParticleDrift(bool Wind, bool Paper, float Phase)
{
    internal (Vector3 Offset, float Angle) At(float seconds, int hz = 60)
    {
        if (!Wind && !Paper) return default;
        float frame = seconds * hz;
        int first = (int)frame;
        float fraction = frame - first;
        var a = Reference((float)first / hz);
        var b = Reference((float)(first + 1) / hz);
        return (Vector3.Lerp(a.Offset, b.Offset, fraction), float.Lerp(a.Angle, b.Angle, fraction));
    }

    internal (Vector3 Offset, float Angle) Reference(float seconds)
    {
        float phase = Phase;
        float Wave(float speed) => MathF.Sin(speed * seconds + phase) - MathF.Sin(phase);
        var offset = Wind ? new Vector3(10 * seconds + 2 * Wave(3), Wave(4), 0) : default;
        if (!Paper) return (offset, 0);
        return (offset + new Vector3(2 * Wave(6), 3 * Wave(4), 0), 180 * seconds + 35 * Wave(7));
    }
}
