using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Mirrors the OpenJK search path (files.cpp): the mod folder beats base, the pk3 whose
/// name sorts last wins within a folder, and dl_ pk3s load only when a server needs them.
/// Names compare with FS_PathCmp (case-insensitive, \ and : read as /).
/// </summary>
public class Pk3OrderingTests
{
    [Theory]
    [InlineData("assets0.pk3", "assets1.pk3", -1)]
    [InlineData("ASSETS0.pk3", "assets0.pk3", 0)]
    [InlineData("z_MBLegends.pk3", "assets2.pk3", 1)]
    [InlineData("assets1.pk3", "assets10.pk3", -1)]
    [InlineData("zz_mb2.pk3", "zz_mb1.pk3", 1)]
    public void PathCmp_MatchesFsPathCmp(string a, string b, int expectedSign)
    {
        int result = Math.Sign(Pk3Ordering.PathCmp(a, b));
        Assert.Equal(expectedSign, result);
    }

    [Fact]
    public void PriorityOrder_IsModFolderThenLastName_WithDownloadsLast()
    {
        string[] expected =
        [
            "game/MBII/zz_custom.pk3", "Downloads/new.pk3", "game/MBII/MBAssets.pk3",
            "game/Base/zz_x.pk3", "game/base/assets1.pk3", "game/base/assets0.pk3",
            "game/MBII/DL_map.pk3", "game/base/dl_zz.pk3"
        ];

        Assert.Equal(expected, expected.Reverse()
            .OrderByDescending(p => p, Comparer<string>.Create(Pk3Ordering.Compare)));
    }

    // These fail on Linux and macOS if the code relies on System.IO.Path to split names.
    [Theory]
    [InlineData(@"C:\game\Base\a.pk3", 1, false)]
    [InlineData(@"C:\game/base\DL_a.pk3", 1, true)]
    [InlineData(@"C:\base\MBII\a.pk3", 2, false)]
    [InlineData("/game/base/dl_a.pk3", 1, true)]
    [InlineData("dl_a.pk3", 2, true)]
    [InlineData(@"C:\dl_x\a.pk3", 2, false)]
    public void Pk3Paths_SplitAtEitherSeparator(string path, int tier, bool download)
    {
        Assert.Equal(tier, Pk3Ordering.FolderTier(path));
        Assert.Equal(download, Pk3Ordering.IsDownloadPak(path));
    }

    [Theory]
    [InlineData(@"C:\game\Base\shaders\a.shader", 1)]
    [InlineData("C:/base/MBII/shaders/a.shader", 2)]
    [InlineData("C:/work/mymod/ext_data/mb2/character/a.mbch", 2)]
    [InlineData("C:/game/MBII/levelshots/a.tga", 2)]
    [InlineData("C:/game/MBII/fonts/a.tga", 2)]
    [InlineData("C:/game/MBII/menu/art/a.tga", 2)]
    [InlineData("C:/game/base/music/a.mp3", 1)]
    [InlineData("C:/loose/a.mbch", 0)]
    [InlineData("C:/base/a.mbch", 0)]
    [InlineData("a.mbch", 0)]
    public void LooseFolderTier_FollowsTheGameFolderLayout(string path, int expected) =>
        Assert.Equal(expected, Pk3Ordering.LooseFolderTier(path));

    [Fact]
    public void MixedSeparators_CompareAsSlashes()
    {
        Assert.Equal(0, Pk3Ordering.PathCmp("a\\b.pk3", "a/b.pk3"));
        Assert.Equal(0, Pk3Ordering.PathCmp("a:b.pk3", "a/b.pk3"));
    }
}
