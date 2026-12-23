using System;
using System.Collections.Generic;
using System.Numerics;

namespace JediEdit.Rendering;

public enum PreviewShape { Plane, Sphere, Cube }

public static class PreviewGeometry
{
    public static PreviewVertex[] Create(PreviewShape shape, bool tile = false)
    {
        var vertices = new List<PreviewVertex>();
        void Add(Vector3 position, float u, float v)
        {
            var uv = new Vector2(u, v);
            if (tile) uv = uv * 2 - new Vector2(0.5f);
            vertices.Add(new(position, Vector3.One, uv));
        }

        void Face(Vector3 center, Vector3 right, Vector3 up)
        {
            Add(center - right + up, 0, 0);
            Add(center - right - up, 0, 1);
            Add(center + right - up, 1, 1);
            Add(center - right + up, 0, 0);
            Add(center + right - up, 1, 1);
            Add(center + right + up, 1, 0);
        }

        var x = Vector3.UnitX;
        var y = Vector3.UnitY;
        var z = Vector3.UnitZ;
        switch (shape)
        {
            case PreviewShape.Plane:
                Face(Vector3.Zero, 1.4f * x, 1.4f * y);
                break;
            case PreviewShape.Cube:
                Face(z, x, y);
                Face(-z, -x, y);
                Face(x, -z, y);
                Face(-x, z, y);
                Face(y, x, -z);
                Face(-y, x, z);
                break;
            case PreviewShape.Sphere:
                const int slices = 48, rings = 24;
                void Point(int i, int j)
                {
                    float u = (float)i / slices, v = (float)j / rings;
                    float theta = (u - 0.5f) * MathF.Tau, phi = v * MathF.PI;
                    float radius = MathF.Sin(phi);
                    var normal = j == 0 ? y : j == rings ? -y :
                        new Vector3(radius * MathF.Sin(theta), MathF.Cos(phi), radius * MathF.Cos(theta));
                    Add(1.45f * normal, u, v);
                }
                for (int j = 0; j < rings; j++)
                for (int i = 0; i < slices; i++)
                {
                    if (j > 0) { Point(i, j); Point(i, j + 1); Point(i + 1, j); }
                    if (j < rings - 1) { Point(i + 1, j); Point(i, j + 1); Point(i + 1, j + 1); }
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape));
        }
        return vertices.ToArray();
    }
}
