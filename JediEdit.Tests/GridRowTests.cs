using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Names, sorting and selection in the entry grid.</summary>
public sealed class GridRowTests : TempFolderTests
{
    private string WriteDrone() => WriteText(SampleClasses.DroneFile, SampleClasses.Drone);

    [Fact]
    public void Refresh_KeepsTemplateName()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteDrone());

        var row = vm.Rows.Single();
        string before = row.DisplayName;
        Assert.NotEqual("cave_drone.mbch", before); // the template name field populated it

        row.RefreshTemplateColumns(
            TestApp.Templates(),
            TestApp.Enums());
        row.Refresh();

        Assert.Equal(before, row.DisplayName);
    }

    [Fact]
    public async Task EditingName_ShowsNewTemplateNameInGrid()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteDrone());

        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        var nameField = vm.Form!.Field("name");
        nameField.Value = "renamed_class";
        vm.Form!.Commit();

        Assert.Equal("renamed_class", row.DisplayName);
    }

    [Fact]
    public async Task FilterRemovingSelectedRow_ClearsEditors()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteDrone());

        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotNull(vm.Form);

        vm.FilterText = "zzz_no_match";

        Assert.Null(vm.SelectedRow);
        Assert.Null(vm.Form);
        Assert.Null(vm.Editor.Text);
        Assert.False(vm.Editor.IsEnabled);
    }

    private string WriteBrokenFile()
    {
        string path = Path.Combine(_dir, "broken_fix.mbch");
        File.WriteAllText(path,
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"broken\"\r\n" +
            "\tclassflagsx\t\tCFL_NOPICKUPS\r\n" +
            "\tclassflags\t\tCFL_NOPICKUPS\r\n" +
            "}\r\n");
        return path;
    }

    [Fact]
    public async Task ProfileSwitchAndFilterDeselect_ClearStaleDiagnostics()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteBrokenFile());
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotEmpty(vm.DiagnosticIssues);

        vm.FilterText = "zzz_no_match";
        Assert.Null(vm.SelectedRow);
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Empty(vm.FileDiagnostics.Rows);

        vm.FilterText = string.Empty;
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotEmpty(vm.DiagnosticIssues);

        vm.SetActiveProfile(new GameProfile(new ProfileSettings { Name = "empty" }));
        Assert.Null(vm.SelectedRow);
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Empty(vm.FileDiagnostics.Rows);
    }

    private string WriteFile(string name, string maxHealth)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path,
            "//t\r\nClassInfo\r\n{\r\n" +
            "\tname\t\t\"" + Path.GetFileNameWithoutExtension(name) + "\"\r\n" +
            "\tmaxhealth\t\t" + maxHealth + "\r\n" +
            "}\r\n");
        return path;
    }

    [Fact]
    public void NumericColumns_SortNumerically()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteFile("a_small.mbch", "200"), WriteFile("b_large.mbch", "1000"));

        var small = vm.Rows.Single(r => r.Entry.File.EntryPath == "a_small.mbch");
        var large = vm.Rows.Single(r => r.Entry.File.EntryPath == "b_large.mbch");

        var ascending = new[] { small, large }.OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.MaxHealth), ascending: true));
        Assert.Equal("200", ascending.First().MaxHealth);

        var descending = new[] { small, large }.OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.MaxHealth), ascending: false));
        Assert.Equal("1000", descending.First().MaxHealth);
    }

    [Fact]
    public void EmptyValues_SortAfterNumbers()
    {
        var vm = TestApp.CreateViewModel();
        string noHealth = Path.Combine(_dir, "c_none.mbch");
        File.WriteAllText(noHealth, "//t\r\nClassInfo\r\n{\r\n\tname\t\t\"c_none\"\r\n}\r\n");
        vm.Open(WriteFile("a_small.mbch", "200"), noHealth);

        var numeric = vm.Rows.Single(r => r.Entry.File.EntryPath == "a_small.mbch");
        var empty = vm.Rows.Single(r => r.Entry.File.EntryPath == "c_none.mbch");
        Assert.Equal("200", numeric.MaxHealth);
        Assert.Equal(string.Empty, empty.MaxHealth);

        var ordered = new[] { empty, numeric }
            .OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.MaxHealth), ascending: true));

        Assert.Same(numeric, ordered.First());
        Assert.Same(empty, ordered.Last());
    }

    [Fact]
    public void TextColumns_SortWithoutRegardToCase()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteFile("b.mbch", "1"), WriteFile("C.mbch", "1"), WriteFile("a.mbch", "1"));
        foreach (var (row, model) in vm.Rows.Zip(["beta", "Gamma", "alpha"])) row.GridValues.Replace(
            new Dictionary<string, string> { ["model"] = model });

        string[] Sorted(bool ascending) => vm.Rows
            .OrderBy(r => r, EntryRowSort.CreateForGridValue("model", numeric: false, ascending))
            .Select(r => r.GridValues["model"]).ToArray();

        Assert.Equal(["alpha", "beta", "Gamma"], Sorted(true));
        Assert.Equal(["Gamma", "beta", "alpha"], Sorted(false));
    }

    [Fact]
    public void PointBudgets_SortByPointsSpent()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteFile("a.mbch", "1"), WriteFile("b.mbch", "1"), WriteFile("c.mbch", "1"), WriteFile("d.mbch", "1"));
        foreach (var (row, power) in vm.Rows.Zip(["30/50 pts", "9/50 pts", "100/50 pts OVER", "25"])) row.GridValues.Replace(
            new Dictionary<string, string> { ["powerEstimate"] = power });

        Assert.Equal(["9/50 pts", "25", "30/50 pts", "100/50 pts OVER"], vm.Rows
            .OrderBy(r => r, EntryRowSort.CreateForGridValue("powerEstimate", numeric: true, ascending: true))
            .Select(r => r.GridValues["powerEstimate"]));
    }
}
