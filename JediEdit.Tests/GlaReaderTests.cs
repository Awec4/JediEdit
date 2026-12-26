using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class GlaReaderTests : TempFolderTests
{
    private const int Skeleton = 108, Child = Skeleton + 176, Frames = Child + 172, Pool = Frames + 12;

    private static readonly GlmModel Hero = new("hero", "models/test/rig", 2, 1, []);

    private static void Int(byte[] data, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);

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
        "root"u8.CopyTo(data.AsSpan(Skeleton));
        "hand"u8.CopyTo(data.AsSpan(Child));
        foreach (int start in new[] { Skeleton, Child })
        foreach (int matrix in new[] { start + 72, start + 120 })
        foreach (int diagonal in new[] { 0, 20, 40 })
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(matrix + diagonal), 1);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(Child + 84), 2);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(Child + 132), -2);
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

    [Fact]
    public void LocalSamplesAndBindMatricesPreserveBoneIndices()
    {
        var data = Fixture();
        var animation = GlaReader.Read(data);
        Assert.Equal(2, animation.FrameCount);
        var hand = animation.Bones[1];
        Assert.Equal("hand", hand.Name);
        Assert.Equal(0, hand.Parent);
        Assert.Equal(2 * Vector3.UnitX, hand.BindPose.Translation);
        Assert.Equal(Matrix4x4.Identity, hand.BindPose * hand.InverseBindPose);
        var frame = animation.Sample(1);
        Assert.Equal(new Quaternion(0, 0, 1, 0), frame[0].Rotation);
        Assert.Equal(2 * Vector3.UnitX, frame[1].Translation);
        Array.Clear(data);
        Assert.Equal(Quaternion.Identity, animation.Sample(0)[0].Rotation);
        Assert.Throws<InvalidDataException>(() => animation.Sample(-1));
        Assert.Throws<InvalidDataException>(() => animation.Sample(2));
    }

    [Fact]
    public void LaterParentCanDriveEarlierBone()
    {
        // Insert a third bone between root and hand, stored last like the humanoid rig.
        const int root = Skeleton + 4, hand = Child + 4, joint = Frames + 4;
        const int frames = joint + 176, pool = frames + 18;
        var source = Fixture();
        var data = new byte[pool + 42];
        source.AsSpan(0, 100).CopyTo(data);
        source.AsSpan(Skeleton, Frames - Skeleton).CopyTo(data.AsSpan(root));
        source.AsSpan(Pool).CopyTo(data.AsSpan(pool));
        Int(data, 80, frames);
        Int(data, 84, 3);
        Int(data, 88, pool);
        Int(data, 92, root);
        Int(data, 96, data.Length);
        Int(data, 100, root - 100);
        Int(data, 104, hand - 100);
        Int(data, 108, joint - 100);
        Int(data, root + 172, 2);
        Int(data, hand + 68, 2);
        Int(data, joint + 168, 1);
        Int(data, joint + 172, 1);
        data[frames + 3] = 2;
        data[frames + 6] = 1;
        Assert.Equal(new[] { 0, 2, 1 }, GlaReader.Read(data).ParentFirst);
        Assert.Equal(-2 * Vector3.UnitX, GlaReader.ReadFrame(data, 3, 0)[1].Translation);
    }

    [Theory]
    [InlineData(76, int.MaxValue)]
    [InlineData(80, int.MaxValue)]
    [InlineData(88, Pool - 1)]
    [InlineData(104, Skeleton - 100)]
    [InlineData(Skeleton + 68, 1)]
    [InlineData(Skeleton + 168, int.MaxValue)]
    [InlineData(Skeleton + 172, 2)]
    [InlineData(Skeleton + 172, 0)]
    [InlineData(Child + 68, 1)]
    [InlineData(Child + 68, -1)]
    [InlineData(Child + 72, 0x7f800000)]
    public void RejectsMalformedSkeletonBeforeSampling(int offset, int value)
    {
        var data = Fixture();
        Int(data, offset, value);
        Assert.Throws<InvalidDataException>(() => GlaReader.Read(data));
    }

    [Theory]
    [InlineData(Frames + 9)]
    [InlineData(Frames + 10)]
    [InlineData(Frames + 11)]
    [InlineData(Pool + 28)]
    public void BadPoolReferencesAndRotationsOnlyFailWhenSampled(int offset)
    {
        var data = Fixture();
        data[offset] = 255;
        if (offset >= Pool) Array.Clear(data, offset, 8);
        var animation = GlaReader.Read(data);
        Assert.Equal(Vector3.Zero, animation.Sample(0)[1].Translation);
        Assert.Throws<InvalidDataException>(() => animation.Sample(1));
    }

    [Fact]
    public void SharedArchiveAnimationHasIndependentSamplesAndChecksEachMesh()
    {
        var profile = new GameProfile(new ProfileSettings());
        var resolver = new AssetResolver(profile);
        Assert.Throws<FileNotFoundException>(() => resolver.ResolveGla(Hero));
        string path = Path.Combine(_dir, "test.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry(Hero.GlaPath).Open())
            stream.Write(Fixture());
        profile.Assets.AddFromArchiveEntry(Hero.GlaPath, path);
        var first = resolver.ResolveGla(Hero);
        var second = new AssetResolver(profile).ResolveGla(Hero with { Name = "other", AnimationName = Hero.GlaPath });
        Assert.Same(first, second);
        var idle = first.Sample(0);
        Assert.Equal(2 * Vector3.UnitX, second.Sample(1)[1].Translation);
        Assert.Equal(Vector3.Zero, idle[0].Translation);
        Assert.Throws<InvalidDataException>(() => resolver.ResolveGla(Hero with { BoneCount = 1 }));
        Assert.Throws<OperationCanceledException>(() => resolver.ResolveGla(Hero, new CancellationToken(true)));
        profile.UpdateSettings(new ProfileSettings());
        Assert.NotSame(first, resolver.ResolveGla(Hero));
    }

    [Fact]
    public void LooseReplacementRefreshesCachedAnimation()
    {
        var profile = new GameProfile(new ProfileSettings { GameDirectory = _dir });
        var resolver = new AssetResolver(profile);
        string path = WriteText(Hero.GlaPath, "");
        File.WriteAllBytes(path, Fixture());
        var first = resolver.ResolveGla(Hero);
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        Assert.NotSame(first, resolver.ResolveGla(Hero));
        var updated = resolver.ResolveGla(Hero);
        new Services.FileService().LoadLooseFiles(profile, [path]);
        Assert.NotSame(updated, resolver.ResolveGla(Hero));
    }
}
