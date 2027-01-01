using System.Linq;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;
using JediEdit.Rendering;

namespace JediEdit.Tests;

public sealed class GlaReaderTests : TempFolderTests
{
    private const int Skeleton = 108, Child = Skeleton + 176, Frames = Child + 172, Pool = Frames + 12;

    private static readonly GlmModel Hero = new("hero", "models/test/rig", 2, 1, []);

    private static void Int(byte[] data, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);

    [Theory]
    [InlineData(1, 1, 24)]
    [InlineData(0, 2, -24)]
    public void ExtractInPlaybackOrder(int start, int count, int fps)
    {
        string input = Path.Combine(_dir, "input.gla"), output = Path.Combine(_dir, "clip.gla");
        File.WriteAllBytes(input, Fixture());
        var token = TestContext.Current.CancellationToken;
        var rig = GlaReader.Read(File.ReadAllBytes(input), token);
        var clip = new AnimationClip("test", start, count, 0, fps);
        GlaReader.Extract(rig, clip, output);
        var result = GlaReader.Read(File.ReadAllBytes(output), token);
        Assert.Equal(count, result.FrameCount);
        Assert.Equal(rig.Bones.ToArray(), result.Bones.ToArray());
        Assert.Equal(rig.Sample(1).ToArray(), result.Sample(0).ToArray());
        Assert.Equal(rig.Sample(start).ToArray(), result.Sample(count - 1).ToArray());
        Assert.ThrowsAny<IOException>(() => GlaReader.Extract(rig, clip, input));
        Assert.Equal(Fixture(), File.ReadAllBytes(input));
    }

    [Fact]
    public async Task ExtractConfirmsBeforeReplacing()
    {
        string path = Path.Combine(_dir, "clip.gla");
        byte[] old = [1, 2];
        File.WriteAllBytes(path, old);
        var rig = GlaReader.Read(Fixture(), TestContext.Current.CancellationToken);
        var clip = new AnimationClip("test", 1, 1, 0, 24);
        bool wrote = false;
        void Write(bool replace)
        {
            wrote = true;
            GlaReader.Extract(rig, clip, path, replace);
        }
        await Views.ModelTools.PublishAsync(path, ".gla", () => Task.FromResult(false), Write);
        Assert.False(wrote);
        Assert.Equal(old, File.ReadAllBytes(path));
        await Views.ModelTools.PublishAsync(path, ".gla", () => Task.FromResult(true), Write);
        Assert.Equal(1, GlaReader.Read(File.ReadAllBytes(path), TestContext.Current.CancellationToken).FrameCount);
    }

