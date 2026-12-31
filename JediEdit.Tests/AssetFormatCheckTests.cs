using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Input;
using JediEdit.Services;
using JediEdit.ViewModels;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Tests;

public sealed class AssetFormatCheckTests : TempFolderTests
{
    private static void Warns(string path, byte[] data, string reason)
    {
        string? message = AssetFormatCheck.Check(path, data);
        Assert.Contains("OpenJK", message);
        Assert.Contains(reason, message);
    }

    [Fact]
    public void TgaChecksPaletteTypeDepthAndRleDirection()
    {
        byte[] header = new byte[18];
        header[12] = header[14] = 1;
        foreach (var (type, bits) in new (byte, byte)[] { (2, 8), (2, 24), (2, 32), (3, 8), (3, 24), (3, 32), (10, 24), (10, 32) })
        {
            header[2] = type;
            header[16] = bits;
            Assert.Null(AssetFormatCheck.Check("pic.TGA", header));
        }
        foreach (byte origin in new byte[] { 0x10, 0x20, 0x30 })
        {
            header[17] = origin;
            Warns("a.tga", header, "bottom-to-top");
        }
        header[2] = 2;
        Assert.Null(AssetFormatCheck.Check("a.tga", header));
        header[17] = 0;
        header[2] = 10;
        header[16] = 16;
        Warns("a.tga", header, "24 or 32");
        header[2] = 11;
        Warns("a.tga", header, "types");
        header[1] = 1;
        Warns("a.tga", header, "palettes");
    }

    [Fact]
    public void TgaValidatesUnusedColorMapMetadataEvenWithoutAPalette()
    {
        byte[] header = new byte[18];
        header[2] = 2;
        header[12] = header[14] = 1;
        header[16] = 24;
        header[6] = 1;
        header[7] = 24;
        Assert.Null(AssetFormatCheck.Check("a.tga", header));
        header[4] = 1;
        Warns("a.tga", header, "index");
        header[4] = 0;
        header[5] = 1;
        Warns("a.tga", header, "length");
        header[5] = 0;
        header[7] = 16;
        Warns("a.tga", header, "entry size");
        header[7] = 0;
        header[16] = 16;
        Warns("a.tga", header, "8, 24 or 32");
    }

    private static byte[] Png() =>
        [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0, 8, 0, 0, 0, 4, 8, 2, 0, 0, 0];

    [Fact]
    public void PngAcceptsBothRgbDepthsAndRequiresPowerOfTwoDimensions()
    {
        var header = Png();
        Assert.Null(AssetFormatCheck.Check("a.png", header));
        header[25] = 6;
        Assert.Null(AssetFormatCheck.Check("a.png", header));
        header[19] = 3;
        Warns("a.png", header, "power of two");
        header[19] = 1;
        header[23] = 0;
        Warns("a.png", header, "power of two");
        header[23] = 8;
        header[24] = 16;
        Assert.Null(AssetFormatCheck.Check("a.png", header));
        header[25] = 2;
        Assert.Null(AssetFormatCheck.Check("a.png", header));
        header[24] = 4;
        Warns("a.png", header, "RGB");
        header[24] = 8;
        header[25] = 3;
        Warns("a.png", header, "RGB");
    }

    [Fact]
    public void ExtensionSelectsTheLoader()
    {
        byte[] jpeg = [0xff, 0xd8, 0xff, 0xe0];
        Assert.Null(AssetFormatCheck.Check("a.JPG", jpeg));
        Warns("a.JPEG", jpeg, ".jpg");
        Warns("a.jpg", Png(), "JPEG");
        Warns("a.png", jpeg, "PNG");
        Warns("a.bmp", jpeg, "no BMP");
        Warns("a.pcx", jpeg, "PCX");
        Assert.Null(AssetFormatCheck.Check("a.bin", jpeg));
        foreach (string ext in new[] { "png", "jpg", "tga", "wav", "mp3" })
        {
            Warns("a." + ext, [], "OpenJK");
            Warns("a." + ext, [0xff], "OpenJK");
        }
    }

    internal static byte[] Wave(ushort channels, uint rate, int padding = 0)
    {
        byte[] wave = new byte[48 + padding + (padding & 1) + (padding > 0 ? 8 : 0)];
        "RIFF"u8.CopyTo(wave);
        WriteUInt32LittleEndian(wave.AsSpan(4), (uint)wave.Length - 8);
        "WAVE"u8.CopyTo(wave.AsSpan(8));
        if (padding > 0)
        {
            "JUNK"u8.CopyTo(wave.AsSpan(12));
            WriteUInt32LittleEndian(wave.AsSpan(16), (uint)padding);
        }
        var fmt = wave.AsSpan(^36);
        "fmt "u8.CopyTo(fmt);
        fmt[4] = 16;
        fmt[8] = 1;
        WriteUInt16LittleEndian(fmt[10..], channels);
        WriteUInt32LittleEndian(fmt[12..], rate);
        WriteUInt32LittleEndian(fmt[16..], rate * channels * 2);
        WriteUInt16LittleEndian(fmt[20..], (ushort)(channels * 2));
        fmt[22] = 16;
        "data"u8.CopyTo(fmt[24..]);
        WriteUInt32LittleEndian(fmt[28..], 4);
        return wave;
    }

