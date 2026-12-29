using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class StageStateTests
{
    private static GameFile Shader(string text) => new(Encoding.UTF8.GetBytes("gfx/demo\n{\n" + text + "\n}\n"),
        "demo.shader", null, null, 0);

    private static CompiledMaterial Compile(string state, string globals = "")
    {
        var file = Shader(globals + "\n{\nmap $whiteimage\n" + state + "\n}");
        return MaterialCompiler.Compile(file.Document.FindBlock("gfx/demo")!);
    }

    [Theory]
    [InlineData("add", BlendFactor.One, BlendFactor.One)]
    [InlineData("filter", BlendFactor.DestinationColour, BlendFactor.Zero)]
    [InlineData("bLeNd", BlendFactor.SourceAlpha, BlendFactor.InverseSourceAlpha)]
    [InlineData("GL_ONE   gl_zero", BlendFactor.One, BlendFactor.Zero)]
    [InlineData("GL_SRC_ALPHA\tGL_ONE", BlendFactor.SourceAlpha, BlendFactor.One)]
    [InlineData("GL_ONE_MINUS_DST_COLOR GL_SRC_COLOR", BlendFactor.InverseDestinationColour, BlendFactor.SourceColour)]
    [InlineData("GL_SRC_ALPHA_SATURATE GL_DST_ALPHA", BlendFactor.SourceAlphaSaturate, BlendFactor.DestinationAlpha)]
    public void BlendsControlImplicitDepthWrites(string value, BlendFactor src, BlendFactor dst)
    {
        var material = Compile("blendFunc " + value);
        Assert.Empty(material.Diagnostics);
        var pass = Assert.Single(material.Passes);
        Assert.Equal(new BlendMode(src, dst), pass.Blend);
        Assert.Equal(pass.Blend == BlendMode.Opaque, pass.WriteDepth);
        Assert.Equal(DepthComparison.LessOrEqual, pass.Depth);
        Assert.True(Compile("depthWrite\nblendFunc " + value).Passes[0].WriteDepth);
    }

    [Theory]
    [InlineData("GT0", AlphaTest.GreaterZero)]
    [InlineData("lt128", AlphaTest.Less128)]
    [InlineData("GE128", AlphaTest.AtLeast128)]
    [InlineData("GE192", AlphaTest.AtLeast192)]
    public void AlphaAndDepthTestsAreIndependent(string test, AlphaTest expected)
    {
        var material = Compile($"alphaFunc {test}\ndepthFunc disable\nblendFunc blend");
        var pass = Assert.Single(material.Passes);
        Assert.Equal(expected, pass.AlphaTest);
        Assert.Equal(DepthComparison.Disabled, pass.Depth);
        Assert.False(pass.WriteDepth);
    }

    [Theory]
    [InlineData("", VisibleFaces.Front)]
    [InlineData("cull front", VisibleFaces.Front)]
    [InlineData("cull BACK", VisibleFaces.Back)]
    [InlineData("cull backsided", VisibleFaces.Back)]
    [InlineData("cull none", VisibleFaces.Both)]
    [InlineData("cull twoSided", VisibleFaces.Both)]
    [InlineData("cull disable", VisibleFaces.Both)]
    public void FacesBelongToTheMaterial(string globals, VisibleFaces expected)
    {
        var material = Compile("", globals);
        Assert.Equal(expected, material.Faces);
        Assert.Empty(material.Diagnostics);
        Assert.True(material.Passes[0].WriteDepth);
    }

    [Fact]
    public void StaticColourGeneratorsSupportIndependentVertexAlphaAndConstants()
    {
        var vertex = Compile("rgbGen vertex").Passes[0];
        Assert.Equal(ColourSource.Vertex, vertex.Rgb);
        Assert.Equal(ColourSource.Vertex, vertex.Alpha);
        var exact = Compile("rgbGen exactVertex").Passes[0];
        Assert.Equal(ColourSource.Vertex, exact.Rgb);
        Assert.Equal(ColourSource.Identity, exact.Alpha);
        var inverted = Compile("alphaGen oneMinusVertex\nrgbGen oneMinusVertex").Passes[0];
        Assert.Equal(ColourSource.InverseVertex, inverted.Rgb);
        Assert.Equal(ColourSource.InverseVertex, inverted.Alpha);
        var tint = Compile("rgbGen const ( 0.25 0.5 1 )\nalphaGen const 0.75").Passes[0];
        Assert.Equal(new Vector4(0.25f, 0.5f, 1, 0.75f), tint.Tint);
        var alpha = Compile("rgbGen vertex\nalphaGen identity").Passes[0];
        Assert.Equal(ColourSource.Identity, alpha.Alpha);
    }

    [Fact]
    public void UnsupportedStateWarnsAndFallsBackLocally()
    {
        var material = Compile("blendFunc GL_SRC_COLOR GL_ONE\nalphaFunc unknown\nrgbGen wave invalid 0 1 0 1\ndepthFunc broken");
        Assert.Equal(4, material.Diagnostics.Count);
        Assert.All(material.Diagnostics, message => Assert.Contains("Stage 1", message));
        Assert.Equal(Compile("").Passes[0], material.Passes[0]);
    }

    [Fact]
    public void SoloKeepsTheAuthoredOrderAndDoesNotChangeTheDocumentOrPreparedPasses()
    {
        var file = Shader("""
            cull none
            {
                map $whiteimage
                rgbGen const ( 1 0 0 )
                blendFunc blend
                depthWrite
            }
            { videoMap intro.roq }
            {
                clampMap $whiteimage
                rgbGen const ( 0 0 1 )
                blendFunc blend
                depthFunc equal
            }
            """);
        var material = MaterialCompiler.Compile(file.Document.FindBlock("gfx/demo")!);
        var prepared = MaterialCompiler.Prepare(material, new GameProfile(new ProfileSettings()).Textures, TestContext.Current.CancellationToken);
        var stages = prepared.Passes.Span;
        Assert.Equal(2, stages.Length);
        Assert.Equal(1, stages[0].Definition.Stage);
        Assert.True(stages[0].Definition.WriteDepth);
        Assert.Equal(3, stages[1].Definition.Stage);
        Assert.False(stages[1].Definition.WriteDepth);
        Assert.Same(stages[0].Image, stages[1].Image);
        var solo = prepared.Solo(1);
        Assert.Equal(VisibleFaces.Both, solo.Faces);
        Assert.Equal(1, solo.Passes.Length);
        Assert.Equal(stages[1].Definition with { Depth = DepthComparison.LessOrEqual }, solo.Passes.Span[0].Definition);
        Assert.Equal(DepthComparison.Equal, prepared.Passes.Span[1].Definition.Depth);
        Assert.Equal(2, prepared.Passes.Length);
        Assert.Equal(file.RawBytes, file.ToBytes());
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public void CancelledPreparationDoesNotPublishPartialPasses()
    {
        var material = Compile("blendFunc add");
        var textures = new GameProfile(new ProfileSettings()).Textures;
        Assert.Throws<OperationCanceledException>(() =>
            MaterialCompiler.Prepare(material, textures, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void SyntheticVertexPaintIsIndependentOfTextureTiling()
    {
        foreach (var shape in Enum.GetValues<PreviewShape>())
        {
            var mesh = PreviewGeometry.Create(shape);
            var tiled = PreviewGeometry.Create(shape, true);
            Assert.True(mesh.Select(v => v.Color).Distinct().Count() > 1);
            Assert.True(mesh.Select(v => v.Alpha).Distinct().Count() > 1);
            Assert.Equal(mesh.Select(v => (v.Color, v.Alpha)), tiled.Select(v => (v.Color, v.Alpha)));
        }
    }
}
