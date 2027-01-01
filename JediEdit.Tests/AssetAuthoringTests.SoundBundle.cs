using System.IO.Compression;
using JediEdit.Services.Audio;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private static Dictionary<string, byte[]> Members(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        });
    }

    private async Task<AssetBrowserViewModel> SelectSounds(params Func<AssetRow, bool>[] choices)
    {
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(Token);
        browser.SelectedRows.Clear();
        foreach (var choice in choices) browser.SelectedRows.Add(browser.Rows.Single(choice));
        return browser;
    }

    [Fact]
    public async Task ExportsSelectedSoundsWithTheWinningDocumentsThatNameThem()
    {
        byte[] sab = "blade\r\n{\r\n soundOn \"sound/a/on.mp3\"\r\n soundOff \"sound/gone.wav\r\n icon\"\r\n soundLoop sound/hum.wav\r\n}\r\n"u8.ToArray();
        string low = Pack("a.pk3", ("ext_data/sabers/a.sab", sab), ("sound/a/on.wav", [1, 2]), ("sound/hum.wav", [3]), ("sound/idle.wav", [4]),
            ("ext_data/sabers/old.sab", "blade\n{\n soundOn sound/a/on.wav\n}\n"u8.ToArray()),
            ("ext_data/sabers/other.sab", "blade\n{\n soundOn sound/hum.wav\n}\n"u8.ToArray()));
        Pack("z.pk3", ("sound/a/on.wav", [9]), ("ext_data/sabers/old.sab", "blade\n{\n soundOn sound/hum.wav\n}\n"u8.ToArray()));
        byte[] before = File.ReadAllBytes(low);
        // The overridden copy is exported because it is the one selected.
        var browser = await SelectSounds(r => r.GamePath == "sound/a/on.wav" && r.Member.Source == low, r => r.GamePath == "sound/idle.wav");
        Assert.True(browser.CanBundleSounds);
        var bundle = await browser.BundleSoundsAsync(Token);
        Assert.Equal(["sound/a/on.wav", "sound/idle.wav", "ext_data/sabers/a.sab"], bundle.Items.Select(i => i.Path));
        Assert.Equal("Names sound/a/on.wav", bundle.Items[2].Reason);
        Assert.Equal(["ext_data/sabers/a.sab names sound/gone.wav icon, which has no file.",
            "ext_data/sabers/a.sab also names sound/hum.wav, which is not selected.",
            "ext_data/sabers/old.sab names a selected sound only in an overridden copy. It is not included."],
            bundle.Notes);

        string target = Path.Combine(_dir, "out.pk3");
        await browser.SaveSoundsAsync(bundle, target, Token);
        var written = Members(target);
        Assert.Equal(3, written.Count);
        Assert.Equal([1, 2], written["sound/a/on.wav"]);
        Assert.Equal([4], written["sound/idle.wav"]);
        Assert.Equal(sab, written["ext_data/sabers/a.sab"]);
        string report = File.ReadAllText(Path.Combine(_dir, "out.sources.txt"));
        Assert.Contains("sound/a/on.wav\n  a.pk3 · #2\n  Selected sound\n  2 bytes, SHA-256 " + bundle.Items[0].Sha256, report);
        Assert.Contains("sound/gone.wav icon, which has no file.", report);
        // Reports are shared, so they never hold a local folder.
        Assert.DoesNotContain(_dir, report);
        Assert.Equal(before, File.ReadAllBytes(low));
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task ExportsLooseSoundsWithoutNamingLocalFolders()
    {
        string path = Path.Combine(_dir, "sound", "loose.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [5]);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, Token);
        browser.SelectedRows.Clear();
        browser.SelectedRows.Add(Assert.Single(browser.Rows));
        var bundle = await browser.BundleSoundsAsync(Token);
        Assert.Equal("No profile is open, so no documents were checked.", Assert.Single(bundle.Notes));
        string target = Path.Combine(_dir, "loose.pk3");
        await browser.SaveSoundsAsync(bundle, target, Token);
        Assert.Equal([5], Assert.Single(Members(target)).Value);
        string report = File.ReadAllText(Path.Combine(_dir, "loose.sources.txt"));
        Assert.Contains("Loose file loose.wav", report);
        Assert.DoesNotContain(_dir, report);
    }

    [Fact]
    public async Task ExportsStagedSoundsAndUnsavedDocuments()
    {
        Pack("a.pk3", ("ext_data/sabers/a.sab", "blade\n{\n soundOn sound/on.wav\n}\n"u8.ToArray()), ("sound/on.wav", [1]), ("sound/off.wav", [2]));
        var browser = await SelectSounds(r => r.GamePath == "sound/on.wav");
        string replacement = Loose("new.wav", [7, 7]).Source;
        await browser.ReplaceAsync(replacement, Token);
        var document = _profile.Files.Single(f => f.Extension == ".sab");
        document.ReplaceDocument(document.ParseText(document.CurrentText.Replace("blade", "changed")));
        var bundle = await browser.BundleSoundsAsync(Token);
        Assert.EndsWith("staged replacement", bundle.Items[0].Source);
        Assert.EndsWith("with unsaved edits", bundle.Items[1].Source);
        string target = Path.Combine(_dir, "staged.pk3");
        await browser.SaveSoundsAsync(bundle, target, Token);
        Assert.Equal([7, 7], Members(target)["sound/on.wav"]);
        Assert.StartsWith("changed", System.Text.Encoding.UTF8.GetString(Members(target)["ext_data/sabers/a.sab"]));

        browser.RenameOrMove("sound/new.wav");
        bundle = await browser.BundleSoundsAsync(Token);
        Assert.Equal("sound/new.wav", Assert.Single(bundle.Items).Path);
        Assert.Equal("sound/new.wav was sound/on.wav. Documents with the old name are not included.", Assert.Single(bundle.Notes));
    }

    [Theory]
    [InlineData("out.sources.txt")]
    [InlineData("out.pk3")]
    public async Task SoundExportPublishesBothFilesOrNeither(string blocked)
    {
        Pack("a.pk3", ("sound/on.wav", [1]));
        var browser = await SelectSounds(r => r.GamePath == "sound/on.wav");
        var bundle = await browser.BundleSoundsAsync(Token);
        // A folder with the name of an output passes the check for existing files but stops the final move.
        string folder = Path.Combine(_dir, blocked);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(_dir, "out.pk3");
        var error = await Record.ExceptionAsync(() => browser.SaveSoundsAsync(bundle, target, Token));
        Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
        Assert.Equal(["a.pk3"], Directory.GetFiles(_dir).Select(Path.GetFileName));
        Directory.Delete(folder);
        await browser.SaveSoundsAsync(bundle, target, Token);
        Assert.Equal(["a.pk3", "out.pk3", "out.sources.txt"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("reordered", true)]
    [InlineData("changed", false)]
    [InlineData("missing", false)]
    [InlineData("extra", false)]
    [InlineData("repeated", false)]
    public async Task SoundExportChecksMembersByName(string mode, bool valid)
    {
        Pack("a.pk3", ("sound/a.wav", [1]), ("sound/b.wav", [2]));
        var browser = await SelectSounds(r => r.GamePath == "sound/a.wav", r => r.GamePath == "sound/b.wav");
        var bundle = await browser.BundleSoundsAsync(Token);
        (string, byte[]) a = ("sound/a.wav", [1]), b = ("sound/b.wav", [2]);
        string path = Pack("check.pk3", mode switch
        {
            "reordered" => [b, a],
            "changed" => [a, ("sound/b.wav", [3])],
            "missing" => [a],
            "extra" => [a, b, ("sound/c.wav", [4])],
            _ => [a, a]
        });
        if (valid) bundle.Verify(path);
        else Assert.Throws<InvalidDataException>(() => bundle.Verify(path));
    }

    [Fact]
    public async Task SoundExportRefusesRepeatedPathsAndExistingFiles()
    {
        string low = Pack("a.pk3", ("sound/on.wav", [1]), ("notes.txt", [2]));
        Pack("b.pk3", ("sound/on.wav", [3]));
        var browser = await SelectSounds(r => r.GamePath == "sound/on.wav" && r.Member.Source == low, r => r.GamePath == "sound/on.wav" && r.Member.Source != low);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => browser.BundleSoundsAsync(Token));
        Assert.Contains("Several copies of sound/on.wav", error.Message);
        browser.SelectedRows.RemoveAt(1);
        var bundle = await browser.BundleSoundsAsync(Token);
        string target = Path.Combine(_dir, "out.pk3"), report = Path.Combine(_dir, "out.sources.txt");
        File.WriteAllText(report, "mine");
        await Assert.ThrowsAsync<IOException>(() => browser.SaveSoundsAsync(bundle, target, Token));
        Assert.False(File.Exists(target));
        Assert.Equal("mine", File.ReadAllText(report));
        File.Delete(report);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => bundle.Save(target, canceled.Token));
        Assert.Equal(["a.pk3", "b.pk3"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
        await browser.SaveSoundsAsync(bundle, target, Token);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveSoundsAsync(bundle, target, Token));

        browser.SelectedRows.Add(browser.Rows.Single(r => r.GamePath == "notes.txt"));
        Assert.False(browser.CanBundleSounds);
    }
}
