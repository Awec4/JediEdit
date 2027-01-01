using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Tests;

public sealed class ModuleBuildTests : TempFolderTests
{
    private static byte[] Library(bool wide = false)
    {
        var bytes = new byte[128];
        "MZ"u8.CopyTo(bytes);
        bytes[60] = 64;
        "PE\0\0"u8.CopyTo(bytes.AsSpan(64));
        WriteUInt16LittleEndian(bytes.AsSpan(68), wide ? (ushort)0x8664 : (ushort)0x14c);
        bytes[87] = 0x20;
        bytes[88] = 0x0b;
        bytes[89] = wide ? (byte)2 : (byte)1;
        return bytes;
    }

    [Fact]
    public void RejectUnknownModuleAndWrongPlatform()
    {
        var id = Guid.NewGuid();
        Assert.Throws<InvalidDataException>(() => ModuleBuild.Create(id, GameKind.JA, "other.dll", Library()));
        Assert.Throws<InvalidDataException>(() => ModuleBuild.Create(id, GameKind.MB2, "swgluix86_64.dll", Library(true)));
        Assert.Throws<InvalidDataException>(() => ModuleBuild.Create(id, GameKind.SWGL, "swgluix86_64.dll", Library()));
        Assert.True(ModuleBuild.Known(GameKind.SWGL, "swgluix86_64.dll"));
        byte[] elf = new byte[52];
        "\u007fELF"u8.CopyTo(elf);
        elf[4] = elf[5] = 1;
        elf[16] = elf[18] = 3;
        Assert.Equal("uii386.so", ModuleBuild.Create(id, GameKind.MB2, "uii386.so", elf).Module);
    }

    [Fact]
    public async Task LinkOnlyExactProfileSourceAndBuildThenReopenOpaqueBytes()
    {
        var token = TestContext.Current.CancellationToken;
        const string name = "cgamex86.dll";
        string path = Path.Combine(_dir, name), input = Path.Combine(_dir, "input.pk3");
        string output = Path.Combine(_dir, "output.pk3");
        using (var zip = ZipFile.Open(input, ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry(name).Open()) stream.Write(Library());
        var original = File.ReadAllBytes(input);
        var settings = new ProfileSettings { Kind = GameKind.MB2 };
        var browser = new AssetBrowserViewModel(new GameProfile(settings));
        await browser.BrowseAsync(input, true, token);
        browser.Selected = browser.Rows.Single();
        await browser.ExportBuildRecordAsync(path + ".json", token);
        var record = JsonSerializer.Deserialize<ModuleBuild>(File.ReadAllBytes(path + ".json"))!;
        var bytes = Library();
        bytes[^1] = 255;
        record = record with { OutputSha256 = Convert.ToHexString(SHA256.HashData(bytes)) };
        File.WriteAllBytes(path, bytes);
        foreach (var wrong in new[] { record with { ProfileId = Guid.NewGuid() }, record with { Game = "JA" },
            record with { SourceSha256 = "stale" }, record with { OutputSha256 = "" }, record with { Module = "uix86.dll" } })
        {
            File.WriteAllBytes(path + ".json", wrong.Serialize());
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.LinkModuleAsync(path, token));
            Assert.False(browser.HasChanges);
        }
        File.WriteAllBytes(path + ".json", record.Serialize());
        File.WriteAllBytes(path, Library(true));
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.LinkModuleAsync(path, token));
        File.WriteAllBytes(path, bytes);
        await browser.LinkModuleAsync(path, token);
        settings.Id = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(output, token));
        settings.Id = record.ProfileId;
        await browser.SaveAsync(output, token);
        Assert.Equal(original, File.ReadAllBytes(input));
        using var result = ZipFile.OpenRead(output);
        using var file = result.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, token);
        Assert.Equal(bytes, buffer.ToArray());
    }
}
