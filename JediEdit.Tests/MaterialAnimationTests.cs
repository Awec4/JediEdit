using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class MaterialAnimationTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private static CompiledMaterial Compile(string commands)
    {
        var bytes = Encoding.UTF8.GetBytes($"demo\n{{\n  {{\n{commands}\n  }}\n}}\n");
        var file = new GameFile(bytes, "demo.shader", null, null, 0);
        var material = MaterialCompiler.Compile(file.Document.FindBlock("demo")!);
        Assert.False(file.HasPendingEdits);
        Assert.Equal(bytes, file.ToBytes());
        return material;
    }

    private PreparedPass Prepare(string commands)
    {
        var material = Compile("map $whiteimage\n" + commands);
        Assert.Empty(material.Diagnostics);
        return MaterialCompiler.Prepare(Assert.Single(material.Passes), _profile.Textures);
    }

    [Fact]
    public void FrameBoundariesMissingImagesAndBackwardSeeksUseTheSameSnapshot()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            _profile.Settings.GameDirectory = dir.FullName;
            string path = Path.Combine(dir.FullName, "blue frame.png");
            File.WriteAllBytes(path, GameImageDecoder.EncodePng(1, 1, [0, 0, 255, 255]));
            var material = Compile("AnImMaP  2 $whiteimage \"blue frame.png\" missing // original");
            var surface = MaterialCompiler.Prepare(material, _profile.Textures, TestContext.Current.CancellationToken);
            var pass = surface.Passes.Span[0];
            File.Delete(path);
            Assert.Contains("Frame 3", pass.Diagnostic);
            Assert.Contains("missing", pass.Diagnostic);
            Assert.Equal(3, pass.Frames.Length);
            Assert.Same(pass.Image, pass.Sample(TimeSpan.FromTicks(4999999)).Image);
            var blue = pass.Sample(TimeSpan.FromSeconds(0.5)).Image;
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, blue.Rgba.ToArray());
            Assert.Same(pass.Frames.Span[2], pass.Sample(TimeSpan.FromSeconds(1)).Image);
            Assert.Same(pass.Image, pass.Sample(TimeSpan.FromSeconds(1.5)).Image);
            Assert.Same(blue, surface.Solo(0).Passes.Span[0].Sample(TimeSpan.FromSeconds(0.5)).Image);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Theory]
    [InlineData("animMap", TextureAddress.Repeat, 0)]
    [InlineData("clampAnimMap", TextureAddress.ClampToEdge, 0)]
    [InlineData("oneShotAnimMap", TextureAddress.Repeat, 2)]
    public void MapVariantsAndLongTimelines(string key, TextureAddress address, int last)
    {
        var material = Compile($"{key} 0.25 a b c");
        var pass = Assert.Single(material.Passes);
        Assert.Equal(address, pass.Address);
        var clock = new PlaybackClock(TimeSpan.FromSeconds(8));
        clock.SetDuration(material.Duration);
        Assert.Equal(TimeSpan.FromSeconds(12), clock.Duration);
        clock.Seek(TimeSpan.FromSeconds(9));
        Assert.Equal(2, pass.Animation!.FrameAt(clock.Position));
        Assert.Equal(last, pass.Animation.FrameAt(clock.Duration));
        clock.SetDuration(TimeSpan.FromSeconds(8));
        Assert.Equal(clock.Duration, clock.Position);
    }

    [Theory]
    [InlineData("animMap 0 a b")]
    [InlineData("animMap NaN a b")]
    [InlineData("animMap 2")]
    [InlineData("animMap -1 a")]
    [InlineData("animMap 1e-30 a")]
    public void InvalidAnimationsAreSkippedWithStageDiagnostics(string directive)
    {
        var material = Compile(directive);
        Assert.Empty(material.Passes);
        Assert.Contains("Stage 1", Assert.Single(material.Diagnostics));
    }

    [Fact]
    public void ModifierOrderAndNegativeScrollArePreserved()
    {
        var first = Prepare("tcMod scroll -0.5 1\nTcMoD  scale 2  3");
        var second = Prepare("tcMod scale 2 3\ntcMod scroll -0.5 1");
        var time = TimeSpan.FromSeconds(0.5);
        var uv = new Vector2(0.25f, 0.5f);
        Assert.Equal(new Vector2(2, 3), first.Sample(time).Transform(uv, default));
        Assert.Equal(new Vector2(1.25f, 2), second.Sample(time).Transform(uv, default));
        Assert.Equal(new Vector2(0.5f, 1.5f), first.Sample(TimeSpan.Zero).Transform(uv, default));
    }

    [Fact]
    public void RotationStretchTransformAndTurbulenceUseTheCorrectOrigins()
    {
        Vector2 At(string args, Vector2 uv, Vector3 position = default) =>
            Prepare("tcMod " + args).Sample(TimeSpan.FromSeconds(1)).Transform(uv, position);
        Assert.Equal(new Vector2(0.5f, 0), At("rotate 90", new(1, 0.5f)));
        Assert.Equal(new Vector2(0.75f), At("stretch sin 1 1 0.25 1", Vector2.One));
        Assert.Equal(Vector2.One, At("stretch sin 0 0 0 0", Vector2.One));
        Assert.Equal(new Vector2(12, 16), At("transform 1 2 3 4 5 6", new(1, 2)));
        Assert.Equal(new Vector2(0.5f, 0), At("turb 0 0.5 0 0", default, new(256, 0, 0)));
    }

    [Theory]
    [InlineData("sin", 1, -1)]
    [InlineData("triangle", 1, -1)]
    [InlineData("square", 1, -1)]
    [InlineData("sawtooth", 0.25, 0.75)]
    [InlineData("inverseSawtooth", 0.75, 0.25)]
    public void ColourAndAlphaHaveIndependentPhaseAndFrequency(string shape, float a, float b)
    {
        var pass = Prepare($"RgBgEn wave {shape} 0.5 0.5 0 1\nalphaGen wave {shape} 0.5 0.5 -0.75 2");
        var tint = pass.Sample(TimeSpan.FromSeconds(0.25)).Tint;
        Assert.Equal(new Vector4(new Vector3(0.5f + 0.5f * a), 0.5f + 0.5f * b), tint);
        Assert.Equal(tint, pass.Sample(TimeSpan.FromSeconds(1.25)).Tint);
    }

    [Fact]
    public void WavesAreClampedAndNoiseIsSeekable()
    {
        var pass = Prepare("rgbGen wave square 0 2 0 1\nalphaGen wave triangle 0 2 0 1");
        Assert.Equal(Vector4.One, pass.Sample(TimeSpan.FromSeconds(0.25)).Tint);
        Assert.Equal(Vector4.Zero, pass.Sample(TimeSpan.FromSeconds(0.75)).Tint);
        var noisy = Prepare("rgbGen wave noise 0.5 0.5 0 1\nalphaGen wave random 0 1 0 1");
        var first = noisy.Sample(TimeSpan.Zero).Tint;
        Assert.NotEqual(first.X, noisy.Sample(TimeSpan.FromSeconds(1)).Tint.X);
        Assert.Equal(first, noisy.Sample(TimeSpan.Zero).Tint);
    }

    [Fact]
    public void BadNumbersAndUnsupportedModifiersLeaveValidOperationsIntact()
    {
        var material = Compile("map $whiteimage\ntcMod rotate NaN\ntcMod entityTranslate\ntcMod scale 2 2\nalphaGen wave sin 1 0");
        Assert.Equal(3, material.Diagnostics.Count);
        Assert.Equal(1, Assert.Single(material.Passes).Modifiers.Length);
    }
}
