using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public class GameKindDetectorTests
{
    [Fact]
    public void DetectsJa_FromAssetsPaks()
    {
        string root = Path.Combine(Path.GetTempPath(), "jediedit-tests", "ja-folder-" + Guid.NewGuid().ToString("N"));
        string dir = Path.Combine(root, "base");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "assets0.pk3"), "placeholder");
            Assert.Equal(GameKind.JA, GameKindDetector.Detect(dir));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void DetectsMb2_FromModFolderName()
    {
        string root = Path.Combine(Path.GetTempPath(), "jediedit-tests", "mb2-folder-" + Guid.NewGuid().ToString("N"));
        string dir = Path.Combine(root, "MBII");
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Equal(GameKind.MB2, GameKindDetector.Detect(dir));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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
