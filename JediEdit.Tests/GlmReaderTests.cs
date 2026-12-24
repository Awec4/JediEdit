using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class GlmReaderTests
{
    private const int Root = 176, Body = Root + 152, Lod = Body + 288;
    private const int Surface = Lod + 16, Size = 188, End = Surface + 3 * Size;
    private const int Packed = Surface + 52 + 24;

    internal static byte[] Fixture(string first = "Base_OFF", string second = "Body", string third = "*bolt")
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        void Name(string value) => writer.Write(Encoding.ASCII.GetBytes(value.PadRight(64, '\0')));
        void Ints(params int[] values) { foreach (int i in values) writer.Write(i); }
        writer.Write("2LGM"u8);
        writer.Write(6);
        Name("Test.GLM");
        Name("models/test/rig");
        Ints(0, 8, 1, Lod, 3, Root, End);
        Ints(12, 164, 308);
        for (int i = 0; i < 3; i++)
        {
            string name = new[] { first, second, third }[i];
            Name(name);
            writer.Write(name.StartsWith('*') ? 1 : i == 0 ? 2 : 0);
            Name("textures/test");
            Ints(0, i == 0 ? -1 : 0, i == 0 ? 2 : 0);
            if (i == 0) Ints(1, 2);
        }
        Ints(End - Lod, 12, 12 + Size, 12 + 2 * Size);
        for (int i = 0; i < 3; i++)
        {
            Ints(0, i, -(Surface + i * Size), 3, 52, 1, 40, 4, 172, Size);
            Ints(0, 2, 1);
            for (int v = 0; v < 3; v++)
            {
                Ints(0, 0, 0x3f800000);
                writer.Write(v == 1 ? 2f : 0f);
                writer.Write(v == 2 ? 1f : 0f);
                writer.Write(0f);
                // Four local references 2, 1, 3, 0. First three weights 513, 258, 3.
                writer.Write(0xc0600c22u);
                writer.Write(0xff030201u);
            }
            Ints(0, 0, 0x3f800000, 0, 0, 0x3f800000);
            Ints(6, 0, 7, 3);
        }
        Assert.Equal(End, memory.Length);
        return memory.ToArray();
    }

    private static void Set(byte[] data, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);

    [Fact]
    public void BindPosePreservesHierarchyBoltsAndGlobalWeights()
    {
        var data = Fixture();
        var original = data.ToArray();
        var model = GlmReader.Read(data);
        Assert.Equal(original, data);
        Assert.Empty(model.Warnings);
        Assert.Equal("models/test/rig.gla", model.GlaPath);
        Assert.Equal("Base", model.Surfaces[0].SkinName);
        Assert.Equal(new[] { 1, 2 }, model.Surfaces[0].Children.ToArray());
        Assert.False(model.Surfaces[0].VisibleByDefault);
        Assert.True(model.Surfaces[2].IsBolt);
        Assert.False(model.Surfaces[2].VisibleByDefault);
        var body = Assert.Single(model.Surfaces.Where(s => s.VisibleByDefault));
        Assert.Equal("textures/test", body.Shader);
        Assert.Equal(0, body.Parent);
        Assert.Equal(new[] { 0, 2, 1 }, body.Indices.ToArray());
        Assert.Equal(Vector2.UnitY, body.TextureCoordinates[2]);
        Assert.Equal(Vector3.UnitZ, body.Vertices[1].Normal);
        Assert.Equal(2 * Vector3.UnitX, body.Vertices[1].Position);
        Assert.Equal(new[] { 7, 0, 3, 6 }, body.Weights[0].Select(w => w.BoneIndex));
        Assert.Equal(new[] { 513, 258, 3, 249 }, body.Weights[0].Select(w => (int)MathF.Round(w.Weight * 1023)));
        var scene = ModelPreviewScene.Create(model);
        Assert.Equal(3, scene.Vertices.Length);
        Assert.True(scene.Vertices.Span[2].Position.Z < scene.Vertices.Span[0].Position.Z);
        Set(data, Root + 64, 0x102);
        Assert.True(ModelPreviewScene.Create(GlmReader.Read(data)).Vertices.IsEmpty);
    }

    [Fact]
    public void OnlyKnownExportVariationsAreToleratedWithWarnings()
    {
        var data = Fixture();
        Set(data, Lod, End - Lod - 12);
        Set(data, Packed, unchecked((int)0x80d00020));
        Set(data, Packed + 4, 0);
        var model = GlmReader.Read(data);
        Assert.Equal(2, model.Warnings.Length);
        Assert.Equal(new[] { 0.25f, 0.75f, 0f }, model.Surfaces[0].Weights[0].Select(w => w.Weight));
        data[Packed + 6] = 1;
        Assert.Throws<InvalidDataException>(() => GlmReader.Read(data));
        data[Packed + 4] = 2;
        Assert.Throws<InvalidDataException>(() => GlmReader.Read(data));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 5)]
    [InlineData(140, 0)]
    [InlineData(144, int.MaxValue)]
    [InlineData(148, -1)]
    [InlineData(152, int.MaxValue)]
    [InlineData(156, int.MaxValue)]
    [InlineData(160, int.MinValue)]
    [InlineData(164, -4)]
    [InlineData(Root + 136, 1)] // root and body form a cycle
    [InlineData(Root + 144, 2)] // duplicate child
    [InlineData(Root + 148, 3)]
    [InlineData(Body + 136, 2)]
    [InlineData(Lod, int.MaxValue)]
    [InlineData(Lod + 4, 0)]
    [InlineData(Surface + 8, 0)]
    [InlineData(Surface + 12, int.MaxValue)]
    [InlineData(Surface + 16, 40)]
    [InlineData(Surface + 24, int.MinValue)]
    [InlineData(Surface + 28, 33)]
    [InlineData(Surface + 32, int.MaxValue)]
    [InlineData(Surface + 36, -1)]
    [InlineData(Surface + 40, 3)]
    [InlineData(Surface + 52, 0x7fc00000)]
    [InlineData(Surface + 148, 0x7f800000)]
    [InlineData(Surface + 172, 8)]
    [InlineData(Packed, 4)]
    public void RejectsCorruptModel(int offset, int value)
    {
        var data = Fixture();
        Set(data, offset, value);
        Assert.Throws<InvalidDataException>(() => GlmReader.Read(data));
    }

    [Fact]
    public void RejectsTruncationAndObservesCancellation()
    {
        var data = Fixture();
        for (int i = 0; i < data.Length; i++)
            Assert.Throws<InvalidDataException>(() => GlmReader.Read(data.AsSpan(0, i)));
        Assert.Throws<OperationCanceledException>(() => GlmReader.Read(data, new CancellationToken(true)));
    }

    [Fact]
    public async Task LooseGlmOpensInModelTabWithoutTextOrGla()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string file = Path.Combine(folder.FullName, "Test.GLM");
            File.WriteAllBytes(file, Fixture());
            var main = new MainViewModel(TestPaths.RepoRoot, profiles: [], profileSaver: _ => true);
            var profile = new GameProfile(new ProfileSettings());
            main.SetActiveProfile(profile);
            await main.OpenPathsAsync([], [file]);
            await main.ModelPreview.Loading;
            Assert.Equal("Test.GLM", Assert.Single(main.ModelPreview.Paths));
            Assert.Contains("Bind pose", main.ModelPreview.Status);
            Assert.Equal(3, main.ModelPreview.Preview!.Vertices.Length);
            Assert.Empty(profile.Files);
            Assert.Equal(Fixture(), File.ReadAllBytes(file));
        }
        finally { folder.Delete(true); }
    }

    [CorpusFact]
    public void StockSaberMatchesMd3ScaleAndOrientation()
    {
        string archive = Path.Combine(TestPaths.ExampleFiles, "base", "assets1.pk3");
        if (!File.Exists(archive)) return;
        var profile = new GameProfile(new ProfileSettings());
        const string stem = "models/weapons2/saber/saber_w";
        profile.Assets.AddFromArchiveEntry(stem + ".glm", archive);
        profile.Assets.AddFromArchiveEntry(stem + ".md3", archive);
        var resolver = new AssetResolver(profile);
        var glm = GlmReader.Read(resolver.ReadBytes(stem + ".glm"));
        var md3 = Md3Reader.Read(resolver.ReadBytes(stem + ".md3"));
        Assert.Equal(2, glm.LodCount);
        Assert.Equal("*default.gla", glm.GlaPath);
        Assert.Equal(new[] { "*blade1", "*parent" }, glm.Surfaces.Where(s => s.IsBolt).Select(s => s.Name));
        var a = ModelPreviewScene.Create(glm).Vertices.Span;
        var b = ModelPreviewScene.Create(md3).Vertices.Span;
        Assert.Equal(534 * 3, a.Length);
        Assert.Equal(b.Length, a.Length);
        for (int s = 0; s < 2; s++)
        {
            var vertices = glm.Surfaces[s].Vertices;
            Assert.Equal(md3.Surfaces[s].Frames[0].Length, vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i].Position;
                var delta = new Vector3(-p.Y, p.X, p.Z) - md3.Surfaces[s].Frames[0][i].Position;
                Assert.InRange(delta.Length(), 0, 0.028f);
            }
        }
    }
}
