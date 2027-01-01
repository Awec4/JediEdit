using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Edits selected vertex records in one validated GLM level. Never rewrites topology or palettes.</summary>
internal sealed class GlmPositionEdit
{
    private readonly byte[] _original;
    internal byte[] Bytes { get; private set; }
    internal GlmModel Mesh { get; private set; }
    internal bool Changed => !ReferenceEquals(Bytes, _original);

    internal GlmPositionEdit(string path, byte[] bytes, CancellationToken token)
    {
        _original = Bytes = bytes;
        Mesh = ModelValidation.ReadMesh(path, bytes, 0, token);
    }

    internal void SelectLevel(int level)
    {
        if (Changed) throw new InvalidOperationException("Stage or reset the changes before switching levels.");
        Mesh = GlmReader.ReadLod(Bytes, level, strict: true);
    }

    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    internal void Move(int surfaceIndex, IReadOnlyCollection<int> indices, Vector3 offset)
    {
        if (offset == Vector3.Zero || !Finite(offset))
            throw new InvalidOperationException("Enter a finite, nonzero offset.");
        Patch(surfaceIndex, indices, (surface, i, vertex, _) =>
        {
            var position = surface.Vertices[i].Position + offset;
            if (!Finite(position)) throw new InvalidDataException("Invalid vertex position.");
            if (offset.X != 0) BinaryPrimitives.WriteSingleLittleEndian(vertex[12..], position.X);
            if (offset.Y != 0) BinaryPrimitives.WriteSingleLittleEndian(vertex[16..], position.Y);
            if (offset.Z != 0) BinaryPrimitives.WriteSingleLittleEndian(vertex[20..], position.Z);
        });
    }

    internal void SetNormal(int surfaceIndex, IReadOnlyCollection<int> indices, Vector3 normal)
    {
        if (!Finite(normal) || normal == Vector3.Zero)
            throw new InvalidOperationException("Enter a finite, nonzero normal.");
        // Scale first so the squared length cannot overflow or underflow.
        var magnitude = Vector3.Abs(normal);
        var unit = Vector3.Normalize(normal / MathF.Max(magnitude.X, MathF.Max(magnitude.Y, magnitude.Z)));
        Patch(surfaceIndex, indices, (_, _, vertex, _) =>
        {
            BinaryPrimitives.WriteSingleLittleEndian(vertex, unit.X);
            BinaryPrimitives.WriteSingleLittleEndian(vertex[4..], unit.Y);
            BinaryPrimitives.WriteSingleLittleEndian(vertex[8..], unit.Z);
        });
    }

    internal void SetUv(int surfaceIndex, IReadOnlyCollection<int> indices, Vector2 uv)
    {
        if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y))
            throw new InvalidOperationException("Enter finite U and V coordinates.");
        Patch(surfaceIndex, indices, (_, _, _, coords) =>
        {
            BinaryPrimitives.WriteSingleLittleEndian(coords, uv.X);
            BinaryPrimitives.WriteSingleLittleEndian(coords[4..], uv.Y);
        });
    }

    internal void SetWeights(int surfaceIndex, IReadOnlyCollection<int> indices, IReadOnlyList<GlmWeight> weights)
    {
        if (weights.Count is < 1 or > 4 || weights.Any(w => !float.IsFinite(w.Weight) || w.Weight < 0)
            || weights.DistinctBy(w => w.BoneIndex).Count() != weights.Count || weights.All(w => w.Weight == 0))
            throw new InvalidOperationException("Use one to four distinct bones with nonnegative weights and a positive total.");
        // Distribute the remaining units by largest fractional part. The reader derives the last weight.
        double sum = weights.Sum(w => (double)w.Weight);
        var scaled = weights.Select(w => 1023d * w.Weight / sum).ToArray();
        var units = scaled.Select(v => (int)v).ToArray();
        foreach (int i in Enumerable.Range(0, units.Length).OrderByDescending(i => scaled[i] - units[i]).Take(1023 - units.Sum()))
            units[i]++;
        Patch(surfaceIndex, indices, (surface, _, vertex, _) =>
        {
            uint packed = (uint)(weights.Count - 1) << 30;
            vertex[28..32].Clear();
            for (int i = 0; i < weights.Count; i++)
            {
                int local = surface.BoneReferences.IndexOf(weights[i].BoneIndex);
                if (local is < 0 or >= 32)
                    throw new InvalidOperationException($"Bone {weights[i].BoneIndex} cannot be represented in this surface palette.");
                packed |= (uint)local << (5 * i);
                packed |= (uint)(units[i] >> 8) << (20 + 2 * i);
                vertex[28 + i] = (byte)(units[i] & 255);
            }
            BinaryPrimitives.WriteUInt32LittleEndian(vertex[24..], packed);
        });
    }

    private delegate void EditVertex(GlmSurface surface, int index, Span<byte> vertex, Span<byte> coords);

    private void Patch(int surfaceIndex, IReadOnlyCollection<int> indices, EditVertex edit)
    {
        if ((uint)surfaceIndex >= Mesh.Surfaces.Length || Mesh.Surfaces[surfaceIndex].IsBolt)
            throw new InvalidOperationException("Select a mesh surface. Bolt surfaces are protected.");
        var surface = Mesh.Surfaces[surfaceIndex];
        if (indices.Count == 0 || indices.Any(i => (uint)i >= surface.Vertices.Length))
            throw new InvalidOperationException("Enter vertex indices in the selected surface.");
        byte[] next = (byte[])Bytes.Clone();
        int coords = checked(surface.VertexOffset + surface.Vertices.Length * 32);
        foreach (int i in indices.Distinct())
            edit(surface, i, next.AsSpan(surface.VertexOffset + i * 32, 32), next.AsSpan(coords + i * 8, 8));
        Mesh = GlmReader.ReadLod(next, Mesh.Level, strict: true);
        Bytes = next.AsSpan().SequenceEqual(_original) ? _original : next;
    }

    internal void Reset()
    {
        Mesh = GlmReader.ReadLod(_original, Mesh.Level, strict: true);
        Bytes = _original;
    }
}
