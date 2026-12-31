using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class GridColumnLayoutTests : TempFolderTests
{
    [Fact]
    public void LayoutsRoundTripByProfileAndTabThroughRename()
    {
        var path = Path.Combine(_dir, "profiles.json");
        var first = new ProfileSettings { Name = "First", LastUsedUtc = DateTime.UtcNow };
        var second = new ProfileSettings { Name = "Second" };
        var vm = TestApp.CreateViewModel(profiles: [first, second],
            profileSaver: profiles => JsonStore.Save(path, profiles));
        vm.SetActiveProfile(new GameProfile(first));
        vm.SetColumnLayout(".mbch", new() { Order = ["issues", "name"], Hidden = ["origin"] });
        vm.SetColumnLayout(".mbtc", new() { Order = ["origin", "name"], Hidden = ["issues"] });
        vm.SetActiveProfile(new GameProfile(second));
        vm.SetColumnLayout(".mbch", new() { Order = ["name", "origin"], Hidden = ["duplicates"] });
        vm.SetColumnLayout(".mbtc", new() { Order = ["name", "issues"], Hidden = ["origin"] });

        var profiles = ProfileStore.ReadOnlyProfiles(path);
        var renamed = new ProfileDialogViewModel(profiles[0]) { Name = "Renamed" }.BuildSettings();
        Assert.Equal(first.Id, renamed.Id);
        Assert.Equal(first.LastUsedUtc, renamed.LastUsedUtc);
        Assert.Equal("Renamed", renamed.Name);
        Assert.Equal(["issues", "name"], renamed.ColumnLayouts[".mbch"].Order);
        Assert.Contains("issues", renamed.ColumnLayouts[".mbtc"].Hidden);
        Assert.Contains("duplicates", profiles[1].ColumnLayouts[".mbch"].Hidden);
        Assert.Equal(["name", "issues"], profiles[1].ColumnLayouts[".mbtc"].Order);
        renamed.ColumnLayouts[".mbch"].Hidden.Clear();
        Assert.Contains("origin", profiles[0].ColumnLayouts[".mbch"].Hidden);
    }

    [Fact]
    public void LegacyAndPartialLayoutsKeepUnknownFieldsAndRequireName()
    {
        var path = WriteText("profiles.json", """
            [{"Name":"Legacy"}, {"ColumnLayouts": {
              "bad":null, ".MBCH":{"Order":["origin","field:old","name","NAME","",null],
                                    "Hidden":["NAME","field:old",null," "]}}}]
            """);
        var profiles = ProfileStore.ReadOnlyProfiles(path);
        Assert.Empty(profiles[0].ColumnLayouts);
        var layout = profiles[1].ColumnLayouts[".mbch"];
        Assert.Equal("field:old", Assert.Single(layout.Hidden));
        Assert.Equal(["origin", "field:old", "name"], layout.Order);
        var changed = layout.Resolve(["name", "field:new", "origin"]);
        Assert.Equal(["origin", "field:new", "name"], changed.Order.Where(id => !changed.Hidden.Contains(id)));
        changed.Reorder(["name", "origin", "field:new"]);
        var restored = changed.Resolve(["name", "field:old", "field:new", "origin"]);
        Assert.Equal(["name", "field:old", "origin", "field:new"], restored.Order);
        Assert.Contains("field:old", restored.Hidden);
    }
}
