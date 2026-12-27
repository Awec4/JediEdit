using System.IO.Compression;
using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

/// <summary>Electricity, cylinders, models and decals of an effect.</summary>
public sealed class EffectShapeTests : TempFolderTests
{
    private static readonly Vector3 End = new(300, 40, 20);

    private static List<BoltSegment> Bolt(Vector3 end, ulong seed = 1, float chaos = .5f, bool tapered = false, ulong shimmer = 0)
    {
        var bolt = new List<BoltSegment>();
        EffectBolt.Build(Vector3.Zero, end, 4, chaos, tapered, seed, shimmer, bolt);
        return bolt;
    }

    [Fact]
    public void Electricity_IsTheSameArcForTheSameSeed()
    {
        Assert.Equal(Bolt(End), Bolt(End));
        Assert.NotEqual(Bolt(End), Bolt(End, seed: 2));
        Assert.NotEqual(Bolt(End), Bolt(End, chaos: 2));
        Assert.NotEqual(Bolt(End), Bolt(End, shimmer: 10));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(39)]
    [InlineData(41)]
    [InlineData(300)]
    [InlineData(100000)]
    public void Electricity_RunsFromOneEndToTheOther(float length)
    {
        var end = length * Vector3.Normalize(End);
        var bolt = Bolt(end);
        // Each part of three is stored from its far end back to the near one.
        Near(Vector3.Zero, bolt[2].End);
        Near(end, bolt[^3].Start, .05f);
        for (int i = 3; i < bolt.Count; i += 3) Assert.Equal(bolt[i - 3].Start, bolt[i + 2].End);
        Assert.All(bolt, s => Assert.True(float.IsFinite(s.Start.LengthSquared() + s.End.LengthSquared())));
        Assert.InRange(bolt.Count, 3, 3 * 512);
    }

