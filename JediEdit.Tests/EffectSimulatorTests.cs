using System.Text;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

/// <summary>Timing read from effect files, and which copies exist at a time.</summary>
public sealed class EffectSimulatorTests
{
    private const string Random = """
        repeatDelay 200
        Particle
        {
            count 5 20
            life 40 400
            delay 0 500
        }
        Tail
        {
            count 8
            life 100 300
            delay 50 250
        }
        """;

    private static EffectDefinition Read(string text) => EffectReader.Read(
        new GameFile(Encoding.UTF8.GetBytes(text), "effects/test.efx", null, null, 0).Document);

    private static EffectSimulator Simulate(string text, int seed = 0, bool repeat = false) => new(Read(text), seed, repeat);

    private static EffectParticle[] At(EffectSimulator simulator, double milliseconds)
    {
        simulator.Seek(TimeSpan.FromMilliseconds(milliseconds));
        return simulator.Live.ToArray();
    }

    [Fact]
    public void MissingValuesUseTheGameDefaults()
    {
        var effect = Read("Particle\n{\n}\nUnknown\n{\n}\nsound\n{\n}\n");
        Assert.Equal(300, effect.RepeatDelay);
        Assert.Equal(["Particle 1", "Sound 2"], effect.Primitives.Select(p => p.Label));
        var first = effect.Primitives[0];
        Assert.Equal((new EffectRange(1, 1), new EffectRange(50, 50), new EffectRange(0, 0), false),
            (first.Count, first.Life, first.Delay, first.EvenDistribution));
    }

    [Fact]
    public void ValuesAreReadAsTheGameReadsThem()
    {
        var primitive = Assert.Single(Read("""
            Particle
            {
                COUNT 2
                count 3.5 1
                count none
                life 100ms
                delay
                [
                    20 -5
                    900
                ]
                spawnFlags orgOnSphere evenDistribution
                spawnFlag cheapOrgCalc
            }
            """).Primitives);
        Assert.Equal(new EffectRange(3.5f, 1), primitive.Count);
        Assert.Equal(new EffectRange(100, 100), primitive.Life);
        Assert.Equal(new EffectRange(20, -5), primitive.Delay);
        Assert.True(primitive.EvenDistribution);
    }

    [Theory]
    [InlineData("repeatDelay 120", 120)]
    [InlineData("repeatDelay \"80.9 x\"", 80)]
    [InlineData("repeatDelay x", 0)]
    [InlineData("repeatDelay 99999999999", int.MaxValue)]
    [InlineData("other 1\nrepeatDelay 120", 300)]
    public void RepeatDelayOnlyCountsAsTheFirstKey(string text, int expected) =>
        Assert.Equal(expected, Read(text + "\nParticle\n{\n}\n").RepeatDelay);

    [Fact]
    public void PrimitivesBeyondTheGameLimitAreLeftOut() =>
        Assert.Equal(24, Read(string.Concat(Enumerable.Repeat("Light\n{\n}\n", 30))).Primitives.Length);

    [Fact]
    public void ACopyLivesFromItsDelayToTheEndOfItsLife()
    {
        var simulator = Simulate("Particle\n{\ndelay 95\nlife 50\n}\n");
        Assert.Empty(At(simulator, 90));
        Assert.Equal(1, simulator.PendingCount);
        var particle = Assert.Single(At(simulator, 100));
        Assert.Equal((100, 150, 5), (particle.Start, particle.End, particle.Late));
        Assert.Equal(particle, Assert.Single(At(simulator, 159.9)));
        Assert.Empty(At(simulator, 160));
        Assert.True(simulator.Duration >= TimeSpan.FromMilliseconds(160));
        Assert.Empty(At(simulator, simulator.Duration.TotalMilliseconds));
    }

    [Fact]
    public void NegativeTimesStartAtOnceOrNeverShow()
    {
        var simulator = Simulate("Particle\n{\ndelay -30\nlife 0\n}\nParticle\n{\nlife -1\n}\nParticle\n{\ncount -4\n}\n");
        var particle = Assert.Single(simulator.Live.ToArray());
        Assert.Equal((0, 0, 0, 30), (particle.Primitive, particle.Start, particle.End, particle.Late));
        Assert.Equal([1, 1, 0], Enumerable.Range(0, 3).Select(simulator.SpawnedBy));
    }

    [Fact]
    public void EvenDistributionSpreadsCopiesFromTheStart()
    {
        var simulator = Simulate("Particle\n{\ncount 4\ndelay 100 500\nlife 1000\nspawnFlags evenDistribution\n}\n");
        Assert.Equal([0, 100, 200, 300], At(simulator, 900).Select(p => p.Start));
    }

    [Fact]
    public void SoundsAndRunnersOnlyTrigger()
    {
        var simulator = Simulate("Sound\n{\nlife 5000\n}\nFxRunner\n{\ndelay 20\ncount 3\n}\nCameraShake\n{\n}\nDecal\n{\n}\nLight\n{\n}\nFlash\n{\n}\n");
        Assert.Equal([4, 5], At(simulator, 20).Select(p => p.Primitive));
        Assert.Equal([1, 3, 1, 1, 1, 1], Enumerable.Range(0, 6).Select(simulator.SpawnedBy));
    }

