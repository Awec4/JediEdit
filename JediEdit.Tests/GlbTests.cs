using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.Views;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class GlbTests : TempFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private (ModelPreviewScene Scene, GlbExport File) Export(bool helmet = false)
    {
        var mesh = GlmReader.Read(Glm("rig", Mesh("coat", new(-1,2,3)), Mesh("helmet", default), Tag("*hand", default)), Token);
        var coat = mesh.Surfaces[0];
        coat = coat with
        {
            Indices = [0,1,2,3,2,1], Vertices = coat.Vertices.Add(coat.Vertices[0]),
            TextureCoordinates = [default, Vector2.UnitX, Vector2.UnitY, new(.5f, .5f)],
            Weights = [[new(0,.25f), new(1,.75f)], [new(1,1)], [new(0,1)], [new(0,1)]]
        };
        mesh = mesh with { BoneCount = 2, Surfaces = mesh.Surfaces.SetItem(0, coat) };
        var rig = GlaReader.Read(GlaReaderTests.Fixture(), Token);
        System.IO.File.WriteAllText(Path.Combine(_dir, "model.skin"), helmet ? "coat,mail\nhelmet,steel\n" : "coat,mail\nhelmet,*off\n");
        var skin = SkinResolver.Load(new(new GameProfile(new() { GameDirectory = _dir })), "model.glm", "model.skin", Token);
        var texture = new TextureImage(1, 1, new byte[] { 15, 90, 75, 255 });
        var pass = new PreparedPass(new(1, "mail", TextureAddress.Repeat, TextureUsage.SrgbColor), texture, null);
        var batches = new List<MaterialBatch> { new(0, 6, new(VisibleFaces.Front, new[] { pass, pass })) };
        if (helmet)
        {
            var steel = new PreparedPass(new(1, "steel", TextureAddress.Repeat, TextureUsage.SrgbColor),
                new TextureImage(1, 1, new byte[] { 85, 95, 99, 255 }), null);
            batches.Add(new(6, 3, new(VisibleFaces.Front, new[] { steel })));
        }
        var scene = ModelPreviewScene.Create(mesh, Token, skin, rig) with
        {
            Batches = batches.ToArray()
        };
        return (scene, GlbExport.Create(scene, Token));
    }

    private static byte[] Change(byte[] bytes, Action<JsonNode, byte[]> edit)
    {
        int length = BitConverter.ToInt32(bytes, 12);
        var root = JsonNode.Parse(bytes.AsSpan(20, length))!;
        var bin = bytes[(28 + length)..];
        edit(root, bin);
        var json = JsonSerializer.SerializeToUtf8Bytes(root);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        int aligned = (json.Length + 3) & ~3;
        writer.Write(0x46546C67); writer.Write(2); writer.Write(28 + aligned + bin.Length);
        writer.Write(aligned); writer.Write(0x4E4F534A); writer.Write(json);
        while (output.Length % 4 != 0) writer.Write((byte)32);
        writer.Write(bin.Length); writer.Write(0x004E4942); writer.Write(bin);
        return output.ToArray();
    }

    [Theory]
    [InlineData(72, "bind")]
    [InlineData(120, "inverse bind")]
    public void ExportRejectsSingularJointTransforms(int offset, string field)
    {
        var bytes = GlaReaderTests.Fixture();
        int child = 100 + BitConverter.ToInt32(bytes, 104);
        bytes.AsSpan(child + offset, 48).Clear();
        var rig = GlaReader.Read(bytes, Token);
        var mesh = GlmReader.Read(Glm("rig", Mesh("body", default)), Token) with { BoneCount = 2 };
        var scene = ModelPreviewScene.Create(mesh, Token, gla: rig);
        var error = Assert.Throws<InvalidDataException>(() => GlbExport.Create(scene, Token));
        Assert.Contains("joint 1", error.Message);
        Assert.Contains(rig.Bones[1].Name, error.Message);
        Assert.Contains(field, error.Message);
    }

    [Fact]
    public async Task ReopensExportWithIndependentOffsetsSeamWindingMirroredPositionAndPosedJoint()
    {
        var (scene, file) = Export();
        Assert.Equal("icon_default.png", PlayerImages.PortraitName(scene));
        var bare = ModelPreviewScene.Create(scene.GlmMesh!, Token, gla: scene.Skeleton);
        Assert.Throws<InvalidDataException>(() => PlayerImages.PortraitName(bare));
        Assert.Throws<InvalidDataException>(() => PlayerImages.PortraitName(scene with { Batches = default }));
        Assert.Contains(file.Notes, n => n.Contains("helmet"));
        Assert.Contains(file.Notes, n => n.Contains("*hand"));
        Assert.Contains(file.Notes, n => n.Contains("stage"));
        var loaded = GlbInspection.Read(file.Bytes, Token);
        Assert.Equal("mail", Assert.Single(loaded.Parts).Material.Name);
        Assert.Equal(new byte[] {15,90,75,255}, loaded.Parts[0].Material.Image!.Rgba.ToArray());
        Assert.Equal(1, loaded.Seams);
        Assert.Equal(new[] {0,2,1,3,1,2}, loaded.Indices);
        Assert.Equal(0, loaded.Joints[1].Parent);
        Assert.Equal(-2 * .0254f, loaded.Joints[1].InverseBind.M41, .00001f);
        var first = loaded.Vertices[0];
        Assert.Equal(new Vector4(.25f,.75f,0,0), first.Weights);
        EffectFixtures.Near(new Vector3(-1,3,-2) * .0254f, first.Pose(loaded.Joints), .00001f);
        EffectFixtures.Near(Vector3.UnitY, first.Normal);
        var posed = Change(file.Bytes, (root, _) =>
        {
            var nodes = root["nodes"]!;
            nodes[0]!["matrix"]![0] = -1;
            nodes[0]!["matrix"]![10] = -1;
            nodes[1]!["matrix"]![12] = 4 * .0254f;
            root["materials"]![0]!["pbrMetallicRoughness"]!["baseColorFactor"] = new JsonArray(1,.5,0,1);
        });
        var imported = GlbInspection.Read(posed, Token);
        var expected = SkeletalPose.Skin(scene.GlmMesh!.Surfaces[0], 0, scene.Skeleton!.SkinMatrices(1)).Position;
        EffectFixtures.Near(expected * .0254f, GlbInspection.ZUp(imported.Vertices[0].Pose(imported.Joints)), .00001f);
        Assert.Equal(.5f, imported.Parts[0].Material.Factor.Y);
        Assert.Equal(6, PlayerImages.Inspect(imported).Vertices.Length);
        string target = Path.Combine(_dir, "out.glb");
        System.IO.File.WriteAllBytes(target, [1,2]);
        await ModelTools.PublishAsync(target, ".glb", file.Bytes, () => Task.FromResult(false));
        Assert.Equal(new byte[] {1,2}, System.IO.File.ReadAllBytes(target));
        await ModelTools.PublishAsync(target, ".glb", file.Bytes, () => Task.FromResult(true));
        Assert.Equal(file.Bytes, System.IO.File.ReadAllBytes(target));
    }

    [Fact]
    public void MultipleSurfacesKeepLocalIndicesAndDistinctImages()
    {
        var file = Export(helmet: true).File;
        Assert.Contains(file.Notes, n => n.Contains("Bind pose only"));
        var loaded = GlbInspection.Read(file.Bytes, Token);
        Assert.Equal(new[] { "mail", "steel" }, loaded.Parts.Select(p => p.Material.Name));
        Assert.Equal(new[] { 4, 6, 5 }, loaded.Indices[6..]);
        var scene = PlayerImages.Inspect(loaded);
        Assert.Equal(2, scene.Batches.Length);
        Assert.Equal(15, scene.Atlas(0, default)!.Image.Rgba.Span[0]);
        Assert.Equal(85, scene.Atlas(6, default)!.Image.Rgba.Span[0]);
        var invalid = Change(file.Bytes, (j, _) => j["meshes"]![0]!["primitives"]![1]!["material"] = 2);
        Assert.Throws<InvalidDataException>(() => GlbInspection.Read(invalid, Token));
    }

    [Fact]
    public void OptionalTextureSourcesAnimationTargetsAndUnknownChunksDoNotBlockInspection()
    {
        var bytes = Change(Export().File.Bytes, (root, _) =>
        {
            root["textures"]![0]!.AsObject().Remove("source");
            root["animations"] = JsonNode.Parse("""
                [{"samplers":[{"input":0,"output":1}],"channels":[{"sampler":0,"target":{"path":"weights"}}]}]
                """);
        });
        byte[] extra = [.. bytes, 4,0,0,0, 65,66,67,68, 1,2,3,4];
        BinaryPrimitives.WriteInt32LittleEndian(extra.AsSpan(8), extra.Length);
        var inspected = GlbInspection.Read(extra, Token);
        Assert.Null(Assert.Single(inspected.Parts).Material.Image);
        Assert.Contains("unknown GLB chunks", inspected.Omitted);
        Assert.Contains("textures without a source", inspected.Omitted);
        Assert.Contains("animation channels", inspected.Omitted);
        extra[bytes.Length] = 8;
        Assert.Throws<InvalidDataException>(() => GlbInspection.Read(extra, Token));
        var invalid = Change(bytes, (root, _) => root["animations"]![0]!["channels"]![0]!["target"]!["node"] = 999);
        Assert.Throws<InvalidDataException>(() => GlbInspection.Read(invalid, Token));
    }

    [Fact]
    public void RejectsMalformedReferencesNumbersAndLimitsBeforeInspection()
    {
        var bytes = Export().File.Bytes;
        void Reject(Action<JsonNode, byte[]> edit) =>
            Assert.Throws<InvalidDataException>(() => GlbInspection.Read(Change(bytes, edit), Token));
        Reject((j, _) => j["nodes"]![1]!["children"] = new JsonArray(0));
        Reject((j, _) => j["extensionsRequired"] = new JsonArray("KHR_draco_mesh_compression"));
        Reject((j, _) => j["buffers"]![0]!["uri"] = "outside.bin");
        Reject((j, _) => j["images"]![0]!["uri"] = "outside.png");
        Reject((j, _) => j["accessors"]![0]!["sparse"] = new JsonObject());
        Reject((j, _) => j["accessors"]![1]!["count"] = 100001);
        Reject((j, _) => j["accessors"]![2]!["byteOffset"] = int.MaxValue);
        Reject((j, _) => j["bufferViews"]![1]!["byteStride"] = 4);
        Reject((j, _) => j["scenes"]![0]!["nodes"]![0] = 4);
        Reject((j, _) => j["skins"]![0]!["skeleton"] = -1);
        Reject((j, _) => j["textures"]![0]!["sampler"] = 1);
        Reject((j, _) => j["materials"]![0]!["normalTexture"] = new JsonObject { ["index"] = 2 });
        Reject((j, _) => j["meshes"]![0]!["primitives"]![0]!["targets"] = new JsonArray(new JsonObject { ["POSITION"] = 88 }));
        Reject((j, _) => j["bufferViews"]![1]!["byteLength"] = int.MaxValue);
        Reject((j, _) => j["nodes"]![0]!["matrix"]![0] = 1e100);
        Reject((j, _) => j["skins"]![0]!["joints"] = new JsonArray(Enumerable.Range(0, 257).Select(i => (JsonNode)i).ToArray()));
        static int At(JsonNode j, int view) => j["bufferViews"]![view]!["byteOffset"]!.GetValue<int>();
        Reject((j, bin) => bin.AsSpan(At(j, 5), 16).Clear());
        Reject((j, bin) => bin[At(j, 4)] = 77);
        Reject((j, bin) => bin[At(j, 6)] = 44);
        Reject((j, bin) => BinaryPrimitives.WriteSingleLittleEndian(bin.AsSpan(At(j, 1)), float.NaN));
        Reject((j, bin) => BinaryPrimitives.WriteInt32BigEndian(bin.AsSpan(At(j, 7) + 16), 4097));
        Assert.Throws<InvalidDataException>(() => GlbInspection.Read(bytes[..^1], Token));
    }
}
