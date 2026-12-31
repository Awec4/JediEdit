using System;
using System.Collections.Generic;
using System.Numerics;

namespace JediEdit.Rendering;

public enum PreviewShape { Plane, Sphere, Cube }

public static class PreviewGeometry
{
    public static PreviewVertex[] Create(PreviewShape shape, bool tile = false, bool synthetic = false)
    {
        var vertices = new List<PreviewVertex>();
        void Add(Vector3 position, Vector3 normal, float u, float v)
        {
            var uv = new Vector2(u, v);
            if (tile) uv = uv * 2 - new Vector2(0.5f);
            // Synthetic vertex paint stays attached to the mesh when UV tiling changes.
            var colour = Vector3.Clamp(new Vector3(0.65f) + position * 0.24f, Vector3.Zero, Vector3.One);
            if (synthetic) colour = new(u, v, 1 - u);
            vertices.Add(new(position, colour, uv, synthetic ? 1 : Math.Clamp(0.65f + position.Y * 0.24f, 0, 1), normal));
        }

        void Face(Vector3 center, Vector3 right, Vector3 up)
        {
            var normal = Vector3.Normalize(Vector3.Cross(right, up));
            Add(center - right + up, normal, 0, 0);
            Add(center - right - up, normal, 0, 1);
            Add(center + right - up, normal, 1, 1);
            Add(center - right + up, normal, 0, 0);
            Add(center + right - up, normal, 1, 1);
            Add(center + right + up, normal, 1, 0);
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
                    Add(1.45f * normal, normal, u, v);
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
