using JediEdit.Models.Game;

namespace JediEdit.Tests;

public sealed class GameKindDetectorTests : TempFolderTests
{
    [Theory]
    [InlineData("base/assets0.pk3", GameKind.JA)]
    [InlineData("mod/zz_mb2_example.pk3", GameKind.MB2)]
    [InlineData("mod/zz_swgl_assets.pk3", GameKind.SWGL)]
    [InlineData("MBII/readme.txt", GameKind.MB2)] // from the folder name
    [InlineData("mod/readme.txt", GameKind.JA)]
    public void Detects(string file, GameKind expected) =>
        Assert.Equal(expected, GameKindDetector.Detect(Path.GetDirectoryName(WriteText(file, "placeholder"))));

    [Fact]
    public void FallsBackToJa_WhenUnknown() => Assert.Equal(GameKind.JA, GameKindDetector.Detect(null));
}
