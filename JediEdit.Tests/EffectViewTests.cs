using System.Numerics;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

/// <summary>What the camera shows of an effect before the user moves it.</summary>
public sealed class EffectViewTests
{
    /// <summary>How much of the window the effect fills over its whole life. 1 touches the edges.</summary>
    private static (float Largest, Vector2 Middle) Fill(EffectDefinition effect, float aspect = 1, EffectGround? ground = null)
    {
        var scene = new EffectScene(effect, Prepare(effect), EffectView.Find(effect, ground: ground), ground: ground) { ShowFloor = false };
        var camera = new OrbitCamera { FitWidth = true };
        var (min, max) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        for (var time = TimeSpan.Zero; time <= scene.Duration; time += TimeSpan.FromMilliseconds(20))
        {
            foreach (var vertex in scene.Build(time, camera, aspect).Vertices.Span)
            {
                var clip = Vector4.Transform(vertex.Position, camera.ViewProjection(aspect));
                Assert.True(clip.W > 0);
                var point = new Vector2(clip.X, clip.Y) / clip.W;
                (min, max) = (Vector2.Min(min, point), Vector2.Max(max, point));
            }
        }

        var size = (max - min) / 2;
        return (Math.Max(size.X, size.Y), (min + max) / 2);
    }

    [Theory]
    [InlineData("Particle;{;life 500;size;{;start 3;end 3;};}")]
    [InlineData("Particle;{;life 500;size;{;start 0.4;end 0.4;};}")]
    [InlineData("Particle;{;life 500;size;{;start 900;end 900;};}")]
    [InlineData("Particle;{;life 500;delay 5000;origin 300 200 -100;size;{;start 40;end 40;};}")]
    [InlineData("Particle;{;life 5000;velocity 100 0 0;}")]
    [InlineData("Particle;{;life 5000;velocity 0 2000 0;}")]
    [InlineData("Line;{;life 500;origin2 6000 0 0;size;{;start 20;end 20;};}")]
    [InlineData("Line;{;life 500;origin2 0 -400 0;}")]
    [InlineData("Cylinder;{;life 500;length;{;start 90;end 90;};size;{;start 30;end 30;};size2;{;start 5;end 5;};}")]
    [InlineData("Particle;{;count 200;life 500;origin -80 -80 -80 80 80 80;size;{;start 5;end 5;};}")]
    public void EveryEffectFillsAboutTheSamePart(string text)
    {
        var (largest, middle) = Fill(Load(text));
        Assert.InRange(largest, .6f, 1);
        Assert.InRange(middle.Length(), 0, .25f);
    }

    [Fact]
    public void NarrowWindowsShowTheWholeEffect()
    {
        var effect = Load("Particle;{;life 500;size;{;start 40;end 40;};}");
        Assert.InRange(Fill(effect, .4f).Largest, .7f, .9f);
        Assert.InRange(Fill(effect, 3).Largest, .7f, .9f);
    }

    [Fact]
    public void FloorMovesTheView()
    {
        var effect = Load("Particle;{;life 3000;gravity -800;flags usePhysics expensivePhysics;}");
        Assert.InRange(Fill(effect, ground: new(100)).Largest, .6f, .95f);
        Assert.True(EffectView.Find(effect).Distance > 5 * EffectView.Find(effect, ground: new(100)).Distance);
    }

    [Fact]
    public void LightsOnlyCountAlone()
    {
        const string light = "Light;{;life 500;size;{;start 1000;end 1000;};}", spark = "Particle;{;life 500;}";
        Assert.Equal(EffectView.Find(Load(spark)), EffectView.Find(Load(light + "\n" + spark)));
        Assert.InRange(EffectView.Find(Load(light)).Distance, 500, 1500);
        Assert.Equal(new(default, 100), EffectView.Find(Load("Sound;{;}")));
    }
}
