using System.Text.Json;

namespace JediEdit.Tests;

public sealed class CorpusTests : TempFolderTests
{
    [Fact]
    public void Disabled_LooksForNothing()
    {
        var lookup = Corpus.Find("1", () => throw new InvalidOperationException("Looked for game files."));
        Assert.Empty(lookup.Files);
        Assert.Empty(lookup.Archives);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    public void NotDisabled_UsesTheFilesFound(string? value)
    {
        var found = new Corpus.Lookup(["a.mbch"], []);
        Assert.Same(found, Corpus.Find(value, () => found));
    }

    [Fact]
    public void NothingConfigured_IsEmpty()
    {
        var lookup = Corpus.Load(Path.Combine(_dir, "absent.json"), Path.Combine(_dir, "absent"));
        Assert.Empty(lookup.Files);
        Assert.Empty(lookup.Archives);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{ \"Folders\": null, \"Archives\": null }")]
    [InlineData("{ \"Folders\": [null] }")]
    public void SettingsWithoutFolders_UseOnlyBundledArchives(string settings)
    {
        string bundled = Path.GetFullPath(WriteText("examples/a.pk3", ""));
        var lookup = Corpus.Load(WriteText(Corpus.SettingsFileName, settings), Path.Combine(_dir, "examples"));
        Assert.Equal([bundled], lookup.Archives);
    }

    [Fact]
    public void Folders_AddArchivesAndIgnoreWhateverIsMissing()
    {
        string bundled = Path.GetFullPath(WriteText("examples/a.pk3", ""));
        WriteText("examples/readme.txt", "");
        WriteText("game/A.pk3", "");
        string listed = WriteText("game/b.pk3", "");
        WriteText("game/unlisted.pk3", "");

        string[] Names(string[]? archives)
        {
            string settings = WriteText(Corpus.SettingsFileName, JsonSerializer.Serialize(new
            {
                Folders = new[] { Path.Combine(_dir, "gone"), Path.Combine(_dir, "game") },
                Archives = archives
            }));
            var lookup = Corpus.Load(settings, Path.Combine(_dir, "examples"));
            Assert.Equal(2, lookup.Files.Count);
            Assert.Equal(bundled, lookup.Archives[0]);
            return lookup.Archives.Skip(1).Select(a => Path.GetFileName(a)).ToArray();
        }

        Assert.Equal([Path.GetFileName(listed)], Names(["B.pk3", "gone.pk3"]));
        Assert.Equal(["b.pk3", "unlisted.pk3"], Names(null));
    }
}
