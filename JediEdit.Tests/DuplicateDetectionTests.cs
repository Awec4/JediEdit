using System;
using System.IO;
using System.IO.Compression;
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
        var enums = TestApp.Enums();
        var templates = TestApp.Templates(enums);
        var row = EntryRowViewModel.Create(loose, templates, enums);
        Assert.Equal("2 identical", row.DuplicateDisplay);
        Assert.Equal(1, winner.IdenticalFileCount);
        Assert.Equal("winner (2) · conflict", EntryRowViewModel.Create(winner, templates, enums).DuplicateDisplay);
        Assert.Contains(@"characters\KYLE.mbch", row.DuplicateTooltip);
        Assert.DoesNotContain("characters/kyle.mbch", row.DuplicateTooltip);
        Assert.Contains("loose/renamed.mbch", row.DuplicateTooltip);
        Assert.Empty(winner.LocationSummary);
    }

    [Theory]
    [InlineData("maps/one.siege")]
    [InlineData("Maps/ONE.siege")]
    [InlineData("maps\\one.siege")]
    public void SeveralMembersAtOnePath_LastOneWins(string lastPath)
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string pk3 = WriteArchive(root, ("maps/one.siege", "// first\n"), ("maps/two.siege", "// other\n"), (lastPath, "// last\n"));
            var profile = new GameProfile(new ProfileSettings());
            new FileService().LoadPk3(profile, pk3);

            var entries = profile.BuildEntries().ToList();
            Assert.Equal(2, entries.Single(e => e.IsDuplicateWinner).File.ArchiveIndex);
            Assert.Equal(0, entries.Single(e => e.IsShadowed).File.ArchiveIndex);
            Assert.Equal(1, entries.Single(e => e.DuplicateCount == 1).File.ArchiveIndex);
            Assert.Equal(2, Assert.Single(profile.MapLinks.SiegeFilesFor(["one"])).ArchiveIndex);

            // Editing even the winning copy stays refused: one text edit cannot be
            // assigned to several members at one path (SAVE-02).
            byte[] original = File.ReadAllBytes(pk3);
            var winner = profile.Files.Single(f => f.ArchiveIndex == 2);
            winner.ReplaceDocument(winner.ParseText("// edited\n"));
            string target = Path.Combine(root, "edited.pk3");
            var refused = Assert.Throws<InvalidDataException>(
                () => new SaveService().SaveToNewPk3(pk3, target, [winner]));
            Assert.Contains("duplicate", refused.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(target));
            Assert.Equal(original, File.ReadAllBytes(pk3));
            Assert.True(winner.HasPendingEdits);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ShaderFilesInOneArchive_KeepTheirOrderWhenOneIsRepeated()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            static string Material(string name, string map) => $"{name}\n{{\n{{\nmap {map}\n}}\n}}\n";
            string pk3 = WriteArchive(root,
                ("shaders/a.shader", Material("m", "a")), ("shaders/b.shader", Material("m", "b")),
                ("shaders/c.shader", Material("n", "first")), ("shaders/c.shader", Material("n", "last")));
            var profile = new GameProfile(new ProfileSettings());
            new FileService().LoadPk3(profile, pk3);

            Assert.Equal("shaders/a.shader", profile.Shaders.Resolve("m")!.File.EntryPath);
            Assert.Equal(3, profile.Shaders.Resolve("n")!.File.ArchiveIndex);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string WriteArchive(string folder, params (string Path, string Text)[] members)
    {
        string path = Path.Combine(folder, "a.pk3");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var member in members)
        {
            using var writer = new StreamWriter(zip.CreateEntry(member.Path).Open());
            writer.Write(member.Text);
        }

        return path;
    }

    [Fact]
    public async System.Threading.Tasks.Task ContentLabels_RefreshBothLocationsAfterEdits()
    {
        var profile = ProfileWithFiles(
            ("// test\n"u8.ToArray(), "a/kyle.mbch", "a.pk3", null),
            ("// test\r\n"u8.ToArray(), "kyle.mbch", null, "b/kyle.mbch"));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        Assert.Equal(2, vm.Rows.Count);
        Assert.All(vm.Rows, row => Assert.Empty(row.DuplicateDisplay));

        var loose = vm.Rows.Single(row => row.Entry.File.LoosePath != null);
        await vm.TrySelectRowAsync(loose);
        vm.ApplyEditorText("// test\n");
        Assert.All(vm.Rows, row => Assert.Equal("2 identical", row.DuplicateDisplay));

        var file = loose.Entry.File;
        file.RevertToOriginal();
        vm.RebuildRows();
        Assert.All(vm.Rows, row => Assert.Empty(row.DuplicateDisplay));

        file.ReplaceDocument(file.ParseText("// test\n"));
        file.MarkSaved(file.ToBytes());
        file.RevertToOriginal();
        vm.RebuildRows();
        Assert.All(vm.Rows, row => Assert.Equal("2 identical", row.DuplicateDisplay));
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

        var vm = TestApp.CreateViewModel();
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
    public void Dropdown_DistinguishesContentOverridesConflictsAndChanges()
    {
        var profile = ProfileWithFiles(
            ("one"u8.ToArray(), "a.cfg", "a.pk3", null),
            ("two"u8.ToArray(), "a.cfg", "b.pk3", null),
            ("two"u8.ToArray(), "copy.txt", "c.pk3", null),
            ("same"u8.ToArray(), "b.cfg", "a.pk3", null),
            ("same"u8.ToArray(), "b.cfg", "b.pk3", null),
            ("unique"u8.ToArray(), "c.cfg", "a.pk3", null));
        profile.Files.Last().MarkEdited();
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        Assert.Equal(5, vm.DuplicateRowCount);

        void Check(RowFilter filter, params int[] indices)
        {
            vm.SelectedRowFilter = filter;
            Assert.Equal(indices.Select(i => profile.Files[i]), vm.Rows.Select(r => r.Entry.File));
        }
        Check(RowFilter.Changed, 5);
        Assert.True(vm.ChangedOnlyFilter);
        Check(RowFilter.Duplicates, 0, 1, 2, 3, 4);
        Assert.False(vm.ChangedOnlyFilter);
        Check(RowFilter.Identical, 1, 2, 3, 4);
        Check(RowFilter.Overrides, 0, 1, 3, 4);
        Check(RowFilter.Conflicts, 0, 1);
        Check(RowFilter.Winners, 1, 4);
        Check(RowFilter.Shadowed, 0, 3);
        Check(RowFilter.Unique, 5);
        Check(RowFilter.All, 0, 1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task RelatedFiles_SuspendFiltersAndRestoreSelectionAndOrder()
    {
        var profile = ProfileWithFiles(
            ("one"u8.ToArray(), "a.cfg", "a.pk3", null),
            ("two"u8.ToArray(), "a.cfg", "b.pk3", null),
            ("two"u8.ToArray(), "copy.txt", "c.pk3", null),
            ("three"u8.ToArray(), "another.cfg", "a.pk3", null),
            ("four"u8.ToArray(), "another.cfg", "b.pk3", null));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".cfg");
        vm.FilterText = "a";
        vm.SelectedRowFilter = RowFilter.Winners;
        var original = vm.Rows.Reverse().ToList();
        vm.Resort(original);
        var anchor = original.Last();
        await vm.TrySelectRowAsync(anchor);
        await vm.ShowRelatedAsync(anchor);
        Assert.True(vm.IsShowingRelated);
        Assert.True(vm.ShowTypeColumn);
        Assert.Same(anchor, vm.SelectedRow);
        Assert.Equal(profile.Files.Take(3), vm.Rows.Select(r => r.Entry.File));
        await vm.TrySelectRowAsync(vm.Rows.Last());
        await vm.ClearRelatedAsync();
        Assert.False(vm.IsShowingRelated);
        Assert.Equal(original, vm.Rows.ToList());
        Assert.Same(anchor, vm.SelectedRow);
        Assert.Equal("a", vm.FilterText);
        Assert.Equal(".cfg", vm.SelectedFileTypeTab?.Id);
        Assert.Same(RowFilter.Winners, vm.SelectedRowFilter);

        vm.ShowAllDuplicates();
        Assert.Equal(5, vm.Rows.Count);
        Assert.Empty(vm.FilterText);
        Assert.True(vm.ShowTypeColumn);
        Assert.Same(RowFilter.Duplicates, vm.SelectedRowFilter);
    }

    [Fact]
    public async Task Edits_UpdateConflictsAndRelatedRowsAcrossDifferentLengths()
    {
        var profile = ProfileWithFiles(
            ("// original"u8.ToArray(), "a.mbch", "a.pk3", null),
            ("// other"u8.ToArray(), "a.mbch", "b.pk3", null),
            ("// original"u8.ToArray(), "copy.mbch", "c.pk3", null));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        vm.SelectedRowFilter = RowFilter.Conflicts;
        var anchor = vm.Rows.Last();
        await vm.ShowRelatedAsync(anchor);
        Assert.Equal(2, vm.Rows.Count);
        vm.ApplyEditorText("// original");
        Assert.Equal(3, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.False(r.HasConflict));
        await vm.ClearRelatedAsync();
        Assert.Empty(vm.Rows);
        Assert.Null(vm.SelectedRow);
        Assert.True(await vm.OpenFileInFormAsync(profile.Files.First()));
        Assert.Same(RowFilter.All, vm.SelectedRowFilter);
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

    [Theory]
    // The mod folder wins over base whatever the names are.
    [InlineData("C:/game/base/zz_x.pk3", null, "C:/game/MBII/MBAssets.pk3", null, 1)]
    [InlineData("C:/game/base/zz_x.pk3", null, null, "C:/game/MBII/shaders/a.shader", 1)]
    [InlineData("C:/game/base/zz_x.pk3", null, null, "C:/game/base/shaders/a.shader", 0)]
    [InlineData("C:/game/MBII/a.pk3", null, null, "C:/game/MBII/shaders/a.shader", 0)]
    [InlineData(null, "C:/game/MBII/shaders/a.shader", null, "C:/game/base/shaders/a.shader", 0)]
    // The game skips dl_ pk3s unless a server asks for them.
    [InlineData("C:/game/MBII/dl_fix.pk3", null, "C:/game/base/assets0.pk3", null, 1)]
    [InlineData("C:/game/MBII/dl_fix.pk3", null, null, "C:/loose/a.shader", 1)]
    [InlineData("C:/game/MBII/dl_fix.pk3", null, "C:/game/base/dl_zz.pk3", null, 0)]
    public void WinnerFollowsTheSearchPath(
        string? firstPk3, string? firstLoose, string? secondPk3, string? secondLoose, int winner)
    {
        foreach (string path in new[] { "shaders/a.shader", "x/a.mbch" })
        {
            foreach (bool reversed in new[] { false, true })
            {
                (byte[], string, string?, string?)[] files =
                    [([1], path, firstPk3, firstLoose), ([2], path, secondPk3, secondLoose)];
                var profile = ProfileWithFiles(reversed ? [files[1], files[0]] : files);
                var won = profile.BuildEntries().Single(e => e.IsDuplicateWinner).File;
                Assert.Equal(winner + 1, won.RawBytes[0]);
            }
        }
    }

    [Theory]
    [InlineData("C:/game/MBII/MBAssets.pk3", null)]
    [InlineData(null, "C:/game/MBII/shaders/mod.shader")]
    public void ShaderMaterials_ComeFromTheModFolder(string? pk3, string? loose)
    {
        var profile = ProfileWithFiles(
            ("gfx/a { }"u8.ToArray(), "shaders/base.shader", "C:/game/base/zz_x.pk3", null),
            ("gfx/a { }"u8.ToArray(), "shaders/mod.shader", pk3, loose),
            ("gfx/a { }"u8.ToArray(), "shaders/dl.shader", "C:/game/MBII/dl_x.pk3", null));
        Assert.Equal("shaders/mod.shader", profile.Shaders.Resolve("gfx/a")!.File.EntryPath);
    }

    [Fact]
    public void DownloadPak_SummariesSayWhenItLoads()
    {
        var entries = ProfileWithFiles(
            ([1], "x/a.mbch", "C:/game/MBII/dl_fix.pk3", null),
            ([2], "x/a.mbch", "C:/game/MBII/a.pk3", null)).BuildEntries().ToList();
        Assert.Equal("shadowed by pk3: a.pk3; dl_ pk3s load only on servers that use them",
            entries.Single(e => e.IsShadowed).DuplicateSummary);
        Assert.Equal("2 copies (winner: pk3: a.pk3)", entries.Single(e => e.IsDuplicateWinner).DuplicateSummary);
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
