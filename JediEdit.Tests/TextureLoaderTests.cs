using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using SkiaSharp;

namespace JediEdit.Tests;

public sealed class TextureLoaderTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly GameProfile _profile;

    public TextureLoaderTests() => _profile = new(new ProfileSettings { GameDirectory = _root.FullName });

    public void Dispose() => _root.Delete(true);

    private string Write(string name, byte[] bytes)
    {
        string path = Path.Combine(_root.FullName, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Png(byte red) => GameImageDecoder.EncodePng(1, 1, [red, 42, 27, 65]);

    [Fact]
    public void PngPreservesStraightAlphaAndSharesPixelsAcrossUsages()
    {
        Write("HeAd.PNG", Png(211));
        var color = _profile.Textures.Load("head");
        var normal = _profile.Textures.Load("HEAD.png", TextureUsage.LinearData);
        Assert.False(color.IsFallback, color.Diagnostic);
        Assert.Equal(TextureUsage.SrgbColor, color.Usage);
        Assert.Equal(TextureUsage.LinearData, normal.Usage);
        Assert.Same(color.Image, normal.Image);
        Assert.Equal(new byte[] { 211, 42, 27, 65 }, normal.Image.Rgba.ToArray());
        Assert.Empty(_profile.Files);
    }

    [Fact]
    public void JpegDecodesToOpaqueRgba()
    {
        using var bitmap = new SKBitmap(3, 2);
        bitmap.Erase(SKColors.Red);
        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        Write("test.jpeg", data.ToArray());
        var result = _profile.Textures.Load("test.jpg");
        Assert.False(result.IsFallback, result.Diagnostic);
        Assert.Equal((3, 2), (result.Image.Width, result.Image.Height));
        Assert.InRange(result.Image.Rgba.Span[0], 245, 255);
        Assert.Equal(255, result.Image.Rgba.Span[3]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    public void BottomRightTgaDecodesToTopLeftRgba(byte type)
    {
        byte[] header = new byte[18];
        header[2] = type;
        header[12] = header[14] = 2;
        header[16] = 32;
        header[17] = 0x18;
        byte[] packet = type == 10 ? [3] : [];
        Write("test.tga", [.. header, .. packet, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16]);
        var texture = _profile.Textures.Load("test");
        Assert.False(texture.IsFallback, texture.Diagnostic);
        Assert.Equal(new byte[] { 15, 14, 13, 16, 11, 10, 9, 12, 7, 6, 5, 8, 3, 2, 1, 4 },
            texture.Image.Rgba.ToArray());
    }

    [Fact]
    public void InvalidMissingAndOversizedTexturesUseRecoverableFallback()
    {
        var loader = _profile.Textures;
        var missing = loader.Load("test.png");
        Assert.True(missing.IsFallback);
        Assert.Contains("test.png", missing.Diagnostic);
        Write("test.png", [1, 2, 3]);
        Assert.Same(missing.Image, loader.Load("test.png").Image);
        int width = GameImageDecoder.MaxTextureDimension + 1;
        Write("test.png", GameImageDecoder.EncodePng(width, 1, new byte[width * 4]));
        Assert.True(loader.Load("test.png").IsFallback);
        Write("test.png", Png(21));
        Assert.False(loader.Load("test.png").IsFallback);
        Assert.Throws<ArgumentException>(() => loader.Load("../test.png"));
    }

    [Fact]
    public void RevisionAndProfileChangesDiscardOldPixels()
    {
        string path = Write("test.png", Png(1));
        var loader = _profile.Textures;
        var original = loader.Load("test").Image;
        var timestamp = File.GetLastWriteTimeUtc(path);
        Write("test.png", Png(2));
        File.SetLastWriteTimeUtc(path, timestamp.AddMinutes(1));
        var updated = loader.Load("test").Image;
        Assert.NotSame(original, updated);
        Assert.Equal(2, updated.Rgba.Span[0]);
        string dir = _root.CreateSubdirectory("other").FullName;
        File.WriteAllBytes(Path.Combine(dir, "test.png"), Png(3));
        _profile.UpdateSettings(new ProfileSettings { GameDirectory = dir });
        Assert.Equal(3, loader.Load("test").Image.Rgba.Span[0]);
    }

    [Fact]
    public void ArchiveWinnerReplacesLooseTextureAndDoesNotStayOpen()
    {
        Write("test.png", Png(1));
        var loader = _profile.Textures;
        Assert.Equal(1, loader.Load("test").Image.Rgba.Span[0]);
        string path = Path.Combine(_root.FullName, "a.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry("TEST.PNG").Open())
        {
            stream.Write(Png(2));
        }
        new FileService().LoadPk3(_profile, path);
        var result = loader.Load("test.png");
        Assert.Equal(path, result.Source?.ArchivePath);
        Assert.Equal(2, result.Image.Rgba.Span[0]);
        using var exclusive = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
    }

    [Fact]
    public async Task ConcurrentUsersShareOneDecodedImage()
    {
        Write("shared.png", Png(78));
        var results = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => Task.Run(() => _profile.Textures.Load("shared.png"))));
        Assert.All(results, result =>
        {
            Assert.False(result.IsFallback, result.Diagnostic);
            Assert.Same(results[0].Image, result.Image);
        });
    }

    [Fact]
    public void ArchiveReplacementInvalidatesCachedEntry()
    {
        string path = Path.Combine(_root.FullName, "textures.pk3");
        void WritePack(byte red)
        {
            using var output = File.Create(path);
            using var archive = new ZipArchive(output, ZipArchiveMode.Create);
            using var stream = archive.CreateEntry("gfx/mask.png").Open();
            stream.Write(Png(red));
        }

        WritePack(70);
        new FileService().LoadPk3(_profile, path);
        var first = _profile.Textures.Load("gfx/mask");
        var time = File.GetLastWriteTimeUtc(path);
        WritePack(90);
        File.SetLastWriteTimeUtc(path, time.AddMinutes(1));
        var next = _profile.Textures.Load(@"GFX\MASK.PNG");
        Assert.Equal(70, first.Image.Rgba.Span[0]);
        Assert.Equal(90, next.Image.Rgba.Span[0]);
    }

    [Fact]
    public void RejectsOverlongRlePacketsAndOversizedInputs()
    {
        byte[] invalid = new byte[22];
        invalid[2] = 10;
        invalid[12] = invalid[14] = 1;
        invalid[16] = 24;
        invalid[18] = 0x81;
        Write("invalid.tga", invalid);
        Assert.True(_profile.Textures.Load("invalid.tga").IsFallback);
        using (var stream = File.Create(Path.Combine(_root.FullName, "large.jpg")))
        {
            stream.SetLength(GameImageDecoder.MaxTextureBytes + 1L);
        }
        Assert.Contains("limit", _profile.Textures.Load("large.jpg").Diagnostic);
    }

    [Fact]
    public void ByteBudgetEvictsLeastRecentlyUsedTexture()
    {
        foreach (string name in new[] { "a", "b", "c" }) Write(name + ".png", Png(2));
        var loader = new TextureLoader(_profile, 8);
        var a = loader.Load("a").Image;
        var b = loader.Load("b").Image;
        Assert.Same(a, loader.Load("a").Image);
        loader.Load("c");
        Assert.Same(a, loader.Load("a").Image);
        Assert.NotSame(b, loader.Load("b").Image);
        loader.Clear();
        Assert.NotSame(a, loader.Load("a").Image);
    }
}
