using System.Buffers.Binary;
using System.Numerics;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class GlaReaderTests
{
    private const int Skeleton = 108, Child = Skeleton + 176, Frames = Child + 172, Pool = Frames + 12;

    private static byte[] Fixture()
    {
        byte[] data = new byte[Pool + 42];
        void Int(int p, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(p), value);
        "2LGA"u8.CopyTo(data);
        Int(4, 6);
        Int(76, 2);
        Int(80, Frames);
        Int(84, 2);
        Int(88, Pool);
        Int(92, Skeleton);
        Int(96, data.Length);
        Int(100, Skeleton - 100);
        Int(104, Child - 100);
        Int(Skeleton + 68, -1);
        Int(Skeleton + 168, 1);
        Int(Skeleton + 172, 1);
        data[Frames + 6] = 1;
        data[Frames + 9] = 2;
        // Frame 1 has a half-turn around Z on the root and +2 X on the child.
        for (int i = 0; i < 3; i++)
        {
            int p = Pool + 14 * i;
            for (int j = 0; j < 7; j++)
            {
                int value = j < 4 ? 32766 : 32768;
                if (j == (i == 1 ? 3 : 0)) value += 16383;
                if (i == 2 && j == 4) value += 128;
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(p + 2 * j), (ushort)value);
            }
        }
        return data;
    }

    [Fact]
    public void FrameUsesParentRotationAfterLocalTranslation()
    {
        var data = Fixture();
        Assert.Equal(Matrix4x4.Identity, GlaReader.ReadFrame(data, 2, 0)[1]);
        var child = GlaReader.ReadFrame(data, 2, 1)[1];
        Assert.Equal(new Vector3(-3, 0, 0), Vector3.Transform(Vector3.UnitX, child));
    }

    [Fact]
    public void RejectsInvalidFramesHierarchyAndCompressedOffsets()
    {
        var data = Fixture();
        Assert.Throws<InvalidDataException>(() => GlaReader.ReadFrame(data, 2, 2));
        Assert.Throws<InvalidDataException>(() => GlaReader.ReadFrame(data, 1, 0));
        Assert.Throws<InvalidDataException>(() => GlaReader.ReadFrame(data[..^1], 2, 0));
        data[Frames + 2] = 1;
        Assert.Throws<InvalidDataException>(() => GlaReader.ReadFrame(data, 2, 0));
        data[Child + 68] = 1;
        Assert.Throws<InvalidDataException>(() => GlaReader.ReadFrame(data, 2, 1));
    }
}