    [Fact]
    public void WaveUsesDestinationAndSkipsPaddedChunks()
    {
        byte[] mono = Wave(1, 44100, 3);
        Assert.Null(AssetFormatCheck.Check("effects/hit.wav", mono));
        Warns("music/song.wav", mono, "immediately");
        Warns("music/song.wav", Wave(1, 22050), "stereo");
        var stereo = Wave(2, 22050);
        Assert.Null(AssetFormatCheck.Check(@"MUSIC\song.WAV", stereo));
        Warns("hit.wav", stereo, "mono");
        Warns("music/song.wav", Wave(2, 48000), "22,050");
        mono[^28] = 3;
        Warns("hit.wav", mono, "PCM");
        Warns("hit.wav", mono[..^16], "complete");
        WriteUInt32LittleEndian(mono.AsSpan(16), uint.MaxValue);
        Warns("hit.wav", mono, "negative");
    }

    [Fact]
    public void WaveRequiresDataAndOnlyEffectsSearchPastExtraChunks()
    {
        var mono = Wave(1, 22050);
        var stereo = Wave(2, 22050);
        Warns("hit.wav", mono[..36], "data chunk");
        Warns("music/song.wav", stereo[..36], "data chunk");
        WriteUInt32LittleEndian(stereo.AsSpan(40), 0);
        Warns("music/song.wav", stereo, "nonempty");
        byte[] extra = [.. mono[..36], .. "JUNK"u8, 1, 0, 0, 0, 42, 0, .. mono[36..]];
        Assert.Null(AssetFormatCheck.Check("hit.wav", extra));
        Warns("music/song.wav", extra, "immediately");
        using var input = new MemoryStream(extra);
        Assert.Null(AssetFormatCheck.Read("hit.wav", input, new byte[AssetFormatCheck.Limit],
            AssetFormatCheck.HeaderSize("hit.wav")));
        Assert.Equal(44, AssetFormatCheck.HeaderSize("hit.wav"));
        using var truncated = new MemoryStream(extra[..46]);
        Assert.Contains("data chunk", AssetFormatCheck.Read("hit.wav", truncated, new byte[AssetFormatCheck.Limit],
            AssetFormatCheck.HeaderSize("hit.wav")));
        stereo[20] = 3;
        Warns("music/song.wav", stereo, "PCM");
    }

    [Fact]
    public void Mp3RequiresStereoForMusicOnly()
    {
        byte[] mono = [0xff, 0xfb, 0x90, 0xc4];
        Assert.Null(AssetFormatCheck.Check("sound/hit.mp3", mono));
        Warns(@"MUSIC\song.MP3", mono, "stereo");
        foreach (byte mode in new byte[] { 0, 0x40, 0x80 })
        {
            mono[3] = mode;
            Assert.Null(AssetFormatCheck.Check("music/song.mp3", mono));
        }
        Warns("music/song.mp3", [.. "ID3"u8, 4, 0, 0, 0, 0, 0, 0, 0xff, 0xfb, 0x90, 0xc0], "stereo");
    }

    [Fact]
    public void Mp3ReadsMpegVersionAndRateAfterId3()
    {
        Assert.Null(AssetFormatCheck.Check("hit.mp3", [0xff, 0xfb, 0x90, 0]));
        Warns("hit.mp3", [0xff, 0xfb, 0x94, 0], "44,100");
        Warns("music/song.mp3", [0xff, 0xf3, 0x90, 0], "44,100");
        byte[] tagged = [.. "ID3"u8, 4, 0, 0, 0, 0, 1, 0, .. new byte[128], 0xff, 0xfb, 0x90, 0];
        Assert.Null(AssetFormatCheck.Check("song.mp3", tagged));
        tagged[^2] = 0x98;
        Warns("song.mp3", tagged, "44,100");
        tagged[7] = 4;
        Assert.Null(AssetFormatCheck.Check("song.mp3", tagged));
    }

    [Fact]
    public void StopsAt64KiBWithoutGuessingAboutALaterHeader()
    {
        var buffer = new byte[AssetFormatCheck.Limit];
        using var input = new MemoryStream(Wave(2, 22050, buffer.Length + 100));
        Assert.Null(AssetFormatCheck.Read("hit.wav", input, buffer, AssetFormatCheck.HeaderSize("hit.wav")));
        Assert.Equal(65536, input.Position);
    }

