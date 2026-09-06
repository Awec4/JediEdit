using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class SaveServiceTests : IDisposable
{
    private readonly string _dir;

    public SaveServiceTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string CreateSourcePk3()
    {
        string path = Path.Combine(_dir, "source.pk3");
        using var archive = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        var entry1 = archive.CreateEntry("ext_data/MB2/character/kyle.mbch");
        using (var writer = new StreamWriter(entry1.Open()))
        {
            writer.Write("ClassInfo\r\n{\r\n\tname \"kyle\"\r\n}\r\n");
        }

        var entry2 = archive.CreateEntry("models/test/x.md3");
        using (var stream = entry2.Open())
        {
            stream.Write([1, 2, 3, 4]);
        }

        return path;
    }

    [Fact]
    public void SaveLooseAsCopy_WritesEditedBytes()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var file = new GameFile("name\tkyle\r\n"u8.ToArray(), "kyle.mbch", null,
            Path.Combine(_dir, "kyle.mbch"), 0);
        profile.AddFile(file);
        file.ReplaceDocument(FaParser.Parse("name\tvader\r\n"));

        string target = Path.Combine(_dir, "kyle_edited.mbch");
        new SaveService().SaveLooseAsCopy(file, target);

        Assert.Equal(file.ToBytes(), File.ReadAllBytes(target));
    }

    [Fact]
    public void SaveToNewPk3_CopiesEntries_AndReplacesEdited()
    {
        string source = CreateSourcePk3();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, source);

        var mbch = profile.Files.Single(f => f.EntryPath == "ext_data/MB2/character/kyle.mbch");
        mbch.ReplaceDocument(FaParser.Parse("ClassInfo\r\n{\r\n\tname \"vader\"\r\n}\r\n"));

        string target = Path.Combine(_dir, "out.pk3");
        new SaveService().SaveToNewPk3(source, target, [mbch]);

        Assert.True(File.Exists(target));
        using var saved = ZipFile.OpenRead(target);
        Assert.Equal(2, saved.Entries.Count(e => !e.FullName.EndsWith('/')));

        var savedMbch = saved.Entries.Single(e => e.FullName == "ext_data/MB2/character/kyle.mbch");
        using var reader = new StreamReader(savedMbch.Open());
        string content = reader.ReadToEnd();
        Assert.Contains("vader", content);

        var model = saved.Entries.Single(e => e.FullName == "models/test/x.md3");
        using var modelStream = model.Open();
        Assert.Equal([1, 2, 3, 4], Enumerable.Range(0, (int)model.Length).Select(_ => modelStream.ReadByte()).Select(b => (byte)b));
    }

    [Fact]
    public void SaveToNewPk3_RefusesExistingTarget()
    {
        string source = CreateSourcePk3();
        string target = Path.Combine(_dir, "existing.pk3");
        File.WriteAllBytes(target, [9]);

        Assert.Throws<InvalidOperationException>(
            () => new SaveService().SaveToNewPk3(source, target, []));
    }

    [Fact]
    public void OverwriteLoose_WritesAndClearsDirty()
    {
        string loosePath = Path.Combine(_dir, "kyle.mbch");
        File.WriteAllBytes(loosePath, "name\tkyle\r\n"u8.ToArray());

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();
        file.ReplaceDocument(FaParser.Parse("name\tvader\r\n"));

        new SaveService().OverwriteLoose(file);

        Assert.Equal(file.ToBytes(), File.ReadAllBytes(loosePath));
        Assert.False(file.HasPendingEdits);
    }
}
