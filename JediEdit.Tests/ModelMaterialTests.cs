using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class ModelMaterialTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());


    private void Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        var path = Path.Combine(_root.FullName, name + ".pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (entry, data) in entries)
            {
                using var stream = zip.CreateEntry(entry).Open();
                stream.Write(data);
            }
        }
        new FileService().LoadPk3(_profile, path);
    }

    private async Task<ModelPreviewViewModel> Open(string path)
    {
        var vm = new ModelPreviewViewModel();
        vm.SetContext(_profile, null);
        vm.Path = path;
        vm.Active = true;
        await vm.Loading;
        Assert.True(vm.Preview != null, vm.Status);
        return vm;
    }

    [Fact]
    public async Task CharacterSkinPartsApplyTogetherToTheSelectedModel()
    {
        Pack("parts", ("models/players/test/mesh.md3", Md3ReaderTests.Fixture()),
            ("models/players/test/model_head.skin", "part_0,*off\n"u8.ToArray()),
            ("models/players/test/body.skin", "part_1,paint/blue\n"u8.ToArray()));
        var file = new GameFile("ClassInfo\n{\n model models/players/test/mesh.md3\n skin \"head | body\"\n}\n"u8.ToArray(),
            "test.mbch", null, null, 0);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(_profile, new GameEntry(file));
        vm.Active = true;
        await vm.Loading;
        Assert.True(vm.Preview != null, vm.Status);
        Assert.Equal("paint/blue", Assert.Single(vm.Preview.Surfaces).Shader);
    }

    [Fact]
    public async Task WinningSkinHidesSurfaceAndCompilesWinningShaderWithAlphaGlowAndAnimation()
    {
        const string skin = "models/test_default.skin";
        var shaderBytes = Encoding.UTF8.GetBytes("""
            custom/paint
            {
                cull none
                {
                    map images/base
                    rgbGen lightingDiffuse
                    alphaFunc GE128
                }
                {
                    animMap 2 images/light images/base
                    blendFunc add
                    tcMod scroll 0.5 0
                    glow
                }
            }
            """);
        Pack("z", (skin, "// test\r\nPaRt_0 , custom/paint.tga // map\r\nPART_1,*OFF\r\ntag_weapon,\r\n"u8.ToArray()),
            ("shaders/test.shader", shaderBytes),
            ("images/light.png", GameImageDecoder.EncodePng(1, 1, [7, 8, 9, 255])));
        Pack("a", ("models/test.md3", Md3ReaderTests.Fixture()),
            (skin, "part_0,*off\n"u8.ToArray()),
            ("shaders/test.shader", "custom/paint\n{\n{\nmap missing\n}\n}\n"u8.ToArray()),
            ("images/base.png", GameImageDecoder.EncodePng(1, 1, [20, 30, 40, 128])));
        var vm = await Open("models/test.md3");
        var scene = vm.Preview!;
        Assert.Empty(scene.Warnings);
        Assert.Contains(skin, scene.Summary);
        Assert.Equal("Part_0", Assert.Single(scene.Surfaces).Name);
        Assert.Equal(3, scene.Vertices.Length);
        var batch = Assert.Single(scene.Batches.ToArray());
        Assert.Equal(VisibleFaces.Both, batch.Material.Faces);
        Assert.True(scene.HasAnimation);
        Assert.True(batch.Material.HasGlow);
        var passes = batch.Material.Passes.ToArray();
        Assert.Equal(2, passes.Length);
        Assert.Equal(AlphaTest.AtLeast128, passes[0].Definition.AlphaTest);
        Assert.Equal(ColourSource.Vertex, passes[0].Definition.Rgb);
        Assert.Equal(128, passes[0].Image.Rgba.Span[3]);
        Assert.Equal(BlendMode.Add, passes[1].Definition.Blend);
        Assert.Equal(7, passes[1].Sample(TimeSpan.Zero).Image.Rgba.Span[0]);
        Assert.Same(passes[0].Image, passes[1].Sample(TimeSpan.FromSeconds(.5)).Image);
        vm.Skin = SkinResolver.Embedded;
        await vm.Loading;
        Assert.Equal(6, vm.Preview!.Vertices.Length);
        Assert.Contains("textures/Test0", vm.Preview.Warnings);
        Assert.Contains("textures/Test1", vm.Preview.Warnings);
        Assert.Contains("Part_1", vm.Preview.Warnings);
        Assert.All(_profile.Files, file => Assert.False(file.HasPendingEdits));
        Assert.Equal(shaderBytes, _profile.Shaders.Resolve("custom/paint")!.File.ToBytes());
    }

    [Fact]
    public async Task SingleFrameGlaUsesSkinFilteredSurfacesWithoutPlayback()
    {
        Pack("character", ("model.glm", ModelFixtures.Glm("rig", ModelFixtures.Mesh("arm", default),
                ModelFixtures.Mesh("body", default))),
            ("rig.gla", ModelFixtures.Gla((ModelFixtures.Turn(90), default))),
            ("red.skin", "arm,*off\nbody,images/body\n"u8.ToArray()));
        var vm = await Open("model.glm");
        vm.Skin = "red.skin";
        await vm.Loading;
        var scene = vm.Preview!;
        Assert.False(scene.CanPlay);
        Assert.Equal(1, scene.FrameCount);
        Assert.Equal("body", Assert.Single(scene.Glm!.Surfaces).Name);
        Assert.Equal(3, scene.Vertices.Length);
        Assert.True(scene.Vertices.Span[1].Position.X < scene.Vertices.Span[0].Position.X);
    }

    [Fact]
    public async Task AlternateGlmSkinKeepsDisabledSurfacesAndBoltsHidden()
    {
        Pack("base", ("model.glm", GlmReaderTests.Fixture("Base_OFF", "Body", "*bolt")),
            ("images/body.png", GameImageDecoder.EncodePng(1, 1, [201, 10, 30, 255])),
            ("red.skin", "body_off,images/body.tga\nbase,missing\n*bolt,missing\n"u8.ToArray()),
            ("hidden.skin", "Body,*off\n"u8.ToArray()));
        var vm = await Open("model.glm");
        Assert.Contains("red.skin", vm.Skins);
        vm.Skin = "red.skin";
        await vm.Loading;
        Assert.Equal("Using bind pose. GLA not found: models/test/rig.gla", vm.Preview!.Warnings);
        Assert.Equal("Body", Assert.Single(vm.Preview.Surfaces).Name);
        var batch = Assert.Single(vm.Preview.Batches.ToArray());
        Assert.Equal(201, batch.Material.Passes.Span[0].Image.Rgba.Span[0]);
        vm.Skin = "hidden.skin";
        await vm.Loading;
        Assert.Empty(vm.Preview!.Surfaces);
        Assert.True(vm.Preview.Vertices.IsEmpty);
        Assert.True(vm.Preview.Batches.IsEmpty);
        vm.Skin = "missing.skin";
        await vm.Loading;
        Assert.Contains("missing.skin", vm.Preview!.Warnings);
        Assert.Equal(3, vm.Preview.Vertices.Length);
    }

    [Fact]
    public async Task ReopeningUsesCurrentShaderWithoutMutatingItAndDrawsOpaqueFirst()
    {
        Pack("models", ("hilt.md3", Md3ReaderTests.Fixture()),
            ("shaders/test.shader", "textures/Test0\n{\n{\nmap $whiteimage\n}\n}\n"u8.ToArray()),
            ("textures/Test1.png", GameImageDecoder.EncodePng(1, 1, [42, 1, 2, 255])));
        var vm = await Open("hilt.md3");
        Assert.Equal(0, vm.Preview!.Batches.Span[0].First);
        vm.Active = false;
        var shader = Assert.Single(_profile.Files);
        const string edited = "textures/Test0\r\n{\r\n {\r\n  map $whiteimage\r\n  blendFunc blend\r\n }\r\n}\r\n";
        shader.ReplaceDocument(shader.ParseText(edited));
        vm.Active = true;
        await vm.Loading;
        var batches = vm.Preview!.Batches.ToArray();
        Assert.Equal(3, batches[0].First);
        Assert.Equal(0, batches[1].First);
        Assert.Equal(BlendMode.Alpha, batches[1].Material.Passes.Span[0].Definition.Blend);
        Assert.True(shader.HasPendingEdits);
        Assert.Equal(edited, shader.CurrentText);
    }

    [Fact]
    public async Task LooseSkinSelectionResetsForNewModelAndLeavesSkinBytesUntouched()
    {
        string first = Path.Combine(_root.FullName, "first.md3");
        string next = Path.Combine(_root.FullName, "next.md3");
        string skin = Path.Combine(_root.FullName, "Alternate.SKIN");
        var original = Encoding.Unicode.GetPreamble().Concat(
            Encoding.Unicode.GetBytes("  part_0, *off\r\npart_1, $whiteimage\r\n")).ToArray();
        File.WriteAllBytes(skin, original);
        File.WriteAllBytes(first, Md3ReaderTests.Fixture());
        File.WriteAllBytes(next, Md3ReaderTests.Fixture());
        var main = TestApp.CreateViewModel(profiles: [], profileSaver: _ => true);
        main.SetActiveProfile(_profile);
        await main.OpenPathsAsync([], [first, next, skin]);
        var vm = main.ModelPreview;
        await vm.Loading;
        Assert.Contains(skin, _profile.Settings.LoosePaths);
        Assert.Contains("Alternate.SKIN", vm.Skins);
        vm.Skin = "Alternate.SKIN";
        await vm.Loading;
        Assert.Equal("Part_1", Assert.Single(vm.Preview!.Surfaces).Name);
        vm.Path = "first.md3";
        await vm.Loading;
        Assert.Equal(SkinResolver.Automatic, vm.Skin);
        Assert.Equal(2, vm.Preview!.Surfaces.Length);
        Assert.Equal(original, File.ReadAllBytes(skin));
        Assert.Empty(_profile.Files);
    }

    [Fact]
    public async Task MissingStageNamesPathAndSharedMaterialKeepsSeparateDrawRanges()
    {
        Pack("models", ("hilt.md3", Md3ReaderTests.Fixture()),
            ("hilt.skin", "part,fx/test\n"u8.ToArray()),
            ("shaders/test.shader", "fx/test\n{\n{\nmap missing/path\n}\n}\n"u8.ToArray()));
        var vm = await Open("hilt.md3");
        var scene = vm.Preview!;
        Assert.Contains("missing/path", scene.Warnings);
        var batches = scene.Batches.ToArray();
        Assert.Equal(2, batches.Length);
        Assert.Same(batches[0].Material, batches[1].Material);
        Assert.Equal((0, 3), (batches[0].First, batches[0].Count));
        Assert.Equal((3, 3), (batches[1].First, batches[1].Count));
        Assert.Equal(2, batches[0].Material.Passes.Span[0].Image.Width);
        var session = new PreviewSession(scene.Vertices);
        session.SetModel(scene.Vertices, batches: scene.Batches);
        session.SelectTarget(GameRenderer.Vulkan);
        Assert.Equal(2, session.Material.Batches.Length);
        Assert.Equal(PreviewSupport.Approximate, session.Material.GameShading);
        session.SetModel(scene.Vertices);
        Assert.True(session.Material.Batches.IsEmpty);
    }
}
