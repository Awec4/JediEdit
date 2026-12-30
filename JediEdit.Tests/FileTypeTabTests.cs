using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M7: filetype tab strip, dynamic template-driven grid columns, and grid-value
/// sorting.
/// </summary>
public class FileTypeTabTests : TempFolderTests
{
    private static string RepoRoot => TestPaths.RepoRoot;

    private string WriteFile(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private string Pack(GameProfile profile, string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var entry in entries)
            {
                using var output = zip.CreateEntry(entry.Path).Open();
                output.Write(entry.Data);
            }
        }

        new FileService().LoadPk3(profile, path);
        return path;
    }

    private static byte[] ReadMember(string pk3, string entry)
    {
        using var zip = ZipFile.OpenRead(pk3);
        using var stream = zip.GetEntry(entry)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static readonly string MbchBody =
        "//t\r\nClassInfo\r\n{\r\n" +
        "\tname\t\t\"tabtest\"\r\n" +
        "\tweapons\t\tWP_SABER|WP_MELEE\r\n" +
        "\tmaxhealth\t\t200\r\n" +
        "\tmodel\t\t\"stormtrooper\"\r\n" +
        "}\r\n";

    [Fact]
    public async Task RebuildRowsAsync_BuildsRowsAndBuildsFormOffThread()
    {
        string txt = WriteFile("readme.txt", "hello\r\n");
        string mbch = WriteFile("a.mbch", MbchBody);

        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [mbch, txt]);

        await vm.RebuildRowsAsync();

        Assert.Equal(3, vm.FileTypeTabs.Count);
        Assert.Equal(2, vm.Rows.Count);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbch"));
        Assert.NotNull(vm.Form);
        Assert.Contains(vm.Form!.Sections.SelectMany(s => s.Fields), f => f.Key == "maxhealth");
    }

    [Fact]
    public void RebuildRows_BuildsTabsPerExtensionWithCounts()
    {
        string txt = WriteFile("readme.txt", "hello\r\n");
        string mbch = WriteFile("a.mbch", MbchBody);

        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [mbch, txt]);
        vm.RebuildRows();

        Assert.Equal(3, vm.FileTypeTabs.Count);
        Assert.Equal("all", vm.FileTypeTabs[0].Id);
        Assert.Equal(2, vm.FileTypeTabs[0].Count);
        Assert.Equal(".mbch", vm.FileTypeTabs[1].Id);
        Assert.Equal(1, vm.FileTypeTabs[1].Count);

        Assert.NotNull(vm.SelectedFileTypeTab);
        Assert.Equal("all", vm.SelectedFileTypeTab!.Id);
        Assert.Equal(2, vm.Rows.Count);
    }

    [Fact]
    public void SelectingFileTypeTab_FiltersRowsAndSwapsColumns()
    {
        string txt = WriteFile("readme.txt", "hello\r\n");
        string mbch = WriteFile("a.mbch", MbchBody);

        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [mbch, txt]);
        vm.RebuildRows();

        // The "All" tab has no template columns.
        Assert.Empty(vm.ActiveGridColumns);

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        Assert.Single(vm.Rows);
        Assert.All(vm.Rows, r => Assert.Equal(".mbch", r.Extension));

        // The .mbch template drives the dynamic columns.
        Assert.NotEmpty(vm.ActiveGridColumns);
        Assert.Contains(vm.ActiveGridColumns, c => c.Field == "model");
        Assert.All(vm.ActiveGridColumns, c => Assert.NotEqual("all", c.Field));

        // Switching back to "All" clears the template columns and shows every row.
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "all");
        Assert.Equal(2, vm.Rows.Count);
        Assert.Empty(vm.ActiveGridColumns);
    }

    [Fact]
    public void GridValues_PopulatedFromTemplateResolution()
    {
        string mbch = WriteFile("a.mbch", MbchBody);

        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [mbch]);
        vm.RebuildRows();

        var row = vm.Rows.Single();
        Assert.Equal("stormtrooper", row.GridValues["model"]);
        Assert.Equal("200", row.GridValues["maxhealth"]);
        Assert.Equal("2", row.GridValues["weapons"]); // count format: WP_NONE excluded
        Assert.Equal(string.Empty, row.GridValues["field-that-does-not-exist"]);
    }

    [Fact]
    public async Task Pk3Maps_AppearAsBrowsableBspRowsWithoutLoadingBytes()
    {
        byte[] mapA = [.."RBSP"u8, 0, 1, 0, 2];
        byte[] mapB = [.."RBSP"u8, 9, 9, 9];
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        string first = Pack(profile, "a.pk3", ("maps/a.bsp", mapA), ("maps/b.bsp", mapB));
        Pack(profile, "b.pk3", ("maps/a.bsp", [.."RBSP"u8, 7, 7]));
        Assert.DoesNotContain(profile.Files, f => f.IsUnavailable);

        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();

        var tab = vm.FileTypeTabs.Single(t => t.Id == ".bsp");
        Assert.Equal(3, tab.Count);
        vm.SelectedFileTypeTab = tab;
        Assert.Equal(3, vm.Rows.Count);

        var copies = vm.Rows.Where(r => r.Entry.DisplayName == "a.bsp").ToList();
        Assert.Equal(2, copies.Count);
        Assert.Single(copies, r => r.IsWinner);
        Assert.Single(copies, r => r.IsShadowed);
        Assert.All(copies, r =>
        {
            Assert.True(r.Entry.File.IsUnloadedBinary);
            Assert.False(r.Entry.File.IsTextContent);
            Assert.Empty(r.Entry.File.RawBytes);
            // Contents were not loaded, so the copies are neither identical nor proven equal.
            Assert.Equal(1, r.Entry.IdenticalFileCount);
            Assert.True(r.Entry.HasConflict);
        });
        Assert.Equal(mapA.Length,
            copies.Single(r => r.Entry.File.SourcePk3Path == first).Entry.File.DeclaredSize);
        Assert.Contains("not loaded",
            FileComparison.Create(copies[0].Entry, copies[1].Entry).Summary, StringComparison.OrdinalIgnoreCase);

        var row = vm.Rows.Single(r => r.Entry.File.DeclaredSize == mapB.Length);
        await vm.TrySelectRowAsync(row);
        Assert.Null(vm.Form);
        Assert.False(vm.ShowFormTab);
        Assert.False(vm.IsRawEditable);
        Assert.Contains("binary", vm.EditorEmptyHint, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(vm.ProfileDiagnosticIssues, i => i.File.Extension == ".bsp");

        // Saving a new pk3 copies the map bytes unchanged.
        string target = Path.Combine(_dir, "out.pk3");
        SaveService.PrepareNewPk3(first, target, [], confirmedStamp: null,
            TestContext.Current.CancellationToken, null)();
        Assert.Equal(mapA, ReadMember(target, "maps/a.bsp"));
        Assert.Equal(mapB, ReadMember(target, "maps/b.bsp"));
    }

    [Fact]
    public void LooseMap_IsBrowsableAndRefusesEditorSave()
    {
        byte[] map = [.."RBSP"u8, 0, 5, 0, 6];
        string folder = Path.Combine(_dir, "maps");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "loose.bsp");
        File.WriteAllBytes(path, map);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = Assert.Single(profile.Files);
        Assert.True(file.IsUnloadedBinary);
        Assert.False(file.IsUnavailable);
        Assert.Equal(map.Length, file.DeclaredSize);

        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        vm.RebuildRows();
        Assert.Single(vm.Rows);
        Assert.Equal(".bsp", vm.Rows[0].Extension);
        Assert.Contains(path, FileService.EnumerateLooseTextFiles(folder));

        var save = new SaveService();
        Assert.Throws<InvalidOperationException>(() => save.OverwriteLoose(file));
        string copy = Path.Combine(_dir, "copy.bsp");
        Assert.Throws<InvalidOperationException>(() => save.SaveLooseAsCopy(file, copy));
        Assert.False(File.Exists(copy));
        Assert.Equal(map, File.ReadAllBytes(path));

        // The save preflight refuses the map up front, before any picker or confirm.
        var problems = SavePreflight.FindBlockingProblems([file], TestApp.Templates(TestApp.Enums()));
        Assert.Contains(problems, p => p.Contains(".bsp") && p.Contains("not loaded"));
    }

    [Fact]
    public async Task BspComparisonRevertIsRefused()
    {
        string path = Path.Combine(_dir, "loose.bsp");
        File.WriteAllBytes(path, [.."RBSP"u8, 0, 5, 0, 6]);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        vm.RebuildRows();

        var file = Assert.Single(profile.Files);
        var comparison = FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken);
        Assert.Contains("not loaded", comparison.Summary, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => vm.ApplyComparisonRevertAsync(comparison));
    }

    [Fact]
    public void GridValueSort_IsNumericForNumberFormats()
    {
        string small = WriteFile("a.mbch", MbchBody.Replace("200", "200"));
        string large = WriteFile("b.mbch", MbchBody.Replace("200", "1000").Replace("tabtest", "bigtest"));

        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [large, small]);
        vm.RebuildRows();

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        var template = vm.ActiveGridColumns;
        Assert.Contains(template, c => c.Field == "maxhealth" && c.Format == "number");

        var rows = vm.Rows.OrderBy(r => r, EntryRowSort.CreateForGridValue("maxhealth", numeric: true, ascending: true)).ToList();
        Assert.Equal("200", rows[0].GridValues["maxhealth"]);
        Assert.Equal("1000", rows[1].GridValues["maxhealth"]);
    }
}
