using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Threading;
using static JediEdit.Services.Preview.ModelValidation;
using JediEdit.Models.Fa;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Ghoul2 MDXM v6. One LOD is materialized, in bind-pose game coordinates.</summary>
public static class GlmReader
{
    private const int Header = 164, HierarchySize = 144, SurfaceSize = 40;
    private sealed record Node(string Name, string Shader, GlmSurfaceFlags Flags, int Parent,
        ImmutableArray<int> Children, int Offset);

    public static GlmModel Read(ReadOnlySpan<byte> data, CancellationToken cancellation = default) =>
        ReadLod(data, 0, cancellation);

    public static GlmModel ReadLod(ReadOnlySpan<byte> data, int level, CancellationToken cancellation = default,
        bool strict = false)
    {
        cancellation.ThrowIfCancellationRequested();
        if (data.Length < Header || data.Length > AssetResolver.MaxAssetBytes)
            throw Invalid("GLM file size", 0, data.Length, $"{Header}–{AssetResolver.MaxAssetBytes} bytes");
        if (!data.StartsWith("2LGM"u8)) throw Invalid("GLM signature", 0, Int(data, 0), "2LGM");
        if (Int(data, 4) != 6) throw Invalid("GLM version", 4, Int(data, 4), "6");

        int bones = Count(data, 140, 65536, "bone", 1);
        int lods = Count(data, 144, 64, "LOD", 1);
        int lod = Int(data, 148);
        int count = Count(data, 152, 4096, "surface", 1);
        int hierarchy = Int(data, 156);
        int end = Int(data, 160);
        if (end < Header || end > data.Length || strict && end != data.Length) throw Invalid("GLM end offset", 160, end, $"{data.Length}");
        if (hierarchy < Header + count * 4 || hierarchy > end - count * HierarchySize - 4)
            throw Invalid("GLM hierarchy offset", 156, hierarchy, $"{Header + count * 4}–{end - count * HierarchySize - 4}");
        if (lod < hierarchy + count * HierarchySize || lod > end - 4)
            throw Invalid("GLM LOD offset", 148, lod, $"{hierarchy + count * HierarchySize}–{end - 4}");

        var nodes = ReadHierarchy(data[..lod], hierarchy, count);
        var (visible, suppressed) = Visibility(nodes);
        var warnings = ImmutableArray.CreateBuilder<string>();
        if (end < data.Length) warnings.Add($"Ignored {data.Length - end} trailing bytes after the GLM end offset.");
        bool rounded = false;
        if ((uint)level >= lods) throw Invalid("GLM detail level", 144, level, $"0–{lods - 1}");
        int selectedOffset = 0;
        var selected = ReadOnlySpan<byte>.Empty;
        for (int i = 0; i < lods; i++)
        {
            if (lod > end - 4) throw Invalid($"GLM LOD {i} offset", lod, lod, $"at most {end - 4}");
            int length = Int(data, lod);
            // Some single-LOD exporters exclude the offset table from the LOD byte count.
            // Still require every surface and its back-pointer to agree with the file boundary.
            if (lods == 1 && length == end - lod - count * 4)
            {
                length += count * 4;
                warnings.Add("GLM LOD length excludes its surface offset table.");
            }
            if (length < 4 + count * 4 || length > end - lod)
                throw Invalid($"GLM LOD {i} length", lod, length, $"{4 + count * 4}–{end - lod}");
            if (i == level)
            {
                selectedOffset = lod;
                selected = data.Slice(lod, length);
            }
            lod += length;
        }
        if (lod != end) throw Invalid("GLM LOD chain end", 160, end, $"{lod}");

        var surfaces = ImmutableArray.CreateBuilder<GlmSurface>(count);
        int cursor = 4 + count * 4;
        for (int i = 0; i < count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            // Both offset tables are relative to their first entry, not the containing header.
            if (Int(selected, 4 + i * 4) != cursor - 4 || cursor > selected.Length - SurfaceSize)
                throw Invalid($"GLM LOD {level} surface {i} offset", selectedOffset + 4 + i * 4,
                    Int(selected, 4 + i * 4), $"{cursor - 4} with room for a surface header");
            var surface = selected[cursor..];
            int size = Int(surface, 36);
            int start = selectedOffset + cursor;
            if (size < SurfaceSize || size > surface.Length)
                throw Invalid("GLM surface length", start + 36, size, $"{SurfaceSize}–{surface.Length}");
            if (Int(surface, 4) != i) throw Invalid("GLM surface index", start + 4, Int(surface, 4), $"{i}");
            if (Int(surface, 8) != -start) throw Invalid("GLM back pointer", start + 8, Int(surface, 8), $"{-start}");
            surfaces.Add(Decode(surface[..size], nodes[i], visible[i], bones, start, cancellation, ref rounded) with
            {
                NameOffset = Header + Int(data, Header + 4 * i),
                Suppressed = suppressed[i],
                VertexOffset = selectedOffset + cursor + Int(surface, 16)
            });
            cursor += size;
        }
        if (cursor != selected.Length) throw Invalid($"GLM LOD {level} length", selectedOffset, selected.Length, $"{cursor}");
        if (rounded) warnings.Add("Adjusted a one-unit rounding excess in packed GLM bone weights for preview.");
        return new(Name(data, 8), Name(data, 72), bones, lods, surfaces.MoveToImmutable())
        {
            Level = level,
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
                throw Invalid($"GLM hierarchy {i} offset", Header + 4 * i, Int(data, Header + 4 * i),
                    $"{cursor - Header} with room for a hierarchy record");
            var record = data[cursor..];
            int parent = Int(record, 136);
            int n = Count(data, cursor + 140, count - 1, "child");
            edges += n;
            if (parent < -1 || parent >= count) throw Invalid("GLM parent", cursor + 136, parent, $"-1–{count - 1}");
            if (edges >= count || record.Length < HierarchySize + 4 * n)
                throw Invalid("GLM child count", cursor + 140, n, $"at most {Math.Min(count - 1 - edges + n, (record.Length - HierarchySize) / 4)}");
            var children = ImmutableArray.CreateBuilder<int>(n);
            for (int j = 0; j < n; j++) children.Add(Int(record, HierarchySize + 4 * j));
            nodes[i] = new(Name(record, 0), Name(record, 68), (GlmSurfaceFlags)Int(record, 64),
                parent, children.MoveToImmutable(), cursor);
            cursor += HierarchySize + 4 * n;
        }
        return nodes;
    }

