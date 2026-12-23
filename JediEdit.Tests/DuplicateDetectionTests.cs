using System;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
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
    public void IdenticalBytesAcrossNames_ListOnlyExactMatchesAndKeepPriorityLocalToPath()
    {
        var profile = ProfileWithFiles(
            ([1], @"characters\KYLE.mbch", "a.pk3", null),
            ([2], "characters/kyle.mbch", "b.pk3", null),
            ([1], "renamed.mbch", null, "loose/renamed.mbch"),
            ([3], "kyle.npc", null, "loose/kyle.npc"));

        var entries = profile.BuildEntries().ToList();
        var winner = entries.Single(e => e.IsDuplicateWinner);
        Assert.Equal("b.pk3", winner.File.SourcePk3Path);
        Assert.Equal(2, winner.DuplicateCount);
        Assert.Equal("a.pk3", entries.Single(e => e.IsShadowed).File.SourcePk3Path);
        Assert.Empty(entries.Single(e => e.Extension == ".npc").LocationSummary);

        var loose = entries.Single(e => e.File.EntryPath == "renamed.mbch");
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
        var templates = new TemplateService(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"), enums);
        var row = EntryRowViewModel.Create(loose, templates, enums);
        Assert.Equal("2 identical", row.DuplicateDisplay);
        Assert.Equal(1, winner.IdenticalFileCount);
        Assert.Equal("winner (2)", EntryRowViewModel.Create(winner, templates, enums).DuplicateDisplay);
        Assert.Contains(@"characters\KYLE.mbch", row.DuplicateTooltip);
        Assert.DoesNotContain("characters/kyle.mbch", row.DuplicateTooltip);
        Assert.Contains("loose/renamed.mbch", row.DuplicateTooltip);
        Assert.Empty(winner.LocationSummary);
    }

    [Fact]
    public async System.Threading.Tasks.Task ContentLabels_RefreshBothLocationsAfterEdits()
    {
        var profile = ProfileWithFiles(
            ("// test\n"u8.ToArray(), "a/kyle.mbch", "a.pk3", null),
            ("// test\r\n"u8.ToArray(), "kyle.mbch", null, "b/kyle.mbch"));
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        Assert.Equal(2, vm.Rows.Count);
        Assert.All(vm.Rows, row => Assert.Empty(row.DuplicateDisplay));

        var loose = vm.Rows.Single(row => row.Entry.File.LoosePath != null);
        await vm.TrySelectRowAsync(loose);
        vm.ApplyEditorText("// test\n");
        Assert.All(vm.Rows, row => Assert.Equal("2 identical", row.DuplicateDisplay));

        loose.Entry.File.ClearDirty();
        vm.RebuildRows();
        Assert.All(vm.Rows, row => Assert.Equal("2 identical", row.DuplicateDisplay));
        loose.Entry.File.RevertToOriginal();
        vm.RebuildRows();
        Assert.All(vm.Rows, row => Assert.Empty(row.DuplicateDisplay));
    }

    [Fact]
    public void LooseModelConfigs_OnlyMatchingVirtualPathIsOverridden()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string[] paths = new[] { "alpha", "beta" }.Select(name =>
            {
                var dir = root.CreateSubdirectory(Path.Combine("models", "players", name));
                string path = Path.Combine(dir.FullName, "modeldata.cfg");
                File.WriteAllText(path, name);
                return path;
            }).ToArray();
            var profile = ProfileWithFiles(("other"u8.ToArray(), "models/players/alpha/modeldata.cfg", "a.pk3", null));
            new FileService().LoadLooseFiles(profile, paths);
            var entries = profile.BuildEntries().ToList();
            Assert.Equal(paths[0], entries.Single(e => e.IsShadowed).File.LoosePath);
            Assert.Equal("a.pk3", entries.Single(e => e.IsDuplicateWinner).File.SourcePk3Path);
            Assert.Equal(paths[1], entries.Single(e => e.DuplicateCount == 1).File.LoosePath);
            Assert.All(entries, e => Assert.Empty(e.LocationSummary));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task RepeatedConfigNames_LoadInOneBatchAndFilterWithoutFalseDuplicates()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        for (int i = 0; i < 500; i++)
            profile.AddFile(new GameFile(BitConverter.GetBytes(i), $"models/players/{i}/modeldata.cfg", "a.pk3", null, 0));

        var vm = new MainViewModel(TestPaths.RepoRoot);
        int notifications = 0;
        vm.Rows.CollectionChanged += (_, _) => notifications++;
        vm.SetActiveProfile(profile);
        Assert.Equal(1, notifications);
        Assert.Equal(500, vm.Rows.Count);
        Assert.All(vm.Rows, row => Assert.Empty(row.DuplicateDisplay));
        var first = vm.Rows.First();
        await vm.TrySelectRowAsync(first);
        vm.FilterText = "modeldata";
        Assert.Same(first, vm.SelectedRow);
        vm.FilterText = "missing";
        Assert.Empty(vm.Rows);
        Assert.Null(vm.SelectedRow);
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
