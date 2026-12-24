using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Ghoul2 MDXM v6. One LOD is materialized, in bind-pose game coordinates.</summary>
public static class GlmReader
{
    private const int Header = 164, HierarchySize = 144, SurfaceSize = 40;
    private sealed record Node(string Name, string Shader, GlmSurfaceFlags Flags, int Parent,
        ImmutableArray<int> Children);

    public static GlmModel Read(ReadOnlySpan<byte> data, CancellationToken cancellation = default) =>
        ReadLod(data, 0, cancellation);

    internal static GlmModel ReadLod(ReadOnlySpan<byte> data, int level, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (data.Length < Header || data.Length > AssetResolver.MaxAssetBytes ||
            !data.StartsWith("2LGM"u8) || Int(data, 4) != 6)
            throw new InvalidDataException("Expected a GLM (2LGM) model, version 6.");

        int bones = Count(data, 140, 65536, "bone", 1);
        int lods = Count(data, 144, 64, "LOD", 1);
        int lod = Int(data, 148);
        int count = Count(data, 152, 4096, "surface", 1);
        int hierarchy = Int(data, 156);
        int end = Int(data, 160);
        if (end > data.Length || hierarchy < Header + count * 4 || lod < hierarchy || lod > end - 4L)
            throw new InvalidDataException("Invalid GLM header offsets.");

        var nodes = ReadHierarchy(data[..lod], hierarchy, count);
        var visible = Visibility(nodes);
        var warnings = ImmutableArray.CreateBuilder<string>();
        bool rounded = false;
        if ((uint)level >= lods) throw new InvalidDataException("Invalid GLM detail level.");
        int selectedOffset = 0;
        var selected = ReadOnlySpan<byte>.Empty;
        for (int i = 0; i < lods; i++)
        {
            if (lod > end - 4) throw new InvalidDataException("Missing GLM LOD.");
            int length = Int(data, lod);
            // Some single-LOD exporters exclude the offset table from the LOD byte count.
            // Still require every surface and its back-pointer to agree with the file boundary.
            if (lods == 1 && length == end - lod - count * 4)
            {
                length += count * 4;
                warnings.Add("GLM LOD length excludes its surface offset table.");
            }
            if (length < 4 + count * 4 || length > end - lod)
                throw new InvalidDataException("Invalid GLM LOD length.");
            if (i == level)
            {
                selectedOffset = lod;
                selected = data.Slice(lod, length);
            }
            lod += length;
        }
        if (lod != end) throw new InvalidDataException("Invalid end of GLM LOD chain.");

        var surfaces = ImmutableArray.CreateBuilder<GlmSurface>(count);
        int cursor = 4 + count * 4;
        for (int i = 0; i < count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            // Both offset tables are relative to their first entry, not the containing header.
            if (Int(selected, 4 + i * 4) != cursor - 4 || cursor > selected.Length - SurfaceSize)
                throw new InvalidDataException($"Invalid GLM surface offset at {i}.");
            var surface = selected[cursor..];
            int size = Int(surface, 36);
            if (size < SurfaceSize || size > surface.Length || Int(surface, 4) != i ||
                Int(surface, 8) != -(selectedOffset + cursor))
                throw new InvalidDataException($"Invalid GLM surface header at {i}.");
            surfaces.Add(Decode(surface[..size], nodes[i], visible[i], bones, cancellation, ref rounded) with
            {
                NameOffset = Header + Int(data, Header + 4 * i),
                VertexOffset = selectedOffset + cursor + Int(surface, 16)
            });
            cursor += size;
        }
        if (cursor != selected.Length) throw new InvalidDataException("Invalid end of GLM surfaces.");
        if (rounded) warnings.Add("Adjusted a one-unit rounding excess in packed GLM bone weights for preview.");
        return new(Name(data, 8), Name(data, 72), bones, lods, surfaces.MoveToImmutable())
        {
            Warnings = warnings.ToImmutable()
        };
    }

    private static Node[] ReadHierarchy(ReadOnlySpan<byte> data, int cursor, int count)
    {
        var nodes = new Node[count];
        int edges = 0;
        for (int i = 0; i < count; i++)
        {
            if (Int(data, Header + 4 * i) != cursor - Header || cursor > data.Length - HierarchySize)
                throw new InvalidDataException($"Invalid GLM hierarchy offset at {i}.");
            var record = data[cursor..];
            int parent = Int(record, 136);
            int n = Count(record, 140, count - 1, "child");
            edges += n;
            if (parent < -1 || parent >= count || edges >= count || record.Length < HierarchySize + 4 * n)
                throw new InvalidDataException("Invalid GLM surface hierarchy.");
            var children = ImmutableArray.CreateBuilder<int>(n);
            for (int j = 0; j < n; j++) children.Add(Int(record, HierarchySize + 4 * j));
            nodes[i] = new(Name(record, 0), Name(record, 68), (GlmSurfaceFlags)Int(record, 64),
                parent, children.MoveToImmutable());
            cursor += HierarchySize + 4 * n;
        }
        return nodes;
    }

