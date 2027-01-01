using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

public sealed class PreviewMotionTests : TempFolderTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FixedStepsStayWithinOnePixelAndScrubIdentically(bool wind, bool paper)
    {
        var drift = new ParticleDrift(wind, paper, 0);
        foreach (int hz in new[] { 60, 120 })
        for (int i = 0; i <= 2000; i++)
        {
            float seconds = i / 1000f;
            var reference = drift.Reference(seconds);
            var sample = drift.At(seconds, hz);
            float pixels = 10 * Vector3.Distance(reference.Offset, sample.Offset)
                + 20 * MathF.Abs(reference.Angle - sample.Angle) * MathF.PI / 180;
            Assert.True(pixels < 1);
        }

        string flags = wind ? "spawnflags affectedByWind" : "flags paperPhysics";
        var effect = Load($"Particle;{{;life 2000;{flags};gravity -2;}}");
        var a = new EffectSimulator(effect, 7);
        var b = new EffectSimulator(effect, 7);
        for (int i = 0; i < 60; i++) a.Seek(TimeSpan.FromSeconds(i / 60d));
        for (int i = 0; i < 120; i++) b.Seek(TimeSpan.FromSeconds(i / 120d));
        var at = Samples(a, 983);
        Assert.Equal(at, Samples(b, 983));
        Assert.Equal(paper, at[0].Sample.Rotation != 0);
        Assert.NotEqual(0, at[0].Sample.Position.X);
        Assert.NotEqual(at[0].Sample, Samples(new EffectSimulator(effect, 8), 983)[0].Sample);
        b.Seek(TimeSpan.FromSeconds(1.7));
        Assert.Equal(at, Samples(b, 983));
    }

    [Fact]
    public void RebuildingEventIndexResetsSteppingAndKeepsTheFullDuration()
    {
        var simulator = new EffectSimulator(Load("Particle;{;life 1007;}"));
        var timeline = new EffectTimeline();
        timeline.Build(simulator, TestContext.Current.CancellationToken);
        var first = Assert.Single(timeline.Events);
        Assert.NotNull(timeline.Detail(first.Seed));
        Assert.Equal((long)Math.Ceiling(simulator.Duration.TotalMilliseconds), timeline.Duration);
        Assert.Equal(0, timeline.Step(default, 1, false)!.Value.Primitive);
        timeline.Build(simulator, TestContext.Current.CancellationToken);
        Assert.Equal(0, timeline.Step(default, 1, false)!.Value.Primitive);
        Assert.Equal(first, Assert.Single(timeline.Events));
        timeline.Build(new EffectSimulator(simulator.Effect, 17), TestContext.Current.CancellationToken);
        Assert.Null(timeline.Detail(first.Seed));
        Assert.NotNull(timeline.Detail(Assert.Single(timeline.Events).Seed));
    }

    [Fact]
    public void GlowMaskAppliesBlackBeforeCaptureBackgroundOverrides()
    {
        var session = new PreviewSession(default) { Drawing = new(GlowDisplay.Mask), Background = Vector4.One };
        var mask = session.BuildFrame(30, 30);
        Assert.Equal(new Vector4(0, 0, 0, 1), mask.Background);
        session.Drawing = new(GlowDisplay.Soft);
        Assert.Equal(Vector4.One, session.BuildFrame(30, 30).Background);
    }

    [Fact]
    public void NearestPlaneWinsTracesAndBouncesAndGrazingMisses()
    {
        var primitive = Load("Line;{;spawnflags org2fromtrace;life 1000;}").Primitives[0];
        var ground = new EffectGround(10, Wall: 3, Slope: 45);
        EffectPath Trace(Vector3 direction, EffectGround planes) =>
            EffectMotion.Spawn(primitive, 1, 0, 0, default, EffectAxis.From(direction), planes: planes.Planes);
        var wall = Trace(new(1, 0, -1), ground);
        Near(new(3, 0, -3), wall.Target);
        Assert.Equal(-Vector3.UnitX, wall.HitNormal);
        var slope = Trace(new(1, 0, -1), ground with { Wall = 20 });
        Near(new(5, 0, -5), slope.Target);
        Near(ground.Floor.Normal, slope.HitNormal);
        Assert.False(Trace(Vector3.UnitY, ground).Hit);
        var grazing = new EffectPath(0, Vector3.UnitZ, -2 * Vector3.UnitZ, 2 * Vector3.UnitZ,
            default, default, 1, true, false);
        Assert.Null(grazing.FallTime(0));
        var resting = Load("Particle;{;life 3000;gravity -800;flags usePhysics expensivePhysics impactKills;}");
        Assert.Empty(At(new EffectSimulator(resting, ground: new(0)), 100));
        var effect = Load("Particle;{;life 1000;flags usePhysics expensivePhysics;spawnflags absoluteVel;velocity 20 0 -10;bounce 1;impactfx hit;}",
            ("hit", "Decal;{;shader patch;size;{;start 1;};}"));
        var simulation = new EffectSimulator(effect, ground: ground);
        var copies = At(simulation, 200);
        Assert.True(copies[0].Path.Velocity.X < 0);
        var decal = Assert.Single(copies, c => c.Primitive == 1);
        Near(-Vector3.UnitX, decal.Path.Axis.Forward);
        Assert.Equal(3, decal.Path.Position.X, .001f);
        var mark = Build(Scene(Load("Decal;{;shader patch;size;{;start 2;};}"), ground: ground), 0);
        Assert.Equal(6, mark.Length);
        Assert.All(mark, v => Assert.Equal(0, Plane.DotCoordinate(ground.Floor, v.Position), .01f));
    }

    [Fact]
    public async Task MountedCopiesCanFollowOrRetainBirthPositionAlongsideWeaponEffects()
    {
        var profile = new GameProfile(new ProfileSettings { GameDirectory = _dir });
        profile.AddFile(EffectFixtures.File("spark", "Particle;{;life 1000;shader spark;size;{;start 1;};}"));
        System.IO.File.WriteAllBytes(Path.Combine(_dir, "test.md3"), Md3ReaderTests.Fixture("tag_flash"));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, null, active: true);
        vm.Path = "test.md3";
        await vm.Loading;
        vm.FlashPath = vm.MountedPath = "effects/spark.efx";
        vm.SelectedNode = Assert.Single(vm.Nodes, n => n.Kind == ModelPart.Tag);
        Assert.Contains($"Frame 1 / origin {new Vector3(1, 2, 3)} / X {Vector3.UnitX}", vm.TagDetails);
        Assert.Contains($"Frame 2 / origin {new Vector3(4, 5, 6)} / X {Vector3.UnitY}", vm.TagDetails);
        Assert.Contains("missing absent", vm.Preview!.TagFrames("absent"));
        vm.MountEffect();
        await vm.Loading;
        var scene = vm.Preview!;
        var effects = Assert.IsType<ModelEffects>(scene.Effects);
        Assert.NotNull(effects.Mounted);
        Assert.NotNull(effects.Burst);
        Assert.Null(scene.EffectPlacement(0, default, mount: "missing"));
        var first = scene.EffectPlacement(0, default, mount: vm.Socket)!.Value;
        var last = scene.EffectPlacement(0, new(1, 1, 0), mount: vm.Socket)!.Value;
        Assert.NotEqual(first.Translation, last.Translation);
        var frame = new PreviewFrame(500, 500, Matrix4x4.Identity, default, scene.Vertices,
            new(GameRenderer.Classic, Batches: scene.Batches), default, Matrix4x4.Identity);
        foreach (bool follow in new[] { true, false })
        {
            var combined = new CombinedFrame(effects with { Follow = follow });
            combined.Sample(default, first, first);
            combined.Sample(TimeSpan.FromMilliseconds(200), last, last);
            var result = combined.Build(frame, new(), 1);
            var batch = result.Material.Batches.Span[^1];
            var center = result.Vertices.Slice(batch.First, batch.Count).ToArray()
                .Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / batch.Count;
            Near((follow ? last : first).Translation, center);
            combined.Sample(default, last, last);
            if (!follow)
            {
                Assert.Equal(last, combined.BirthPose(0));
                for (int i = 1; i <= 1000; i++)
                    combined.Sample(TimeSpan.FromMilliseconds(i), null, Matrix4x4.CreateTranslation(i, 0, 0));
                Assert.Equal(101, combined.HistoryCount);
                Assert.Equal(20, combined.BirthPose(20).Translation.X);
            }
        }
        vm.Continuous = true;
        await vm.Loading;
        Assert.Equal(EffectSimulator.MaxDuration, vm.Preview!.Effects!.Duration);
        vm.DetachEffect();
        await vm.Loading;
        Assert.Null(vm.Preview!.Effects!.Mounted);
        Assert.NotNull(vm.Preview.Effects.Burst);
    }

    [Fact]
    public void PicmipAndBlendInspectionNeverMutateSourcePixelsOrPasses()
    {
        var image = new TextureImage(8, 8, Enumerable.Range(0, 256).Select(i => (byte)i).ToArray());
        Assert.Same(image, PreviewDrawing.Reduce(image, 0));
        Assert.Equal(18, PreviewDrawing.Reduce(image, 1).Rgba.Span[0]);
        Assert.Equal(2, PreviewDrawing.Reduce(image, 2).Width);
        Assert.Equal(1, PreviewDrawing.Reduce(image, 3).Height);
        Assert.Equal(0, image.Rgba.Span[0]);
        var pass = new MaterialPass(1, "map", TextureAddress.Repeat, TextureUsage.SrgbColor);
        Assert.Equal(BlendMode.Add, new PreviewDrawing(Blend: BlendDisplay.Additive).Inspect(pass).Blend);
        Assert.Equal(BlendMode.Alpha, new PreviewDrawing(Blend: BlendDisplay.Alpha).Inspect(pass).Blend);
        Assert.Same(pass, new PreviewDrawing().Inspect(pass));
    }
}