    [Fact]
    public async Task ReplacementWarningsUseTheGamePathAndNeverBlockExportOrSave()
    {
        var token = TestContext.Current.CancellationToken;
        string path = WriteText("sound/hit.wav", "broken");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, token);
        await browser.FormatChecks;
        var row = Assert.Single(browser.Rows);
        Assert.Contains("Check format", row.RowStatus);
        Assert.Contains("OpenJK", row.Details);
        string exported = Path.Combine(_dir, "original.wav");
        await browser.ExportAsync(exported, token);
        Assert.Equal("broken", File.ReadAllText(exported));
        browser.FormatOnly = true;
        string good = Path.Combine(_dir, "good.bin");
        File.WriteAllBytes(good, Wave(1, 44100, 13));
        await browser.ReplaceAsync(good, token);
        await browser.FormatChecks;
        Assert.Null(row.FormatWarning);
        Assert.Same(row, browser.Selected);
        string bad = Path.Combine(_dir, "bad.bin");
        File.WriteAllBytes(bad, Wave(2, 22050));
        await browser.ReplaceAsync(bad, token);
        await browser.FormatChecks;
        Assert.Contains("mono", row.Details);
        Assert.Contains("Replace", row.RowStatus);
        string output = Path.Combine(_dir, "copy.wav");
        await browser.SaveAsync(output, token);
        await browser.FormatChecks;
        Assert.Equal(File.ReadAllBytes(bad), File.ReadAllBytes(output));
        Assert.Equal("broken", File.ReadAllText(path));
        Assert.Contains("RIFF", row.Details);
    }

    [Fact]
    public async Task BrowserRechecksJpegExtensionAndMp3Destination()
    {
        var token = TestContext.Current.CancellationToken;
        string path = Path.Combine(_dir, "assets.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var image = zip.CreateEntry("gfx/photo.jpeg").Open())
                image.Write([0xff, 0xd8, 0xff, 0xe0]);
            using var audio = zip.CreateEntry("sound/test.mp3").Open();
            audio.Write([0xff, 0xfb, 0x90, 0xc4]);
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, token);
        await browser.FormatChecks;
        var imageRow = browser.Rows.Single(row => row.GamePath == "gfx/photo.jpeg");
        var audioRow = browser.Rows.Single(row => row.GamePath == "sound/test.mp3");
        Assert.Contains(".jpeg", imageRow.FormatWarning);
        Assert.Null(audioRow.FormatWarning);
        browser.Selected = imageRow;
        browser.RenameOrMove("gfx/photo.jpg");
        browser.Selected = audioRow;
        browser.RenameOrMove("music/test.mp3");
        await browser.FormatChecks;
        Assert.Null(imageRow.FormatWarning);
        Assert.Contains("stereo", audioRow.FormatWarning);
        browser.FormatOnly = true;
        Assert.Same(audioRow, Assert.Single(browser.Rows));
    }

    [Fact]
    public async Task RenameAndRevertRecheckOnlyTheAffectedMember()
    {
        var token = TestContext.Current.CancellationToken;
        string path = Path.Combine(_dir, "sound.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var output = zip.CreateEntry("music/a.wav").Open();
            output.Write(Wave(2, 22050));
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, token);
        browser.RenameOrMove("sound/a.wav");
        await browser.FormatChecks;
        Assert.Contains("mono", browser.Selected!.Details);
        browser.Revert();
        await browser.FormatChecks;
        Assert.Null(browser.Selected!.FormatWarning);
    }
}

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task AssetFormatCheck_CancelAfterInventoryKeepsRowsAndDiscardsPendingWarnings() => Run(async () =>
    {
        using var cancellation = new CancellationTokenSource();
        var browser = new AssetBrowserViewModel(null);
        browser.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(browser.Rows) && browser.Rows.Count != 0)
                cancellation.Cancel();
        };
        await browser.BrowseAsync(WriteText("bad.png", "bad"), false, cancellation.Token);
        await browser.FormatChecks;
        Assert.Null(Assert.Single(browser.Rows).FormatWarning);
        Assert.True(browser.CanExport);
    });

    [Fact]
    public Task AssetFormatCheck_FilterUsesTheExactArchiveMember() => Run(async () =>
    {
        string source = PackAssets("audio.pk3", ("sound/hit.wav", AssetFormatCheckTests.Wave(1, 22050)),
            ("sound/hit.wav", AssetFormatCheckTests.Wave(2, 22050)), ("other.dat", [1]));
        var (vm, window) = Open();
        await vm.OpenPathsAsync([source], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        await browser.FormatChecks;
        var filter = Find<CheckBox>(dialog, c => Equals(c.Content, "Check format only"));
        Assert.True(filter.Focus());
        Press(dialog, PhysicalKey.Space);
        Assert.Equal(1, Assert.Single(browser.Rows).Member.Index);
        Assert.Contains("mono", browser.Selected!.Details);
        Assert.Equal("Ambiguous\nCheck format", Find<TextBlock>(dialog, t => t.Text == "Ambiguous\nCheck format").Text);
        Press(dialog, PhysicalKey.Space);
        Assert.Equal(3, browser.Rows.Count);
        dialog.Close();
        await closed;
        window.Close();
    });
}
