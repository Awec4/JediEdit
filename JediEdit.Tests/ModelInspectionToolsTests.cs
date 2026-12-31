using System.Collections.Immutable;
using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class ModelInspectionToolsTests : TempFolderTests
{
    private readonly GameProfile _profile;
    public ModelInspectionToolsTests() => _profile = new(new ProfileSettings { GameDirectory = _dir });
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private void Save(string file, byte[] bytes)
    {
        var path = Path.Combine(_dir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private async Task<ModelPreviewViewModel> Open(byte[] bytes, GameEntry? entry = null)
    {
        Save("actor.glm", bytes);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(_profile, entry, active: true);
        vm.Path = "actor.glm";
        await vm.Loading;
        Assert.NotNull(vm.Preview);
        return vm;
    }

    private sealed class ManualTime : TimeProvider
    {
        internal long Milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }

    [Fact]
    public void QueueLocksAreIndependentAndRespectAuthoredReverseRatesAndWrap()
    {
        var vm = new ModelPreviewViewModel();
        var track = vm.PrimaryTrack;
        var time = new ManualTime();
        var timeline = new Md3Timeline(time);
        var a = new AnimationClip("Z", 0, 2, 0, 10);
        var b = new AnimationClip("A", 4, 3, -1, -20);
        track.Configure([a, b]);
        track.Choice = a.Name;
        track.Add();
        track.Choice = b.Name;
        track.Add();
        track.Locked = track.Repeat = true;
        Assert.True(track.Active);
        Assert.False(vm.SecondaryTrack.Active);
        track.ByName();
        Assert.Equal(b, track.Queue[0]);
        track.ByFrame();
        timeline.SetQueue(track.Queue, track.Repeat);
        timeline.Toggle();
        time.Milliseconds = 200;
        timeline.Tick();
        Assert.Equal(6, timeline.Sample.First);
        time.Milliseconds = 275;
        timeline.Tick();
        Assert.Equal(new Md3Sample(5, 4, .5f), timeline.Sample);
        time.Milliseconds = 350;
        timeline.Tick();
        Assert.Equal(0, timeline.Sample.First);
        timeline.Step(-1);
        Assert.Equal(4, timeline.Sample.First);
        timeline.SetQueue(track.Queue, false);
        timeline.Toggle();
        time.Milliseconds += 400;
        timeline.Tick();
        Assert.False(timeline.IsPlaying);
        Assert.Equal(4, timeline.Sample.First);
        track.Remove();
        Assert.Single(track.Queue);
        track.Clear();
        Assert.False(track.Locked);
        timeline.SetQueue([], true);
        Assert.Equal(default, timeline.Sample);
        timeline.Reset(8, b);
        Assert.False(timeline.Queued);
        Assert.Equal(6, timeline.Sample.First);
    }

    [Fact]
    public void WeldsOnlyPositionsForAdjacencyAndKeepsSeamUvsForTheAtlas()
    {
        Vector3 a = default, b = Vector3.UnitX, c = Vector3.UnitY, d = Vector3.UnitZ;
        Vector3[] positions = [a,b,c, a,d,b, a,c,d, b,d,c];
        var vertices = positions.Select((p,i) => new PreviewVertex(p, default, new(i / 16f, .9f))).ToArray();
        Assert.Empty(MeshCheck.Check("closed", vertices).Edges);
        Assert.Equal(3, MeshCheck.Check("open", vertices.AsSpan(3)).Edges.Length);
        Assert.Equal(3, MeshCheck.Check("extra", [.. vertices, .. vertices[..3]]).Edges.Count(e => e.Uses == 3));
        var pass = new PreparedPass(new(1, "atlas", TextureAddress.Repeat, TextureUsage.SrgbColor), TextureLoader.Missing, null);
        var scene = new ModelPreviewScene(vertices, "", "")
            { Batches = new MaterialBatch[] { new(0, 12, new(VisibleFaces.Both, new[] { pass })) } };
        var first = scene.Atlas(0, default)!;
        var second = scene.Atlas(3, default)!;
        Assert.True(first.Missing);
        Assert.NotEqual(first.Corners[0], second.Corners[0]);
        Assert.Equal(vertices[3..6].Select(v => v.UV), second.Corners);
    }

    [Fact]
    public void WeightsIncludeTheCutoffAndUseThePosedSurface()
    {
        var mesh = GlmReader.Read(Glm("rig", Mesh("hand", Vector3.UnitX)), Token);
        var surface = mesh.Surfaces[0];
        ImmutableArray<GlmWeight> weights = [new(0, .75f), new(1, .25f)];
        var rig = GlaReader.Read(GlaReaderTests.Fixture(), Token);
        mesh = mesh with { BoneCount = 2, Surfaces = [surface with { Weights = [.. surface.Weights.Select(_ => weights)] }] };
        var scene = ModelPreviewScene.Create(mesh, Token, gla: rig);
        Assert.True(scene.Affected(0, 0, 1, .25));
        Assert.False(scene.Affected(0, 0, 1, .251));
        Assert.False(scene.Affected(0, 0, 2, 0));
        var posed = scene.Vertices.ToArray();
        new GlmAnimation.Player(scene.Glm!).WriteVertices(new(1, 1, 0), posed);
        Assert.NotEqual(scene.Vertices.Span[0].Position, posed[0].Position);
    }

    [Fact]
    public async Task CoatHeatMapFollowsBothLegsAndRestoresMaterialsAtTheSamePose()
    {
        var mesh = GlmReader.Read(Glm("rig", Mesh("coat", Vector3.UnitX)), Token);
        var coat = mesh.Surfaces[0] with
        {
            Weights = [[new(0, 1)], [new(0, .5f), new(1, .5f)], [new(1, 1)]]
        };
        mesh = mesh with { BoneCount = 2, Surfaces = [coat] };
        var scene = await ModelMaterialResolver.PrepareAsync(ModelPreviewScene.Create(mesh, Token,
            gla: GlaReader.Read(GlaReaderTests.Fixture(), Token)), _profile, Token);
        var session = new PreviewSession(scene.Vertices);
        var player = new GlmAnimation.Player(scene.Glm!);
        var pose = scene.Vertices.ToArray();
        session.SetModelMaterials(scene, scene.Batches, 1);
        Vector3[] expected = [new Vector3(32, 48, 160) / 255, new Vector3(143.5f, 136, 112) / 255, new Vector3(255, 224, 64) / 255];
        foreach (float fraction in new[] { 0, 1, .5f })
        {
            player.WriteVertices(new(0, 1, fraction), pose);
            session.SetPose(pose);
            var frame = session.BuildFrame(200, 200);
            Assert.Same(ModelPreviewScene.VertexPaint, frame.Material.Batches.Span[0].Material);
            Assert.Equal(expected, frame.Vertices.ToArray().Select(v => v.Color));
            Assert.Equal(pose.Select(v => v.Position), frame.Vertices.ToArray().Select(v => v.Position));
            if (fraction > 0) Assert.All(Enumerable.Range(0, 3), i => Assert.NotEqual(scene.Vertices.Span[i].Position, pose[i].Position));
        }
        session.SetModelMaterials(scene, scene.Batches, -1);
        var restored = session.BuildFrame(200, 200);
        Assert.Equal(scene.Batches, restored.Material.Batches);
        Assert.Equal(pose, restored.Vertices.ToArray());
    }

    [Theory]
    [InlineData(10)]
    [InlineData(80)]
    [InlineData(90)]
    public void LensPreservesTargetFramingAndRemainsFiniteAtZoomLimits(float fov)
    {
        var camera = new OrbitCamera();
        float height = camera.HalfHeight(1) * camera.Distance;
        camera.FieldOfViewDegrees = fov;
        Assert.Equal(height, camera.HalfHeight(1) * camera.Distance, .001f);
        foreach (float zoom in new[] { 1000f, -1000 })
        {
            camera.Zoom(zoom);
            foreach (float aspect in new[] { .125f, 1, 4 })
                Assert.True(Matrix4x4.Invert(camera.ViewProjection(aspect), out _));
        }
        camera.Reset();
        Assert.Equal(45, camera.FieldOfViewDegrees);
    }

    [Fact]
    public async Task ShaderOverridesFollowPoseAndLodAndReloadOnlyCurrentImages()
    {
        Save("models/test/rig.gla", Gla((Turn(0), default), (Turn(90), default)));
        Save("actor.skin", "body,body_image\ndetail,detail_image\n"u8.ToArray());
        Save("patch.png", GameImageDecoder.EncodePng(1, 1, [10, 0, 0, 255]));
        const string shader = "paint\n{\n deformVertexes bulge 2 3 1\n {\n map patch\n glow\n }\n}\n";
        var file = new GameFile(Encoding.UTF8.GetBytes(shader), "shaders/paint.shader", null, null, 0);
        _profile.AddFile(file);
        var vm = await Open(TwoLevels(), new(file) { BlockIndex = 0, BlockPath = "paint" });
        vm.PickSurface(0);
        vm.ApplyShader();
        await vm.Loading;
        var first = vm.Preview!;
        Assert.Equal(["paint", "detail_image"], first.Surfaces.Select(s => s.Shader));
        Assert.True(first.CanPlay);
        vm.Atlas = first.Atlas(0, default);
        Assert.Equal(10, vm.Atlas!.Image.Rgba.Span[0]);
        Save("patch.png", GameImageDecoder.EncodePng(1, 1, [25, 0, 0, 255]));
        vm.ReloadTextures();
        await vm.Loading;
        Assert.Equal(25, vm.Atlas!.Image.Rgba.Span[0]);
        string edit = shader.Replace("map patch", "map missing");
        file.ReplaceDocument(file.ParseText(edit));
        vm.RefreshEditor();
        await vm.Loading;
        Assert.True(vm.Preview!.Atlas(0, default)!.Missing);
        vm.Level = 1;
        await vm.Loading;
        Assert.Equal("paint", Assert.Single(vm.Preview!.Surfaces).Shader);
        Assert.Null(vm.Atlas);
        vm.ClearShader();
        await vm.Loading;
        Assert.Equal("body_image", Assert.Single(vm.Preview!.Surfaces).Shader);
        Assert.Equal(edit, file.CurrentText);
        Assert.Equal(TwoLevels(), File.ReadAllBytes(Path.Combine(_dir, "actor.glm")));
    }

    [Fact]
    public void BulgeUsesPosedNormalsAndOriginalUVsWithOneGeometryForAllPasses()
    {
        const string text = "paint\n{\n deformVertexes bulge 1 2 1\n deformVertexes bulge x 2 3\n deformVertexes wave 2\n {\n map $whiteimage\n glow\n }\n}\n";
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "paint.shader", null, null, 0);
        var compiled = MaterialCompiler.Compile(file.Document.FindBlock("paint")!, true, GameRenderer.Classic);
        Assert.Single(compiled.Bulges.ToArray());
        Assert.Contains(compiled.Diagnostics, d => d.Contains("bulge x"));
        Assert.Contains(compiled.Diagnostics, d => d.Contains("wave"));
        var material = MaterialCompiler.Prepare(compiled, _profile.Textures, Token);
        var vertex = new PreviewVertex(default, default, Normal: Vector3.UnitX);
        PreviewVertex[] vertices = [vertex, vertex with { UV = new(MathF.PI / 2, 0) }, vertex];
        var session = new PreviewSession(vertices) { Units = .5f };
        session.SetPreview(material, vertices);
        EffectFixtures.Near(Vector3.UnitX, session.Geometry.Span[1].Position);
        session.SetPose(vertices.Select(v => v with { Normal = Vector3.UnitZ }).ToArray());
        session.SetSample(TimeSpan.FromSeconds(Math.PI / 2), Matrix4x4.Identity);
        var frame = session.BuildFrame(600, 400);
        EffectFixtures.Near(Vector3.UnitZ, frame.Vertices.Span[0].Position);
        EffectFixtures.Near(default, frame.Vertices.Span[1].Position);
        Assert.True(frame.Vertices.Equals(session.Geometry));
        Assert.Equal(default, vertices[0].Position);
        Assert.True(frame.Material.Batches.Span[0].Material.Passes.Span[0].Definition.Glow);
    }

    [Fact]
    public async Task ReportComparesDefaultWithEmbeddedAndFindsBrokenPackageParts()
    {
        Save("actor.skin", "hair,*off\nhelmet,missing_hat\n"u8.ToArray());
        Save("rig.gla", GlaReaderTests.Fixture());
        var vm = await Open(Glm("rig", Mesh("hair", default), Mesh("helmet", Vector3.UnitX),
            Mesh("helmet_b", Vector3.UnitY), Tag("*r_hand", default)));
        await vm.InspectPackageAsync();
        foreach (var value in new[] { "Hidden vs embedded · hair", "missing texture missing_hat", "Missing portrait",
            "Missing or invalid *l_hand", "GLA rig.gla", "bones", "Possible overlap" })
            Assert.Contains(value, vm.PackageReport);
        Assert.Contains("bind pose", vm.PackageReport);
        Assert.Equal(2, vm.Preview!.Surfaces.Length);
    }

    [Fact]
    public async Task StaffAndSecondHandUseIndependentBladesAndLeaveTheDefinitionUntouched()
    {
        const string text = "staff\n{\n saberModel hilt.glm\n numBlades 3\n saberLength 32\n saberLength2 20\n saberColor2 red\n}\n";
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "ext_data/sabers/dual.sab", null, null, 0);
        _profile.AddFile(file);
        Save("hilt.glm", Glm("static", Mesh("grip", default), Tag("*blade1", default), Tag("*blade2", Vector3.UnitZ)));
        var vm = await Open(Glm("static", Mesh("body", default), Tag("*r_hand", Vector3.UnitX), Tag("*l_hand", -Vector3.UnitX)));
        vm.Saber = Assert.Single(vm.SaberNames);
        foreach (var hand in new[] { "Left hand", "Right hand" })
        {
            vm.ItemIndex = 0;
            vm.Mount = hand;
            vm.EquipSaber();
            await vm.Loading;
        }
        Assert.Equal(2, vm.Preview!.Items.Length);
        Assert.Equal(20, vm.Attachments[0].Blades[1].Length);
        Assert.Contains("*blade3", vm.Preview.Warnings);
        Assert.Equal(2, vm.Preview.Batches.ToArray().Count(b => b.Material.Passes.Span[0].Definition.Glow));
        vm.Ignited = false;
        await vm.Loading;
        Assert.True(vm.Preview!.Items[0].Child.BladeRange.Count > 0);
        Assert.Equal(0, vm.Preview.Items[1].Child.BladeRange.Count);
        vm.Ignited = true;
        vm.BladePreset = 1;
        vm.BladeBlue = 255;
        vm.BladeLength = 50;
        await vm.Loading;
        Assert.Equal(new Vector3(1, 0, 1), vm.Attachments[1].Colour);
        Assert.Equal(.5, vm.Attachments[1].Length);
        vm.ResetBlades();
        await vm.Loading;
        Assert.Equal(vm.Attachments[0].Blades.ToArray(), vm.Attachments[1].Blades.ToArray());
        Assert.Null(vm.Attachments[1].Colour);
        Assert.Equal(text, file.CurrentText);
    }

    [Fact]
    public void AnimatedMuzzleFollowsChildAndFinishedClipStaysStoppedOnReconfigure()
    {
        Save("item.glm", Glm("item", Mesh("part", default), Tag("*flash", default)));
        Save("item.gla", Gla((Turn(0), Vector3.UnitZ * 4), (Turn(0), Vector3.UnitZ * 8)));
        Save("animation.cfg", "SHOT 0 2 -1 10\n"u8.ToArray());
        var actor = ModelPreviewScene.Create(GlmReader.Read(Glm("unused", Mesh("actor", default), Tag("*r_hand", default)), Token), Token);
        var scene = actor.Attach(new AssetResolver(_profile), new Attachment(1, 0, "Right hand", "item.glm")
            { Playing = true, Clip = "SHOT" }, Token);
        var item = Assert.Single(scene.Items);
        var vertices = scene.Vertices.ToArray();
        var first = scene.EffectPlacement(0, default)!.Value.Translation;
        EffectFixtures.Near(first, vertices[item.First].Position);
        var time = new ManualTime();
        var children = new AttachmentPlayback(time);
        children.Configure(scene);
        children.Write(scene, default, null, vertices);
        time.Milliseconds = 150;
        children.Write(scene, default, null, vertices);
        var last = vertices[item.First].Position;
        Assert.NotEqual(first, last);
        children.WriteAt(scene, default, null, scene.Vertices.ToArray(), TimeSpan.FromMilliseconds(100).Ticks);
        EffectFixtures.Near(last, scene.EffectPlacement(0, default, children: children)!.Value.Translation);
        Assert.False(children.Running);
        children.Configure(scene with { Summary = "reprepared" });
        children.Write(scene, default, null, vertices);
        Assert.False(children.Running);
        EffectFixtures.Near(last, vertices[item.First].Position);
    }

    [Fact]
    public async Task MovingChildAndNestedSocketHaveIndependentLocalTime()
    {
        Save("rig.gla", Gla((Turn(0), default), (Turn(90), Vector3.UnitZ)));
        Save("item.glm", Glm("rig", Mesh("part", default), Tag("*tip", Vector3.UnitX)));
        Save("item.skin", "part,repaint\n"u8.ToArray());
        Save("animation.cfg", "TURN 0 2 0 10\n"u8.ToArray());
        var vm = await Open(Glm("rig", Mesh("actor", default), Tag("*r_hand", Vector3.UnitX)));
        vm.ItemPath = "item.glm";
        vm.AddItem();
        await vm.Loading;
        vm.ItemSkin = "item.skin";
        vm.ItemClip = "TURN";
        vm.PlayItem = true;
        vm.Mount = "*tip";
        vm.AddItem();
        await vm.Loading;
        var scene = vm.Preview!;
        Assert.Equal("repaint", scene.Surfaces[1].Shader);
        var time = new ManualTime();
        var children = new AttachmentPlayback(time);
        children.Configure(scene);
        var body = new GlmAnimation.Player(scene.Glm!);
        var vertices = scene.Vertices.ToArray();
        Vector3 Pose(int frame)
        {
            var sample = new Md3Sample(frame, frame, 0);
            body.WriteVertices(sample, vertices);
            children.Write(scene, sample, body.Bones, vertices);
            return vertices[scene.Items[1].First].Position;
        }
        var start = Pose(0);
        time.Milliseconds = 100;
        var next = Pose(0);
        Assert.NotEqual(start, next);
        Assert.NotEqual(next, Pose(1));
        vm.ItemIndex = 1;
        vm.RemoveItem();
        await vm.Loading;
        children.Configure(vm.Preview);
        Assert.Empty(vm.Preview!.Items);
        Assert.False(children.Running);
    }
}
