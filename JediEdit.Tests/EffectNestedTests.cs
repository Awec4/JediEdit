using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

/// <summary>Effects that start other effects, and what the floor does to them.</summary>
public sealed class EffectNestedTests
{
    private const string Spark = "Particle;{;life 100;}";

    private static int Count(EffectSimulator simulator, double milliseconds, string label) =>
        Samples(simulator, milliseconds).Count(s => s.Label == label);

    [Fact]
    public void Runner_StartsItsEffectAfterItsDelay()
    {
        var effect = Load("FxRunner;{;delay 200;origin 7 0 0;playfx sub/A;}", ("sub/a", "Particle;{;delay 50;life 100;origin 1 0 0;}"));
        Assert.Empty(effect.Problems);
        var simulator = new EffectSimulator(effect);
        Assert.Empty(At(simulator, 240));
        var (label, sample) = Assert.Single(Samples(simulator, 250));
        Assert.Equal("sub/a · Particle 1", label);
        Near(new(0, 0, 8), sample.Position);
        Assert.Single(At(simulator, 350));
        Assert.Empty(At(simulator, 360));
        Assert.True(simulator.Duration >= TimeSpan.FromMilliseconds(360));
        Assert.Empty(At(simulator, simulator.Duration.TotalMilliseconds));
    }

    [Fact]
    public void DeathEffect_StartsWhereTheCopyEnds()
    {
        var simulator = new EffectSimulator(Load("Particle;{;life 200;velocity 100 0 0;deathfx a;}", ("a", Spark)));
        Assert.Equal(["Particle 1"], Samples(simulator, 200).Select(s => s.Label));
        var (label, sample) = Assert.Single(Samples(simulator, 210));
        Assert.Equal("a · Particle 1", label);
        Near(new(0, 0, 20), sample.Position);
    }

    [Fact]
    public void Emitter_LeavesEffectsAlongItsWay()
    {
        var simulator = new EffectSimulator(Load("Emitter;{;life 1000;velocity 100 0 0;density 19.5;variance 0;emitfx a;}",
            ("a", "Particle;{;life 5000;}")));
        var trail = Samples(simulator, 1000).Where(s => s.Label != "Emitter 1").Select(s => s.Sample.Position.Z).ToArray();
        Assert.Equal(5, trail.Length);
        for (int i = 0; i < trail.Length; i++) Assert.Equal(20 * (i + 1), trail[i], .01f);
        // Without motion there is no trail.
        var still = new EffectSimulator(Load("Emitter;{;life 1000;emitfx a;}", ("a", Spark)));
        Assert.Equal(0, Count(still, 1000, "a · Particle 1"));
    }

    /// <summary>As in the game, the choice is made once for each copy.</summary>
    [Theory]
    [InlineData("Emitter;{;count 20;life 1000;velocity 100 0 0;density 19.5;variance 0;emitfx;[;a;b;];}")]
    [InlineData("Particle;{;count 20;life 3000;gravity -800;flags expensivePhysics;bounce 0.5;impactfx;[;a;b;];}")]
    public void EachCopyKeepsTheEffectItPicked(string text)
    {
        // Each copy's number is found by where it is.
        text = text.Replace("life", "origin 0 0 0 0 1000 1000;life");
        const string mark = "Particle;{;life 5000;}";
        var samples = Samples(new(Load(text, ("a", mark), ("b", mark)), ground: new(100)), 2900).Where(s => s.Label[0] is 'a' or 'b').ToList();
        var copies = samples.GroupBy(s => (MathF.Round(s.Sample.Position.X), MathF.Round(s.Sample.Position.Y))).ToList();
        Assert.Equal(20, copies.Count);
        Assert.All(copies, c => Assert.True(c.Count() > 1 && c.Select(s => s.Label).Distinct().Count() == 1));
        Assert.Equal(2, samples.Select(s => s.Label).Distinct().Count());
    }

    [Fact]
    public void HidingARunnerHidesWhatItStarted()
    {
        var scene = Scene(Load("FxRunner;{;playfx a;};Particle;{;life 100;}", ("a", "FxRunner;{;playfx b;}"), ("b", Spark)));
        Assert.Equal(12, Build(scene, 0).Length);
        scene.SetVisible(0, false);
        Assert.Equal(6, Build(scene, 0).Length);
        scene.SetVisible(1, false);
        Assert.Empty(Build(scene, 0));
    }

    [Fact]
    public void MissingEffectsAreReportedOnce()
    {
        var effect = Load("FxRunner;{;playfx none;};FxRunner;{;playfx effects/none.efx;};Particle;{;}");
        Assert.Equal(["FxRunner 1: Missing effect 'none'."], effect.Problems.ToArray());
        Assert.Contains(effect.Problems[0], Prepare(effect).Warnings);
        Assert.Single(At(new(effect), 0));
    }

