using System.IO.Compression;
using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class Rend2LightingTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private static CompiledMaterial Compile(string body, GameRenderer target = GameRenderer.Rend2, bool model = false)
    {
        var bytes = Encoding.UTF8.GetBytes($"gfx/demo\r\n{{\r\n{body}\r\n}}\r\n");
        var file = new GameFile(bytes, "example.shader", null, null, 0);
        var compiled = MaterialCompiler.Compile(file.Document.FindBlock("gfx/demo")!, model, target);
        Assert.Equal(bytes, file.ToBytes());
        return compiled;
    }

    private static StageLighting Lit(string directives) =>
        Assert.Single(Compile($"{{ map gfx/a\nrgbGen lightingDiffuse\n{directives}\n}}").Passes).Lighting!;

    private void Load(params string[] images)
    {
        string path = Path.Combine(_dir, Guid.NewGuid() + ".pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var image in images)
            {
                using var stream = zip.CreateEntry(image).Open();
                // One uncompressed 32-bit pixel. The name makes the pixels differ.
                stream.Write([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 32, 8, (byte)image.Length, 128, 128, 255]);
            }
        new FileService().LoadPk3(_profile, path);
    }

    private PreparedPass Prepare(string directives) => Assert.Single(MaterialCompiler.Prepare(
        Compile($"{{ map gfx/a.tga\nrgbGen lightingDiffuse\n{directives}\n}}"), _profile.Textures).Passes.ToArray());

    [Fact]
    public void OnlyRend2LightsStagesAndOnlyWhenTheyAskForIt()
    {
        const string lit = "{ map gfx/a\nrgbGen lightingDiffuse\n}";
        foreach (bool model in new[] { false, true })
        {
            Assert.Null(Compile(lit, GameRenderer.Classic, model).Passes[0].Lighting);
            Assert.Null(Compile(lit, GameRenderer.Vulkan, model).Passes[0].Lighting);
            var material = Compile(lit, model: model);
            Assert.Empty(material.Diagnostics);
            Assert.True(material.Passes[0].Lighting!.FindMaps);
            // The shader applies the light, so the light baked into model vertices must not count too.
            Assert.Equal(ColourSource.Identity, material.Passes[0].Rgb);
        }
        Assert.Null(Compile("{ map gfx/a\n}").Passes[0].Lighting);
        // One deformation disables per-pixel lighting. Two do not.
        const string deform = "deformVertexes wave 100 sin 0 1 0 1\n";
        Assert.Null(Compile(deform + lit).Passes[0].Lighting);
        Assert.NotNull(Compile(deform + deform + lit).Passes[0].Lighting);
    }

    [Fact]
    public void VertexColoursTintShapesButNotModels()
    {
        const string body = "{ map gfx/a\nrgbGen exactVertex\n}";
        Assert.Equal(ColourSource.Vertex, Compile(body).Passes[0].Rgb);
        Assert.Equal(ColourSource.Identity, Compile(body, model: true).Passes[0].Rgb);
        Assert.Contains("replaces baked map lighting", Assert.Single(Compile(body).Diagnostics));
    }

    [Theory]
    [InlineData("{ map gfx/a\n} { map $lightmap\nblendFunc filter\n}", 1)]
    [InlineData("{ map $lightmap\n} { map gfx/a\nblendFunc GL_ZERO GL_SRC_COLOR\n}", 2)]
    public void LightmapFoldsIntoItsDiffuseStage(string body, int stage)
    {
        var material = Compile(body);
        var pass = Assert.Single(material.Passes);
        Assert.Equal(stage, pass.Stage);
        Assert.NotNull(pass.Lighting);
        Assert.Equal(BlendMode.Opaque, pass.Blend);
        Assert.True(pass.WriteDepth);
        Assert.Contains(material.Diagnostics, d => d.Contains("replaces baked map lighting"));
        Assert.Equal(2, Compile(body, GameRenderer.Classic).Passes.Count);
    }

    [Fact]
    public void AnUnusualLightmapStopsTheSearchForMaps()
    {
        var material = Compile("{ map $lightmap\n} { map gfx/a\nblendFunc blend\nrgbGen lightingDiffuse\nnormalMap gfx/n\n}");
        Assert.Equal(2, material.Passes.Count);
        Assert.Null(material.Passes[0].Lighting);
        Assert.False(material.Passes[1].Lighting!.FindMaps);
        Assert.Equal("gfx/n", material.Passes[1].Lighting!.NormalMap);
    }

    [Fact]
    public void InputsFollowDirectiveOrder()
    {
        Assert.Equal(new Vector2(2, 3), Lit("NormalMap gfx/n\nnormalScale 2 3").NormalScale);
        Assert.Equal(new Vector2(2), Lit("normalMap gfx/n\nnormalScale 2").NormalScale);
        Assert.Equal(Vector2.One, Lit("normalScale 2 3\nnormalMap gfx/n").NormalScale);
        Assert.Equal(new Vector4(1, 1, 1, 0), Lit("roughness 0.5\nspecularMap gfx/s").SpecularScale);
        Assert.Equal(new Vector4(0.5f, 0.5f, 0.5f, 0.75f), Lit("specMap gfx/s\nspecularScale 0.5 0.25").SpecularScale);
        Assert.Equal(new Vector4(1, 0.2f, 0, 0.3f), Lit("rmoMap $whiteimage\nspecularScale 1 0.2 0\nroughness 0.3").SpecularScale);
        Assert.Equal(SpecularLayout.RoughnessMetalOcclusion, Lit("rmosMap gfx/s").Layout);
        Assert.Equal(SpecularLayout.MetalOcclusionRoughness, Lit("mosrMap gfx/s").Layout);
        Assert.Equal(SpecularLayout.OcclusionRoughnessMetal, Lit("ormsMap gfx/s").Layout);
    }

    [Fact]
    public void ReportsInputsThatHaveNoEffect()
    {
        string Note(string body) => Assert.Single(Compile(body).Diagnostics);
        Assert.Contains("skipped normalMap, rmoMap", Note("{ map gfx/a\nnormalMap gfx/n\nrmoMap gfx/r\n}"));
        Assert.Contains("ignores roughness", Note("{ map gfx/a\nrgbGen lightingDiffuse\nroughness 0.2\n}"));
        Assert.Contains("ignores gloss", Note("{ map gfx/a\nrgbGen lightingDiffuse\nrmoMap gfx/r\ngloss 0.2\n}"));
        Assert.Contains("ignores normalScale", Note("{ map gfx/a\nrgbGen lightingDiffuse\nnormalScale 2\n}"));
        Assert.Contains("without parallax", Note("{ map gfx/a\nrgbGen lightingDiffuse\nnormalHeightMap gfx/n\n}"));
        Assert.Contains("skipped bumpMap", Note("{ map gfx/a\nrgbGen lightingDiffuse\nbumpMap gfx/n\n}"));
        Assert.Empty(Compile("{ map gfx/a\nrgbGen lightingDiffuse\nrmoMap $whiteimage\nroughness 0.2\n}").Diagnostics);
    }

    [Fact]
    public void FindsMapsByNameInTheRenderersOrder()
    {
        Load("gfx/a.tga");
        var none = Prepare("");
        Assert.Null(none.Diagnostic);
        Assert.Null(none.Lighting!.Normal);
        Assert.Null(none.Lighting.Specular);
        Assert.Equal(new Vector4(0, 0.5f, 1, 1), none.Lighting.SpecularScale);
        Assert.Contains("no _nh or _n image", none.Lighting.Summary);

        Load("gfx/a_n.tga", "gfx/a_orm.tga");
        var maps = Prepare("");
        Assert.Null(maps.Diagnostic);
        Assert.Contains("gfx/a_n (found by name)", maps.Lighting!.Summary);
        Assert.Equal(SpecularLayout.OcclusionRoughnessMetal, maps.Lighting.Layout);
        Assert.Equal(new Vector4(1, 0.5f, 1, 1), maps.Lighting.SpecularScale);
        Assert.Equal(Vector2.One, maps.Lighting.NormalScale);

        Load("gfx/a_nh.tga", "gfx/a_rmo.tga");
        maps = Prepare("");
        Assert.Contains("gfx/a_nh", maps.Lighting!.Summary);
        Assert.Equal(SpecularLayout.RoughnessMetalOcclusion, maps.Lighting.Layout);
        Load("gfx/a_specGloss.tga");
        maps = Prepare("");
        Assert.Equal(SpecularLayout.SpecularGloss, maps.Lighting!.Layout);
        Assert.Equal(new Vector4(1, 1, 1, 0), maps.Lighting.SpecularScale);

        // Authored maps win over found ones.
        Load("gfx/other.tga");
        maps = Prepare("normalMap gfx/other\normMap gfx/other\nroughness 0.2");
        Assert.Same(maps.Lighting!.Normal, maps.Lighting.Specular);
        Assert.Equal(new Vector4(1, 0.5f, 1, 1), maps.Lighting.SpecularScale);
        Assert.DoesNotContain("found by name", maps.Lighting.Summary);
    }

    [Fact]
    public async Task MissingAuthoredMapsWarnAndStayNeutral()
    {
        Load("gfx/a.tga");
        var pass = Prepare("normalMap gfx/no_normal\nspecularMap gfx/no_specular");
        Assert.Contains("gfx/no_normal", pass.Diagnostic);
        Assert.Contains("gfx/no_specular", pass.Diagnostic);
        Assert.Null(pass.Lighting!.Normal);
        Assert.Null(pass.Lighting.Specular);
        Assert.Equal(SpecularLayout.Constant, pass.Lighting.Layout);
        Assert.Equal(new Vector4(0, 0.5f, 1, 1), pass.Lighting.SpecularScale);

        new FileService().LoadLooseFiles(_profile, [WriteText("shaders/t.shader",
            "gfx/m { { map gfx/a\nrgbGen lightingDiffuse\nnormalMap gfx/no_normal\nrmoMap $whiteimage\n} }\n")]);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.RebuildRowsAsync();
        var row = vm.Rows.Single(r => r.Extension == ".shader");
        await vm.TrySelectRowAsync(row);
        var issue = Assert.Single(vm.DiagnosticIssues, i => i.Message.Contains("Missing image"));
        Assert.Contains("gfx/no_normal", issue.Message);
        Assert.EndsWith("/ normalMap", issue.Location);

        // An ordinary .shader file previews as lit in Rend2 without edits.
        var preview = vm.OpenPreview()!.Material!.Value;
        Assert.Null(preview.Classic.Material.Passes[0].Lighting);
        Assert.NotNull(preview.Rend2.Material.Passes[0].Lighting);
        Assert.True(preview.Rend2.IsSelected);
        Assert.False(row.Entry.File.HasPendingEdits);
    }

    [Fact]
    public async Task ModelSurfaceWithoutAShaderIsLitAndListsFoundMaps()
    {
        Load("models/part.tga", "models/part_n.tga");
        string path = Path.Combine(_dir, "model.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var mesh = zip.CreateEntry("hilt.md3").Open()) mesh.Write(Md3ReaderTests.Fixture());
            using var skin = zip.CreateEntry("hilt.skin").Open();
            skin.Write("part_0,models/part.tga\npart_1,models/part.tga\n"u8);
        }
        new FileService().LoadPk3(_profile, path);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(_profile, null);
        vm.Path = "hilt.md3";
        vm.Active = true;
        await vm.Loading;
        Assert.False(vm.Preview!.IsLit);
        vm.Target = GameRenderer.Rend2;
        await vm.Loading;
        Assert.True(vm.Preview!.IsLit);
        Assert.Contains("models/part_n (found by name)", vm.Status);
        Assert.Equal("", vm.Preview.Warnings);
        Assert.All(vm.Preview.Vertices.ToArray(), v => Assert.Equal(1, v.Normal.Length(), 3));
    }

    private static PreviewVertex[] Quad(float left, float uLeft, float uRight) => [
        Corner(left, 1, uLeft, 0), Corner(left, 0, uLeft, 1), Corner(left + 1, 0, uRight, 1),
        Corner(left, 1, uLeft, 0), Corner(left + 1, 0, uRight, 1), Corner(left + 1, 1, uRight, 0)];

    private static PreviewVertex Corner(float x, float y, float u, float v) =>
        new(new(x, y, 0), Vector3.One, new(u, v), 1, Vector3.UnitZ);

    private static Vector4[] Tangents(PreviewVertex[] mesh, PreviewVertex[]? pose = null)
    {
        var space = new TangentSpace(mesh);
        space.Update(pose ?? mesh);
        return space.Tangents;
    }

    [Fact]
    public void MirroredUvsFlipTheTangentButKeepTheBitangentAlongV()
    {
        // The halves share the vertices at u = 1, so averaging across the seam would cancel their tangents.
        var mesh = Quad(-1, 0, 1).Concat(Quad(0, 1, 0)).ToArray();
        foreach (var vertices in new[] { mesh, mesh.Reverse().ToArray() })
        {
            var tangents = Tangents(vertices);
            for (int i = 0; i < tangents.Length; i++)
            {
                bool mirrored = (i < 6) != ReferenceEquals(vertices, mesh);
                var tangent = new Vector3(tangents[i].X, tangents[i].Y, tangents[i].Z);
                Assert.Equal(mirrored ? -Vector3.UnitX : Vector3.UnitX, tangent);
                // V grows downwards in both halves.
                Assert.Equal(-Vector3.UnitY, tangents[i].W * Vector3.Cross(vertices[i].Normal, tangent));
            }
        }
    }

    [Fact]
    public void DegenerateUvsUseANeighbourOrAnyDirectionOnTheSurface()
    {
        var flat = Quad(0, 0.5f, 0.5f);
        Assert.All(Tangents(flat), t => Assert.Equal(new Vector4(1, 0, 0, 1), t));
        // The collapsed triangle touches a mirrored quad and takes over its direction.
        var mesh = Quad(0, 1, 0);
        mesh = [.. mesh, mesh[0], mesh[0], mesh[1]];
        var tangents = Tangents(mesh);
        Assert.All(tangents, t => Assert.Equal(new Vector4(-1, 0, 0, 1), t));
        Assert.Equal(new Vector4(1, 0, 0, 1), Tangents([default, default, default])[0]);
    }

    [Fact]
    public void TangentsFollowThePose()
    {
        var mesh = Quad(0, 1, 0);
        var turn = Matrix4x4.CreateRotationY(MathF.PI / 2);
        var pose = mesh.Select(v => v with
        {
            Position = Vector3.Transform(v.Position, turn), Normal = Vector3.TransformNormal(v.Normal, turn)
        }).ToArray();
        Assert.All(Tangents(mesh, pose), t =>
        {
            Assert.Equal(0, Vector3.Distance(new(t.X, t.Y, t.Z), Vector3.UnitZ), 5);
            Assert.Equal(1, t.W);
        });
    }

    private sealed class Recorder : IGraphicsBackend
    {
        public PreviewFrame Frame { get; private set; }
        public string Name => "Recorder";
        public void Initialize() { }
        public void Draw(in PreviewFrame frame) => Frame = frame;
        public void Dispose() { }
    }

    [Fact]
    public void FramesCarryTheLightAndOnlyNeededTangents()
    {
        Load("gfx/a.tga", "gfx/a_n.tga");
        var session = new PreviewSession(PrototypeMesh.Create());
        var backend = new Recorder();
        session.Open(backend);
        var lit = MaterialCompiler.Prepare(Compile("{ map gfx/a\nrgbGen lightingDiffuse\n}"), _profile.Textures, TestContext.Current.CancellationToken);
        var plain = MaterialCompiler.Prepare(Compile("{ map gfx/a\n}"), _profile.Textures, TestContext.Current.CancellationToken);
        session.SetPreview(plain, PreviewShape.Sphere, false);
        session.Render(100, 100);
        Assert.True(backend.Frame.Tangents.IsEmpty);
        session.SetPreview(lit, PreviewShape.Sphere, false);
        session.SetLight(90, 0);
        session.Render(100, 100);
        var frame = backend.Frame;
        Assert.Equal(frame.Vertices.Length, frame.Tangents.Length);
        Assert.Equal(0, Vector3.Distance(frame.Light, Vector3.UnitX), 5);
        Assert.Equal(session.Camera.Eye, frame.Eye);
        for (int i = 0; i < frame.Vertices.Length; i++)
        {
            var tangent = frame.Tangents.Span[i];
            Assert.Equal(1, new Vector3(tangent.X, tangent.Y, tangent.Z).Length(), 3);
            Assert.Equal(-1, tangent.W);
            Assert.Equal(0, Vector3.Dot(new(tangent.X, tangent.Y, tangent.Z), frame.Vertices.Span[i].Normal), 3);
        }
        // Another shape needs new shared corners.
        session.SetPreview(lit, PreviewShape.Cube, false);
        session.Render(100, 100);
        Assert.Equal(36, backend.Frame.Tangents.Length);
        session.Close();
    }
}
