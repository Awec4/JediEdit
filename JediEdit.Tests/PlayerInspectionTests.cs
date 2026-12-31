using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.Views;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

public sealed class PlayerInspectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly MaterialPass Map = new(1, "image", TextureAddress.Repeat, TextureUsage.SrgbColor);
    private static TextureImage Pixel(byte r, byte g, byte b, byte a) => new(1, 1, new byte[] { r, g, b, a });

    [Theory]
    [InlineData(SpecularLayout.OcclusionRoughnessMetal, 11, 22, 33)]
    [InlineData(SpecularLayout.RoughnessMetalOcclusion, 33, 11, 22)]
    [InlineData(SpecularLayout.MetalOcclusionRoughness, 22, 44, 11)]
    public void ChannelsUsePreparedLightingLayoutAndCurrentAnimationFrame(SpecularLayout layout,
        byte occlusion, byte roughness, byte metal)
    {
        var packed = Pixel(11, 22, 33, 44);
        var next = Pixel(91, 92, 93, 94);
        var pass = new PreparedPass(Map with { Animation = new(2, ["a", "b"], false) }, packed, null)
        {
            Frames = new[] { packed, next },
            Lighting = new(Pixel(128, 128, 255, 0), Vector2.One, packed, layout, Vector4.One, "inferred")
        };
        Assert.Equal(occlusion, StageInspection.Extract(pass, StageInput.Occlusion, default).Rgba.Span[0]);
        Assert.Equal(roughness, StageInspection.Extract(pass, StageInput.Roughness, default).Rgba.Span[0]);
        Assert.Equal(metal, StageInspection.Extract(pass, StageInput.Metalness, default).Rgba.Span[0]);
        var time = TimeSpan.FromSeconds(.5);
        Assert.Equal(94, StageInspection.Extract(pass, StageInput.Alpha, time).Rgba.Span[0]);
        Assert.Equal(92, StageInspection.Extract(pass, StageInput.Green, time).Rgba.Span[0]);
        Assert.Equal(255, StageInspection.Extract(pass, StageInput.Normal, default).Rgba.Span[2]);
        Assert.Equal(0, StageInspection.Extract(pass with { Lighting = null }, StageInput.Metalness, default).Rgba.Span[0]);
        Assert.Equal(44, packed.Rgba.Span[3]);
    }

    [Fact]
    public void SyntheticInputsAndGridPreserveTheOriginalStageOrderAndCoordinates()
    {
        var file = new GameFile("sample\n{\n{\nmap $whiteimage\ntcMod scale 2 4\ntcMod rotate 90\ntcMod scroll 0.5 0\n}\n{\nmap $lightmap\nblendFunc filter\n}\n}"u8.ToArray(),
            "sample.shader", null, null, 0);
        var material = MaterialCompiler.Compile(file.Document.FindBlock("sample")!);
        var prepared = MaterialCompiler.Prepare(material, Profile().Textures, Token);
        var first = prepared.Passes.Span[0];
        var test = StageInspection.Inspect(prepared, first, null, true, true);
        Assert.Equal([1, 2, 1], test.Passes.ToArray().Select(p => p.Definition.Stage));
        var gradient = test.Passes.Span[1].Image;
        Assert.Equal(0, gradient.Rgba.Span[0]);
        Assert.Equal(255, gradient.Rgba.Span[^2]);
        var original = StageInspection.Inspect(prepared, first, null, false, false);
        Assert.Same(prepared, original);
        Assert.Same(MaterialCompiler.NeutralFallback, original.Passes.Span[1].Image);
        var grid = test.Passes.Span[2];
        var time = TimeSpan.FromSeconds(1);
        var uv = new Vector2(-.25f, 1.5f);
        var transformed = first.Sample(time).Transform(uv, default);
        Assert.NotEqual(uv, transformed);
        Assert.Equal(transformed, grid.Sample(time).Transform(uv, default));
        Assert.Equal(new(.75f, .5f), StageInspection.Address(uv, TextureAddress.Repeat));
        Assert.Equal(Vector2.UnitY, StageInspection.Address(uv, TextureAddress.ClampToEdge));
        var plane = PreviewGeometry.Create(PreviewShape.Plane, true, true);
        Assert.Equal(Vector3.UnitZ, plane[0].Color);
        Assert.Equal(Vector3.UnitX, plane[^1].Color);
        var center = TriangleHit.Pick(plane, new OrbitCamera().ViewProjection(1), Vector2.Zero, VisibleFaces.Front);
        Assert.True(Vector2.Distance(new(.5f), center!.Value.UV) < .0001f);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public void SpawnTreeKeepsRepeatedParentsSeparateIncludingDeathImpactAndRecursion()
    {
        var effect = Load("FxRunner;{;playfx child;};FxRunner;{;playfx child;}",
            ("child", "Particle;{;life 750;gravity -800;flags usePhysics expensivePhysics;bounce 0.5;impactfx spark;deathfx spark;shader missing;}"),
            ("spark", "Light;{;life 90;}"));
        var timeline = new EffectTimeline();
        timeline.Build(new(effect, 23, false, new(100)), Token);
        Assert.Equal(2, timeline.Events.Count);
        var copies = timeline.Events.Select(e => Assert.Single(timeline.Detail(e.Seed)!.Children)).ToArray();
        Assert.NotEqual(copies[0].Copy.Seed, copies[1].Copy.Seed);
        foreach (var copy in copies)
        {
            Assert.Equal("Play", copy.Trigger);
            Assert.Equal(["Impact", "Death"], copy.Children.Select(c => c.Trigger));
            Assert.Contains("missing", copy.Describe());
            Assert.Single(copy.Collisions);
            Assert.Contains(Prepare(effect).Links, warning => ReferenceEquals(warning.Block, copy.Primitive.SourceBlock));
        }
        var cycle = Load("FxRunner;{;playfx test;}");
        var trace = new EffectTimeline();
        trace.Build(new(cycle), Token);
        Assert.Equal(1, trace.Detail(trace.Events[0].Seed)!.Descendants().Last().Stopped);
    }

    [Fact]
    public void PausedGuidesUseActualBounceAndRespectVisibilityWithoutChangingGeometry()
    {
        var effect = Load("Particle;{;gravity -800;flags usePhysics expensivePhysics;bounce 0.5;life 1000;};" +
            "Line;{;life 1000;spawnflags org2fromTrace;};Light;{;life 1000;}");
        var timeline = new EffectTimeline();
        var scene = new EffectScene(effect, Prepare(effect), new(default, 5), 0, false, new(100), timeline);
        scene.IndexEvents(timeline, Token);
        var at = TimeSpan.FromMilliseconds(700);
        var frame = Build(scene, 700);
        var guides = scene.Guides(at);
        Assert.Contains(guides, g => g.Kind == GuideKind.Normal && g.From.Y == -100);
        Assert.Contains(guides, g => g.Kind == GuideKind.Miss);
        Assert.Contains(guides, g => g.Kind == GuideKind.Radius);
        Assert.Equal(frame, Build(scene, 700));
        scene.SetVisible(0, false);
        Assert.DoesNotContain(scene.Guides(at), g => g.Kind == GuideKind.Path || g.Kind == GuideKind.Normal);
        var decal = Scene(Load("Decal;{;shader test;}"), ground: new(5));
        Assert.Contains(decal.Guides(default), g => g.Kind == GuideKind.Normal && g.From.Y == -5);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadbackFreezesTheDisplayedSampleAndRestoresPlaybackEvenOnFailure(bool playing)
    {
        var clock = new PlaybackClock(TimeSpan.FromSeconds(2));
        var at = TimeSpan.FromMilliseconds(350);
        clock.Seek(at);
        if (playing) clock.Play();
        var scene = Scene(Load("Particle;{;life 1000;count 4;gravity -80;}"), seed: 345);
        var before = Build(scene, at.TotalMilliseconds);
        await Assert.ThrowsAsync<IOException>(() => PlaybackBar.FreezeAsync(clock, () => { }, async () =>
        {
            await Task.Yield();
            Assert.False(clock.IsPlaying);
            Assert.Equal(at, clock.Position);
            Assert.Equal(before, Build(scene, clock.Position.TotalMilliseconds));
            throw new IOException();
        }));
        Assert.Equal(playing, clock.IsPlaying);
    }
}
