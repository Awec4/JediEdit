using System;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public class DuplicateDetectionTests
{
    private static GameProfile ProfileWithFiles(params (byte[] bytes, string entryPath, string? sourcePk3, string? loose)[] files)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        foreach (var f in files)
        {
            profile.AddFile(new GameFile(f.bytes, f.entryPath, f.sourcePk3, f.loose, 0));
        }

        return profile;
    }

    [Fact]
    public void LastSortedPk3Wins_OverEarlier()
    {
        var profile = ProfileWithFiles(
            (new byte[] { 1 }, @"ext_data\MB2\character\kyle.mbch", @"C:\game\base\assets1.pk3", null),
            (new byte[] { 2 }, @"ext_data/MB2/character/kyle.mbch", @"C:\game\base\assets0.pk3", null));

        var entries = profile.BuildEntries().ToList();

        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(2, e.DuplicateCount));

        var winner = entries.Single(e => e.IsDuplicateWinner);
        Assert.EndsWith("assets1.pk3", winner.File.SourcePk3Path);
    }

    [Fact]
    public void DownloadPak_BeatsEverything()
    {
        var profile = ProfileWithFiles(
            (new byte[] { 1 }, "x/file.mbch", @"C:\game\base\zz_last.pk3", null),
            (new byte[] { 2 }, "x/file.mbch", @"C:\game\base\dl_fix.pk3", null));

        var entries = profile.BuildEntries().ToList();
        var winner = entries.Single(e => e.IsDuplicateWinner);
        Assert.EndsWith("dl_fix.pk3", winner.File.SourcePk3Path);
    }

    [Fact]
    public void Pk3BeatsLoose_FsDirBeforePak0()
    {
        var profile = ProfileWithFiles(
            (new byte[] { 1 }, "kyle.mbch", null, @"C:\loose\kyle.mbch"),
            (new byte[] { 2 }, "kyle.mbch", @"C:\game\base\assets0.pk3", null));

        var entries = profile.BuildEntries().ToList();
        var winner = entries.Single(e => e.IsDuplicateWinner);
        Assert.NotNull(winner.File.SourcePk3Path);
        var loose = entries.Single(e => e.File.SourcePk3Path == null);
        Assert.True(loose.IsShadowed);
    }

    [Fact]
    public void UniqueEntries_AreNotFlagged()
    {
        var profile = ProfileWithFiles(
            (new byte[] { 1 }, "a.mbch", null, @"C:\loose\a.mbch"));

        var entries = profile.BuildEntries().ToList();
        Assert.Equal(1, entries[0].DuplicateCount);
        Assert.False(entries[0].IsDuplicateWinner);
        Assert.False(entries[0].IsShadowed);
        Assert.Equal(string.Empty, entries[0].DuplicateSummary);
    }

    [Fact]
    public void LooseDuplicate_LaterLoadedWins()
    {
        // The old code passed AddOrder=0 for every file, so loose duplicates
        // always tied and the first-loaded copy won, contradicting the rule
        // documented in DuplicateResolver (loose: later-loaded wins).
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        profile.AddFile(new GameFile(new byte[] { 1 }, "kyle.mbch", null, @"C:\loose\old\kyle.mbch", 0));
        profile.AddFile(new GameFile(new byte[] { 2 }, "kyle.mbch", null, @"C:\loose\new\kyle.mbch", 0));

        var entries = profile.BuildEntries().ToList();
        var winner = entries.Single(e => e.IsDuplicateWinner);

        Assert.EndsWith(@"new\kyle.mbch", winner.File.LoosePath, StringComparison.OrdinalIgnoreCase);
        Assert.True(entries.Single(e => e.File.LoosePath!.EndsWith(@"old\kyle.mbch", StringComparison.OrdinalIgnoreCase)).IsShadowed);
    }
}
