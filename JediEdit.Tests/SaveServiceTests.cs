using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class SaveServiceTests : TempFolderTests
{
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

    private string[] TempArtifacts() =>
        Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            .ToArray();

    [Fact]
    public void LoadPk3_OversizedTextEntry_LoadsAsUnavailablePlaceholder()
    {
        string path = Path.Combine(_dir, "huge.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("ext_data/MB2/character/huge.mbch");
            using var stream = entry.Open();
            byte[] chunk = new byte[64 * 1024];
            long remaining = FileService.MaxTextEntryBytes + 1L;
            while (remaining > 0)
            {
                int count = (int)Math.Min(chunk.Length, remaining);
                stream.Write(chunk, 0, count);
                remaining -= count;
            }
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var result = new FileService().LoadPk3(profile, path);
        // AUD-07: the archive still loads; the oversized member is a placeholder.
        var placeholder = Assert.Single(profile.Files);
        Assert.True(placeholder.IsUnavailable);
        Assert.Equal(FileService.MaxTextEntryBytes + 1L, placeholder.DeclaredSize);
        Assert.Contains("limit", Assert.Single(result.Failures));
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
        Assert.Empty(TempArtifacts());
    }

    [Fact]
    public void OverwriteLoose_FailedReplace_KeepsDirtyAndLeavesNoTemp()
    {
        string targetDir = Path.Combine(_dir, "target_is_directory");
        Directory.CreateDirectory(targetDir);
        var file = new GameFile("old\r\n"u8.ToArray(), "target_is_directory", null, targetDir, 0);
        file.ReplaceDocument(FaParser.Parse("new\r\n"));

        Exception? error = Record.Exception(() => new SaveService().OverwriteLoose(file));

        Assert.NotNull(error);
        Assert.True(file.HasPendingEdits, "a failed save must not clear the dirty flag");
        Assert.Empty(TempArtifacts());
    }

    [Fact]
    public void SaveToNewPk3_DuplicateEditedEntries_ThrowsAndLeavesNoTemp()
    {
        string source = CreateSourcePk3();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var loader = new FileService();
        var first = loader.LoadPk3(profile, source);
        var refreshed = loader.LoadPk3(profile, source);
        var mbchFiles = first.TextFiles.Concat(refreshed.TextFiles)
            .Where(f => f.EntryPath == "ext_data/MB2/character/kyle.mbch")
            .ToList();
        Assert.Equal(2, mbchFiles.Count);
        mbchFiles[1].ReplaceDocument(FaParser.Parse("ClassInfo\r\n{\r\n\tname \"vader\"\r\n}\r\n"));

        string target = Path.Combine(_dir, "duplicates_out.pk3");
        // Two inputs for one member name are ambiguous; refuse instead of letting
        // dictionary order pick a winner (SAVE-02).
        Assert.Throws<InvalidOperationException>(
            () => new SaveService().SaveToNewPk3(source, target, mbchFiles));

        Assert.False(File.Exists(target));
        Assert.Empty(TempArtifacts());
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
        Assert.Empty(TempArtifacts());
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
        Assert.Empty(TempArtifacts());
    }
}
