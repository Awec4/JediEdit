using System;
using System.IO;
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
public class FileTypeTabTests : IDisposable
{
    private readonly string _dir;

    public FileTypeTabTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string RepoRoot => TestPaths.RepoRoot;

    private string WriteFile(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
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

        var vm = new MainViewModel(RepoRoot);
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

        var vm = new MainViewModel(RepoRoot);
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

        var vm = new MainViewModel(RepoRoot);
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

        var vm = new MainViewModel(RepoRoot);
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
    public void GridValueSort_IsNumericForNumberFormats()
    {
        string small = WriteFile("a.mbch", MbchBody.Replace("200", "200"));
        string large = WriteFile("b.mbch", MbchBody.Replace("200", "1000").Replace("tabtest", "bigtest"));

        var vm = new MainViewModel(RepoRoot);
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
