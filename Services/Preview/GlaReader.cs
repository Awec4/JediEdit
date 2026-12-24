using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace JediEdit.Services.Preview;

/// <summary>Ghoul2 version 6 frame transforms, before the engine's model-to-world rotation.</summary>
public static class GlaReader
{
    internal static int FrameCount(ReadOnlySpan<byte> data)
    {
        if (data.Length < 100 || !data[..4].SequenceEqual("2LGA"u8) || Int(data, 4) != 6 ||
            Int(data, 96) != data.Length)
            throw new InvalidDataException("Invalid GLA v6 header.");

        int count = Int(data, 76);
        if (count < 1 || count > data.Length / 3) throw new InvalidDataException("Invalid GLA frame count.");
        return count;
    }

    public static Matrix4x4[] ReadFrame(ReadOnlySpan<byte> data, int boneCount, int frame)
    {
        int frames = FrameCount(data), indices = Int(data, 80), pool = Int(data, 88), skeleton = Int(data, 92);
        if (boneCount is < 1 or > 4096 || Int(data, 84) != boneCount || frame < 0 || frame >= frames ||
            skeleton < 100 + 4 * boneCount || indices < skeleton || pool < indices || pool > data.Length ||
            (long)frames * boneCount * 3 > pool - indices)
            throw new InvalidDataException("Invalid GLA skeleton, frame range or bone count.");

        var bones = new Matrix4x4[boneCount];
        for (int i = 0; i < boneCount; i++)
        {
            int offset = Int(data, 100 + 4 * i);
            if (offset < skeleton - 100 || offset > indices - 100 - 172)
                throw new InvalidDataException("Invalid GLA bone offset.");
            int parent = Int(data, 100 + offset + 68);
            if (parent < -1 || parent >= i)
                throw new InvalidDataException("Invalid GLA parent order.");

            int p = indices + 3 * (frame * boneCount + i);
            int index = data[p] | data[p + 1] << 8 | data[p + 2] << 16;
            if (index >= (data.Length - pool) / 14)
                throw new InvalidDataException("Invalid GLA compressed bone index.");
            var record = data.Slice(pool + 14 * index, 14);
            var rotation = new Quaternion(Component(record, 2), Component(record, 4),
                Component(record, 6), Component(record, 0));
            if (MathF.Abs(rotation.LengthSquared() - 1) > 0.01f)
                throw new InvalidDataException("Invalid GLA rotation.");
            var local = Matrix4x4.CreateFromQuaternion(rotation);
            local.Translation = new Vector3(Translation(record, 8), Translation(record, 10), Translation(record, 12));
            // System.Numerics uses row vectors. Ghoul2's compressed transforms already
            // include the bind correction, so skinning needs no extra inverse bind.
            bones[i] = parent < 0 ? local : local * bones[parent];
        }
        return bones;
    }

    private static int Int(ReadOnlySpan<byte> data, int p) => BinaryPrimitives.ReadInt32LittleEndian(data[p..]);
    private static float Component(ReadOnlySpan<byte> data, int p) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) / 16383f - 2;
    private static float Translation(ReadOnlySpan<byte> data, int p) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) / 64f - 512;
}