    private static bool[] Visibility(Node[] nodes)
    {
        var queue = new Queue<int>();
        var seen = new bool[nodes.Length];
        var suppressed = new bool[nodes.Length];
        var visible = new bool[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
            if (nodes[i].Parent == -1) queue.Enqueue(i);

        int visited = 0;
        while (queue.TryDequeue(out int index))
        {
            visited++;
            var node = nodes[index];
            visible[index] = !suppressed[index] && (node.Flags & (GlmSurfaceFlags.Off | GlmSurfaceFlags.Bolt)) == 0;
            foreach (int child in node.Children)
            {
                if ((uint)child >= nodes.Length || seen[child] || nodes[child].Parent != index)
                    throw new InvalidDataException("Invalid GLM child or parent link.");
                seen[child] = true;
                suppressed[child] = suppressed[index] || (node.Flags & GlmSurfaceFlags.NoDescendants) != 0;
                queue.Enqueue(child);
            }
        }
        if (visited != nodes.Length) throw new InvalidDataException("Cyclic or disconnected GLM hierarchy.");
        return visible;
    }

    private static GlmSurface Decode(ReadOnlySpan<byte> data, Node node, bool visible, int bones,
        CancellationToken cancellation, ref bool rounded)
    {
        int vertices = Count(data, 12, 65536, "vertex");
        int xyz = Int(data, 16);
        int triangles = Count(data, 20, 131072, "triangle");
        int indices = Int(data, 24);
        int references = Count(data, 28, 32, "bone reference");
        int refs = Int(data, 32);
        if (indices < SurfaceSize || indices > data.Length - triangles * 12 ||
            xyz < indices + triangles * 12 || xyz > data.Length - vertices * 40 ||
            refs < xyz + vertices * 40 || refs > data.Length - references * 4)
            throw new InvalidDataException($"Invalid GLM geometry ranges on '{node.Name}'.");

        var palette = ImmutableArray.CreateBuilder<int>(references);
        for (int i = 0; i < references; i++)
        {
            int bone = Int(data, refs + i * 4);
            if ((uint)bone >= bones) throw new InvalidDataException("Invalid GLM global bone reference.");
            palette.Add(bone);
        }
        var map = palette.MoveToImmutable();
        var topology = ImmutableArray.CreateBuilder<int>(triangles * 3);
        for (int i = 0; i < triangles * 3; i++)
        {
            int index = Int(data, indices + 4 * i);
            if ((uint)index >= vertices) throw new InvalidDataException("Invalid GLM triangle index.");
            topology.Add(index);
        }
        var pose = ImmutableArray.CreateBuilder<MeshVertex>(vertices);
        var uv = ImmutableArray.CreateBuilder<Vector2>(vertices);
        var weights = ImmutableArray.CreateBuilder<ImmutableArray<GlmWeight>>(vertices);
        int coords = xyz + vertices * 32;
        for (int i = 0; i < vertices; i++)
        {
            if ((i & 1023) == 0) cancellation.ThrowIfCancellationRequested();
            int start = xyz + i * 32;
            pose.Add(new(Vector(data, start + 12), Vector(data, start)));
            uv.Add(new(Float(data, coords + i * 8), Float(data, coords + i * 8 + 4)));
            weights.Add(Weights(data[(start + 24)..], map, ref rounded));
        }
        return new(node.Name, node.Shader, node.Flags, node.Parent, node.Children, visible, map,
            topology.MoveToImmutable(), pose.MoveToImmutable(), uv.MoveToImmutable(), weights.MoveToImmutable());
    }

    private static ImmutableArray<GlmWeight> Weights(ReadOnlySpan<byte> data, ImmutableArray<int> palette, ref bool rounded)
    {
        uint packed = (uint)Int(data, 0);
        int count = 1 + (int)(packed >> 30);
        var result = ImmutableArray.CreateBuilder<GlmWeight>(count);
        int total = 0;
        for (int i = 0; i < count - 1; i++) total += PackedWeight(data, packed, i);
        // Independently rounded influences can sum to 1024 with a zero final influence.
        if (total > 1024 || (total == 1024 && PackedWeight(data, packed, count - 1) != 0))
            throw new InvalidDataException("GLM bone weights exceed one.");
        rounded |= total == 1024;
        int denominator = Math.Max(1023, total);
        for (int i = 0; i < count; i++)
        {
            int local = (int)(packed >> (5 * i)) & 31;
            if (local >= palette.Length) throw new InvalidDataException("Invalid GLM local bone reference.");
            // Ghoul2 derives the final weight from the remainder, ignoring its stored byte.
            int weight = i == count - 1 ? denominator - total : PackedWeight(data, packed, i);
            result.Add(new(palette[local], weight / (float)denominator));
        }
        return result.MoveToImmutable();
    }

    private static int PackedWeight(ReadOnlySpan<byte> data, uint packed, int index) =>
        data[4 + index] | ((int)(packed >> (12 + 2 * index)) & 0x300);

    private static int Count(ReadOnlySpan<byte> data, int offset, int max, string label, int min = 0)
    {
        int value = Int(data, offset);
        if (value < min || value > max) throw new InvalidDataException($"Invalid GLM {label} count {value}.");
        return value;
    }

    private static int Int(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

    private static float Float(ReadOnlySpan<byte> data, int offset)
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        if (!float.IsFinite(value)) throw new InvalidDataException("Non-finite GLM coordinate.");
        return value;
    }

    private static Vector3 Vector(ReadOnlySpan<byte> data, int offset) =>
        new(Float(data, offset), Float(data, offset + 4), Float(data, offset + 8));

    private static string Name(ReadOnlySpan<byte> data, int offset)
    {
        var field = data.Slice(offset, 64);
        int end = field.IndexOf((byte)0);
        return EncodingDetector.Windows1252.GetString(end < 0 ? field : field[..end]);
    }
}
