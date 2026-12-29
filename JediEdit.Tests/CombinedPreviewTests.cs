using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class CombinedPreviewTests : TempFolderTests
{
    private const string Particle = "Particle\n{\n life 1000\n shaders\n [\n textures/test0\n ]\n}\n";
    private const string Shader = "textures/test0 { { map $whiteimage } }\n";

    private GameProfile Profile()
    {
        var profile = new GameProfile(new ProfileSettings { GameDirectory = _dir });
        profile.AddFile(new(Encoding.ASCII.GetBytes(Shader), "shaders/test.shader", null, null, 0));
        profile.AddFile(new(Encoding.ASCII.GetBytes(Particle), "effects/test.efx", null, null, 0));
        return profile;
    }

    private void Weapon() => File.WriteAllBytes(Path.Combine(_dir, "weapon.md3"), Md3ReaderTests.Fixture("tag_flash"));

    [Theory]
    [InlineData("weapon.md3", "weapon_default.skin", "Part_1")]
    [InlineData("weapon.glm", "weapon.skin", "cover")]
    public async Task ShaderGeometryMatchesAutomaticSkinVisibilityAndFit(string path, string skin, string hidden)
    {
        Weapon();
        File.WriteAllBytes(Path.Combine(_dir, "weapon.glm"),
            Glm("static", Mesh("body", default), Mesh("cover", Vector3.UnitX * 10)));
        File.WriteAllText(Path.Combine(_dir, skin), $"{hidden},*off\n");
        var profile = Profile();
        var vm = new ModelPreviewViewModel();
        vm.SetContext(profile, null, active: true);
        vm.Path = path;
        await vm.Loading;
        var model = Assert.IsType<ModelPreviewScene>(vm.Preview);
        var geometry = ModelPreviewScene.ShaderGeometry(new(profile), path, TestContext.Current.CancellationToken);
        Assert.Single(model.Surfaces);
        Assert.Equal(model.Surfaces.ToArray(), geometry.Surfaces.ToArray());
        Assert.Equal(model.Vertices.ToArray(), geometry.Vertices.ToArray());
    }

    [Fact]
    public async Task EffectSettingsRefreshAnInjectedModelWithoutACachedMesh()
    {
        var scene = ModelPreviewScene.Create(Md3Reader.Read(Md3ReaderTests.Fixture("tag_flash"), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        var vm = new ModelPreviewViewModel((_, _, _) => Task.FromResult(scene));
        vm.SetContext(Profile(), null, active: true);
        vm.Path = "weapon.md3";
        await vm.Loading;
        vm.TestEffects = true;
        vm.FlashPath = "effects/test.efx";
        await vm.Loading;
        Assert.NotNull(vm.Preview!.Effects?.Burst);
        vm.TestEffects = false;
        await vm.Loading;
        Assert.Null(vm.Preview!.Effects);
    }

    [Fact]
    public async Task EnablingEffectsRetriesAFailedLoad()
    {
        var vm = new ModelPreviewViewModel();
        vm.SetContext(Profile(), null, active: true);
        vm.Path = "weapon.md3";
        await vm.Loading;
        Assert.Null(vm.Preview);
        Weapon();
        vm.TestEffects = true;
        await vm.Loading;
        Assert.NotNull(vm.Preview);
    }

    [Fact]
    public async Task SharedShaderEditAndRevertRefreshWeaponAndBothEffectsWithoutWritingDependents()
    {
        Weapon();
        var profile = Profile();
        var main = TestApp.CreateViewModel();
        main.SetActiveProfile(profile);
        await main.TrySelectRowAsync(main.Rows.Single(r => r.Extension == ".shader"));
        var vm = main.ModelPreview;
        main.SelectionPreview.OpenModel("weapon.md3");
        vm.TestEffects = true;
        vm.FlashPath = vm.TrailPath = "effects/test.efx";
        await vm.Loading;
        Check(1);
        var mesh = vm.Preview!.Vertices;
        main.ApplyEditorText("textures/test0 { { map $whiteimage } { map $whiteimage } }\n");
        await vm.Loading;
        Check(2);
        Assert.Equal(mesh, vm.Preview!.Vertices);
        main.RevertAllUnsavedChanges();
        await vm.Loading;
        Check(1);
        Assert.False(main.HasUnsavedChanges);
        Assert.Equal(Encoding.ASCII.GetBytes(Particle), profile.Files[1].ToBytes());
        main.SetActiveProfile(new(new ProfileSettings()));
        await vm.Loading;
        Assert.Null(vm.Preview);
        Assert.False(vm.TestEffects);
        Assert.Empty(vm.FlashPath);

        void Check(int count)
        {
            var scene = Assert.IsType<ModelPreviewScene>(vm.Preview);
            int first = scene.Surfaces.First(s => s.Shader == "textures/Test0").First;
            Assert.Equal(count, scene.Batches.ToArray().Single(b => b.First == first).Material.Passes.Length);
            var effects = Assert.IsType<ModelEffects>(scene.Effects);
            Assert.Equal(count, effects.Burst!.Library.Span[0].Passes.Length);
            Assert.Equal(count, effects.Trail!.Library.Span[0].Passes.Length);
            Assert.False(profile.Files[1].HasPendingEdits);
        }
    }

    [Theory]
    [InlineData(GameRenderer.Classic)]
    [InlineData(GameRenderer.Rend2)]
    [InlineData(GameRenderer.Vulkan)]
    public async Task ShotFollowsInterpolatedTagAndReplaysWithSeparateMaterialTime(GameRenderer target)
    {
        Weapon();
        var vm = new ModelPreviewViewModel { Target = target };
        vm.SetContext(Profile(), null, active: true);
        vm.Path = "weapon.md3";
        vm.TestEffects = true;
        vm.FlashPath = vm.TrailPath = "effects/test.efx";
        await vm.Loading;
        var scene = Assert.IsType<ModelPreviewScene>(vm.Preview);
        var effects = Assert.IsType<ModelEffects>(scene.Effects);
        var sample = new Md3Sample(0, 1, .5f);
        var placement = scene.EffectPlacement(0, sample)!.Value;
        Near(scene.Md3!.Markers(sample)[0].Origin, placement.Translation);
        var forward = Vector3.Normalize(new Vector3(1, 0, -1));
        Near(forward, Vector3.TransformNormal(Vector3.UnitY, placement));
        var camera = new OrbitCamera();
        var frame = new PreviewFrame(640, 480, Matrix4x4.Identity, default, scene.Vertices,
            new(target, Batches: scene.Batches), TimeSpan.FromSeconds(3), Matrix4x4.Identity);
        var combined = new CombinedFrame(effects) { Placement = placement, Time = TimeSpan.FromMilliseconds(250) };
        var result = combined.Build(frame, camera, 1);
        var burst = result.Material.Batches.Span[^2];
        var trail = result.Material.Batches.Span[^1];
        Assert.Equal(frame.Vertices.Length, burst.First);
        Assert.Equal(burst.First + burst.Count, trail.First);
        Assert.Equal(combined.Time, result.SampleTime - burst.Start);
        var vertices = result.Vertices.ToArray();
        Vector3 Center(MaterialBatch batch) => vertices.Skip(batch.First).Take(batch.Count)
            .Aggregate(Vector3.Zero, (sum, vertex) => sum + vertex.Position) / batch.Count;
        Near(placement.Translation, Center(burst));
        Near(forward, Vector3.Normalize(Center(trail) - Center(burst)));
        combined.Time = effects.Duration;
        Assert.Equal(frame.Vertices.Length, combined.Build(frame, camera, 1).Vertices.Length);
        combined.Time = TimeSpan.FromMilliseconds(250);
        Assert.Equal(vertices, combined.Build(frame, camera, 1).Vertices.ToArray());
    }

    [Theory]
    [InlineData("weapon.md3")]
    [InlineData("weapon.glm")]
    public void AttachedMuzzleFollowsAnimatedHandAndMissingMuzzleLeavesWeaponAlone(string path)
    {
        var origin = new Vector3(1, 2, 3);
        var barrel = new Part("barrel", origin, origin + Vector3.UnitY, origin + Vector3.UnitZ);
        void WriteWeapon(bool flash) => File.WriteAllBytes(Path.Combine(_dir, path), path == "weapon.md3"
            ? Md3ReaderTests.Fixture(flash ? "tag_flash" : "tag_other", markMuzzle: true)
            : Glm("static", barrel, Tag(flash ? "*flash" : "*other", origin, 180)));
        WriteWeapon(true);
        var model = GlmReader.Read(Glm("rig", Mesh("body", default), Tag("*r_hand", Vector3.UnitX)), TestContext.Current.CancellationToken);
        var skeleton = GlaReader.Read(Gla((Turn(0), default), (Turn(90), Vector3.UnitX)), TestContext.Current.CancellationToken);
        var actor = ModelPreviewScene.Create(model, cancellation: TestContext.Current.CancellationToken, gla: skeleton);
        Assert.Null(actor.EffectPlacement(0, default));
        var held = actor.Attach(new(Profile()), path, false, TestContext.Current.CancellationToken);
        var player = new GlmAnimation.Player(held.Glm!);
        var vertices = held.Vertices.ToArray();
        int first = actor.Vertices.Length;
        foreach (float fraction in new[] { 0f, .5f, 1f })
        {
            var sample = new Md3Sample(0, 1, fraction);
            player.WriteVertices(sample, vertices);
            var placement = held.EffectPlacement(0, sample, player.Bones)!.Value;
            var muzzle = vertices[first].Position;
            Near(muzzle, placement.Translation);
            Near(Vector3.Normalize(vertices[first + 1].Position - muzzle), Vector3.TransformNormal(Vector3.UnitY, placement));
            Near(Vector3.Normalize(vertices[first + 2].Position - muzzle), Vector3.TransformNormal(Vector3.UnitX, placement));
        }
        Assert.NotEqual(held.Vertices.Span[first].Position, vertices[first].Position);
        WriteWeapon(false);
        var missing = actor.Attach(new(Profile()), path, false, TestContext.Current.CancellationToken);
        Assert.Null(missing.EffectPlacement(0, default));
        Assert.Equal(held.Vertices.ToArray(), missing.Vertices.ToArray());
    }

    [Fact]
    public async Task ClashTracksSecondBladeAndMissingEffectLeavesSaberUntouched()
    {
        File.WriteAllBytes(Path.Combine(_dir, "hilt.glm"), Glm("rig", Mesh("body", default),
            Tag("*blade1", default), Tag("*blade2", Vector3.UnitZ, 180)));
        const string text = "dual\n{\n saberModel hilt.glm\n numBlades 2\n saberLength 20\n}\n";
        var profile = Profile();
        var saber = new GameFile(Encoding.ASCII.GetBytes(text), "dual.sab", null, null, 0);
        profile.AddFile(saber);
        var main = TestApp.CreateViewModel();
        main.SetActiveProfile(profile);
        await main.TrySelectRowAsync(main.Rows.Single(r => r.Extension == ".sab"));
        var vm = main.ModelPreview;
        vm.Active = true;
        vm.EffectMode = 1;
        vm.ImpactBlade = 2;
        vm.ClashPath = "effects/test.efx";
        vm.TestEffects = true;
        await vm.Loading;
        var scene = Assert.IsType<ModelPreviewScene>(vm.Preview);
        Assert.Equal(2, scene.Effects!.Blade);
        var placement = scene.EffectPlacement(2, default)!.Value;
        int start = scene.BladeRange.First + scene.BladeRange.Count / 2;
        Near(Vector3.Lerp(scene.Vertices.Span[start].Position, scene.Vertices.Span[start + 11].Position, .75f),
            placement.Translation);
        Assert.Null(scene.EffectPlacement(3, default));
        vm.ClashPath = "effects/missing.efx";
        await vm.Loading;
        Assert.Null(vm.Preview!.Effects);
        Assert.Contains("Missing effect", vm.Preview.Warnings);
        Assert.Equal(scene.Vertices, vm.Preview.Vertices);
        Assert.Equal(text, main.Editor.Text);
        Assert.False(saber.HasPendingEdits);
        Assert.Equal(Encoding.ASCII.GetBytes(text), saber.ToBytes());
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < .001f, $"Expected {expected}, got {actual}");
}
