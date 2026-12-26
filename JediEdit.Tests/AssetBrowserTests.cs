using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetBrowserTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.CreateEntry("textures/");
        foreach (var entry in entries)
        {
            using var output = zip.CreateEntry(entry.Path).Open();
            output.Write(entry.Data);
        }
        return path;
    }

    private static byte[] Read(ZipArchive archive, string name)
    {
        using var bytes = new MemoryStream();
        using var stream = archive.GetEntry(name)!.Open();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    [Fact]
    public async Task ProfileLoadCanRetryAfterCancellationAndKeepsStagedRowsOnRepeat()
    {
        string archive = Pack("assets.pk3", ("a", [1]), ("b", [2]));
        string loose = WriteText("loose", "original");
        var files = new FileService();
        files.LoadPk3(_profile, archive);
        files.LoadLooseFiles(_profile, [loose]);
        var browser = new AssetBrowserViewModel(_profile);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            browser.LoadAsync(new CancellationToken(true)));
        await Task.WhenAll(browser.LoadAsync(default), browser.LoadAsync(default));
        Assert.Equal(3, browser.Rows.Count);
        await browser.ReplaceAsync(loose, default);
        var staged = browser.Selected;
        await browser.LoadAsync(default);
        Assert.Equal(3, browser.Rows.Count);
        Assert.Same(staged, browser.Selected);
        Assert.True(browser.CanRevert);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            browser.BrowseAsync(Path.Combine(_dir, ".", "assets.pk3"), true, default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BrowseNormalizesAliasesBeforeSelectingOrRejectingDuplicates(bool archive)
    {
        string path = archive ? Pack("a.pk3", ("a", [1])) : WriteText("a", "data");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(WriteText("first", "first"), false, default);
        await browser.BrowseAsync(Path.Combine(_dir, ".", Path.GetFileName(path)), archive, default);
        Assert.Equal(Path.GetFullPath(path), browser.Selected?.Member.Source);
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.BrowseAsync(path, archive, default));
        Assert.Equal(2, browser.Rows.Count);
    }

    [Fact]
    public async Task StagingRevertAndSaveNotifyComputedState()
    {
        var browser = new AssetBrowserViewModel(null);
        Assert.False(browser.CanReplace);
        await browser.BrowseAsync(WriteText("input", "old"), false, default);
        Assert.True(browser.CanReplace);
        var changes = new List<bool>();
        var summaries = new List<string>();
        browser.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(browser.HasChanges)) changes.Add(browser.HasChanges);
            if (args.PropertyName == nameof(browser.Summary)) summaries.Add(browser.Summary);
        };
        string replacement = WriteText("replacement", "new");
        await browser.ReplaceAsync(replacement, default);
        browser.Revert();
        await browser.ReplaceAsync(replacement, default);
        await browser.SaveAsync(Path.Combine(_dir, "copy"), default);
        Assert.Equal(new[] { true, false, true, false }, changes);
        Assert.Collection(summaries,
            value => Assert.EndsWith("1 staged", value),
            value => Assert.EndsWith("0 staged", value),
            value => Assert.EndsWith("1 staged", value),
            value => Assert.EndsWith("0 staged", value));
    }

    [Fact]
    public async Task MixedArchiveSavePreservesOriginalAndUntouchedBytes()
    {
        byte[] payload = [0, 255, 128, 42];
        string source = Pack("a.pk3", ("textures/Alpha", payload), ("b.odd", []),
            ("c.dat", payload), ("info.txt", "old\r\n"u8.ToArray()));
        byte[] original = File.ReadAllBytes(source);
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        file.ReplaceDocument(FaParser.Parse("new\r\n"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(default);
        Assert.Equal(4, browser.Rows.Count);
        browser.Filter = "ALPHA";
        Assert.Equal(1, Assert.Single(browser.Rows).Member.Index);
        await browser.ReplaceAsync(WriteText("one", "first"), default);
        string exported = Path.Combine(_dir, "export");
        await browser.ExportAsync(exported, default);
        Assert.Equal(payload, File.ReadAllBytes(exported));
        browser.Filter = "b.odd";
        await browser.ReplaceAsync(WriteText("two", "second"), default);
        Assert.Contains("info.txt", browser.Review());
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, default);
        Assert.False(browser.HasChanges);
        Assert.True(file.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var zip = ZipFile.OpenRead(target);
        Assert.Equal("first"u8.ToArray(), Read(zip, "textures/Alpha"));
        Assert.Equal("second"u8.ToArray(), Read(zip, "b.odd"));
        Assert.Equal(payload, Read(zip, "c.dat"));
        Assert.Equal("new\r\n"u8.ToArray(), Read(zip, "info.txt"));
        Assert.NotNull(zip.GetEntry("textures/"));
    }

    [Fact]
    public async Task LooseBinaryPathsPersistAndSaveSeparately()
    {
        string dat = WriteText("binary.dat", "\0\0\0\0");
        string other = WriteText("custom", "raw");
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.OpenPathsAsync([], [dat, other]);
        Assert.Equal(new[] { dat, other }, _profile.Settings.LoosePaths);
        Assert.Empty(_profile.Files);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(default);
        await browser.ReplaceAsync(other, default);
        browser.Selected = browser.Rows.Last();
        await browser.ReplaceAsync(dat, default);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(other, default));
        string target = Path.Combine(_dir, "copy");
        await browser.SaveAsync(target, default);
        Assert.Equal(File.ReadAllBytes(dat), File.ReadAllBytes(target));
        Assert.Equal("raw", File.ReadAllText(other));
        browser.StagedOnly = true;
        Assert.Equal(dat, Assert.Single(browser.Rows).Member.Source);
        browser.Revert();
        Assert.Empty(browser.Rows);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task PriorityUsesVirtualFoldersArchiveOrderAndLooseAddOrder()
    {
        var files = new FileService();
        string a = WriteText("first/textures/a", "a");
        string b = WriteText("second/textures/A", "b");
        files.LoadLooseFiles(_profile, [a, b]);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(default);
        Assert.Equal(Path.GetFullPath(b), browser.Rows[0].Member.Source);
        Assert.Equal("Winner", browser.Rows[0].State);
        string z = Pack("z.pk3", ("textures/a", []));
        await browser.BrowseAsync(z, true, default);
        await browser.BrowseAsync(Pack("a.pk3", ("Textures/A", [])), true, default);
        Assert.Equal(z, browser.Rows[0].Member.Source);
        Assert.All(browser.Rows.Skip(1), row => Assert.Equal("Shadowed", row.State));
    }

    [Fact]
    public async Task AmbiguousNamesAreIndividuallyExportableButNotReplaceable()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("dup.pk3", ("A", [1]), ("a", [2]), ("a", [3])), true, default);
        foreach (var row in browser.Rows)
        {
            browser.Selected = row;
            Assert.Equal("Ambiguous", row.State);
            Assert.False(browser.CanReplace);
            string target = Path.Combine(_dir, $"out{row.Member.Index}");
            await browser.ExportAsync(target, default);
            Assert.Equal(row.Member.Index, (int)File.ReadAllBytes(target)[0]);
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.ReplaceAsync(target, default));
        }
    }

    [Fact]
    public async Task FailedAndCanceledSavesRetainReplacementAndDiscardTemporaryFiles()
    {
        string source = Pack("source.pk3", ("original", [1]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, default);
        string change = WriteText("replacement", "new");
        await browser.ReplaceAsync(change, default);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.SaveAsync(target, new CancellationToken(true)));
        var modified = File.GetLastWriteTimeUtc(change);
        File.WriteAllText(change, "alt");
        File.SetLastWriteTimeUtc(change, modified);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, default));
        await browser.ReplaceAsync(change, default);
        File.AppendAllText(source, "changed");
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, default));
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.True(browser.CanRevert);
    }

    [Fact]
    public async Task BadChecksumDoesNotPublishCorruptExportOrRepackedArchive()
    {
        string path = Pack("bad.pk3", ("broken", [1, 2, 3]), ("other", [4]));
        byte[] bytes = File.ReadAllBytes(path);
        int name = bytes.AsSpan().LastIndexOf("broken"u8);
        // The CRC is at offset 16 of the 46-byte ZIP central-directory header.
        bytes[name - 46 + 16] ^= 1;
        File.WriteAllBytes(path, bytes);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, default);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.ExportAsync(target, default));
        browser.Selected = browser.Rows.Last();
        await browser.ReplaceAsync(WriteText("input", "new"), default);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, default));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task RefusesUnsafeArchiveAndConflictingTextEdit()
    {
        string source = Pack("a.pk3", ("note.txt", "old"u8.ToArray()), ("../escape", []));
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(default);
        browser.Filter = "note";
        string input = WriteText("input", "new");
        await browser.ReplaceAsync(input, default);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, default));
        file.ReplaceDocument(FaParser.Parse("dirty"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.ReplaceAsync(input, default));
        Assert.False(File.Exists(target));
    }
}
