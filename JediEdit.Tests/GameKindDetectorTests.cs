using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public class GameKindDetectorTests
{
    private static string Base(string sub) => System.IO.Path.Combine(TestPaths.ExampleFiles, sub);

    [CorpusFact]
    public void DetectsJa_FromAssetsPaks()
    {
        // ExampleFiles/base contains assets0-3.pk3.
        Assert.Equal(GameKind.JA, GameKindDetector.Detect(Base("base")));
    }

    [CorpusFact]
    public void DetectsMb2_FromModFolderName()
    {
        Assert.Equal(GameKind.MB2, GameKindDetector.Detect(Base("MBII")));
    }

    [Fact]
    public void DetectsMb2_FromZzMb2Pk3Name()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", "mb2-detect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "zz_mb2_example.pk3"), "placeholder");
            Assert.Equal(GameKind.MB2, GameKindDetector.Detect(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DetectsSwgl_FromPk3Name()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", "swgl-detect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "zz_swgl_assets.pk3"), "placeholder");
            Assert.Equal(GameKind.SWGL, GameKindDetector.Detect(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void FallsBackToJa_WhenUnknown()
    {
        Assert.Equal(GameKind.JA, GameKindDetector.Detect(null));
    }
}
