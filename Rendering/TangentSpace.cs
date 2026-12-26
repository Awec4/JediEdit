using System;
using System.Collections.Generic;
using System.Numerics;

namespace JediEdit.Rendering;

/// <summary>Tangents for normal mapping on a triangle list. W changes sign where the UVs are mirrored, so
/// that <c>W × cross(normal, tangent)</c> always follows increasing V. Corners that share position, normal and UV
/// are smoothed together, but never across a mirrored seam.</summary>
public sealed class TangentSpace
{
    private readonly int[] _corners;
    // Zero marks triangles whose UVs cover no area.
    private readonly sbyte[] _uvSigns;
    private readonly float[] _angles;
    private readonly Vector3[] _sums;

    public Vector4[] Tangents { get; }

    public TangentSpace(ReadOnlySpan<PreviewVertex> mesh)
    {
        int count = mesh.Length - mesh.Length % 3;
        Tangents = new Vector4[mesh.Length];
        _corners = new int[count];
        _angles = new float[count];
        _uvSigns = new sbyte[count / 3];
        var ids = new Dictionary<(Vector3, Vector3, Vector2), int>(count / 2);
        for (int i = 0; i < count; i++)
        {
            var key = (mesh[i].Position, mesh[i].Normal, mesh[i].UV);
            if (!ids.TryGetValue(key, out int id)) ids.Add(key, id = ids.Count);
            _corners[i] = 2 * id;
        }

        _sums = new Vector3[2 * ids.Count];
        var used = new bool[2 * ids.Count];
        for (int i = 0; i < count; i += 3)
        {
            var (a, b, c) = (mesh[i], mesh[i + 1], mesh[i + 2]);
            var (u, v) = (b.UV - a.UV, c.UV - a.UV);
            float area = u.X * v.Y - v.X * u.Y;
            if (!(MathF.Abs(area) > 1e-6f * u.Length() * v.Length())) continue;
            _uvSigns[i / 3] = (sbyte)MathF.Sign(area);
            // Winding differs between formats, so compare the UVs with the shading normals instead.
            float facing = Vector3.Dot(a.Normal + b.Normal + c.Normal,
                Vector3.Cross(b.Position - a.Position, c.Position - a.Position));
            bool mirrored = facing * area < 0;
            for (int j = 0; j < 3; j++)
            {
                if (mirrored) _corners[i + j]++;
                used[_corners[i + j]] = true;
                _angles[i + j] = Angle(mesh[i + j].Position, mesh[i + (j + 1) % 3].Position, mesh[i + (j + 2) % 3].Position);
            }
        }
        // Degenerate triangles borrow the direction of a neighbour.
        for (int i = 0; i < count; i++)
            if (_uvSigns[i / 3] == 0 && !used[_corners[i]] && used[_corners[i] + 1]) _corners[i]++;
    }

    public void Update(ReadOnlySpan<PreviewVertex> pose)
    {
        Array.Clear(_sums);
        for (int i = 0; i < _corners.Length; i += 3)
        {
            if (_uvSigns[i / 3] == 0) continue;
            float v1 = pose[i + 1].UV.Y - pose[i].UV.Y, v2 = pose[i + 2].UV.Y - pose[i].UV.Y;
            var direction = _uvSigns[i / 3] * ((pose[i + 1].Position - pose[i].Position) * v2 -
                (pose[i + 2].Position - pose[i].Position) * v1);
            for (int j = i; j < i + 3; j++)
                if (Project(direction, pose[j].Normal) is { } tangent) _sums[_corners[j]] += tangent * _angles[j];
        }
        for (int i = 0; i < _corners.Length; i++)
        {
            var normal = pose[i].Normal;
            var tangent = Project(_sums[_corners[i]], normal)
                ?? Project(MathF.Abs(normal.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY, normal) ?? Vector3.UnitX;
            Tangents[i] = new(tangent, (_corners[i] & 1) == 0 ? 1 : -1);
        }
    }

    private static Vector3? Project(Vector3 direction, Vector3 normal)
    {
        float scale = normal.LengthSquared();
        if (scale > 0) direction -= normal * (Vector3.Dot(direction, normal) / scale);
        float length = direction.Length();
        return length > 1e-12f && float.IsFinite(length) ? direction / length : null;
    }

    private static float Angle(Vector3 corner, Vector3 a, Vector3 b)
    {
        var (u, v) = (a - corner, b - corner);
        float length = u.Length() * v.Length();
        return length > 0 ? MathF.Acos(Math.Clamp(Vector3.Dot(u, v) / length, -1, 1)) : 0;
    }
}