    [Fact]
    public void Cycles_StopAtTheDepthLimitAndAreReported()
    {
        var effect = Load("FxRunner;{;playfx a;}", ("a", "Particle;{;life 50;};FxRunner;{;delay 10;playfx b;}"), ("b", "FxRunner;{;playfx a;}"));
        Assert.StartsWith("a → b → a starts itself again", Assert.Single(effect.Problems));
        var simulator = new EffectSimulator(effect);
        Assert.InRange(simulator.Duration.TotalMilliseconds, 100, 1000);
        Assert.Empty(At(simulator, simulator.Duration.TotalMilliseconds));
        Assert.Equal(0, simulator.PendingCount);
        // Depths 1, 3, 5 and 7 are a. The others are b.
        int particle = effect.AllPrimitives.IndexOf(effect.AllPrimitives.Single(p => p.Label == "a · Particle 1"));
        Assert.Equal(4, simulator.SpawnedBy(particle));
        Assert.Equal(1, simulator.Stopped);

        Assert.StartsWith("test → test starts itself again", Assert.Single(Load("Particle;{;deathfx test;}").Problems));
    }

    [Fact]
    public void WideChains_StayWithinTheStepLimit()
    {
        const string wide = "FxRunner;{;count 50;playfx a;}";
        var effect = Load(wide, ("a", "Particle;{;count 50;life 1000;};FxRunner;{;count 50;playfx a;}"));
        var simulator = new EffectSimulator(effect);
        Assert.InRange(simulator.Live.Length, 1, EffectSimulator.MaxLive);
        Assert.InRange(Enumerable.Range(0, effect.AllPrimitives.Length).Sum(simulator.SpawnedBy), 1, EffectSimulator.MaxCopiesPerStep);
        Assert.True(simulator.Dropped > 0);
    }

    [Fact]
    public void Load_UsesTheWinnerAndUnsavedEdits()
    {
        var profile = Profile(("test", "FxRunner;{;playfx a;}"), ("a", "Particle;{;life 100;}"));
        var winner = File("a", Spark, "z.pk3", 2);
        profile.AddFile(winner);
        profile.AddFile(File("a", "Particle;{;life 300;}", "b.pk3", 3));
        winner.ReplaceDocument(File("a", "Particle;{;life 700;}").Document);
        var effect = EffectLoader.Load(profile, profile.Files[0]);
        Assert.Equal(new(700), Assert.Single(effect.Nested).Primitives[0].Life);
    }

    [Theory]
    [InlineData("bounce 0.5", EffectFlags.UsePhysics)]
    [InlineData("min -1 -1 -1", EffectFlags.UsePhysics | EffectFlags.UseBBox)]
    [InlineData("max 1 1 1", EffectFlags.UsePhysics | EffectFlags.UseBBox)]
    [InlineData("impactfx a", EffectFlags.UsePhysics | EffectFlags.ImpactFx)]
    [InlineData("deathfx a", EffectFlags.DeathFx)]
    [InlineData("emitfx a", EffectFlags.EmitFx)]
    [InlineData("model a", EffectFlags.UseModel)]
    public void SomeKeysTurnFlagsOn(string line, EffectFlags expected) =>
        Assert.Equal(expected, Load($"Emitter;{{;{line};}}", ("a", Spark)).Primitives[0].Flags);

    // Falls 100 units in half a second.
    private const string Falling = "gravity -800;flags usePhysics expensivePhysics;";
    private static readonly EffectGround Ground = new(100);

    [Fact]
    public void Impact_HappensOncePerCrossing()
    {
        var effect = Load($"Particle;{{;life 3000;{Falling}bounce 0.5;impactfx a;}}", ("a", "Particle;{;life 5000;}"));
        var simulator = new EffectSimulator(effect, ground: Ground);
        const string hit = "a · Particle 1";
        Assert.Equal(0, Count(simulator, 490, hit));
        Assert.Equal(1, Count(simulator, 510, hit));
        Assert.Equal(1, Count(simulator, 1000, hit));
        Near(new(0, 0, -100), Samples(simulator, 1000).Single(s => s.Label == hit).Sample.Position);
        // It leaves the floor with 200 units a second and is back after half a second.
        Near(new(0, 0, -99 + 40 - 16), Samples(simulator, 700)[0].Sample.Position, .1f);
        Assert.Equal(2, Count(simulator, 1020, hit));
        // The next bounces keep a quarter and an eighth of the speed. The last one is too slow, so it stops.
        Assert.Equal(3, Count(simulator, 2900, hit));
        Near(new(0, 0, -99), Samples(simulator, 2900)[0].Sample.Position);
        Assert.InRange(simulator.Duration.TotalMilliseconds, 3000, EffectSimulator.MaxDuration.TotalMilliseconds);
    }

    [Theory]
    [InlineData("flags usePhysics expensivePhysics;impactfx a;", false, false)]
    [InlineData("flags usePhysics;", true, false)]
    [InlineData("flags expensivePhysics;", true, false)]
    [InlineData("flags usePhysics expensivePhysics paperPhysics;impactfx a;", true, false)]
    // impactfx turns usePhysics on.
    [InlineData("flags expensivePhysics;impactfx a;", true, true)]
    public void OnlyCollidesWithGroundAndPhysics(string text, bool ground, bool expected)
    {
        var simulator = new EffectSimulator(Load($"Particle;{{;life 1000;gravity -800;{text}}}", ("a", Spark)), ground: ground ? Ground : null);
        Assert.Equal(expected ? 1 : 0, Count(simulator, 510, "a · Particle 1"));
        float height = Samples(simulator, 1000)[0].Sample.Position.Z;
        if (expected) Assert.InRange(height, -100, -90);
        else Assert.Equal(-400, height, .1f);
    }

