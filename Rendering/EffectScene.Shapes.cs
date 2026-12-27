using System;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Rendering;

public sealed partial class EffectScene
{
    private const int CylinderSides = 32;

    /// <summary>An open tube. As in the game, it has fewer sides further away.</summary>
    private void AddCylinder(in EffectSample sample, in View view)
    {
        float distance = Vector3.Distance((sample.Position + sample.End) / 2, view.Eye);
        int sides = (int)Math.Clamp(CylinderSides * (1 - distance / 1024), 8, CylinderSides);
        var (forward, _, across) = EffectAxis.From(sample.Normal);
        var around = Vector3.Cross(forward, across);
        var last = across;
        for (int i = 1; i <= sides; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / sides);
            var next = cos * across + sin * around;
            float u = (i - 1f) / sides, v = (float)i / sides;
            var (near, far) = (sample.Position + sample.Size2 * last, sample.End + sample.Size * last);
            var (nearNext, farNext) = (sample.Position + sample.Size2 * next, sample.End + sample.Size * next);
            Triangle(sample, (near, new(u, 1)), (far, new(u, 0)), (farNext, new(v, 0)));
            Triangle(sample, (farNext, new(v, 0)), (nearNext, new(v, 1)), (near, new(u, 1)));
            last = next;
        }
    }

    /// <summary>A mark that is cast on the floor along its direction.</summary>
    private void AddDecal(in EffectSample sample)
    {
        // The game reports an error for these.
        if (!(sample.Size > 0)) return;
        var normal = EffectAxis.Unit(sample.Normal);
        // The world axis that is furthest from the normal decides how the picture lies.
        var flat = Vector3.Abs(normal);
        var axis = flat.X <= flat.Y && flat.X <= flat.Z ? Vector3.UnitX : flat.Y <= flat.Z ? Vector3.UnitY : Vector3.UnitZ;
        var across = Vector3.Normalize(axis - Vector3.Dot(axis, normal) * normal);
        var up = Vector3.Transform(across, Quaternion.CreateFromAxisAngle(normal, sample.Rotation * MathF.PI / 180));
        var side = Vector3.Cross(normal, up);
        // Keep it just above the floor, so that both do not flicker.
        float size = sample.Size;
        var center = sample.Position + Vector3.UnitZ * (.002f / _scale);
        var (a, b, c, d) = (Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, 1));
        // The game clips its marks to the surface, which keeps the winding of the surface.
        Triangle(sample, a, b, c);
        Triangle(sample, a, c, d);

        (Vector3, Vector2) Corner(float x, float y)
        {
            var offset = size * (x * side + y * up);
            return (center + offset - offset.Z / normal.Z * normal, new((x + 1) / 2, (y + 1) / 2));
        }
    }

    private void AddModel(in EffectSample sample, in EffectModelPart part)
    {
        if (!HasRoom(part.Vertices.Length)) return;
        var axis = sample.Axis;
        foreach (var vertex in part.Vertices.Span)
        {
            // This turns game axes to display axes, as Place does.
            var position = sample.Position + sample.Size * axis.Transform(vertex.Position) - _center;
            var point = Vector3.Transform(Display(position) * _scale, _placement);
            var normal = Vector3.TransformNormal(Display(axis.Transform(vertex.Normal)), _placement);
            _vertices.Add(ModelPreviewScene.LitVertex(Game(point), Game(normal), vertex.UV, out _));
        }
    }
}