    [Fact]
    public void RandomValuesStayInTheirRange()
    {
        var simulator = Simulate("Particle\n{\ncount 200\nlife 900 700\ndelay 300 100\n}\n");
        var live = At(simulator, 400);
        Assert.Equal(200, live.Length);
        Assert.All(live, p => Assert.InRange(p.Start - p.Late, 100, 300));
        Assert.All(live, p => Assert.InRange(p.End - p.Start, 700, 900));
        Assert.True(live.Select(p => p.Start).Distinct().Count() > 10);
        Assert.Equal(200, live.Select(p => p.Seed).Distinct().Count());
        for (int seed = 0; seed < 50; seed++)
            Assert.InRange(Simulate("Particle\n{\ncount 2 5\n}\n", seed).Live.Length, 2, 5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestartAndSeekReproduceTheSameSamples(bool repeat)
    {
        double[] times = [0, 10, 130, 250, 490, 730, 1500];
        var forward = Simulate(Random, 7, repeat);
        var samples = times.Select(t => At(forward, t)).ToArray();
        Assert.Contains(samples, s => s.Length > 1);

        var other = Simulate(Random, 7, repeat);
        foreach (int i in new[] { 5, 1, 6, 3, 0, 4, 2 }) Assert.Equal(samples[i], At(other, times[i]));

        forward.Restart();
        Assert.Equal(TimeSpan.Zero, forward.Time);
        for (int i = 0; i < times.Length; i++) Assert.Equal(samples[i], At(forward, times[i]));
        Assert.NotEqual(samples[3], At(Simulate(Random, 8, repeat), times[3]));
    }

    [Fact]
    public void SamplesDoNotDependOnTheFrameRate()
    {
        var smooth = Simulate(Random, 3);
        for (double time = 0; time < 300; time += 16.67) smooth.Seek(TimeSpan.FromMilliseconds(time));
        Assert.Equal(At(Simulate(Random, 3), 300), At(smooth, 300));
    }

    [Fact]
    public void ChangingOnePrimitiveLeavesTheOthersAlone()
    {
        var before = At(Simulate(Random, 5), 200).Where(p => p.Primitive == 1);
        var after = At(Simulate(Random.Replace("count 5 20", "count 90"), 5), 200).Where(p => p.Primitive == 1);
        Assert.NotEmpty(before);
        Assert.Equal(before, after);
    }

    [Fact]
    public void RepeatPlaysAgainAfterTheDelay()
    {
        const string text = "repeatDelay 100\nParticle\n{\nlife 30\n}\n";
        var once = Simulate(text);
        Assert.Empty(At(once, 100));
        var repeated = Simulate(text, repeat: true);
        Assert.Equal(EffectSimulator.MaxDuration, repeated.Duration);
        Assert.Equal(0, Assert.Single(At(repeated, 30)).Start);
        Assert.Empty(At(repeated, 90));
        Assert.Equal(100, Assert.Single(At(repeated, 100)).Start);
        At(repeated, 1000);
        Assert.Equal(11, repeated.SpawnedBy(0));
    }

    [Theory]
    [InlineData("life 1e9")]
    [InlineData("life 1e9\ndelay 10 1e9")]
    [InlineData("life 0\ndelay 0 20")]
    [InlineData("life 1e9\ndelay 0 1e9\nspawnFlags evenDistribution")]
    public void ExtremeCountsStayWithinTheLimits(string values)
    {
        string primitive = $"Particle\n{{\ncount 1e30\n{values}\n}}\n";
        var simulator = Simulate("repeatDelay -5\n" + string.Concat(Enumerable.Repeat(primitive, 24)), repeat: true);
        for (int time = 0; time <= 500; time += 50)
        {
            Assert.InRange(At(simulator, time).Length, 0, EffectSimulator.MaxLive);
            Assert.InRange(simulator.PendingCount, 0, EffectSimulator.MaxPending);
        }

        Assert.True(simulator.Dropped > int.MaxValue);
        simulator.Seek(TimeSpan.MaxValue);
        Assert.Equal(EffectSimulator.MaxDuration, simulator.Time);
        simulator.Seek(TimeSpan.MinValue);
        Assert.Equal(TimeSpan.Zero, simulator.Time);
    }

    [Fact]
    public void AnEffectWithoutPrimitivesIsEmpty()
    {
        var simulator = Simulate("// nothing\n");
        Assert.True(simulator.Duration > TimeSpan.Zero);
        Assert.Empty(At(simulator, 100));
    }

    [Fact]
    public void TheSharedClockLoopsAnEffectWithTheSameSamples()
    {
        var simulator = Simulate(Random, 2);
        var clock = new PlaybackClock(simulator.Duration);
        clock.Seek(TimeSpan.FromMilliseconds(120));
        simulator.Seek(clock.Position);
        var sample = simulator.Live.ToArray();
        clock.Seek(simulator.Duration);
        simulator.Seek(clock.Position);
        Assert.Empty(simulator.Live.ToArray());
        clock.Seek(TimeSpan.FromMilliseconds(120));
        simulator.Seek(clock.Position);
        Assert.Equal(sample, simulator.Live.ToArray());
    }
}
