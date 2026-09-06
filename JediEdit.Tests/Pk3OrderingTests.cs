using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Mirrors OpenJK paksort (files.cpp:3025): dl_ files sort last (and therefore
/// win, because each sorted pack is pushed onto the head of the search path),
/// everything else compares with FS_PathCmp (case-insensitive, \ and : read as /).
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
    public void DownloadPaks_AlwaysSortLast()
    {
        Assert.Equal(1, Pk3Ordering.Compare("dl_mappack.pk3", "zz_zzz.pk3"));
        Assert.Equal(-1, Pk3Ordering.Compare("zz_zzz.pk3", "dl_mappack.pk3"));
        Assert.Equal(0, Pk3Ordering.Compare("DL_A.pk3", "dl_a.pk3"));
    }

    [Fact]
    public void PriorityOrder_LastSortedWins_DLFirst()
    {
        var names = new[] { "assets1.pk3", "dl_map.pk3", "zz_mb2_custom.pk3", "assets0.pk3" };
        var priority = Pk3Ordering.SortByPriority(names);

        Assert.Equal(
            ["dl_map.pk3", "zz_mb2_custom.pk3", "assets1.pk3", "assets0.pk3"],
            priority);
    }

    [Fact]
    public void MixedSeparators_CompareAsSlashes()
    {
        Assert.Equal(0, Pk3Ordering.PathCmp("a\\b.pk3", "a/b.pk3"));
        Assert.Equal(0, Pk3Ordering.PathCmp("a:b.pk3", "a/b.pk3"));
    }
}