    private static (bool[] Visible, bool[] Suppressed) Visibility(Node[] nodes)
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
            for (int j = 0; j < node.Children.Length; j++)
            {
                int child = node.Children[j];
                if ((uint)child >= nodes.Length || seen[child] || nodes[child].Parent != index)
                    throw Invalid("GLM child link", node.Offset + HierarchySize + 4 * j, child,
                        $"a unique child of {index} in 0–{nodes.Length - 1}");
                seen[child] = true;
                suppressed[child] = suppressed[index] || (node.Flags & GlmSurfaceFlags.NoDescendants) != 0;
                queue.Enqueue(child);
            }
        }
        if (visited != nodes.Length)
        {
            int i = 0;
            while (nodes[i].Parent < 0 || seen[i]) i++;
            throw Invalid("GLM parent link", nodes[i].Offset + 136, nodes[i].Parent, "a reachable parent without cycles");
        }
        return (visible, suppressed);
    }

    private static GlmSurface Decode(ReadOnlySpan<byte> data, Node node, bool visible, int bones, int offset,
        CancellationToken cancellation, ref bool rounded)
    {
        int vertices = Count(data, 12, 65536, "vertex", origin: offset);
        int xyz = Int(data, 16);
        int triangles = Count(data, 20, 131072, "triangle", origin: offset);
        int indices = Int(data, 24);
        int references = Count(data, 28, 32, "bone reference", origin: offset);
        int refs = Int(data, 32);
        if (indices < SurfaceSize || indices > data.Length - triangles * 12)
            throw Invalid("GLM triangle offset", offset + 24, indices, $"{SurfaceSize}–{data.Length - triangles * 12}");
        if (xyz < indices + triangles * 12 || xyz > data.Length - vertices * 40)
            throw Invalid("GLM vertex offset", offset + 16, xyz, $"{indices + triangles * 12}–{data.Length - vertices * 40}");
        if (refs < xyz + vertices * 40 || refs > data.Length - references * 4)
            throw Invalid("GLM palette offset", offset + 32, refs, $"{xyz + vertices * 40}–{data.Length - references * 4}");

        var palette = ImmutableArray.CreateBuilder<int>(references);
        for (int i = 0; i < references; i++)
        {
            int bone = Int(data, refs + i * 4);
            if ((uint)bone >= bones) throw Invalid("GLM global bone reference", offset + refs + i * 4, bone, $"0–{bones - 1}");
            palette.Add(bone);
        }
        var map = palette.MoveToImmutable();
        var topology = ImmutableArray.CreateBuilder<int>(triangles * 3);
        for (int i = 0; i < triangles * 3; i++)
        {
            int index = Int(data, indices + 4 * i);
            if ((uint)index >= vertices) throw Invalid("GLM triangle index", offset + indices + i * 4, index, $"0–{vertices - 1}");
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
            pose.Add(new(Vector(data, start + 12, offset), Vector(data, start, offset)));
            uv.Add(new(Float(data, coords + i * 8, offset), Float(data, coords + i * 8 + 4, offset)));
            weights.Add(Weights(data[(start + 24)..], map, offset + start + 24, ref rounded));
        }
        return new(node.Name, node.Shader, node.Flags, node.Parent, node.Children, visible, map,
            topology.MoveToImmutable(), pose.MoveToImmutable(), uv.MoveToImmutable(), weights.MoveToImmutable());
    }

    private static ImmutableArray<GlmWeight> Weights(ReadOnlySpan<byte> data, ImmutableArray<int> palette, int offset, ref bool rounded)
    {
        uint packed = (uint)Int(data, 0);
        int count = 1 + (int)(packed >> 30);
        var result = ImmutableArray.CreateBuilder<GlmWeight>(count);
        int total = 0;
        for (int i = 0; i < count - 1; i++) total += PackedWeight(data, packed, i);
        // Independently rounded influences can sum to 1024 with a zero final influence.
        if (total > 1024 || (total == 1024 && PackedWeight(data, packed, count - 1) != 0))
            throw Invalid("GLM packed bone weight sum", offset, total, "0–1023 or 1024 with a zero final weight");
        rounded |= total == 1024;
        int denominator = Math.Max(1023, total);
        for (int i = 0; i < count; i++)
        {
            int local = (int)(packed >> (5 * i)) & 31;
            if (local >= palette.Length) throw Invalid("GLM local bone reference", offset, local, $"0–{palette.Length - 1}");
            // Ghoul2 derives the final weight from the remainder, ignoring its stored byte.
            int weight = i == count - 1 ? denominator - total : PackedWeight(data, packed, i);
            result.Add(new(palette[local], weight / (float)denominator));
        }
        return result.MoveToImmutable();
    }

    private static int PackedWeight(ReadOnlySpan<byte> data, uint packed, int index) =>
        data[4 + index] | ((int)(packed >> (12 + 2 * index)) & 0x300);

    private static int Count(ReadOnlySpan<byte> data, int offset, int max, string label, int min = 0, int origin = 0)
    {
        int value = Int(data, offset);
        if (value < min || value > max) throw Invalid($"GLM {label} count", origin + offset, value, $"{min}–{max}");
        return value;
    }

    private static int Int(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

    private static float Float(ReadOnlySpan<byte> data, int offset, int origin)
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        if (!float.IsFinite(value)) throw Invalid("GLM coordinate", origin + offset, value, "a finite number");
        return value;
    }

    private static Vector3 Vector(ReadOnlySpan<byte> data, int offset, int origin) =>
        new(Float(data, offset, origin), Float(data, offset + 4, origin), Float(data, offset + 8, origin));

    private static string Name(ReadOnlySpan<byte> data, int offset)
    {
        var field = data.Slice(offset, 64);
        int end = field.IndexOf((byte)0);
        return EncodingDetector.Windows1252.GetString(end < 0 ? field : field[..end]);
    }
}
