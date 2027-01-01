using System.IO.Compression;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Tests;

public sealed class NavigationOutputTests : TempFolderTests
{
    [Fact]
    public async Task NavigationTracksMapThroughSave()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(0x7a0148a4u ^ 0x52d821af ^ 0xe80ac15f ^ 0x9d72a67a, NavigationOutput.Checksum("abc"u8, token));
        string input = Path.Combine(_dir, "maps.pk3"), output = Path.Combine(_dir, "output.pk3");
        string path = Path.Combine(_dir, "generated.nav");
        byte[] map = new byte[152];
        "RBSP"u8.CopyTo(map);
        map[4] = 1;
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry("maps/demo.bsp").Open()) stream.Write(map);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(input, true, token);
        var row = browser.Selected = browser.Rows.Single();
        byte[] nav = new byte[12 + 40 + 512];
        "5VNJ"u8.CopyTo(nav);
        nav[8] = 1;
        "EDON"u8.CopyTo(nav.AsSpan(12));
        nav[44] = 1;
        File.WriteAllBytes(path, nav);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.StageNavigationAsync(path, token));
        Assert.False(browser.HasChanges);
        WriteUInt32LittleEndian(nav.AsSpan(4), NavigationOutput.Checksum(map, token));
        File.WriteAllBytes(path, nav);
        await browser.StageNavigationAsync(path, token);
        browser.Selected = row;
        map[100]++;
        string changed = Path.Combine(_dir, "changed.bsp");
        File.WriteAllBytes(changed, map);
        await browser.ReplaceAsync(changed, token);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(output, token));
        Assert.False(File.Exists(output));
        browser.Revert();
        browser.Selected = browser.Rows.Single(r => r.GamePath == "maps/demo.nav");
        await browser.SaveAsync(output, token);
        using var result = ZipFile.OpenRead(output);
        using var file = result.GetEntry("maps/demo.nav")!.Open();
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes, token);
        Assert.Equal(nav, bytes.ToArray());
    }
}
