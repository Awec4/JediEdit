using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class CinematicTests : TempFolderTests
{
    [Fact]
    public async Task StageUndoAndReopenShortMovie()
    {
        var token = TestContext.Current.CancellationToken;
        byte[] movie = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8, 0, 0, 0, 0, 0,
            16, 0, 16, 0, 8, 0, 4, 0, 0x11, 16, 2, 0, 0, 0, 0, 0, 0, 0];
        string input = Path.Combine(_dir, "input.pk3"), output = Path.Combine(_dir, "output.pk3");
        const string member = "video/test.roq";
        using (var archive = System.IO.Compression.ZipFile.Open(input, System.IO.Compression.ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry(member).Open()) stream.Write(movie);
        byte[] original = File.ReadAllBytes(input);
        var browser = new AssetBrowserViewModel(new GameProfile(new ProfileSettings()));
        await browser.BrowseAsync(input, true, token);
        browser.Selected = browser.Rows.Single();
        await browser.FormatChecks;
        string path = Path.Combine(_dir, "new.roq");
        File.WriteAllBytes(path, movie[..^1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.ReplaceAsync(path, token));
        movie[16] = 32;
        File.WriteAllBytes(path, movie);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.ReplaceAsync(path, new(true)));
        Assert.False(browser.HasChanges);
        await browser.ReplaceAsync(path, token);
        browser.UndoAsset();
        Assert.False(browser.HasChanges);
        browser.RedoAsset();
        await browser.SaveAsync(output, token);
        Assert.Equal(original, File.ReadAllBytes(input));
        using var zip = System.IO.Compression.ZipFile.OpenRead(output);
        using var result = zip.GetEntry(member)!.Open();
        using var bytes = new MemoryStream();
        await result.CopyToAsync(bytes, token);
        Assert.Equal(movie, bytes.ToArray());
    }

    [Fact]
    public async Task UnknownAndTruncatedMoviesStayExportable()
    {
        byte[] movie = new byte[24];
        new byte[] { 0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8 }.CopyTo(movie, 0);
        string input = Path.Combine(_dir, "test.roq");
        File.WriteAllBytes(input, movie);
        var browser = new AssetBrowserViewModel(new GameProfile(new ProfileSettings { Kind = GameKind.MB2 }));
        var token = TestContext.Current.CancellationToken;
        await browser.BrowseAsync(input, false, token);
        browser.Selected = browser.Rows.Single();
        await browser.FormatChecks;
        Assert.True(browser.CanReplace && browser.CanExport);
        string bad = Path.Combine(_dir, "bad.roq");
        File.WriteAllBytes(bad, movie[..16]);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.ReplaceAsync(bad, token));
        Assert.False(browser.HasChanges);
        var unknown = new AssetBrowserViewModel(null);
        await unknown.BrowseAsync(bad, false, token);
        unknown.Selected = unknown.Rows.Single();
        await unknown.FormatChecks;
        Assert.False(unknown.CanReplace);
        Assert.True(unknown.CanExport);
        Assert.Contains("Truncated", unknown.Selected.FormatWarning);
    }

    [Fact]
    public void StereoFirstChunkIsOnlyObservedInTwoProfiles()
    {
        byte[] header = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 0x21, 0x10, 0, 46, 0, 0, 0, 0];
        Assert.True(AssetFormatCheck.ProbeMovie("a.roq", header, 11792, GameKind.JA).Observed);
        Assert.False(AssetFormatCheck.ProbeMovie("a.roq", header, 11792, GameKind.SWGL).Observed);
        Assert.False(AssetFormatCheck.ProbeMovie("a.roq", header, 11792, null).Observed);
    }

    [Fact]
    public void DistinguishUnknownFromMalformedAndRecognized()
    {
        byte[] header = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8, 0, 0, 0, 0, 0];
        Assert.Contains("recognized", AssetFormatCheck.Check("a.roq", header));
        Assert.Contains("Truncated", AssetFormatCheck.Check("a.roq", header[..8]));
        header[12] = 2;
        Assert.Contains("Malformed", AssetFormatCheck.Check("a.roq", header));
        header[0] = 0;
        Assert.Contains("Unknown", AssetFormatCheck.Check("a.roq", header));
    }
}
