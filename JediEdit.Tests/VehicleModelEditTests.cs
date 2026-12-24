using System.IO.Compression;
using System.Buffers.Binary;
using System.Numerics;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class VehicleModelEditTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private const string ModelPath = "models/players/ship/model.glm";

    public void Dispose() => _root.Delete(true);

    private static byte[] Read(ZipArchive zip, string name)
    {
        using var stream = zip.GetEntry(name)!.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(bytes);
    }

    private static GameProfile Load(string archive)
    {
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, archive);
        return profile;
    }

    private VehicleModelEdit Loose(byte[] bytes)
    {
        string path = Path.Combine(_root.FullName, ModelPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return new(new GameProfile(new ProfileSettings { GameDirectory = _root.FullName }), ModelPath, 2);
    }

    [Fact]
    public void LooseTransformUsesGameAxesAndUndoRestoresExactBytes()
    {
        var bytes = GlmReaderTests.Fixture(third: "*muzzle1");
        var edit = Loose(bytes);
        var target = Path.Combine(_root.FullName, "new.pk3");
        Assert.Throws<InvalidOperationException>(() => edit.Save(target));
        var p = edit.Position(2);
        edit.Adjust(2, new(1, 2, -3), new(90, 0, 0));
        Assert.Equal(p + new Vector3(1, 2, -3), edit.Position(2));
        Assert.True(Vector3.Distance(Vector3.UnitX, edit.Direction(2)!.Value) < .0001f);
        edit.Adjust(2, Vector3.Zero, new(0, 90, 0));
        Assert.True(Vector3.Distance(Vector3.UnitZ, edit.Direction(2)!.Value) < .0001f);
        edit.Assign(1, DamageRegion.Right);
        edit.Save(target);
        using var zip = ZipFile.OpenRead(target);
        Assert.Single(zip.Entries);
        Assert.Equal("r_wing1_Body", GlmReader.Read(Read(zip, ModelPath)).Surfaces[1].Name);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_root.FullName, ModelPath)));
        for (int i = 0; i < 3; i++) edit.Undo();
        Assert.False(edit.Modified);
        Assert.Equal(0, edit.Changes);
    }

    [Fact]
    public void TagEditReachesEachLodAndLoosePathsRemainRelative()
    {
        var single = GlmReaderTests.Fixture();
        int start = BinaryPrimitives.ReadInt32LittleEndian(single.AsSpan(148));
        var data = single.Concat(single.Skip(start)).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(144), 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(160), data.Length);
        int surface = single.Length + 16;
        for (int i = 0; i < 3; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(surface + 8), -surface);
            surface += BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(surface + 36));
        }
        var edit = Loose(data);
        edit.Adjust(2, Vector3.UnitX, default);
        string target = Path.Combine(_root.FullName, "copy.pk3");
        Assert.Throws<InvalidOperationException>(() => edit.Save(target, "models/../bad.glm"));
        edit.Save(target, "models/players/custom/model.glm");
        using var archive = ZipFile.OpenRead(target);
        var saved = Read(archive, "models/players/custom/model.glm");
        Assert.False(data.AsSpan(start, single.Length - start).SequenceEqual(saved.AsSpan(start, single.Length - start)));
        Assert.False(data.AsSpan(single.Length).SequenceEqual(saved.AsSpan(single.Length)));
        edit.Undo();
        Assert.False(edit.Modified);
    }

    [Fact]
    public void RejectsInvalidChangesWithoutDirtyingTheModel()
    {
        var edit = Loose(GlmReaderTests.Fixture("nose_Body"));
        Assert.Throws<InvalidOperationException>(() => edit.Assign(1, DamageRegion.Front));
        Assert.Throws<InvalidOperationException>(() => edit.Assign(2, DamageRegion.Front));
        Assert.Throws<InvalidDataException>(() => edit.Adjust(1, Vector3.UnitY, default));
        Assert.Throws<InvalidDataException>(() => edit.Adjust(2, new(float.NaN, 0, 0), default));
        Assert.False(edit.Modified);
        var longName = Loose(GlmReaderTests.Fixture(second: new string('x', 63)));
        Assert.Throws<InvalidOperationException>(() => longName.Assign(1, DamageRegion.Left));
        Assert.False(longName.Modified);
    }

    [Fact]
    public void ProtectsExistingArchivesAndRejectsStaleSource()
    {
        string path = Path.Combine(_root.FullName, "source.pk3");
        string target = Path.Combine(_root.FullName, "copy.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            Add(zip, ModelPath, GlmReaderTests.Fixture());
        var edit = new VehicleModelEdit(Load(path), ModelPath);
        edit.Assign(1, DamageRegion.Front);
        var original = File.ReadAllBytes(path);
        Assert.Throws<InvalidOperationException>(() => edit.Save(path));
        Assert.Equal(original, File.ReadAllBytes(path));
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.GetEntry(ModelPath)!.Delete();
            Add(zip, ModelPath, GlmReaderTests.Fixture(second: "wing"));
        }
        Assert.Throws<InvalidDataException>(() => edit.Save(target));
        Assert.False(File.Exists(target));
        Assert.Empty(_root.GetFiles("*.tmp"));
    }

    [CorpusTheory]
    [InlineData("mini_arc")]
    [InlineData("trifighter_if")]
    public async Task AnimatedArchiveEditsSurviveFreshLoad(string model)
    {
        string moo = Path.Combine(TestPaths.RepoRoot, "ExampleFiles", "MBII", "zzzzz_MOO_Prequels_v2.2.pk3");
        if (!File.Exists(moo)) return;
        string path = Path.Combine(_root.FullName, "source.pk3");
        string target = Path.Combine(_root.FullName, "target.pk3");
        string folder = $"models/players/{model}/";
        string glm = folder + "model.glm";
        using (var source = ZipFile.OpenRead(moo))
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (string file in new[] { "model.glm", "animation.cfg", model + ".gla" })
                Add(zip, folder + file, Read(source, folder + file));
            Add(zip, "keep.dat", [0, 255, 4]);
        }
        var original = File.ReadAllBytes(path);
        var edit = new VehicleModelEdit(Load(path), glm);
        var editor = new VehicleEditorViewModel(edit);
        Assert.Empty(editor.Preview.Warnings);
        if (model == "mini_arc")
        {
            for (int i = 0; i < 4; i++)
            {
                editor.TagIndex = i;
                Assert.Contains("122", editor.TagDetails);
                editor.Adjust(default, default, true);
            }
        }
        else
        {
            editor.Tab = 1;
            editor.SurfaceIndex = Array.IndexOf(editor.Surfaces, "wingl");
            editor.Region = DamageRegion.Left;
            editor.Assign();
            editor.SurfaceIndex = Array.IndexOf(editor.Surfaces, "wingr");
            editor.Region = DamageRegion.Right;
            editor.Assign();
        }
        await editor.SaveAsync(target);
        Assert.Equal(original, File.ReadAllBytes(path));
        var check = new VehicleModelEdit(Load(target), glm);
        Assert.Empty(check.Preview().Warnings);
        if (model == "mini_arc")
        {
            var rays = check.Preview().Markers.Where(m => m.FiringDirection.HasValue).ToList();
            Assert.Equal(4, rays.Count);
            Assert.All(rays, m => Assert.True(m.FiringDirection!.Value.X > .99999f));
        }
        else
        {
            Assert.Contains(check.Preview().Regions, r => r.Region == DamageRegion.Left && r.Names.Contains("l_wing1_wingl"));
            Assert.Contains(check.Preview().Regions, r => r.Region == DamageRegion.Right && r.Names.Contains("r_wing1_wingr"));
        }
        using var before = ZipFile.OpenRead(path);
        using var after = ZipFile.OpenRead(target);
        Assert.Equal(before.Entries.Count, after.Entries.Count);
        foreach (var entry in before.Entries.Where(e => e.FullName != glm))
            Assert.Equal(Read(before, entry.FullName), Read(after, entry.FullName));
    }

    [CorpusFact]
    public void RotatedWingPoseUsesInverseSkinningForPositionAndYaw()
    {
        var path = Path.Combine(TestPaths.RepoRoot, "ExampleFiles", "MBII", "zzzzz_MOO_Original_Trilogy_v2.2.pk3");
        if (!File.Exists(path)) return;
        var edit = new VehicleModelEdit(Load(path), "models/players/b-wing/model.glm");
        Assert.Contains("BOTH_GEARS_CLOSE", edit.Pose);
        var tag = edit.Model.Surfaces.Single(s => s.Name == "*muzzle2");
        int i = edit.Model.Surfaces.IndexOf(tag);
        var start = edit.Position(i);
        var movement = new Vector3(10, -5, 2);
        edit.Adjust(i, movement, new(90, 0, 0));
        Assert.InRange(Vector3.Distance(edit.Position(i), start + movement), 0, .001f);
        Assert.True(edit.Direction(i)!.Value.Y > .9999f);
        edit.Undo();
        Assert.False(edit.Modified);
    }
}
