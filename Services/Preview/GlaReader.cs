using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Threading;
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

    internal static GlaAnimation ReadOwned(byte[] data, CancellationToken cancellation)
    {
        if (data.Length < Header || !data.AsSpan().StartsWith("2LGA"u8) || Int(data, 4) != 6 ||
            Int(data, 96) != data.Length)
            throw new InvalidDataException("Invalid GLA v6 header.");

        int frames = Int(data, 76), indices = Int(data, 80), count = Int(data, 84);
        int pool = Int(data, 88), skeleton = Int(data, 92);
        if (count is < 1 or > 4096 || frames < 1 || skeleton < Header + 4 * count ||
            indices < skeleton || pool < indices || pool > data.Length - RecordSize ||
            (long)frames * count * 3 > pool - indices)
            throw new InvalidDataException("Invalid GLA skeleton, frame range or bone count.");

        var bones = ImmutableArray.CreateBuilder<GlaBone>(count);
        var starts = new int[count];
        int end = skeleton;
        for (int i = 0; i < count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            int offset = Int(data, Header + 4 * i);
            if (offset < end - Header || offset > indices - Header - BoneSize)
                throw new InvalidDataException("Invalid GLA bone offset.");
            int start = starts[i] = Header + offset;
            int parent = Int(data, start + 68);
            if (i == 0 ? parent != -1 : (uint)parent >= count)
                throw new InvalidDataException("Invalid GLA parent link.");

            int children = Int(data, start + 168);
            if (children < 0 || children >= count || children * 4 > indices - start - BoneSize)
                throw new InvalidDataException("Invalid GLA child count.");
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
                    throw new InvalidDataException("Invalid GLA child link.");
                visited[child] = true;
                order.Add(child);
            }
        }
        if (order.Count != count) throw new InvalidDataException("Disconnected GLA skeleton.");
        return new(data, bones.MoveToImmutable(), frames, order.MoveToImmutable());
    }

    // Transpose Ghoul2's 3x4 affine matrix for System.Numerics row vectors.
    private static Matrix4x4 Matrix(byte[] data, int start)
    {
        float Value(int i)
        {
            float value = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(start + i * 4));
            return float.IsFinite(value) ? value : throw new InvalidDataException("Invalid GLA bind matrix.");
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

    internal static ImmutableArray<GlaTransform> Sample(ReadOnlySpan<byte> data, int count, int frames, int frame)
    {
        if ((uint)frame >= frames) throw new InvalidDataException("Invalid GLA frame number.");
        int p = Int(data, 80) + 3 * frame * count, pool = Int(data, 88);
        var samples = ImmutableArray.CreateBuilder<GlaTransform>(count);
        for (int i = 0; i < count; i++, p += 3)
        {
            int index = data[p] | data[p + 1] << 8 | data[p + 2] << 16;
            if (index >= (data.Length - pool) / RecordSize)
                throw new InvalidDataException("Invalid GLA compressed bone index.");
            var record = data.Slice(pool + RecordSize * index, RecordSize);
            var rotation = new Quaternion(Component(record, 2), Component(record, 4),
                Component(record, 6), Component(record, 0));
            if (MathF.Abs(rotation.LengthSquared() - 1) > 0.01f)
                throw new InvalidDataException("Invalid GLA rotation.");
            samples.Add(new(Quaternion.Normalize(rotation),
                new(Translation(record, 8), Translation(record, 10), Translation(record, 12))));
        }
        return samples.MoveToImmutable();
    }

    private static int Int(ReadOnlySpan<byte> data, int p) => BinaryPrimitives.ReadInt32LittleEndian(data[p..]);
    private static float Component(ReadOnlySpan<byte> data, int p) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) / 16383f - 2;
    private static float Translation(ReadOnlySpan<byte> data, int p) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) / 64f - 512;
}
