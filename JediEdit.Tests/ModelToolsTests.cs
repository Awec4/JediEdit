using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class ModelToolsTests : TempFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private GameProfile Profile => new(new ProfileSettings { GameDirectory = _dir });
    private void Save(string name, byte[] data) => File.WriteAllBytes(Path.Combine(_dir, name), data);
    private async Task<ModelPreviewViewModel> Open(byte[] data)
    {
        Save("actor.glm", data);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(Profile, null, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        Assert.NotNull(vm.Preview);
        return vm;
    }

    [Fact]
    public async Task VisibilityFollowsSurfaceIdentityAcrossLevelsAndResetsToPartSkins()
    {
        Save("head.skin", "// comment\nbody,*off\ndetail,blue // detail\n"u8.ToArray());
        Save("torso.skin", "detail,red\nunknown,absent\n"u8.ToArray());
        var vm = await Open(TwoLevels());
        vm.HeadSkin = "head.skin";
        vm.TorsoSkin = "torso.skin";
        vm.LowerSkin = "missing.skin";
        vm.ApplyParts();
        await vm.Loading;
        Assert.Contains("missing.skin", vm.Preview!.Warnings);
        Assert.Equal("blue", Assert.Single(vm.Preview.Surfaces).Shader);
        await vm.ValidateSkinAsync();
        Assert.Contains("unknown surface unknown", vm.SkinReport);
        Assert.Contains("missing material blue", vm.SkinReport);
        vm.PickSurface(0);
        vm.ToggleSurface();
        await vm.Loading;
        Assert.Equal(2, vm.Preview.Surfaces.Length);
        Assert.Contains("skin *off", vm.SurfaceDetails);
        vm.PickSurface(1);
        vm.IsolateBranch();
        await vm.Loading;
        Assert.Equal([0, 1, 2], Assert.Single(vm.Preview.Surfaces).Indices);
        Assert.Contains("missing", vm.SurfaceDetails);
        vm.Level = 1;
        await vm.Loading;
        Assert.Empty(vm.Preview.Surfaces);
        Assert.Contains("absent", vm.SurfaceDetails);
        vm.Level = 0;
        await vm.Loading;
        Assert.Equal(1, Assert.Single(vm.Preview.Surfaces).Index);
        vm.ResetVisibility();
        await vm.Loading;
        Assert.Equal("blue", Assert.Single(vm.Preview.Surfaces).Shader);
        vm.ResetAppearance();
        await vm.Loading;
        Assert.Equal(2, vm.Preview.Surfaces.Length);
        Assert.Empty(vm.Mappings);
    }

    [Fact]
    public async Task ExplicitOffMappingEnablesTheSurfaceInPreviewAndReport()
    {
        var data = Glm("rig", Mesh("body", default), Mesh("hair_off", default));
        data[BitConverter.ToInt32(data, 156) + 144 + 4 + 64] = (byte)GlmSurfaceFlags.Off;
        Save("rig.gla", Gla((Turn(0), default)));
        Save("actor.skin", "hair_off,red\n"u8.ToArray());
        var vm = await Open(data);
        Assert.Equal("red", vm.Preview!.Surfaces.Single(s => s.Index == 1).Shader);
        var report = PlayerReport.Read(Profile, AssetMember.Loose(Path.Combine(_dir, "actor.glm"), 0), false, Token);
        Assert.Equal([1, 2], report.Skins.Select(s => s.Visible));
        Assert.Equal([1, 0], report.Skins.Select(s => s.Hidden));
        data[BitConverter.ToInt32(data, 156) + 65] = 1;
        var suppressed = await Open(data);
        Assert.Equal("body", Assert.Single(suppressed.Preview!.Surfaces).Name);
    }

    [Fact]
    public async Task DefaultOffAndBranchActionsLeaveSiblingsAlone()
    {
        var data = Glm("rig", Mesh("torso", default), Mesh("hair_off", default), Mesh("legs", default));
        int hierarchy = BitConverter.ToInt32(data, 156);
        data[hierarchy + 144 + 8 + 64] = (byte)GlmSurfaceFlags.Off;
        var vm = await Open(data);
        Assert.Equal(2, vm.Preview!.Surfaces.Length);
        vm.ShowDefaultOff();
        await vm.Loading;
        Assert.Equal(3, vm.Preview.Surfaces.Length);
        vm.PickSurface(2);
        vm.SuppressBranch();
        await vm.Loading;
        vm.ResetDefaultOff();
        await vm.Loading;
        Assert.Equal("torso", Assert.Single(vm.Preview.Surfaces).Name);
        vm.ResetVisibility();
        await vm.Loading;
        vm.PickSurface(0);
        vm.SuppressBranch();
        await vm.Loading;
        Assert.Empty(vm.Preview.Surfaces);
    }

    [Fact]
    public async Task OverrideReadsSiblingClipsAndRejectsMissingRenamedAndCorruptSkeletons()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "alt"));
        var gla = Gla((Turn(0), default), (Turn(30), Vector3.UnitX));
        Save("rig.gla", gla);
        Save("alt/test.gla", gla);
        Save("alt/animation.cfg", "TORSO 0 2 0 30\nBAD 1 9 0 20\n"u8.ToArray());
        gla[104] = (byte)'x';
        Save("renamed.gla", gla);
        Save("bad.gla", gla[..120]);
        var vm = await Open(Glm("rig", Mesh("shirt", default)));
        vm.GlaPath = "alt/test.gla";
        vm.ApplyAnimation();
        await vm.Loading;
        var valid = vm.Preview!;
        Assert.Equal("TORSO", Assert.Single(valid.Clips).Name);
        foreach (string path in new[] { "bad.gla", "renamed.gla", "missing.gla" })
        {
            vm.GlaPath = path;
            vm.ApplyAnimation();
            await vm.Loading;
            Assert.Same(valid, vm.Preview);
            Assert.Contains("Cannot preview", vm.Status);
        }
        vm.RestoreAnimation();
        await vm.Loading;
        Assert.Empty(vm.Preview!.Clips);
        Assert.Equal("rig.gla", vm.Preview.GlmMesh!.GlaPath);
    }

    [Fact]
    public async Task RecentModelsKeepFolderContextAndSurfaceShowsTheWinningImage()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "first"));
        Directory.CreateDirectory(Path.Combine(_dir, "second"));
        Directory.CreateDirectory(Path.Combine(_dir, "textures"));
        Save("textures/test.png", OpenGlBackend.Encode(1, 1, [255, 128, 0, 255], null));
        Save("first/model.glm", Glm("missing", Mesh("first", default)));
        Save("second/model.glm", Glm("missing", Mesh("second", default)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(Profile, null, active: true);
        foreach (var folder in new[] { "first", "second" })
        {
            vm.Path = folder + "/model.glm";
            await vm.Loading;
        }
        Assert.Equal(["second/model.glm", "first/model.glm"], vm.Recent);
        vm.RecentModel = vm.Recent[1];
        await vm.Loading;
        vm.PickSurface(0);
        Assert.Contains("first", vm.SurfaceDetails);
        Assert.Contains("textures/test.png", vm.SurfaceDetails);
        var details = vm.SurfaceDetails;
        File.Delete(Path.Combine(_dir, "textures/test.png"));
        Assert.Equal(details, vm.SurfaceDetails);
        vm.Target = GameRenderer.Rend2;
        await vm.Loading;
        Assert.Contains("missing", vm.SurfaceDetails);
        vm.SetContext(Profile, null);
        Assert.Empty(vm.Recent);
    }

    [Fact]
    public void SplitUsesLocalJointsThenThePrimaryParentAndClearsCleanly()
    {
        var gla = GlaReader.Read(GlaReaderTests.Fixture(), Token);
        var hand = GlmReader.Read(Glm("rig", Tag("*r_hand", Vector3.UnitX)), Token).Surfaces[0];
        hand = hand with { Weights = [.. hand.Weights.Select(w => w.SetItem(0, new GlmWeight(1, 1)))] };
        var pose = new SkeletalPose(gla);
        var bones = new Matrix4x4[2];
        pose.Evaluate(default, bones, 1, new(1, 1, 0));
        EffectFixtures.Near(new(3, 0, 0), VehiclePose.Bolt(hand, bones)!.Value.Origin);
        pose.Evaluate(new(1, 1, 0), bones, 1, default);
        EffectFixtures.Near(-Vector3.UnitX, VehiclePose.Bolt(hand, bones)!.Value.Origin);
        pose.Evaluate(new(1, 1, 0), bones);
        EffectFixtures.Near(new(-3, 0, 0), VehiclePose.Bolt(hand, bones)!.Value.Origin);
    }

    [Fact]
    public async Task BothHandsSiblingsAndNestedMountsFollowPoseWithoutChangingMeasurements()
    {
        Save("rig.gla", Gla((Turn(0), default), (Turn(90), Vector3.UnitZ * 3)));
        Save("item.glm", Glm("static", Mesh("item", Vector3.UnitZ * 40), Tag("*tip", Vector3.UnitX)));
        var vm = await Open(Glm("rig", Mesh("body", default), Tag("*r_hand", Vector3.UnitX),
            Tag("*l_hand", -Vector3.UnitX)));
        var origin = vm.Preview!;
        var body = origin.Measure(origin.Vertices.Span)!.Value;
        vm.ItemPath = "item.glm";
        foreach (var (index, mount) in new[] { (0, "Right hand"), (0, "Left hand"), (0, "*r_hand"), (1, "*tip") })
        {
            vm.ItemIndex = index;
            vm.Mount = mount;
            vm.AddItem();
            await vm.Loading;
        }
        var scene = vm.Preview!;
        Assert.Equal(4, scene.Items.Length);
        Assert.Equal([0, 1, 4, 2, 3], vm.ItemNames.Select(item => item.Index));
        vm.PickItem(scene.Surfaces[4]);
        Assert.Equal(4, vm.ItemIndex);
        Assert.Contains("item.glm", vm.SurfaceDetails);
        vm.Red = 42;
        vm.ActiveItem = vm.ItemNames[3];
        Assert.Equal(255, vm.Red);
        Assert.Empty(vm.SurfaceDetails);
        vm.ActiveItem = vm.ItemNames[2];
        Assert.Equal(42, vm.Red, 3);
        var player = new GlmAnimation.Player(scene.Glm!);
        var vertices = scene.Vertices.ToArray();
        foreach (int frame in new[] { 0, 1 })
        {
            player.WriteVertices(new(frame, frame, 0), vertices);
            Assert.Equal(vertices[3], vertices[9]);
            Assert.NotEqual(vertices[3], vertices[6]);
            var measure = scene.Measure(vertices)!.Value;
            EffectFixtures.Near(frame == 0 ? body.Size : new(0, 1, 1), measure.Size);
            Assert.Equal(body.Min.Y + frame * 3 * scene.Glm!.Scale, measure.Min.Y, 4);
            var grip = scene.Items[0].Transform(null, default, player.Bones)!.Value;
            var tip = scene.Items[3].Transform(null, default, player.Bones)!.Value;
            EffectFixtures.Near(Vector3.Transform(Vector3.UnitX, grip), tip.Translation);
            var bolt = VehiclePose.Bolt(scene.GlmMesh!.Surfaces[1], player.Bones)!.Value;
            Assert.Equal(bolt.Transform, grip);
            EffectFixtures.Near(scene.ToDisplay(Vector3.Transform(Vector3.UnitZ * 40, grip)), vertices[3].Position);
        }
        vm.ItemIndex = 1;
        vm.RemoveItem();
        await vm.Loading;
        Assert.Equal(2, vm.Preview!.Items.Length);
        var assets = new AssetResolver(Profile);
        var chain = origin;
        for (int i = 1; i <= 8; i++)
            chain = chain.Attach(assets, new(i, i - 1, i == 1 ? "Right hand" : "*tip", "item.glm"), Token);
        foreach (var invalid in new[] { new Attachment(9, 8, "*tip", "item.glm"),
            new(9, 9, "*tip", "item.glm"), new(9, 1, "*missing", "item.glm") })
            Assert.Throws<InvalidDataException>(() => chain.Attach(assets, invalid, Token));
    }

    [Fact]
    public void SharedMaterialsReceiveIndependentEntityColoursAndKeepCutouts()
    {
        var file = new GameFile(Encoding.UTF8.GetBytes("test\n{\n{\nmap $whiteimage\nrgbGen entity\nalphaGen oneMinusEntity\nalphaFunc GE128\ntcMod scroll 1 0\n}\n}\n"),
            "test.shader", null, null, 0);
        var shared = MaterialCompiler.Prepare(MaterialCompiler.Compile(file.Document.FindBlock("test")!, true), Profile.Textures, Token);
        var scene = new ModelPreviewScene(default, "", "")
        {
            Batches = new[] { new MaterialBatch(0, 3, shared), new MaterialBatch(3, 3, shared) { Owner = 2 } }
        };
        var batches = scene.ColourBatches(new Dictionary<int, Vector4> { [2] = new(.1f, .2f, .3f, .25f) });
        var first = batches.Span[0].Material.Passes.Span[0];
        var second = batches.Span[1].Material.Passes.Span[0];
        Assert.Equal(new Vector4(1, 1, 1, 0), first.Sample(default).Tint);
        Assert.Equal(new Vector4(.1f, .2f, .3f, .75f), second.Sample(default).Tint);
        Assert.Equal(AlphaTest.AtLeast128, second.Definition.AlphaTest);
        Assert.Equal(Vector4.One, shared.Passes.Span[0].Definition.Tint);
        Assert.NotEqual(first.Sample(default).Transform(default, default),
            second.Sample(TimeSpan.FromSeconds(.5)).Transform(default, default));
    }

    [Fact]
    public void PickerChoosesNearestTriangleAndItsOwnSideOfASeam()
    {
        PreviewVertex[] triangles = [new(new(-1, -1, .8f), default), new(new(1, -1, .8f), default),
            new(new(0, 1, .8f), default), new(new(-1, -1, .1f), default, Vector2.One),
            new(new(1, -1, .1f), default, Vector2.One), new(new(0, 1, .1f), default, Vector2.One)];
        var hit = TriangleHit.Pick(triangles, Matrix4x4.Identity, Vector2.Zero)!.Value;
        Assert.Equal(3, hit.First);
        Assert.Equal(Vector2.One, hit.UV);
        Assert.Equal(Vector2.Zero, TriangleHit.Pick(triangles.AsSpan(0, 3), Matrix4x4.Identity, Vector2.Zero)!.Value.UV);
        Assert.Null(TriangleHit.Pick(triangles, Matrix4x4.Identity, Vector2.One));
    }
}
