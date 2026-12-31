using System.Text;
using JediEdit.Models.Game;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class CombinedFilterTests
{
    private readonly GameProfile _profile = new(new ProfileSettings { Name = "filters" });

    private GameFile Add(string path, string text, string archive = "b.pk3")
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(text), path, archive, null, 0);
        _profile.AddFile(file);
        return file;
    }

    [Fact]
    public void EveryPairIntersectsAndRemovingOnePreservesTheOther()
    {
        Add("arena.siege", "UseTeam red\n");
        Add("red.mbtc", "Classes\n{\n class1 cave_drone\n class2 knight\n}\n");
        Add(SampleClasses.DroneFile, SampleClasses.Drone, "a.pk3");
        var drone = Add(SampleClasses.DroneFile, SampleClasses.Drone);
        Add("knight.mbch", SampleClasses.Knight);
        Add("other.mbch", SampleClasses.Drone.Replace("cave_drone", "other").Replace("drone", "bot"));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        var all = vm.Rows.ToArray();
        var target = all.Single(r => r.Entry.File == drone);
        Assert.NotEmpty(target.ClassLabel);
        Assert.NotEmpty(target.Model);
        Action[] apply =
        [
            () => vm.MoreFilters[0].Selected = target.ClassLabel,
            () => vm.MoreFilters[1].Selected = target.Model,
            () => vm.MoreFilters[2].Selected = target.Origin,
            () => vm.MoreFilters[3].Selected = "arena",
            () => vm.FilterText = "CAVE",
            () => vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch"),
            () => vm.SelectedRowFilter = RowFilter.Overrides
        ];
        var matches = apply.Select(set =>
        {
            set();
            Assert.Contains(target, vm.Rows);
            Assert.True(vm.Rows.Count < all.Length);
            var result = vm.Rows.ToArray();
            vm.ClearFilters();
            return result;
        }).ToArray();
        for (int i = 0; i < apply.Length; i++)
        for (int j = i + 1; j < apply.Length; j++)
        {
            apply[i]();
            var first = Assert.Single(vm.ActiveFilters);
            apply[j]();
            Assert.Equal(matches[i].Intersect(matches[j]), vm.Rows);
            first.Remove();
            Assert.Equal(matches[j], vm.Rows);
            vm.ClearFilters();
        }
        vm.MoreFilters[2].Selected = "pk3: a.pk3";
        Assert.True(Assert.Single(vm.Rows).IsShadowed);
        vm.ShowAllDuplicates();
        Assert.Contains(target, vm.Rows);
        Assert.Single(vm.ActiveFilters);
        Assert.False(vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task EditedModelStaysUntilFilterChangesAndReloadDropsOnlyMissingValues()
    {
        Add(SampleClasses.DroneFile, SampleClasses.Drone);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        var model = vm.MoreFilters[1];
        vm.SelectedRowFilter = RowFilter.Unique;
        model.Selected = "drone";
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        vm.ApplyEditorText(SampleClasses.Drone.Replace("\"drone\"", "\"robot\""));
        Assert.Same(row, Assert.Single(vm.Rows));
        Assert.Contains("robot", model.Options);
        vm.MoreFilters[2].Selected = row.Origin;
        Assert.Empty(vm.Rows);
        await vm.RebuildRowsAsync();
        Assert.Null(model.Selected);
        Assert.Equal(row.Origin, vm.MoreFilters[2].Selected);
        Assert.Equal("robot", Assert.Single(vm.Rows).Model);
    }

    [Fact]
    public async Task MapUsesWinningCopiesAndFollowsEditedTeamAndInternalClassNames()
    {
        var old = Add("arena.siege", "UseTeam blue\n", "a.pk3");
        var map = Add("arena.siege", "UseTeam red\nUseTeam absent\n");
        Add("red.mbtc", "Classes\n{\n class1 other\n}\n", "a.pk3");
        var red = Add("red.mbtc", "Classes\n{\n class1 missing\n}\nSubclassesForClass1\n{\n subclass1 cave_drone\n}\n");
        var drone = Add("pilot.mbch", SampleClasses.Drone);
        var blue = Add("blue.team", "Classes\n{\n class1 other\n}\n");
        var other = Add("other.scl", "ClassInfo\n{\n name other\n}\n");
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        var links = _profile.MapLinks.FilesForMap(old, [(drone, new[] { "cave_drone" })]);
        Assert.Equal(["absent"], links.MissingTeams);
        Assert.Equal(["missing"], links.MissingClasses);
        var filter = vm.MoreFilters[3];
        filter.Selected = Assert.Single(filter.Options);
        Assert.Equal([map, red, drone], vm.Rows.Select(r => r.Entry.File));
        await vm.TrySelectRowAsync(vm.Rows.First());
        vm.ApplyEditorText("UseTeam blue\n");
        filter.Remove();
        filter.Selected = "arena";
        Assert.Equal([map, blue, other], vm.Rows.Select(r => r.Entry.File));
    }

    [Fact]
    public async Task ReferencesRevealHiddenTeamAndCanceledCloseRevealsEveryChangedFile()
    {
        var team = Add("red.mbtc", "Classes\n{\n class1 cave_drone\n}\n");
        var drone = Add(SampleClasses.DroneFile, SampleClasses.Drone);
        var vm = TestApp.CreateViewModel(confirmClose: (_, _) => Task.FromResult(CloseChoice.Cancel));
        vm.SetActiveProfile(_profile);
        vm.MoreFilters[1].Selected = "drone";
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        vm.ReferencesActive = true;
        await vm.ReferenceSearch;
        Assert.True(await vm.OpenEntryAsync(Assert.Single(vm.ReferenceItems).Row));
        Assert.Same(team, vm.SelectedRow!.Entry.File);
        Assert.False(vm.HasActiveFilters);
        team.MarkEdited();
        drone.MarkEdited();
        vm.RebuildRows();
        vm.MoreFilters[1].Selected = "drone";
        vm.FilterText = "cave";
        Assert.False(await vm.ConfirmCloseAsync());
        Assert.True(vm.ChangedOnlyFilter);
        Assert.Equal(2, vm.Rows.Count);
    }
}
