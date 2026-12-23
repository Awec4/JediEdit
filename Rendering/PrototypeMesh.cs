using System;
using System.Collections.Generic;
using System.Numerics;

namespace JediEdit.Rendering;

public static class PrototypeMesh
{
    public readonly record struct Vertex(Vector3 Position, Vector3 Color);

    public static Vertex[] Create()
    {
        var vertices = new List<Vertex>();
        var light = Vector3.Normalize(new Vector3(-2, 4, 3));

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 color)
        {
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            color *= 0.48f + 0.52f * Vector3.Dot(normal, light);
            vertices.Add(new(a, color));
            vertices.Add(new(b, color));
            vertices.Add(new(c, color));
        }

        void Solid(Vector3 center, float radius, float height, Vector3 tip, int sides, Vector3 color)
        {
            Vector3 Ring(int i)
            {
                float angle = MathF.Tau * (i % sides) / sides;
                return center + radius * new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            }

            var offset = Vector3.UnitY * height;
            for (int i = 0; i < sides; i++)
            {
                var a = Ring(i);
                var b = Ring(i + 1);
                Face(center, a, b, color);
                Face(a, a + offset, b, color);
                Face(b, a + offset, b + offset, color);
                Face(b + offset, a + offset, center + offset + tip, color);
            }
        }

        Solid(new(-0.35f, -0.75f, -0.15f), 0.48f, 1.25f, new(0.12f, 0.67f, 0), 6, new(0.2f, 0.95f, 1));
        Solid(new(0.52f, -0.75f, 0.14f), 0.35f, 0.72f, new(0.1f, 0.45f, 0), 5, new(1, 0.64f, 0.2f));
        Solid(new(-0.09f, -0.75f, 0.6f), 0.24f, 0.35f, new(0, 0.3f, 0), 5, new(0.66f, 0.54f, 1));
        Solid(new(0, -0.94f, 0), 1.22f, 0.19f, Vector3.Zero, 24, new(0.34f, 0.43f, 0.58f));
        return vertices.ToArray();
    }
}
