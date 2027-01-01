using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class CompanionFileTests : TempFolderTests
{
    private async Task<MainViewModel> Open(string file, string text, Func<string, string?> choose,
        GameKind kind = GameKind.SWGL)
    {
        var vm = TestApp.CreateViewModel(pickSaveTarget: (_, name, _) => Task.FromResult(choose(name)));
        var profile = new GameProfile(new ProfileSettings { Name = "test", Kind = kind });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [WriteText(file, text)]);
        await vm.RebuildRowsAsync();
        Assert.True(await vm.TrySelectRowAsync(vm.Rows.MaxBy(r => r.Entry.BlockIndex)));
        return vm;
    }

    [Fact]
    public async Task VehicleUsesSelectedBlockAndOpensNeutralNpc()
    {
        const string source = "first\n{\n}\nScout-2\n{\n width 64\n height 90\n}\n";
        var vm = await Open("pack.veh", source, name => Path.Combine(_dir, name));
        Assert.True(vm.Form!.ShowCompanion);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal("Scout-2.npc", vm.SelectedRow!.Entry.File.FileName);
        Assert.Equal("Scout-2", vm.Form!.BlockPath);
        Assert.Equal("CLASS_VEHICLE", vm.Form.Field("class").Value);
        Assert.Equal("Scout-2", vm.Form.Field("playerModel").Value);
        Assert.Equal("TEAM_NEUTRAL", vm.Form.Field("playerTeam").Value);
        Assert.Contains("width\t64", File.ReadAllText(Path.Combine(_dir, "Scout-2.npc")));
        Assert.Equal("Open VEH", vm.Form.CompanionLabel);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal(".veh", vm.SelectedRow!.Extension);
        Assert.Equal(1, vm.SelectedRow.Entry.BlockIndex);
        Assert.Equal(source, File.ReadAllText(Path.Combine(_dir, "pack.veh")));
    }

    [Fact]
    public async Task PickupUsesPendingWeaponClassAndPreventsDuplicates()
    {
        const string source = "{\n ammo AMMO_TEST\n}\n{\n weaponclass weapon_old\n weaponmodel models/test.md3\n}\n";
        int picks = 0;
        var vm = await Open("pack.wpn", source, name => { picks++; return Path.Combine(_dir, name); });
        vm.Form!.Field("weaponclass").Value = "weapon_Test";
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal("itm_Test.itm", vm.SelectedRow!.Entry.File.FileName);
        Assert.Equal("weapon_Test", vm.Form!.Field("classname").Value);
        Assert.Equal("IT_WEAPON", vm.Form.Field("type").Value);
        Assert.Equal("weapon_Test", vm.Form.Field("tag").Value);
        Assert.Contains("models/test.md3", File.ReadAllText(Path.Combine(_dir, "itm_Test.itm")));
        Assert.Equal(source, File.ReadAllText(Path.Combine(_dir, "pack.wpn")));
        Assert.Equal("Open WPN", vm.Form!.CompanionLabel);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal(".wpn", vm.SelectedRow!.Extension);
        Assert.Equal(1, vm.SelectedRow.Entry.BlockIndex);
        Assert.Equal("Open ITM", vm.Form!.CompanionLabel);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal(1, picks);
        Assert.Equal("itm_Test.itm", vm.SelectedRow!.Entry.File.FileName);
    }

    [Theory]
    [InlineData("SCOUT", "")]
    [InlineData("pilot", " playerModel SCOUT\n")]
    public async Task OpenNpcSelectsMatchingBlockWithoutSaving(string npc, string model)
    {
        int picks = 0;
        var vm = await Open("test.veh", "scout\n{\n}\n", _ => { picks++; return null; });
        Assert.Equal("Create NPC…", vm.Form!.CompanionLabel);
        string text = $"other\n{{\n playerModel scout\n}}\n{npc}\n{{\n class CLASS_VEHICLE\n{model}}}\n";
        string path = WriteText("pack.npc", text);
        await vm.OpenPathsAsync([], [path]);
        Assert.True(await vm.OpenEntryAsync(vm.Rows.Single(r => r.Extension == ".veh")));
        Assert.Equal("Open NPC", vm.Form!.CompanionLabel);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal(0, picks);
        Assert.Equal(npc, vm.Form!.BlockPath);
        Assert.Equal(1, vm.SelectedRow!.Entry.BlockIndex);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.Equal("Open VEH", vm.Form!.CompanionLabel);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal(".veh", vm.SelectedRow!.Extension);
        Assert.Equal(0, picks);
    }

    [Theory]
    [InlineData("pickups.itm", "weapon_BLASTER")]
    [InlineData("items.dat", "WP_BLASTER")]
    public async Task PendingClassSwitchesToOpenAndSelectsEffectivePickup(string file, string tag)
    {
        int picks = 0;
        var vm = await Open("test.wpn", "{\n weaponclass weapon_other\n}\n", _ => { picks++; return null; });
        string text = "{\n itemname ITM_AMMO\n type IT_AMMO\n tag weapon_blaster\n}\n" +
            $"{{\n itemname ITM_BLASTER_PICKUP\n type IT_WEAPON\n tag {tag}\n}}\n";
        await vm.OpenPathsAsync([], [WriteText(file, text)]);
        Assert.True(await vm.OpenEntryAsync(vm.Rows.Single(r => r.Extension == ".wpn")));
        var form = vm.Form!;
        Assert.Equal("Create ITM…", form.CompanionLabel);
        var labels = new List<string?>();
        form.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(form.CompanionLabel)) labels.Add(form.CompanionLabel);
        };
        form.Field("weaponclass").Value = "weapon_blaster";
        Assert.Contains("Open ITM", labels);
        await form.OpenOrCreateCompanionAsync();
        Assert.Equal(0, picks);
        Assert.Equal(file, vm.SelectedRow!.Entry.File.FileName);
        Assert.Equal(1, vm.SelectedRow.Entry.BlockIndex);
        Assert.Equal("ITM_BLASTER_PICKUP", vm.Form!.Field("itemname").Value);
        Assert.True(vm.Rows.Single(r => r.Extension == ".wpn").Entry.File.HasPendingEdits);
        Assert.Equal("Open WPN", vm.Form!.CompanionLabel);
        var pickup = vm.Form!;
        pickup.Field("tag").Value = "";
        Assert.False(pickup.ShowCompanion);
        pickup.Field("tag").Value = tag;
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal(".wpn", vm.SelectedRow!.Extension);
        Assert.Equal(0, picks);
    }

    [Fact]
    public async Task VehicleLinkTracksPendingModelAndClass()
    {
        var vm = await Open("pilot.npc", "pilot\n{\n class CLASS_VEHICLE\n playerModel missing\n}\n", _ => null);
        await vm.OpenPathsAsync([], [WriteText("pack.veh", "pilot\n{\n}\nscout\n{\n}\n")]);
        Assert.True(await vm.OpenEntryAsync(vm.Rows.Single(r => r.Extension == ".npc")));
        var form = vm.Form!;
        Assert.False(form.ShowCompanion);
        form.Field("playerModel").Value = "SCOUT";
        Assert.Equal("Open VEH", form.CompanionLabel);
        form.Field("class").Value = "CLASS_STORMTROOPER";
        Assert.False(form.ShowCompanion);
        form.Field("class").Value = "CLASS_VEHICLE";
        await form.OpenOrCreateCompanionAsync();
        Assert.Equal("scout", vm.Form!.BlockPath);
        Assert.True(vm.Rows.Single(r => r.Extension == ".npc").Entry.File.HasPendingEdits);
    }

    [Fact]
    public async Task WeaponLinkRequiresLoadedWeaponAndLivePickupType()
    {
        int picks = 0;
        var vm = await Open("test.itm", "{\n itemname custom\n type IT_WEAPON\n tag weapon_missing\n}\n",
            _ => { picks++; return null; });
        await vm.OpenPathsAsync([], [WriteText("guns.wpn", "{\n weaponclass weapon_scout\n}\n")]);
        Assert.True(await vm.OpenEntryAsync(vm.Rows.Single(r => r.Extension == ".itm")));
        var form = vm.Form!;
        Assert.False(form.ShowCompanion);
        await form.OpenOrCreateCompanionAsync();
        Assert.Equal(0, picks);
        form.Field("tag").Value = "weapon_SCOUT";
        Assert.Equal("Open WPN", form.CompanionLabel);
        form.Field("type").Value = "IT_AMMO";
        Assert.False(form.ShowCompanion);
        form.Field("type").Value = "IT_WEAPON";
        await form.OpenOrCreateCompanionAsync();
        Assert.Equal(".wpn", vm.SelectedRow!.Extension);
        Assert.Equal(0, picks);
    }

    [Fact]
    public async Task PartialItemUsesInheritedTagAndPrefersWeaponOverride()
    {
        var vm = await Open("override.itm", "{\n itemname ITM_BLASTER_PICKUP\n count 4\n}\n", _ => null);
        await vm.OpenPathsAsync([], [
            WriteText("items.dat", "{\n itemname ITM_BLASTER_PICKUP\n type IT_WEAPON\n tag WP_BLASTER\n}\n"),
            WriteText("weapons.dat", "{\n weaponclass weapon_blaster\n}\n"),
            WriteText("override.wpn", "{\n weaponclass weapon_blaster\n}\n")]);
        Assert.True(await vm.OpenEntryAsync(vm.Rows.Single(r => r.Extension == ".itm")));
        Assert.Equal("Open WPN", vm.Form!.CompanionLabel);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal("override.wpn", vm.SelectedRow!.Entry.File.FileName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("existing.npc")]
    [InlineData("wrong.itm")]
    public async Task CancellationOrInvalidDestinationLeavesFilesAlone(string? destination)
    {
        string existing = WriteText("existing.npc", "keep");
        var vm = await Open("test.veh", "scout\n{\n}\n", _ => destination == null ? null : Path.Combine(_dir, destination));
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal("keep", File.ReadAllText(existing));
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
        Assert.Single(vm.Rows);
    }

    [Theory]
    [InlineData("ammo AMMO_TEST")]
    [InlineData("weaponclass test")]
    [InlineData("weaponclass weapon_")]
    [InlineData("weaponclass weapon_../test")]
    public async Task NonPickupEntriesNeverPrompt(string field)
    {
        bool prompted = false;
        var vm = await Open("test.wpn", "{\n " + field + "\n}\n", _ => { prompted = true; return null; });
        Assert.False(vm.Form!.ShowCompanion);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.False(prompted);
    }

    [Fact]
    public async Task PickupVisibilityTracksPendingClassInBothDirections()
    {
        var vm = await Open("test.wpn", "{\n weaponclass invalid\n}\n", _ => null);
        var form = vm.Form!;
        var changes = new List<bool>();
        form.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(form.ShowCompanion)) changes.Add(form.ShowCompanion);
        };
        form.Field("weaponclass").Value = "weapon_valid";
        form.Field("weaponclass").Value = "";
        Assert.Equal([true, false], changes);
    }

    [Theory]
    [InlineData(GameKind.JA)]
    [InlineData(GameKind.MB2)]
    public async Task ExtensionFallbackCannotCreatePickup(GameKind kind)
    {
        bool prompted = false;
        var vm = await Open("test.wpn", "{\n weaponclass weapon_valid\n}\n", _ => { prompted = true; return null; }, kind);
        Assert.False(vm.Form!.ShowCompanion);
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.False(prompted);
        var profile = new GameProfile(new ProfileSettings { Name = "test", Kind = kind });
        Assert.Throws<InvalidOperationException>(() =>
            CompanionFile.Create(vm.SelectedRow!.Entry, profile, TestApp.Enums().ForGame(kind)));
    }

    [Fact]
    public async Task SameFilenameInAnotherModDoesNotBlockCreation()
    {
        string other = WriteText("other/scout.npc", "other\n{\n}\n");
        string target = Path.Combine(_dir, "scout.npc");
        var vm = await Open("test.veh", "scout\n{\n}\n", _ => target);
        await vm.OpenPathsAsync([], [other]);
        Assert.True(await vm.OpenEntryAsync(vm.Rows.Single(r => r.Extension == ".veh")));
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.True(File.Exists(target));
        Assert.Equal("other\n{\n}\n", File.ReadAllText(other));
    }

    [Theory]
    [InlineData("con")]
    [InlineData("NUL")]
    [InlineData("Aux.extra")]
    [InlineData("com1")]
    [InlineData("LpT9")]
    public async Task DeviceNamesKeepTheVehicleReferenceInASafeFile(string name)
    {
        var vm = await Open("test.veh", name + "\n{\n}\n", suggested => Path.Combine(_dir, suggested));
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Equal($"npc_{name}.npc", vm.SelectedRow!.Entry.File.FileName);
        Assert.Equal(name, vm.Form!.Field("playerModel").Value);
    }

    [Fact]
    public async Task ManuallyEnteredDeviceNameReportsHelpfulMessage()
    {
        var vm = await Open("test.veh", "scout\n{\n}\n", _ => Path.Combine(_dir, "prn.npc"));
        await vm.Form!.OpenOrCreateCompanionAsync();
        Assert.Contains("reserved on Windows", vm.StatusText);
        Assert.Single(vm.Rows);
    }

    [Theory]
    [InlineData("vehicles/test.veh", "ext_data/npcs")]
    [InlineData("test.wpn", "ext_data")]
    public void ArchiveCompanionsSuggestLooseGameFolderBesideArchive(string entry, string folder)
    {
        var file = new GameFile([], "ext_data/" + entry, Path.Combine(_dir, "mod.pk3"), null, 0);
        var companion = new CompanionFile("test", folder, "");
        Assert.Equal(Path.GetFullPath(Path.Combine(_dir, folder)), companion.SuggestedFolder(file));
    }
}
