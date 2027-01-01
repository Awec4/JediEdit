using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Threading;
using static JediEdit.Services.Preview.ModelValidation;
using JediEdit.Models.Fa;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

/// <summary>Ghoul2 MDXA v6, before the engine's model-to-world rotation.</summary>
public static class GlaReader
{
    private const int Header = 100, BoneSize = 172, RecordSize = 14;

    public static GlaAnimation Read(ReadOnlySpan<byte> data, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (data.Length > AssetResolver.MaxAssetBytes) throw new InvalidDataException("GLA exceeds asset limit.");
        return ReadOwned(data.ToArray(), cancellation);
    }

    internal static void Extract(GlaAnimation source, AnimationClip clip, string path, bool overwrite = false)
    {
        if (!path.EndsWith(".gla", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a .gla file.");
        if (clip.Start < 0 || clip.Count < 1 || clip.Start > source.FrameCount - clip.Count)
            throw new InvalidDataException("Clip outside animation.");
        int Frame(int i) => clip.Start + (clip.Fps < 0 ? clip.Count - 1 - i : i);
        SaveService.WriteAtomically(path, overwrite, temp =>
        {
            var data = source.Data;
            var (_, indices, count, pool, _) = ReadHeader(data, data.Length);
            int stride = count * 3;
            int start = (indices + stride * clip.Count + 3) & ~3;
            var result = new byte[start + data.Length - pool];
            data[..indices].CopyTo(result);
            int end = start;
            // Pool indices are unsigned 24-bit values. Copy each referenced sample once.
            var mapped = new int[(data.Length - pool) / RecordSize];
            int target = indices;
            for (int i = 0; i < clip.Count; i++)
            {
                int first = indices + Frame(i) * stride;
                for (int pos = first; pos < first + stride; pos += 3)
                {
                    int old = data[pos] | data[pos + 1] << 8 | data[pos + 2] << 16;
                    if (old >= mapped.Length) throw new InvalidDataException("Invalid GLA sample.");
                    if (mapped[old] == 0)
                    {
                        mapped[old] = (end - start) / RecordSize + 1;
                        data.Slice(pool + old * RecordSize, RecordSize).CopyTo(result.AsSpan(end));
                        end += RecordSize;
                    }
                    int index = mapped[old] - 1;
                    result[target++] = (byte)index;
                    result[target++] = (byte)(index >> 8);
                    result[target++] = (byte)(index >> 16);
                }
            }
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(76), clip.Count);
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(88), start);
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(96), end);
            File.WriteAllBytes(temp, result.AsSpan(0, end));
            var check = ReadOwned(File.ReadAllBytes(temp), default);
            if (check.FrameCount != clip.Count || !check.Bones.AsSpan().SequenceEqual(source.Bones.AsSpan()) ||
                !check.Sample(0).AsSpan().SequenceEqual(source.Sample(Frame(0)).AsSpan()) ||
                !check.Sample(clip.Count - 1).AsSpan().SequenceEqual(source.Sample(Frame(clip.Count - 1)).AsSpan()))
                throw new InvalidDataException("Extracted clip failed verification.");
        });
    }

    internal static int FrameCount(Stream stream, long length)
    {
        Span<byte> header = stackalloc byte[Header];
        stream.ReadExactly(header);
        return ReadHeader(header, checked((int)length)).Frames;
    }

    private static (int Frames, int Indices, int Count, int Pool, int Skeleton) ReadHeader(
        ReadOnlySpan<byte> data, int length)
    {
        if (length < Header || length > AssetResolver.MaxAssetBytes)
            throw Invalid("GLA file size", 0, length, $"{Header}–{AssetResolver.MaxAssetBytes} bytes");
        if (!data.StartsWith("2LGA"u8)) throw Invalid("GLA signature", 0, Int(data, 0), "2LGA");
        if (Int(data, 4) != 6) throw Invalid("GLA version", 4, Int(data, 4), "6");
        if (Int(data, 96) != length) throw Invalid("GLA end offset", 96, Int(data, 96), $"{length}");

        int frames = Int(data, 76), indices = Int(data, 80), count = Int(data, 84);
        int pool = Int(data, 88), skeleton = Int(data, 92);
        if (count is < 1 or > 4096) throw Invalid("GLA bone count", 84, count, "1–4096");
        if (skeleton < Header + 4 * count || skeleton > length - count * BoneSize)
            throw Invalid("GLA skeleton offset", 92, skeleton, $"{Header + 4 * count}–{length - count * BoneSize}");
        if (indices < skeleton + count * BoneSize || indices > length - RecordSize)
            throw Invalid("GLA frame offset", 80, indices, $"{skeleton + count * BoneSize}–{length - RecordSize}");
        if (pool < indices || pool > length - RecordSize)
            throw Invalid("GLA pool offset", 88, pool, $"{indices}–{length - RecordSize}");
        if (frames < 1 || (long)frames * count * 3 > pool - indices)
            throw Invalid("GLA frame count", 76, frames, $"1–{(pool - indices) / (3 * count)}");

        return (frames, indices, count, pool, skeleton);
    }

    internal static GlaAnimation ReadOwned(byte[] data, CancellationToken cancellation)
    {
        var (frames, indices, count, pool, skeleton) = ReadHeader(data, data.Length);
        var bones = ImmutableArray.CreateBuilder<GlaBone>(count);
        var starts = new int[count];
        int end = skeleton;
        for (int i = 0; i < count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            int offset = Int(data, Header + 4 * i);
            if (offset < end - Header || offset > indices - Header - BoneSize)
                throw Invalid("GLA bone offset", Header + 4 * i, offset, $"{end - Header}–{indices - Header - BoneSize}");
            int start = starts[i] = Header + offset;
            int parent = Int(data, start + 68);
            if (i == 0 ? parent != -1 : (uint)parent >= count)
                throw Invalid("GLA parent link", start + 68, parent, i == 0 ? "-1" : $"0–{count - 1}");

            int children = Int(data, start + 168);
            if (children < 0 || children >= count || children * 4 > indices - start - BoneSize)
                throw Invalid("GLA child count", start + 168, children, $"0–{Math.Min(count - 1, (indices - start - BoneSize) / 4)}");
            end = start + BoneSize + children * 4;
            var name = data.AsSpan(start, 64);
            int nul = name.IndexOf((byte)0);
            bones.Add(new(EncodingDetector.Windows1252.GetString(nul < 0 ? name : name[..nul]),
                Int(data, start + 64), parent, Matrix(data, start + 72), Matrix(data, start + 120)));
        }
        // The shared humanoid stores some parents after their children. Preserve
        // GLM bone indices and compute a separate parent-first traversal.
        var order = ImmutableArray.CreateBuilder<int>(count);
        var visited = new bool[count];
        order.Add(0);
        visited[0] = true;
        for (int i = 0; i < order.Count; i++)
        {
            int parent = order[i], start = starts[parent];
            int children = Int(data, start + 168);
            for (int j = 0; j < children; j++)
            {
                int child = Int(data, start + BoneSize + 4 * j);
                if ((uint)child >= count || visited[child] || bones[child].Parent != parent)
                    throw Invalid("GLA child link", start + BoneSize + 4 * j, child, $"a unique child of {parent} in 0–{count - 1}");
                visited[child] = true;
                order.Add(child);
            }
        }
        if (order.Count != count)
        {
            int i = Array.IndexOf(visited, false);
            throw Invalid("GLA parent", starts[i] + 68, bones[i].Parent, "a reachable parent without cycles");
        }
        return new(data, bones.MoveToImmutable(), frames, order.MoveToImmutable());
    }

    // Transpose Ghoul2's 3x4 affine matrix for System.Numerics row vectors.
    private static Matrix4x4 Matrix(byte[] data, int start)
    {
        float Value(int i)
        {
            float value = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(start + i * 4));
            return float.IsFinite(value) ? value : throw Invalid("GLA bind matrix", start + i * 4, value, "a finite number");
        }
        return new(Value(0), Value(4), Value(8), 0, Value(1), Value(5), Value(9), 0,
            Value(2), Value(6), Value(10), 0, Value(3), Value(7), Value(11), 1);
    }

    public static Matrix4x4[] ReadFrame(ReadOnlySpan<byte> data, int boneCount, int frame)
    {
        var animation = Read(data);
        if (animation.Bones.Length != boneCount) throw new InvalidDataException("GLA bone count mismatch.");
        return animation.SkinMatrices(frame);
    }

    internal static void Sample(ReadOnlySpan<byte> data, Span<GlaTransform> samples, int frames, int frame)
    {
        if ((uint)frame >= frames) throw new InvalidDataException("Invalid GLA frame number.");
        int p = Int(data, 80) + 3 * frame * samples.Length, pool = Int(data, 88);
        for (int i = 0; i < samples.Length; i++, p += 3)
        {
            int index = data[p] | data[p + 1] << 8 | data[p + 2] << 16;
            if (index >= (data.Length - pool) / RecordSize)
                throw Invalid($"GLA frame {frame} compressed bone index", p, index, $"0–{(data.Length - pool) / RecordSize - 1}");
            var record = data.Slice(pool + RecordSize * index, RecordSize);
            var rotation = new Quaternion(Component(record, 2), Component(record, 4),
                Component(record, 6), Component(record, 0));
            if (MathF.Abs(rotation.LengthSquared() - 1) > 0.01f)
                throw Invalid($"GLA frame {frame} rotation length squared", pool + RecordSize * index, rotation.LengthSquared(), "0.99–1.01");
            samples[i] = new(Quaternion.Normalize(rotation),
                new(Translation(record, 8), Translation(record, 10), Translation(record, 12)));
        }
    }

    private static int Int(ReadOnlySpan<byte> data, int p) => BinaryPrimitives.ReadInt32LittleEndian(data[p..]);
    private static float Component(ReadOnlySpan<byte> data, int p) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) / 16383f - 2;
    private static float Translation(ReadOnlySpan<byte> data, int p) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) / 64f - 512;
}
