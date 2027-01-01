using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class CinematicTests : TempFolderTests
{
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
