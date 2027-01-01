using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class FontAtlasTests : TempFolderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResolveProfileAtlasAndCheckLocalizedRectangle(bool shader)
    {
        var profile = new Models.Game.GameProfile(new Models.Game.ProfileSettings { GameDirectory = _dir });
        string image = shader ? "textures/letters.png" : "fonts/ui.png";
        string file = Path.Combine(_dir, image);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, GameImageDecoder.EncodePng(16, 8, new byte[16 * 8 * 4]));
        if (shader)
            profile.AddFile(new Models.Game.GameFile("fonts/ui\n{\n{\nclampmap textures/letters.png\n}\n}"u8.ToArray(),
                "shaders/font.shader", "a.pk3", null, 0));
        var data = new byte[FontAtlas.Size];
        const int start = 233 * 28;
        data[start] = data[start + 2] = 4;
        void Set(int offset, float value) =>
            System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(start + offset), value);
        Set(20, .25f);
        Set(24, .5f);
        string Inspect() => FontAtlas.Inspect(data, "fonts/ui.fontdat", profile, TestContext.Current.CancellationToken);
        string report = Inspect();
        Assert.Contains(image, report);
        Assert.DoesNotContain("slot 233.", report);
        Set(20, .01f);
        Assert.Contains("Invalid bounds at slot 233.", Inspect());
        Set(20, float.NaN);
        Assert.Contains("Invalid bounds at slot 233.", Inspect());
    }

    [Fact]
    public void UnknownLayoutsAndMissingSlotsStayDistinct()
    {
        byte[] bytes = new byte[FontAtlas.Size];
        Assert.Contains("truncated", FontAtlas.Check(bytes[..^1], 32, 32));
        Assert.Contains("Missing Latin-1 slot 233", FontAtlas.Check(bytes, 32, 32));
        Assert.Contains("Missing", FontAtlas.Inspect(bytes, "a.fontdat", null, TestContext.Current.CancellationToken));
        bytes[28] = 33;
        Assert.Contains("Invalid bounds at slot 1.", FontAtlas.Check(bytes, 32, 32));
    }
}
