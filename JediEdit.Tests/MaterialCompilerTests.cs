using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class MaterialCompilerTests
{
    [Fact]
    public void CompilerSnapshotsOrderedPassesWithoutRewritingUnsupportedStages()
    {
        const string text = """
            gfx/test
            {
                qer_editorimage other
                { MaP "Gfx/Check" }
                { videoMap intro.roq }
                { CLAMPMAP gfx/check }
                { map }
            }
            """;
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "test.shader", null, null, 0);
        var block = file.Document.FindBlock("gfx/test")!;
        var material = MaterialCompiler.Compile(block);
        Assert.Equal("gfx/test", material.Name);
        Assert.Equal(new MaterialPass(1, "Gfx/Check", TextureAddress.Repeat, TextureUsage.SrgbColor), material.Passes[0]);
        Assert.Equal(new MaterialPass(3, "gfx/check", TextureAddress.ClampToEdge, TextureUsage.SrgbColor), material.Passes[1]);
        Assert.Equal(2, material.Passes.Count);
        Assert.Contains(material.Diagnostics, d => d.Contains("Stage 2"));
        Assert.Contains(material.Diagnostics, d => d.Contains("Stage 4"));
        Assert.Equal(file.RawBytes, file.ToBytes());
        Assert.False(file.HasPendingEdits);
        block.Children.Clear();
        Assert.Equal(2, material.Passes.Count);
    }

    [Fact]
    public void WrapAndClampShareCheckerboardPixelsButKeepIndependentSampling()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            byte[] rgba = [255,0,0,255, 0,255,0,255, 0,255,0,255, 255,0,0,255];
            File.WriteAllBytes(Path.Combine(dir.FullName, "check.png"), GameImageDecoder.EncodePng(2, 2, rgba));
            var profile = new GameProfile(new ProfileSettings { GameDirectory = dir.FullName });
            var file = new GameFile(Encoding.UTF8.GetBytes("test { { map check } { clampMap check.png } }"),
                "test.shader", null, null, 0);
            profile.AddFile(file);
            var passes = MaterialCompiler.Compile(profile.Shaders.Resolve("test")!.ResolveBlock()!).Passes;
            var repeat = MaterialCompiler.Prepare(passes[0], profile.Textures);
            var clamp = MaterialCompiler.Prepare(passes[1], profile.Textures);
            Assert.Null(repeat.Diagnostic);
            Assert.Equal(rgba, repeat.Image.Rgba.ToArray());
            Assert.Same(repeat.Image, clamp.Image);
            Assert.Equal(TextureAddress.Repeat, repeat.Definition.Address);
            Assert.Equal(TextureAddress.ClampToEdge, clamp.Definition.Address);
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Theory]
    [InlineData("gfx/absent")]
    [InlineData("../invalid")]
    [InlineData("$lightmap")]
    public void UnavailableImagesIdentifyTheAuthoredPath(string path)
    {
        var textures = new GameProfile(new ProfileSettings()).Textures;
        var pass = new MaterialPass(1, path, TextureAddress.ClampToEdge, TextureUsage.SrgbColor);
        var prepared = MaterialCompiler.Prepare(pass, textures);
        Assert.Contains(path, prepared.Diagnostic);
        Assert.False(prepared.Image.Rgba.IsEmpty);
        var white = MaterialCompiler.Prepare(pass with { Path = "$WhiteImage" }, textures);
        Assert.Null(white.Diagnostic);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, white.Image.Rgba.ToArray());
    }

    [Theory]
    [InlineData(PreviewShape.Plane)]
    [InlineData(PreviewShape.Sphere)]
    [InlineData(PreviewShape.Cube)]
    public void TrianglesFaceOutwardAndTilingOnlyChangesUVs(PreviewShape shape)
    {
        var mesh = PreviewGeometry.Create(shape);
        var tiled = PreviewGeometry.Create(shape, true);
        Assert.NotEmpty(mesh);
        Assert.Equal(0, mesh.Length % 3);
        Assert.Equal(mesh.Length, tiled.Length);
        for (int i = 0; i < mesh.Length; i += 3)
        {
            var a = mesh[i].Position;
            var normal = Vector3.Cross(mesh[i + 1].Position - a, mesh[i + 2].Position - a);
            Assert.True(Vector3.Dot(normal, shape == PreviewShape.Plane ? Vector3.UnitZ : a) > 0);
        }
        for (int i = 0; i < mesh.Length; i++)
        {
            var uv = mesh[i].UV;
            Assert.InRange(uv.X, 0, 1);
            Assert.InRange(uv.Y, 0, 1);
            Assert.Equal(mesh[i].Position, tiled[i].Position);
            Assert.Equal(uv * 2 - new Vector2(0.5f), tiled[i].UV);
        }
        Assert.Contains(tiled, v => v.UV.X < 0);
        Assert.Contains(tiled, v => v.UV.Y > 1);
    }
}
