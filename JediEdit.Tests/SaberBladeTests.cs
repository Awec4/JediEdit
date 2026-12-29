using System.IO.Compression;
using System.Numerics;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using static JediEdit.Tests.ModelFixtures;

namespace JediEdit.Tests;

public sealed class SaberBladeTests : TempFolderTests
{
    // Twelve segments, each with two side triangles and two cap triangles.
    private const int BladeVertices = 12 * 4 * 3;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    public void GlmBladesFollowNumberedBoltsAndAnimatedPose(int count)
    {
        var model = GlmReader.Read(Glm("rig", [Mesh("body", default),
            .. Enumerable.Range(1, count).Select(i => Tag($"*BLADE{i}", Vector3.UnitZ * i, (i - 1) * 180))]), TestContext.Current.CancellationToken);
        var skeleton = GlaReader.Read(Gla((Turn(0), default), (Turn(90), Vector3.UnitX)), TestContext.Current.CancellationToken);
        var scene = ModelPreviewScene.Create(model, cancellation: TestContext.Current.CancellationToken, gla: skeleton, blades: [.. Enumerable.Range(1, count).Select(i => new SaberBlade(10 * i, i, Vector3.UnitX))]);
        var animation = Assert.IsType<GlmAnimation>(scene.Glm);
        var vertices = scene.Vertices.ToArray();
        var player = new GlmAnimation.Player(animation);
        player.WriteVertices(default, vertices);
        Assert.Equal(scene.Vertices.ToArray(), vertices);
        Assert.Equal(3 + count * BladeVertices, vertices.Length);
        Assert.All(vertices, vertex => Assert.True(vertex.Position.Length() <= 1.51f));
        for (int i = 1; i <= count; i++)
        {
            int index = 3 + (i - 1) * BladeVertices;
            var origin = vertices[index].Position;
            Near(vertices[0].Position + Vector3.UnitY * (i * animation.Scale), origin);
            float length = (i % 2 == 1 ? 10 : -10) * i * animation.Scale;
            Near(origin + Vector3.UnitX * length, vertices[index + 11].Position);
            Assert.Equal(i * animation.Scale, Vector3.Distance(origin, vertices[index + 1].Position), 4);
        }
        player.WriteVertices(new(0, 1, 1), vertices);
        Near(vertices[3].Position - Vector3.UnitZ * (10 * animation.Scale), vertices[14].Position);
    }

    [Fact]
    public void Md3UsesInterpolatedForwardAndSkipsMissingSecondTag()
    {
        var model = Md3Reader.Read(Md3ReaderTests.Fixture(), TestContext.Current.CancellationToken);
        var scene = ModelPreviewScene.Create(model, cancellation: TestContext.Current.CancellationToken, blades: [new(20, 1, Vector3.UnitY), new(30, 2, Vector3.One)]);
        Assert.Contains("tag_blade2", scene.Warnings);
        var vertices = scene.Vertices.ToArray();
        scene.Md3!.WriteVertices(new(0, 1, .5f), vertices);
        int start = scene.Surfaces.Sum(surface => surface.Count);
        Assert.Equal(Vector3.UnitY, vertices[start].Color);
        Near(Vector3.Normalize(new Vector3(1, 0, -1)),
            Vector3.Normalize(vertices[start + 11].Position - vertices[start].Position));
        Near(scene.Md3.Markers(new(0, 1, .5f))[0].Origin, vertices[start].Position);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SameHiltRefreshesFromPendingAndCommittedSettingsWithoutExtraEdits(bool archive)
    {
        const string text = "test\r\n{\r\n saberModel hilt.glm\r\n numBlades 2\r\n saberLength 20\r\n" +
            " saberRadius 1\r\n saberColor red\r\n saberColor2 GREEN\r\n saberLength2 10\r\n saberRadius2 2\r\n}\r\n";
        File.WriteAllBytes(Path.Combine(_dir, "hilt.glm"),
            Glm("static", Mesh("grip", default), Tag("*blade1", default), Tag("*blade2", default, 180)));
        string source = Path.Combine(_dir, archive ? "source.pk3" : "test.sab");
        string target = Path.Combine(_dir, archive ? "copy.pk3" : "copy.sab");
        if (archive)
        {
            using var zip = ZipFile.Open(source, ZipArchiveMode.Create);
            using var stream = zip.CreateEntry("ext_data/sabers/test.sab").Open();
            stream.Write(Encoding.ASCII.GetBytes(text));
        }
        else File.WriteAllText(source, text);

        GameProfile Open(string path)
        {
            var profile = new GameProfile(new ProfileSettings { GameDirectory = _dir });
            if (archive) new FileService().LoadPk3(profile, path);
            else new FileService().LoadLooseFiles(profile, [path]);
            return profile;
        }

        var main = TestApp.CreateViewModel();
        main.SetActiveProfile(Open(source));
        await main.TrySelectRowAsync(Assert.Single(main.Rows));
        var file = main.SelectedRow!.Entry.File;
        var vm = main.ModelPreview;
        var form = Assert.IsType<JediEdit.ViewModels.EntryFormViewModel>(main.Form);
        var field = form.Field("saberLength");
        field.Value = "40";
        vm.Active = true;
        await vm.Loading;
        var scene = Assert.IsType<ModelPreviewScene>(vm.Preview);
        Assert.True(scene.Batches.Span[^1].Material.HasGlow);
        var vertices = scene.Vertices.ToArray();
        float Distance(int index) => Vector3.Distance(vertices[index].Position, vertices[index + 11].Position);
        Assert.Equal(4, Distance(3) / Distance(3 + BladeVertices), 4);
        Assert.Equal(2, Vector3.Distance(vertices[3 + BladeVertices].Position, vertices[4 + BladeVertices].Position) /
            Vector3.Distance(vertices[3].Position, vertices[4].Position), 4);
        Assert.Equal(1, vertices[3].Color.X);
        Assert.Equal(1, vertices[3 + BladeVertices].Color.Y);
        Assert.True(field.IsDirty);
        Assert.Equal(text, main.Editor.Text);
        Assert.Equal(Encoding.ASCII.GetBytes(text), file.ToBytes());
        field.Value = "30";
        form.Commit();
        await vm.Loading;
        vertices = vm.Preview!.Vertices.ToArray();
        Assert.Equal(3, Distance(3) / Distance(3 + BladeVertices), 4);
        string edited = text.Replace("Length 20", "Length 30").Replace("Blades 2", "Blades 1");
        main.ApplyEditorText(edited);
        await vm.Loading;
        Assert.Contains("Blades 1/1", vm.Preview!.Summary);
        vm.Active = false;
        var save = new SaveService();
        if (archive) save.SaveToNewPk3(source, target, [file]);
        else save.SaveLooseAsCopy(file, target);
        Assert.Equal(edited, Assert.Single(Open(target).Files).CurrentText);
        Assert.Equal(text, Assert.Single(Open(source).Files).CurrentText);
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < .001f, $"{expected} vs {actual}");
}
