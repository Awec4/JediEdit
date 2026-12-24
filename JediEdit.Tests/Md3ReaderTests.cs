using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class Md3ReaderTests
{
    private const int Frames = 108, Tags = Frames + 2 * 56, Surfaces = Tags + 2 * 112;
    private const int Triangles = 108, Shaders = Triangles + 12, Uvs = Shaders + 68;
    private const int Vertices = Uvs + 24, SurfaceSize = Vertices + 2 * 3 * 8;
    private const int End = Surfaces + 2 * SurfaceSize;

    internal static byte[] Fixture()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        void Name(string text, int size = 64) => writer.Write(Encoding.ASCII.GetBytes(text.PadRight(size, '\0')));
        void Ints(params int[] values) { foreach (int value in values) writer.Write(value); }
        void Floats(params float[] values) { foreach (float value in values) writer.Write(value); }
        void Vertex(short x, short y, short z, byte polar, byte azimuth)
        {
            writer.Write(x);
            writer.Write(y);
            writer.Write(z);
            writer.Write(polar);
            writer.Write(azimuth);
        }

        writer.Write("IDP3"u8);
        writer.Write(15);
        Name("Models/Test.MD3");
        Ints(7, 2, 1, 2, 0, Frames, Tags, Surfaces, End);
        for (int i = 0; i < 2; i++)
        {
            Floats(-2, -3, -4, 5, 6, 7 + i, 1, 2, i, 10 + i);
            Name($"pose{i}", 16);
        }
        Name("tag_blade");
        Floats(1, 2, 3, 1, 0, 0, 0, 1, 0, 0, 0, 1);
        Name("tag_blade");
        Floats(4, 5, 6, 0, 1, 0, -1, 0, 0, 0, 0, 1);
        for (int surface = 0; surface < 2; surface++)
        {
            writer.Write("IDP3"u8);
            Name($"Part_{surface}");
            Ints(surface, 2, 1, 3, 1, Triangles, Shaders, Uvs, Vertices, SurfaceSize);
            Ints(2, 0, 1);
            Name($"textures/Test{surface}");
            writer.Write(42);
            Floats(-0.5f, 1.25f, 1, 0, 0, 1);
            Vertex(-96, 32, 128, 0, 0);
            Vertex(64, 0, 0, 64, 0);
            Vertex(0, 64, 0, 64, 64);
            Vertex(16, -32, (short)(192 + surface * 64), 128, 0);
            Vertex(64, 0, 64, 64, 128);
            Vertex(0, 64, 64, 64, 192);
        }
        Assert.Equal(End, stream.Length);
        return stream.ToArray();
    }

    [Fact]
    public void TwoFramesRetainTopologyCoordinatesAndTagOrientation()
    {
        var bytes = Fixture();
        var original = bytes.ToArray();
        var model = Md3Reader.Read(bytes);
        Assert.Equal(original, bytes);
        Array.Clear(bytes);
        Assert.Equal("Models/Test.MD3", model.Name);
        Assert.Equal(7, model.Flags);
        Assert.Equal(2, model.Frames.Length);
        Assert.Equal(2, model.Surfaces.Length);
        var frame = model.Frames[1];
        Assert.Equal("pose1", frame.Name);
        Assert.Equal(new Vector3(-2, -3, -4), frame.BoundsMin);
        Assert.Equal(new Vector3(5, 6, 8), frame.BoundsMax);
        Assert.Equal(new Vector3(1, 2, 1), frame.LocalOrigin);
        Assert.Equal(11, frame.Radius);
        Assert.Equal(Vector3.UnitX, Assert.Single(model.Frames[0].Tags).AxisX);
        var tag = Assert.Single(frame.Tags);
        Assert.Equal("tag_blade", tag.Name);
        Assert.Equal(new Vector3(4, 5, 6), tag.Origin);
        Assert.Equal(Vector3.UnitY, tag.AxisX);
        Assert.Equal(-Vector3.UnitX, tag.AxisY);
        Assert.Equal(Vector3.UnitZ, tag.AxisZ);
        Assert.Equal(new Vector3(4, 6, 6), Vector3.Transform(Vector3.UnitX, tag.Transform));

        var surface = model.Surfaces[1];
        Assert.Equal("Part_1", surface.Name);
        Assert.Equal(1, surface.Flags);
        var shader = Assert.Single(surface.Shaders);
        Assert.Equal("textures/Test1", shader.Name);
        Assert.Equal(42, shader.Index);
        Assert.Equal(new[] { 2, 0, 1 }, surface.Indices.ToArray());
        Assert.Equal(new Vector2(-0.5f, 1.25f), surface.TextureCoordinates[0]);
        Assert.Equal(new Vector3(-1.5f, 0.5f, 2), surface.Frames[0][0].Position);
        Assert.Equal(new Vector3(0.25f, -0.5f, 4), surface.Frames[1][0].Position);
        Assert.Equal(3, model.Surfaces[0].Frames[1][0].Position.Z);
        var expected = new[] { Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ, -Vector3.UnitX, -Vector3.UnitY };
        for (int i = 0; i < expected.Length; i++)
            Assert.InRange(Vector3.Distance(expected[i], surface.Frames[i / 3][i % 3].Normal), 0, 0.00001f);
    }

    [Fact]
    public void TagOnlyModelsRetainEmptyBoundsAndAttachmentFrames()
    {
        var bytes = Fixture()[..Surfaces];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(84), 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(104), bytes.Length);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Frames), 99999);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(Frames + 12), -99999);
        var model = Md3Reader.Read(bytes);
        Assert.Empty(model.Surfaces);
        Assert.Equal(99999, model.Frames[0].BoundsMin.X);
        Assert.Equal(-99999, model.Frames[0].BoundsMax.X);
        Assert.Equal("tag_blade", Assert.Single(model.Frames[1].Tags).Name);
    }

    [Theory]
    [InlineData(999, 1999, false, false)]
    [InlineData(1000, 1999, true, false)]
    [InlineData(999, 2000, true, false)]
    [InlineData(4096, 8192, true, false)]
    [InlineData(4284, 100, true, true)]
    [InlineData(999, 8193, true, true)]
    public void LargeValidSurfacesRemainInspectable(int vertices, int triangles, bool runtime, bool format)
    {
        var bytes = Fixture();
        int uv = Triangles + triangles * 12;
        int xyz = uv + vertices * 8;
        int size = xyz + vertices * 16;
        Array.Resize(ref bytes, Surfaces + size);
        Array.Clear(bytes, Surfaces + Triangles, size - Triangles);
        void Set(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        Set(84, 1);
        Set(104, bytes.Length);
        Set(Surfaces + 76, 0);
        Set(Surfaces + 80, vertices);
        Set(Surfaces + 84, triangles);
        Set(Surfaces + 96, uv);
        Set(Surfaces + 100, xyz);
        Set(Surfaces + 104, size);
        Set(Surfaces + Triangles, vertices - 1);
        var model = Md3Reader.Read(bytes);
        Assert.Equal(vertices, Assert.Single(model.Surfaces).Frames[0].Length);
        var preview = Rendering.ModelPreviewScene.Create(model);
        Assert.Equal(triangles * 3, preview.Vertices.Length);
        Assert.Equal(runtime, preview.Warnings.Contains("Game maximum"));
        Assert.Equal(format, preview.Warnings.Contains("MD3 format"));
        if (runtime) Assert.Contains("Part_0", Assert.Single(model.CompatibilityWarnings));
        else Assert.Empty(model.CompatibilityWarnings);
    }

    [Fact]
    public void AllTruncationsAreRejected()
    {
        var bytes = Fixture();
        for (int length = 0; length < bytes.Length; length++)
            Assert.Throws<InvalidDataException>(() => Md3Reader.Read(bytes.AsSpan(0, length)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 14)]
    [InlineData(76, 0)]
    [InlineData(76, int.MaxValue)]
    [InlineData(80, -1)]
    [InlineData(80, int.MaxValue)]
    [InlineData(84, int.MaxValue)]
    [InlineData(84, 1)]
    [InlineData(92, 4)]
    [InlineData(96, Frames)]
    [InlineData(96, int.MaxValue)]
    [InlineData(100, Tags)]
    [InlineData(100, End - 1)]
    [InlineData(104, End - 1)]
    [InlineData(104, int.MaxValue)]
    [InlineData(Frames, 0x7fc00000)]
    [InlineData(Frames, 0x41200000)] // Minimum X of 10 exceeds maximum X of 5.
    [InlineData(Frames + 36, unchecked((int)0xbf800000))] // Negative radius.
    [InlineData(Tags + 76, 0x7f800000)]
    [InlineData(Surfaces, 0)]
    [InlineData(Surfaces + 72, 1)]
    [InlineData(Surfaces + 76, int.MaxValue)]
    [InlineData(Surfaces + 80, int.MaxValue)]
    [InlineData(Surfaces + 80, 4284)] // Large counts still require a complete buffer.
    [InlineData(Surfaces + 84, int.MaxValue)]
    [InlineData(Surfaces + 88, -1)]
    [InlineData(Surfaces + 92, Triangles)]
    [InlineData(Surfaces + 96, int.MaxValue)]
    [InlineData(Surfaces + 100, Vertices + 1)]
    [InlineData(Surfaces + 104, 0)]
    [InlineData(Surfaces + 104, int.MaxValue)]
    [InlineData(Surfaces + Uvs, 0x7fc00000)]
    [InlineData(Surfaces + Triangles, -1)]
    [InlineData(Surfaces + SurfaceSize + Triangles + 8, 3)]
    public void InvalidDataNeverProducesAPartialModel(int offset, int value)
    {
        var bytes = Fixture();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        Assert.Throws<InvalidDataException>(() => Md3Reader.Read(bytes));
    }

    [Fact]
    public void CancellationStopsBeforeDecode()
    {
        var bytes = Fixture();
        Assert.Throws<OperationCanceledException>(() => Md3Reader.Read(bytes, new CancellationToken(true)));
    }

    [CorpusFact]
    public void BaseArchiveModelsDecodeAndSaberHasKnownGeometry()
    {
        string path = Path.Combine(TestPaths.ExampleFiles, "base", "assets1.pk3");
        if (!File.Exists(path)) return;
        var profile = new GameProfile(new ProfileSettings());
        using var archive = ZipFile.OpenRead(path);
        foreach (var entry in archive.Entries.Where(e => e.Name.EndsWith(".md3", StringComparison.OrdinalIgnoreCase)))
        {
            profile.Assets.AddFromArchiveEntry(entry.FullName, path);
            Assert.InRange(entry.Length, 0, AssetResolver.MaxAssetBytes);
            using var stream = entry.Open();
            var bytes = new byte[checked((int)entry.Length)];
            stream.ReadExactly(bytes);
            var model = Md3Reader.Read(bytes);
            Assert.All(model.Surfaces, surface => Assert.Equal(model.Frames.Length, surface.Frames.Length));
        }

        var resolver = new AssetResolver(profile);
        var saber = Md3Reader.Read(resolver.ReadBytes("models/weapons2/saber/saber_w.md3"));
        var frame = Assert.Single(saber.Frames);
        Assert.Equal(new[] { "tag_blade1", "tag_parent" }, frame.Tags.Select(t => t.Name));
        Assert.Equal(2, saber.Surfaces.Length);
        Assert.Equal("w_saber", saber.Surfaces[0].Name);
        Assert.Equal("w_handle", saber.Surfaces[1].Name);
        Assert.Equal(426, saber.Surfaces[0].Frames[0].Length);
        Assert.Equal(370 * 3, saber.Surfaces[0].Indices.Length);
        Assert.Equal("models/weapons2/saber/saber.tga", saber.Surfaces[0].Shaders[0].Name);
        var hand = Md3Reader.Read(resolver.ReadBytes("models/weapons2/blaster_r/blaster_hand.md3"));
        Assert.Empty(hand.Surfaces);
        Assert.Equal(15, hand.Frames.Length);
        Assert.Equal(2, hand.Frames[14].Tags.Length);
        Assert.Empty(profile.Files);
    }
}
