using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class ModelPreviewTests
{
    [Fact]
    public async Task VehiclePreviewFallsBackToBindPoseWithRegionsAndFlashOrigin()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dir = root.CreateSubdirectory("models/players/test");
            File.WriteAllBytes(Path.Combine(dir.FullName, "model.glm"),
                GlmReaderTests.Fixture("Base_OFF", "l_wing1_gun", "*flash1"));
            var profile = new GameProfile(new ProfileSettings { GameDirectory = root.FullName });
            var bytes = Encoding.ASCII.GetBytes("ship\n{\n model test\n type VH_FIGHTER\n}\n");
            var file = new GameFile(bytes, "ship.veh", null, null, 0);
            var vm = new ModelPreviewViewModel();
            vm.SetContext(profile, new GameEntry(file));
            vm.Active = true;
            await vm.Loading;
            Assert.Equal("models/players/test/model.glm", vm.Path);
            var scene = Assert.IsType<ModelPreviewScene>(vm.Preview);
            Assert.Contains("Flight pose unavailable", scene.Warnings);
            Assert.Equal("l_wing1_gun", scene.Regions.Single(r => r.Region == DamageRegion.Left).Names);
            var tag = Assert.Single(scene.Markers);
            Assert.Equal("*flash1", tag.Name);
            Assert.Equal(scene.Vertices.Span[1].Position, tag.Origin);
            Assert.Equal(System.Numerics.Vector3.UnitZ, tag.FiringDirection);
            Assert.Equal(scene.Vertices.Length, scene.DamageVertices.Length);
            Assert.NotEqual(scene.Vertices.Span[0].Color, scene.DamageVertices.Span[0].Color);
            Assert.False(file.HasPendingEdits);
            Assert.Equal(bytes, file.ToBytes());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void PreviewFitsIndexedFirstPoseAndKeepsUvs()
    {
        var model = Md3Reader.Read(Md3ReaderTests.Fixture(), TestContext.Current.CancellationToken);
        var scene = ModelPreviewScene.Create(model, TestContext.Current.CancellationToken);
        Assert.Equal(6, scene.Vertices.Length);
        Assert.Equal(2, scene.FrameCount);
        Assert.All(scene.Vertices.ToArray(), vertex => Assert.InRange(vertex.Position.Length(), 0, 1.501f));
        var vertices = scene.Vertices.Span;
        Assert.Equal(model.Surfaces[0].TextureCoordinates[2], vertices[0].UV);
        Assert.True(vertices[1].Position.Y > vertices[0].Position.Y);
        Assert.Equal(vertices[1], vertices[4]);
        Assert.Empty(scene.Warnings);
        var empty = ModelPreviewScene.Create(model with { Surfaces = [] }, TestContext.Current.CancellationToken);
        Assert.True(empty.Vertices.IsEmpty);
        Assert.Contains("No drawable triangles", empty.Summary);
    }

    [Fact]
    public async Task LateSuccessAndFailureCannotReplaceNewerSelection()
    {
        var first = new TaskCompletionSource<ModelPreviewScene>();
        var second = new TaskCompletionSource<ModelPreviewScene>();
        var tokens = new List<CancellationToken>();
        var vm = new ModelPreviewViewModel((_, path, token) =>
        {
            tokens.Add(token);
            return path switch
            {
                "a.md3" => first.Task,
                "b.md3" => second.Task,
                _ => throw new FileNotFoundException("Missing")
            };
        });
        vm.SetContext(new GameProfile(new ProfileSettings()), null);
        vm.Path = "a.md3";
        Assert.Empty(tokens);
        vm.Active = true;
        var a = vm.Loading;
        vm.Path = "b.md3";
        var b = vm.Loading;
        Assert.True(tokens[0].IsCancellationRequested);
        vm.Path = "missing.md3";
        Assert.True(tokens[1].IsCancellationRequested);
        await vm.Loading;
        second.SetResult(new(ReadOnlyMemory<PreviewVertex>.Empty, "b", ""));
        first.SetException(new InvalidDataException("a"));
        await Task.WhenAll(a, b);
        Assert.Null(vm.Preview);
        Assert.Contains("missing.md3", vm.Status);
    }

    [Fact]
    public async Task SelectedBlockFollowsArchiveReferenceAndPreservesCleanAndDirtyDocuments()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string archive = Path.Combine(root.FullName, "weapons.pk3");
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
            {
                using var stream = zip.CreateEntry("Models/Hilt.MD3").Open();
                stream.Write(Md3ReaderTests.Fixture());
            }
            var profile = new GameProfile(new ProfileSettings());
            profile.Assets.AddFromArchiveEntry("Models/Hilt.MD3", archive);
            profile.Assets.AddFromArchiveEntry("models/excluded.gla", archive);
            var bytes = Encoding.ASCII.GetBytes("one\r\n{\r\n  sabermodel   \"models/hilt.md3\"\r\n}\r\ntwo\r\n{\r\n saberModel missing.md3\r\n}\r\n");
            var file = new GameFile(bytes, "ext_data/sabers/test.sab", null, null, 0);
            profile.AddFile(file);
            var main = TestApp.CreateViewModel(profiles: []);
            main.SetActiveProfile(profile);
            var vm = main.ModelPreview;
            await main.TrySelectRowAsync(main.Rows.Single(r => r.Entry.BlockPath == "one"));
            Assert.Null(vm.Preview);
            main.SelectionPreview.TabActive = true;
            await vm.Loading;
            Assert.Equal("models/hilt.md3", Assert.Single(vm.Paths));
            Assert.Equal(6, vm.Preview!.Surfaces.Sum(surface => surface.Count));
            Assert.Contains("Blades 1/1", vm.Preview.Summary);
            Assert.Equal(6, vm.Preview.Batches.Span[^1].First);
            Assert.True(vm.Preview.Batches.Span[^1].Material.HasGlow);
            Assert.False(file.HasPendingEdits);
            Assert.Equal(bytes, file.ToBytes());
            file.MarkEdited();
            await main.TrySelectRowAsync(main.Rows.Single(r => r.Entry.BlockPath == "two"));
            Assert.Null(vm.Preview);
            await vm.Loading;
            Assert.Contains("missing.md3", vm.Status);
            Assert.True(file.HasPendingEdits);
            Assert.Equal(bytes, file.ToBytes());
            main.SetActiveProfile(new GameProfile(new ProfileSettings()));
            Assert.Empty(vm.Paths);
            Assert.Empty(vm.Path);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task FileRowsFollowNestedWeaponReferencesAndClearWhenRemoved()
    {
        var file = new GameFile(Encoding.ASCII.GetBytes("WeaponInfo\n{\n NewWorldModel models/gun.md3\n}\n"),
            "test.mbch", null, null, 0);
        var vm = new ModelPreviewViewModel((_, path, _) =>
            Task.FromResult(new ModelPreviewScene(ReadOnlyMemory<PreviewVertex>.Empty, path, "")));
        vm.SetContext(new GameProfile(new ProfileSettings()), new GameEntry(file));
        vm.Active = true;
        await vm.Loading;
        Assert.Equal("models/gun.md3", vm.Preview!.Summary);
        vm.Active = false;
        file.Document.Tokens.Clear();
        vm.Active = true;
        Assert.Empty(vm.Path);
        Assert.Null(vm.Preview);
    }

    [Fact]
    public async Task OpeningLooseModelSelectsPreviewWithoutCreatingTextRows()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(root.FullName, "Hilt.MD3");
            File.WriteAllBytes(path, Md3ReaderTests.Fixture());
            var profile = new GameProfile(new ProfileSettings());
            var main = TestApp.CreateViewModel(profiles: [], profileSaver: _ => true);
            main.SetActiveProfile(profile);
            await main.OpenPathsAsync([], [path]);
            var vm = main.ModelPreview;
            await vm.Loading;
            Assert.True(vm.Active);
            Assert.NotNull(vm.Preview);
            Assert.Empty(profile.Files);
            Assert.Contains(path, profile.Settings.LoosePaths);
            vm.Active = false;
            Assert.Null(vm.Preview);
            File.WriteAllBytes(path, [1, 2]);
            vm.Active = true;
            await vm.Loading;
            Assert.Null(vm.Preview);
            Assert.Contains("Invalid MD3", vm.Status);
        }
        finally { root.Delete(true); }
    }
}
