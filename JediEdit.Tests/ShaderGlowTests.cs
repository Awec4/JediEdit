using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class ShaderGlowTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private static CompiledMaterial Compile(string body)
    {
        var bytes = Encoding.UTF8.GetBytes($"gfx/demo\r\n{{\r\n{body}\r\n}}\r\n");
        var file = new GameFile(bytes, "example.shader", null, null, 0);
        var compiled = MaterialCompiler.Compile(file.Document.FindBlock("gfx/demo")!);
        Assert.Equal(bytes, file.ToBytes());
        Assert.False(file.HasPendingEdits);
        return compiled;
    }

    [Fact]
    public void GlowFollowsStageSelectionAndCanBeComparedWithoutEditing()
    {
        var material = Compile("""
            { map $whiteimage }
            {
                map $whiteimage
                GlOw // keep
                alphaFunc GE128
                depthFunc equal
                blendFunc add
            }
            """);
        Assert.Empty(material.Diagnostics);
        Assert.False(material.Passes[0].Glow);
        var pass = material.Passes[1];
        Assert.True(pass.Glow);
        Assert.Equal(AlphaTest.AtLeast128, pass.AlphaTest);
        Assert.Equal(BlendMode.Add, pass.Blend);
        var surface = MaterialCompiler.Prepare(material, _profile.Textures, TestContext.Current.CancellationToken);
        Assert.True(surface.HasGlow);
        Assert.False(surface.Solo(0).HasGlow);
        Assert.True(surface.Solo(1).HasGlow);
        var disabled = surface with { GlowEnabled = false };
        Assert.False(disabled.HasGlow);
        Assert.False(disabled.Solo(1).HasGlow);
        Assert.True(surface.HasGlow);
        Assert.Same(pass, disabled.Passes.Span[1].Definition);
    }

    [Fact]
    public void FallbackFramesNeverEmitPlaceholderColours()
    {
        var material = Compile("{\nanimMap 1 $whiteimage missing $lightmap\n glow\n}");
        var surface = MaterialCompiler.Prepare(material, _profile.Textures, TestContext.Current.CancellationToken);
        var pass = surface.Passes.Span[0];
        Assert.True(pass.EmitsGlow(pass.Sample(TimeSpan.Zero).Image));
        Assert.False(pass.EmitsGlow(pass.Sample(TimeSpan.FromSeconds(1)).Image));
        Assert.False(pass.EmitsGlow(pass.Sample(TimeSpan.FromSeconds(2)).Image));
        Assert.Contains("missing", pass.Diagnostic);
        Assert.Contains("$lightmap", pass.Diagnostic);
    }

    [Fact]
    public void UnsupportedSpritesDoNotPaintThePreviewOrRenumberLaterStages()
    {
        var material = Compile("""
            DeformVertexes   wave 10 sin 0 1 0 1
            deform autoSprite2
            { map $whiteimage }
            {
                map gfx/grass
                surfaceSprites vertical 8 12 16 512
                ssWind 3
                glow
            }
            {
                map $LIGHTMAP
                tcGen lightmap
                blendFunc filter
            }
            """);
        Assert.Equal(new[] { 1, 3 }, material.Passes.Select(p => p.Stage));
        Assert.Contains(material.Diagnostics, s => s.Contains("DeformVertexes wave 10 sin"));
        Assert.Contains(material.Diagnostics, s => s.Contains("deform autoSprite2"));
        Assert.Contains(material.Diagnostics, s => s.Contains("Stage 2") && s.Contains("surfaceSprites vertical"));
        Assert.Contains(material.Diagnostics, s => s.Contains("Stage 2") && s.Contains("ssWind 3"));
        Assert.Contains(material.Diagnostics, s => s.Contains("Stage 3") && s.Contains("$LIGHTMAP"));
        Assert.Contains(material.Diagnostics, s => s.Contains("Stage 3") && s.Contains("tcGen lightmap"));
        var surface = MaterialCompiler.Prepare(material, _profile.Textures, TestContext.Current.CancellationToken);
        Assert.False(surface.HasGlow);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, surface.Passes.Span[1].Image.Rgba.ToArray());
    }

    [Theory]
    [InlineData("fogParms ( 1 1 1 ) 128")]
    [InlineData("skyparms env/test - -")]
    [InlineData("q3map_sun 1 1 1 120 60 45")]
    [InlineData("surfaceparm sky")]
    [InlineData("portal")]
    public void MapSceneDirectivesAreIdentifiedWithoutDroppingRegularPasses(string directive)
    {
        var material = Compile($"{directive}\n{{\nmap $whiteimage\ntexGen texture\n}}");
        Assert.Contains(directive, Assert.Single(material.Diagnostics));
        Assert.Single(material.Passes);
    }

    [Fact]
    public void SpriteOnlyMaterialsExplainWhyThereIsNoPreview()
    {
        var material = Compile("{\nmap grass\nSurfaceSprites vertical 8 12 16 512\n}");
        Assert.Empty(material.Passes);
        Assert.Contains("SurfaceSprites", Assert.Single(material.Diagnostics));
    }
}