    [Fact]
    public void ImpactKills_SkipsTheDeathEffect()
    {
        string text = $"Particle;{{;life 3000;{Falling}flags impactKills;impactfx a;deathfx b;}}";
        var simulator = new EffectSimulator(Load(text, ("a", Spark), ("b", Spark)), ground: Ground);
        Assert.Equal(["a · Particle 1"], Samples(simulator, 510).Select(s => s.Label));
        Assert.Empty(At(simulator, 3010));
        Assert.Equal(["b · Particle 1"], Samples(new(simulator.Effect), 3010).Select(s => s.Label));
    }

    [Fact]
    public void BoxStopsAtItsLowerCorner()
    {
        var effect = Load($"Particle;{{;life 3000;{Falling}bounce 0;min -5 -5 -5;max 5 5 5;}}");
        Near(new(0, 0, -94), Assert.Single(Samples(new(effect, ground: Ground), 2000)).Sample.Position);
    }

    [Fact]
    public void TracedLine_StartsItsImpactOnTheFloor()
    {
        var effect = Load("Line;{;life 500;spawnflags org2fromTrace traceImpactFx;impactfx a;}", ("a", Spark));
        var hit = Samples(new(effect, ground: new(80, PointDown: true)), 0).ToDictionary(s => s.Label, s => s.Sample);
        Near(new(0, 0, -80), hit["Line 1"].End);
        Near(new(0, 0, -80), hit["a · Particle 1"].Position);
        Near(Vector3.UnitZ, hit["a · Particle 1"].Normal);
        Assert.Equal(["Line 1"], Samples(new(effect, ground: new(80)), 0).Select(s => s.Label));
        Assert.Equal(["Line 1"], Samples(new(effect), 0).Select(s => s.Label));
    }

    [Fact]
    public void ImpactLeavesADecal()
    {
        var simulator = new EffectSimulator(Load($"Particle;{{;life 600;{Falling}velocity 0 50 0;impactfx a;}}",
            ("a", "Decal;{;shader a;size;{;start 4;};}")), ground: Ground);
        var mark = Samples(simulator, simulator.Duration.TotalMilliseconds).Single();
        Assert.Equal("a · Decal 1", mark.Label);
        Assert.Equal(-100, mark.Sample.Position.Z, .01f);
        Assert.Equal(25, new Vector2(mark.Sample.Position.X, mark.Sample.Position.Y).Length(), .1f);
    }

    [Fact]
    public void SeekingBackGivesTheSameCopies()
    {
        var effect = Load($"Emitter;{{;count 6;life 800 1500;velocity 50 -90 -90 200 90 90;{Falling}bounce 0.6;impactfx a;deathfx a;emitfx a;}}",
            ("a", "Particle;{;count 2;life 100 300;velocity -10 -10 -10 10 10 10;};Decal;{;shader a;}"));
        var simulator = new EffectSimulator(effect, 5, ground: Ground);
        var copies = At(simulator, 900);
        Assert.NotEmpty(copies);
        At(simulator, 1400);
        Assert.Equal(copies, At(simulator, 900));
        Assert.Equal(copies, At(new(effect, 5, ground: Ground), 900));
        Assert.NotEqual(copies, At(new(effect, 6, ground: Ground), 900));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(42)]
    public void EverySecondRestoresTheSameStateAsForwardPlayback(int seed)
    {
        var effect = Load($"repeatDelay 180;Emitter;{{;life 800 1500;velocity 50 -90 -90 200 90 90;{Falling}bounce 0.6;impactfx a;deathfx a;emitfx a;}}",
            ("a", "Particle;{;delay 10 200;life 100 300;};Decal;{;shader a;}"));
        var replay = new EffectSimulator(effect, seed, repeat: true, ground: Ground);
        var rewind = new EffectSimulator(effect, seed, repeat: true, ground: Ground);
        rewind.Seek(EffectSimulator.MaxDuration);
        var times = Enumerable.Range(0, 30).SelectMany(second => new[] { second * 1000, second * 1000 + 70 });
        var expected = times.Select(time =>
        {
            var live = At(replay, time);
            return (time, live, replay.PendingCount, replay.Dropped, replay.Stopped,
                counts: effect.AllPrimitives.Select((_, i) => replay.SpawnedBy(i)).ToArray());
        }).ToArray();

        foreach (var state in expected.Reverse())
        {
            Assert.Equal(state.live, At(rewind, state.time));
            Assert.Equal((state.PendingCount, state.Dropped, state.Stopped),
                (rewind.PendingCount, rewind.Dropped, rewind.Stopped));
            Assert.Equal(state.counts, state.counts.Select((_, i) => rewind.SpawnedBy(i)));
        }
    }
}