    [Fact]
    public void Electricity_TapersOnlyWithUseModel()
    {
        Assert.All(Bolt(End), s => Assert.Equal((4, 4), (MathF.Round(s.StartSize, 1), MathF.Round(s.EndSize, 1))));
        var bolt = Bolt(End, tapered: true);
        Assert.Equal((4, 0), (bolt[2].EndSize, bolt[^3].StartSize));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(19)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    public void Electricity_WithoutAUsableLengthDrawsNothing(float length) => Assert.Empty(Bolt(new(length, 0, 0)));

    [Fact]
    public void Electricity_GrowsAndStaysTheSameAfterSeeking()
    {
        var effect = Load("Electricity;{;life 1000;origin2 200 0 0;bounce 1;flags useBBox;size;{;start 2;};}");
        var simulator = new EffectSimulator(effect);
        Near(new(0, 0, 50), Assert.Single(Samples(simulator, 250)).Sample.End);
        Near(new(0, 0, 200), Assert.Single(Samples(simulator, 1000)).Sample.End);

        var scene = Scene(effect);
        Assert.Empty(Build(scene, 0));
        var first = Build(scene, 500);
        Assert.NotEmpty(first);
        Build(scene, 900);
        Assert.Equal(first, Build(scene, 500));
        Assert.NotEqual(first, Build(Scene(effect, seed: 1), 500));
    }

    [Fact]
    public void Cylinder_HasSize2AtTheOriginAndSizeAtTheEnd()
    {
        // The effect points up.
        var vertices = Build(Scene(Load(
            "Cylinder;{;life 1000;origin 5 0 0;size;{;start 3;};size2;{;start 7;};length;{;start 40;};}")), 0);
        Assert.NotEmpty(vertices);
        foreach (var vertex in vertices)
        {
            var (height, size) = vertex.UV.Y == 1 ? (5f, 7f) : (45f, 3f);
            Assert.Equal(height, vertex.Position.Z, .01f);
            Assert.Equal(size, new Vector2(vertex.Position.X, vertex.Position.Y).Length(), .01f);
            Assert.InRange(vertex.UV.X, 0, 1);
        }
        Assert.Equal([0f, 1f], vertices.Select(v => v.UV.Y).Distinct().Order());
    }

    [Fact]
    public void Cylinder_WithoutLengthIsFlatAndFinite()
    {
        var vertices = Build(Scene(Load("Cylinder;{;life 1000;size;{;start 3;};length;{;start 0;};}")), 0);
        Assert.All(vertices, v => Assert.Equal(0, v.Position.Z, .001f));
    }

    [Fact]
    public void Cylinder_TracedEndIgnoresItsLength()
    {
        var effect = Load("Cylinder;{;life 1000;spawnflags org2fromTrace;length;{;start 5;};}");
        Near(new(0, 0, EffectMotion.TraceLength), Assert.Single(Samples(new(effect), 0)).Sample.End);
        var down = new EffectSimulator(effect, ground: new(60, PointDown: true));
        Near(new(0, 0, -60), Assert.Single(Samples(down, 0)).Sample.End);
    }

    private GameProfile WithModel()
    {
        var profile = Profile();
        string path = Path.Combine(_dir, "test.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry("models/test.md3").Open())
            stream.Write(Md3ReaderTests.Fixture());
        profile.Assets.AddFromArchiveEntry("models/test.md3", path);
        return profile;
    }

    [Fact]
    public void Models_ShareTheirGeometryAndLeaveWithTheirCopy()
    {
        var profile = WithModel();
        var effect = Load("""
            Emitter;{;count 3;life 200;origin 0 0 0 0 90 90;model models/test.md3;}
            Emitter;{;life 400;models;[;models/test.md3;MODELS/TEST.md3;];}
            """);
        var materials = Prepare(effect, profile);
        var model = Assert.Single(materials.Models);
        Assert.Equal(["textures/Test0", "textures/Test1"], model.Parts.Select(p => p.Shader));
        Assert.Equal([0, 0], materials.ModelsByPrimitive[1].ToArray());

        var scene = new EffectScene(effect, materials, new(default, 5)) { ShowFloor = false };
        int one = model.Parts.Sum(p => p.Vertices.Length);
        var (vertices, batches) = scene.Build(TimeSpan.Zero, new(), 1);
        Assert.Equal(4 * one, vertices.Length);
        // One draw call for each material, however many copies there are.
        Assert.Equal(model.Parts.Length, batches.Length);
        Assert.Equal(one, Build(scene, 300).Length);
        Assert.Empty(Build(scene, 410));
        Assert.Equal(4 * one, Build(scene, 0).Length);
    }

    [Fact]
    public void Models_AreScaledTurnedAndMoved()
    {
        var profile = WithModel();
        var effect = Load("Emitter;{;life 1000;origin 9 0 0;angle 90 0 0;model models/test.md3;size;{;start 2;};}");
        var source = Prepare(effect, profile).Models[0].Parts[0].Vertices.Span[0];
        // Facing up is a pitch of -90, which the angle turns back.
        Near(2 * source.Position + new Vector3(0, 0, 9), Build(Scene(effect, profile), 0)[0].Position);

        var simulator = new EffectSimulator(Load("Emitter;{;life 1000;velocity 1 0 0;angle 90 0 0;angleDelta 0 45 0;model models/test.md3;}"));
        // Turning is measured in hundredths of a second.
        Near(new(MathF.Cos(MathF.PI / 4), MathF.Sin(MathF.PI / 4), 0), Samples(simulator, 100)[0].Sample.Axis.Forward);
    }

    [Fact]
    public void Models_ThatCannotLoadAreReported()
    {
        var effect = Load("Emitter;{;life 1000;model models/none.md3;};Emitter;{;life 1000;model models/a.glm;}");
        var materials = Prepare(effect);
        Assert.Contains(materials.Warnings, w => w.StartsWith("Model 'models/none.md3' cannot be shown."));
        Assert.Contains(materials.Warnings, w => w.StartsWith("Model 'models/a.glm' cannot be shown."));
        Assert.Empty(Build(Scene(effect), 0));
    }

    [Fact]
    public void Models_StopAtTheVertexLimit()
    {
        var effect = Load("Emitter;{;count 3;life 100;model a;}");
        var vertices = new EffectModelVertex[EffectScene.MaxVertices / 2];
        var materials = new EffectMaterials([new(VisibleFaces.Both, Array.Empty<PreparedPass>())], [[]], [])
        {
            Models = [new("a", [new("a", vertices, 0)], 1)], ModelsByPrimitive = [[0]]
        };
        var scene = new EffectScene(effect, materials, new(default, 5)) { ShowFloor = false };
        Assert.Equal(2 * vertices.Length, scene.Build(TimeSpan.Zero, new(), 1).Vertices.Length);
        Assert.True(scene.Truncated && scene.IsIncomplete);
        scene.Build(TimeSpan.FromMilliseconds(200), new(), 1);
        Assert.False(scene.IsIncomplete);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("flags setShaderTime;", 3)]
    public void Models_StartTheirMaterialWithTheCopy(string flags, int starts)
    {
        var effect = Load($"Emitter;{{;count 3;delay 0 300;spawnflags evenDistribution;life 1000;{flags}model models/test.md3;}}");
        var scene = new EffectScene(effect, Prepare(effect, WithModel()), new(default, 5)) { ShowFloor = false };
        var batches = scene.Build(TimeSpan.FromMilliseconds(400), new(), 1).Batches.ToArray();
        Assert.Equal(2 * starts, batches.Length);
        Assert.Equal(starts == 1 ? [0d] : [0d, 100, 200], batches.Select(b => b.Start.TotalMilliseconds).Distinct().Order());
    }

    [Fact]
    public void Decals_LieOnTheFloorAndFaceUp()
    {
        var effect = Load("Decal;{;origin 0 0 0;rotation 30;shader a;size;{;start 6;};}");
        Assert.Empty(Build(Scene(effect), 0));

        var vertices = Build(Scene(effect, ground: new(15)), 0);
        Assert.Equal(6, vertices.Length);
        foreach (var vertex in vertices)
        {
            Assert.Equal(-15, vertex.Position.Z, .01f);
            Assert.Equal(6 * MathF.Sqrt(2), new Vector2(vertex.Position.X, vertex.Position.Y).Length(), .01f);
        }
        for (int i = 0; i < 6; i += 3)
        {
            // As with sprites, the visible side is the one the corners go around clockwise.
            var facing = Vector3.Cross(vertices[i + 1].Position - vertices[i].Position, vertices[i + 2].Position - vertices[i].Position);
            Assert.True(facing.Z < 0);
        }

        // Too far away.
        Assert.Empty(Build(Scene(effect, ground: new(21)), 0));
        // Behind it, because the effect points away from the floor only when it is upright.
        Assert.Empty(Build(Scene(effect, ground: new(15, PointDown: true)), 0));
    }

    [Fact]
    public void Decals_StayUntilThereAreTooMany()
    {
        var effect = Load("Decal;{;count 60;shader a;size;{;start 6;};}\nDecal;{;count 60;delay 100;shader a;size;{;start 6;};}");
        var simulator = new EffectSimulator(effect, ground: new());
        Assert.Equal(60, At(simulator, 50).Length);
        var left = At(simulator, simulator.Duration.TotalMilliseconds);
        Assert.Equal(EffectSimulator.MaxDecals, left.Length);
        Assert.Equal(60, left.Count(p => p.Primitive == 1));
    }
}
