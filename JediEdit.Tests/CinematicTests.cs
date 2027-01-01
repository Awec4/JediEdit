using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class CinematicTests : TempFolderTests
{
    [Fact]
    public async Task TranscodeChecksToolCancellationAndProfileBeforeStaging()
    {
        var token = TestContext.Current.CancellationToken;
        string tool = Path.Combine(_dir, "ffmpeg"), input = Path.Combine(_dir, "source.mp4");
        File.WriteAllBytes(input, [1, 2, 3]);
        byte[] movie = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8, 0, 0, 0, 0, 0,
            16, 0, 16, 0, 8, 0, 4, 0, 0x11, 16, 2, 0, 0, 0, 0, 0, 0, 0];
        string target = Path.Combine(_dir, "movie.roq");
        File.WriteAllBytes(target, movie);
        var browser = new AssetBrowserViewModel(new GameProfile(new ProfileSettings { Kind = GameKind.SWGL }))
            { CinematicTool = tool };
        await browser.BrowseAsync(target, false, token);
        browser.Selected = browser.Rows.Single();
        await browser.FormatChecks;
        await Assert.ThrowsAsync<FileNotFoundException>(() => browser.TranscodeAsync(input, token));
        File.WriteAllText(tool, "");
        using var cancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.TranscodeAsync(input, cancel.Token, (start, ct) =>
        {
            cancel.Cancel();
            return Task.FromResult((0, ""));
        }));
        byte[] result = [.. movie[..8], 0x21, 16, 0, 46, 0, 0, 0, 0, .. new byte[11776], .. movie[8..]];
        Task<(int, string)> Run(System.Diagnostics.ProcessStartInfo start, CancellationToken ct)
        {
            Assert.False(start.UseShellExecute);
            Assert.Contains(input, start.ArgumentList);
            File.WriteAllBytes(start.ArgumentList.Last(), result);
            return Task.FromResult((0, ""));
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.TranscodeAsync(input, token, Run));
        Assert.False(browser.HasChanges);
        result = movie.ToArray();
        result[16] = 32;
        await browser.TranscodeAsync(input, token, Run);
        string copy = Path.Combine(_dir, "copy.roq");
        await browser.SaveAsync(copy, token);
        Assert.Equal(result, File.ReadAllBytes(copy));
        Assert.Equal(movie, File.ReadAllBytes(target));
    }

    [Fact]
    public async Task RealFfmpegOutputPassesTheProfileChecks()
    {
        string tool = ExternalTool.Find("JEDIEDIT_TEST_FFMPEG");
        var token = TestContext.Current.CancellationToken;
        // Uncompressed 20x20 video whose size needs padding.
        string input = Path.Combine(_dir, "source.y4m");
        using (var video = File.Create(input))
        {
            video.Write("YUV4MPEG2 W20 H20 F30:1 Ip A1:1 C420jpeg\n"u8);
            for (int frame = 0; frame < 4; frame++)
            {
                video.Write("FRAME\n"u8);
                byte[] pixels = new byte[600];
                Array.Fill(pixels, (byte)(60 + frame * 30));
                video.Write(pixels);
            }
        }
        byte[] movie = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8, 0, 0, 0, 0, 0,
            16, 0, 16, 0, 8, 0, 4, 0, 0x11, 16, 2, 0, 0, 0, 0, 0, 0, 0];
        string target = Path.Combine(_dir, "movie.roq");
        File.WriteAllBytes(target, movie);
        var browser = new AssetBrowserViewModel(new GameProfile(new ProfileSettings { Kind = GameKind.JA })) { CinematicTool = tool };
        await browser.BrowseAsync(target, false, token);
        browser.Selected = browser.Rows.Single();
        await browser.FormatChecks;
        await browser.TranscodeAsync(input, token);
        string copy = Path.Combine(_dir, "copy.roq");
        await browser.SaveAsync(copy, token);
        Assert.NotEqual(movie, File.ReadAllBytes(copy));
        Assert.Equal(movie, File.ReadAllBytes(target));
    }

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
        Assert.Null(browser.Selected!.FormatWarning);
        Assert.DoesNotContain("Check format", browser.Selected.RowStatus);
        Assert.Contains("Playback unverified", browser.Selected.Details);
        browser.FormatOnly = true;
        Assert.Empty(browser.Rows);
        browser.FormatOnly = false;
        browser.Selected = browser.Rows.Single();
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

    [Theory]
    [InlineData("video/intro.bik")]
    [InlineData("video/intro.roq")]
    public async Task UnrecognizedMoviesCanBeDuplicatedButNotReplaced(string member)
    {
        var token = TestContext.Current.CancellationToken;
        byte[] movie = "BIKi and more than sixteen bytes"u8.ToArray();
        string input = Path.Combine(_dir, "input.pk3"), output = Path.Combine(_dir, "output.pk3");
        using (var archive = System.IO.Compression.ZipFile.Open(input, System.IO.Compression.ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry(member).Open()) stream.Write(movie);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(input, true, token);
        browser.Selected = browser.Rows.Single();
        await browser.FormatChecks;
        Assert.False(browser.CanReplace);
        Assert.True(browser.CanDuplicate);
        string copy = member.Replace("intro", "copy");
        browser.Duplicate(copy);
        await browser.SaveAsync(output, token);
        using var zip = System.IO.Compression.ZipFile.OpenRead(output);
        using var result = zip.GetEntry(copy)!.Open();
        using var bytes = new MemoryStream();
        await result.CopyToAsync(bytes, token);
        Assert.Equal(movie, bytes.ToArray());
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
    public void TruncatedFirstChunkIsNotReportedAsComplete()
    {
        byte[] data = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        int size = AssetFormatCheck.HeaderSize("a.roq");
        string? Read(byte[] bytes) =>
            AssetFormatCheck.Read("a.roq", new MemoryStream(bytes), new byte[AssetFormatCheck.Limit], size);
        Assert.Contains("Truncated first", Read(data[..20]));
        Assert.Contains("Compatibility unknown", Read(data));
        Assert.Contains("not checked for truncation", AssetFormatCheck.Check("a.roq", data[..20]));
        Assert.Contains("Compatibility unknown", AssetFormatCheck.Check("a.roq", data));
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