    internal static byte[] Fixture()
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
    public void TwoBoneCheckMeasuresThePosedTriangleAndRejectsWrongTimeOrMotion()
    {
        var data = Fixture();
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(Child + 84), 1);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(Child + 132), -1);
        data[Frames + 6] = 0;
        data[Frames + 9] = 1;
        // Encode a quarter turn about the child pivot (1,0,0).
        int turn = Pool + 14;
        foreach (int component in new[] { 0, 6 })
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(turn + component),
                (ushort)MathF.Round((2 + MathF.Sqrt(.5f)) * 16383));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(turn + 8), 32768 + 64);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(turn + 10), 32768 - 64);

        "model_root"u8.CopyTo(data.AsSpan(Skeleton));
        var mesh = ModelFixtures.Glm("models/players/twobone/twobone",
            new ModelFixtures.Part("triangle", default, new(2, 0, 0), new(1, 0, 1)));
        Array.Resize(ref mesh, mesh.Length + 4);
        int lod = BitConverter.ToInt32(mesh, 148);
        int surface = lod + 8;
        Int(mesh, 140, 2);
        Int(mesh, 160, mesh.Length);
        Int(mesh, lod, mesh.Length - lod);
        Int(mesh, surface + 28, 2);
        Int(mesh, surface + 36, mesh.Length - surface);
        Int(mesh, mesh.Length - 4, 1);
        foreach (int vertex in new[] { 1, 2 }) Int(mesh, surface + 52 + 32 * vertex + 24, 1);

        string model = Path.Combine(_dir, "model.glm");
        string rig = Path.Combine(_dir, "twobone.gla");
        File.WriteAllBytes(model, mesh);
        File.WriteAllBytes(rig, data);
        string timing = WriteText("animation.cfg", "TEST_TURN 0 2 -1 20");
        Assert.Contains("50 ms / vertex 1", TwoBoneCheck.Measure(model, rig, timing));
        int axisWeight = surface + 52 + 32 * 2 + 24;
        Int(mesh, axisWeight, 0);
        File.WriteAllBytes(model, mesh);
        Assert.Contains("vertex 2", Assert.Throws<InvalidDataException>(() => TwoBoneCheck.Measure(model, rig, timing)).Message);
        Int(mesh, axisWeight, 1);
        mesh[72] = (byte)'x';
        File.WriteAllBytes(model, mesh);
        Assert.Contains("skeleton", Assert.Throws<InvalidDataException>(() => TwoBoneCheck.Measure(model, rig, timing)).Message);
        mesh[72] = (byte)'m';
        File.WriteAllBytes(model, mesh);
        Assert.Throws<InvalidDataException>(() => TwoBoneCheck.Measure(model, rig, WriteText("bad.cfg", "TEST_TURN 0 2 -1 30")));
        data[Frames + 9] = 0;
        File.WriteAllBytes(rig, data);
        Assert.Throws<InvalidDataException>(() => TwoBoneCheck.Measure(model, rig, timing));
    }

    [Fact]
    public void JointNamesFollowReorderedSamplesAndWithholdIncompatibleDistances()
    {
        static GlaBone Bone(string name, int parent) =>
            new(name, 0, parent, Matrix4x4.Identity, Matrix4x4.Identity);
        static ClipComparison Sample(bool swap, string child, int parent)
        {
            // Use the first three compressed indices as one three-joint pose.
            var bytes = Fixture();
            bytes[Frames + 3] = swap ? (byte)2 : (byte)1;
            bytes[Frames + 6] = swap ? (byte)1 : (byte)2;
            var rig = new GlaAnimation(bytes, [Bone("root", -1),
                Bone(swap ? child : "hand", swap ? parent : 0),
                Bone(swap ? "hand" : child, swap ? 0 : parent)], 1, [0, 1, 2]);
            return new(rig, new("idle", 0, 1, 0, 15));
        }
        var first = Sample(false, "foot", 0);
        Assert.Contains("distance 0 ", first.Compare(Sample(true, "foot", 0)));
        Assert.Equal("Reparented foot", first.Compare(Sample(false, "foot", 1)));
        Assert.Equal("Missing foot, Added toe", first.Compare(Sample(false, "toe", 0)));
        Assert.Contains("Ambiguous", first.Compare(Sample(false, "hand", 0)));
    }

    [Fact]
    public void EqualNamesDoNotHideMotion()
    {
        var rig = GlaReader.Read(ModelFixtures.Gla((Quaternion.Identity, Vector3.UnitX),
            (Quaternion.Identity, 3 * Vector3.UnitX)), TestContext.Current.CancellationToken);
        var first = new ClipComparison(rig, new("walk", 0, 1, 0, 10));
        var second = new ClipComparison(rig, new("walk", 0, 2, 0, -20));
        Assert.Contains("distance 0 ", first.Compare(first));
        Assert.Contains("distance 2 ", first.Compare(second));
    }

    [Fact]
    public void InterpolatesAboutBindJointAndSkinsWeightedPositionsAndNormals()
    {
        var data = Fixture();
        // A half-turn about the child's bind origin X=2 maps X to 4-X.
        data[Frames + 6] = 0;
        data[Frames + 9] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(Pool + 14 + 8), 32768 + 4 * 64);
        var pose = new SkeletalPose(GlaReader.Read(data, TestContext.Current.CancellationToken));
        var bones = new Matrix4x4[2];
        pose.Evaluate(default, bones);
        Assert.All(bones, matrix => Assert.Equal(Matrix4x4.Identity, matrix));
        pose.Evaluate(new(0, 1, .5f), bones);
        var surface = new GlmSurface("hand", "", 0, -1, [], true, [0, 1], [0],
            [new(new(3, 0, 0), Vector3.UnitX)], [Vector2.Zero], [[new(0, .25f), new(1, .75f)]]);
        var vertex = SkeletalPose.Skin(surface, 0, bones);
        Assert.True(Vector3.Distance(new(2.25f, .75f, 0), vertex.Position) < 1e-5f);
        Assert.True(Vector3.Distance(Vector3.Normalize(new(1, 3, 0)), vertex.Normal) < 1e-5f);
    }

    [Fact]
    public void PlayerUsesFixedFitAndPreservesSurfaceOrderAcrossFrames()
    {
        var mesh = GlmReader.Read(ModelFixtures.Glm("rig", ModelFixtures.Mesh("body", Vector3.Zero),
            ModelFixtures.Tag("*hand", Vector3.Zero), ModelFixtures.Mesh("head", Vector3.UnitZ)), TestContext.Current.CancellationToken);
        var gla = GlaReader.Read(ModelFixtures.Gla((Quaternion.Identity, Vector3.UnitX),
            (Quaternion.Identity, 3 * Vector3.UnitX)), TestContext.Current.CancellationToken);
        var scene = ModelPreviewScene.Create(mesh, cancellation: TestContext.Current.CancellationToken, gla: gla);
        Assert.True(scene.CanPlay);
        Assert.Equal(6, scene.Vertices.Length);
        var player = new GlmAnimation.Player(scene.Glm!);
        var vertices = new PreviewVertex[6];
        player.WriteVertices(default, vertices);
        Assert.Equal(scene.Vertices.ToArray(), vertices);
        player.WriteVertices(new(0, 1, .5f), vertices);
        for (int i = 0; i < vertices.Length; i++)
        {
            var original = scene.Vertices.Span[i];
            var expected = original.Position - Vector3.UnitZ * scene.Glm!.Scale;
            Assert.True(Vector3.Distance(expected, vertices[i].Position) < 1e-5f);
            Assert.Equal(original.UV, vertices[i].UV);
        }
    }

    [Fact]
    public void FrameUsesParentRotationAfterLocalTranslation()
    {
        var data = Fixture();
        Assert.Equal(Matrix4x4.Identity, GlaReader.ReadFrame(data, 2, 0)[1]);
        var child = GlaReader.ReadFrame(data, 2, 1)[1];
        Assert.Equal(new Vector3(-3, 0, 0), Vector3.Transform(Vector3.UnitX, child));
        var matrices = new Matrix4x4[2];
        new SkeletalPose(GlaReader.Read(data, TestContext.Current.CancellationToken)).Evaluate(new(0, 1, .5f), matrices);
        Assert.True(Vector3.Distance(new(0, 2, 0), Vector3.Transform(Vector3.UnitX, matrices[1])) < 1e-5f);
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
        var animation = GlaReader.Read(data, TestContext.Current.CancellationToken);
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
        Assert.Equal(new[] { 0, 2, 1 }, GlaReader.Read(data, TestContext.Current.CancellationToken).ParentFirst);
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
        Assert.Throws<InvalidDataException>(() => GlaReader.Read(data, TestContext.Current.CancellationToken));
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
        var animation = GlaReader.Read(data, TestContext.Current.CancellationToken);
        Assert.Equal(Vector3.Zero, animation.Sample(0)[1].Translation);
        Assert.Throws<InvalidDataException>(() => animation.Sample(1));
    }

    [Fact]
    public void SharedArchiveAnimationHasIndependentSamplesAndChecksEachMesh()
    {
        var profile = new GameProfile(new ProfileSettings());
        var resolver = new AssetResolver(profile);
        Assert.Throws<FileNotFoundException>(() => resolver.ResolveGla(Hero, TestContext.Current.CancellationToken));
        string path = Path.Combine(_dir, "test.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry(Hero.GlaPath).Open())
            stream.Write(Fixture());
        profile.Assets.AddFromArchiveEntry(Hero.GlaPath, path);
        var first = resolver.ResolveGla(Hero, TestContext.Current.CancellationToken);
        var second = new AssetResolver(profile).ResolveGla(Hero with { Name = "other", AnimationName = Hero.GlaPath }, TestContext.Current.CancellationToken);
        Assert.Same(first, second);
        var idle = first.Sample(0);
        Assert.Equal(2 * Vector3.UnitX, second.Sample(1)[1].Translation);
        Assert.Equal(Vector3.Zero, idle[0].Translation);
        Assert.Throws<InvalidDataException>(() => resolver.ResolveGla(Hero with { BoneCount = 1 }, TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => resolver.ResolveGla(Hero, new CancellationToken(true)));
        profile.UpdateSettings(new ProfileSettings());
        Assert.NotSame(first, resolver.ResolveGla(Hero, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void LooseReplacementRefreshesCachedAnimation()
    {
        var profile = new GameProfile(new ProfileSettings { GameDirectory = _dir });
        var resolver = new AssetResolver(profile);
        string path = WriteText(Hero.GlaPath, "");
        File.WriteAllBytes(path, Fixture());
        var first = resolver.ResolveGla(Hero, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(1));
        Assert.NotSame(first, resolver.ResolveGla(Hero, TestContext.Current.CancellationToken));
        var updated = resolver.ResolveGla(Hero, TestContext.Current.CancellationToken);
        new Services.FileService().LoadLooseFiles(profile, [path]);
        Assert.NotSame(updated, resolver.ResolveGla(Hero, TestContext.Current.CancellationToken));
    }
}
