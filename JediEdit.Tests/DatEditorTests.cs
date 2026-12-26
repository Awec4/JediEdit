using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class DatEditorTests : TempFolderTests
{
    private string WriteFile(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private const string TwoItems =
        "// item header comment\r\n" +
        "{\r\n" +
        "\titemname\tITM_BATTERY_PICKUP\r\n" +
        "\tclassname\titem_battery\r\n" +
        "\tcount\t5\r\n" +
        "\ticon\tgfx/hud/icon_battery\r\n" +
        "\tmin\t-16 -16 -2\r\n" +
        "\tmax\t16 16 16\r\n" +
        "\tpickupsound\titems/battery\r\n" +
        "\ttag\tITM_BATTERY_PICKUP\r\n" +
        "\ttype\tIT_BATTERY\r\n" +
        "\tworldmodel\tmodels/items/battery.md3\r\n" +
        "}\r\n" +
        "\r\n" +
        "{\r\n" +
        "\titemname\tITM_MEDPAK_PICKUP\r\n" +
        "\tclassname\titem_medpak\r\n" +
        "\tcount\t10\r\n" +
        "\tmin\t-8 -8 -2\r\n" +
        "\tmax\t8 8 8\r\n" +
        "\ttag\tITM_MEDPAK_PICKUP\r\n" +
        "\ttype\tIT_HEALTH\r\n" +
        "}\r\n";

    private const string WeaponAndAmmo =
        "// weapon header comment\r\n" +
        "{\r\n" +
        "\tweapontype\tWP_BLASTER\r\n" +
        "\tweaponclass\tweapon_blaster\r\n" +
        "\tweaponmodel\tmodels/weapons2/blaster/blaster.md3\r\n" +
        "\tweaponicon\tgfx/hud/w_icon_blaster\r\n" +
        "\tammotype\t2\r\n" +
        "\tammolowcount\t10\r\n" +
        "\tfiringsound\tweapons/blaster/fire\r\n" +
        "\tfiretime\t100\r\n" +
        "\trange\t8192\r\n" +
        "\tmissilelight\t10\r\n" +
        "\tmissilelightcolor\t1.0 0.5 0.25\r\n" +
        "\tmissilefuncname\tblaster_func\r\n" +
        "\tselectforce\tfffx/weapons/blaster/select\r\n" +
        "}\r\n" +
        "// ammo comment\r\n" +
        "{\r\n" +
        "\tammo\tAMMO_BLASTER\r\n" +
        "\tammoicon\tgfx/hud/ammo_blaster\r\n" +
        "\tammomax\t300\r\n" +
        "}\r\n";

    [Fact]
    public void Templates_ResolveBySharedDatFileName()
    {
        var templates = TestApp.Templates();

        Assert.Equal("items", templates.FindForFile("ext_data/items.dat")?.Format);
        Assert.Equal("weapons", templates.FindForFile("ext_data/weapons.dat")?.Format);
        Assert.Null(templates.FindForFile("ext_data/dms.dat"));
        Assert.Null(templates.FindForExtension(".dat"));
    }

    [Fact]
    public void StructuredDatFiles_OptIntoFormsAndRawEditing()
    {
        Assert.True(KnownFormats.HasForm("ext_data/items.dat"));
        Assert.True(KnownFormats.HasForm("ext_data/weapons.dat"));
        Assert.True(KnownFormats.AllowsRawEditing("ext_data/items.dat"));
        Assert.False(KnownFormats.HasForm("ext_data/dms.dat"));
        Assert.False(KnownFormats.AllowsRawEditing("ext_data/dms.dat"));
    }

    [Fact]
    public void BuildEntries_SplitsAnonymousTopLevelBlocks()
    {
        string path = WriteFile("items.dat", TwoItems);
        var templates = TestApp.Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entries = profile.BuildEntries(templates).ToList();

        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Null(e.BlockPath));
        Assert.Equal([0, 1], entries.Select(e => e.BlockIndex).ToArray());
        Assert.Equal("", entries[0].ResolveBlock()!.Key);
        Assert.Equal("", entries[1].ResolveBlock()!.Key);
        Assert.Contains("ITM_BATTERY_PICKUP", entries[0].ResolveBlock()!.RawText);
        Assert.Contains("ITM_MEDPAK_PICKUP", entries[1].ResolveBlock()!.RawText);
    }

    [Fact]
    public async Task Items_MainViewModel_ShowsRowsAndEditsSelectedAnonymousBlock()
    {
        string path = WriteFile("items.dat", TwoItems);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        Assert.Equal(2, vm.Rows.Count);
        var battery = vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP");
        var medpak = vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP");
        Assert.Equal("Battery Pickup", battery.GridValues["itemname"]);
        Assert.Equal("Battery", battery.GridValues["type"]);
        Assert.Equal("5", battery.GridValues["count"]);

        await vm.TrySelectRowAsync(medpak);
        Assert.NotNull(vm.Form);
        Assert.Null(vm.Form!.BlockPath);
        Assert.Equal("10", vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "count").Value);

        var count = vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "count");
        count.Value = "12";
        var min = Assert.IsType<Vector3FieldViewModel>(
            vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "min"));
        min.X = "-4";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tcount\t12\r\n", serialized);
        Assert.Contains("\tmin\t-4 -8 -2\r\n", serialized); // items min/max stay unquoted
        Assert.Contains("\tcount\t5\r\n", serialized); // first block untouched
        Assert.Contains("\titemname\tITM_MEDPAK_PICKUP\r\n", serialized);
        Assert.StartsWith("// item header comment\r\n", serialized);
    }

    [Fact]
    public async Task Items_CleanCommit_DoesNotRewriteFile()
    {
        string path = WriteFile("items.dat", TwoItems);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        vm.Form!.Commit();

        Assert.Equal(TwoItems, profile.Files.Single().Document.Serialize());
    }

    [Fact]
    public async Task Weapons_ShowsWeaponAndAmmoRowsWithConditionalFields()
    {
        string path = WriteFile("weapons.dat", WeaponAndAmmo);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        Assert.Equal(2, vm.Rows.Count);
        var weapon = vm.Rows.Single(r => r.DisplayName == "WP_BLASTER");
        var ammo = vm.Rows.Single(r => r.DisplayName == "AMMO_BLASTER");
        Assert.Equal("Blaster", weapon.GridValues["weapontype"]);
        Assert.Equal("weapon_blaster", weapon.GridValues["weaponclass"]);
        Assert.Equal("100", weapon.GridValues["firetime"]);
        Assert.Equal("Blaster", ammo.GridValues["ammo"]);
        Assert.Equal("300", ammo.GridValues["ammomax"]);

        await vm.TrySelectRowAsync(weapon);
        var weaponFields = vm.Form!.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.Key);
        Assert.True(weaponFields["weaponclass"].IsVisible);
        Assert.True(weaponFields["firetime"].IsVisible);
        Assert.False(weaponFields["ammo"].IsVisible);
        Assert.False(weaponFields["ammoicon"].IsVisible);
        Assert.False(weaponFields["ammomax"].IsVisible);

        await vm.TrySelectRowAsync(ammo);
        var ammoFields = vm.Form!.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.Key);
        Assert.True(ammoFields["ammo"].IsVisible);
        Assert.True(ammoFields["ammoicon"].IsVisible);
        Assert.True(ammoFields["ammomax"].IsVisible);
        Assert.False(ammoFields["weaponclass"].IsVisible);
        Assert.False(ammoFields["weapontype"].IsVisible);
        Assert.False(ammoFields["firetime"].IsVisible);
    }

    [Fact]
    public async Task Weapons_EditsOnlySelectedBlockAndKeepsUnquotedColorAndLegacyFields()
    {
        string path = WriteFile("weapons.dat", WeaponAndAmmo);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "WP_BLASTER"));
        var form = vm.Form!;
        var fields = form.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.Key);
        fields["firetime"].Value = "150";
        var color = Assert.IsType<Vector3FieldViewModel>(fields["missilelightcolor"]);
        color.X = "0";
        color.Y = "1";
        color.Z = "0.75";
        form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tfiretime\t150\r\n", serialized);
        Assert.Contains("\tmissilelightcolor\t0 1 0.75\r\n", serialized); // parser reads 3 unquoted floats
        Assert.Contains("\tselectforce\tfffx/weapons/blaster/select\r\n", serialized);
        Assert.Contains("\tammomax\t300\r\n", serialized); // ammo block untouched
        Assert.StartsWith("// weapon header comment\r\n", serialized);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "AMMO_BLASTER"));
        var ammoMax = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "ammomax");
        ammoMax.Value = "250";
        vm.Form.Commit();

        serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tammomax\t250\r\n", serialized);
        Assert.Contains("\tfiretime\t150\r\n", serialized);
        Assert.Contains("// ammo comment\r\n", serialized);
    }

    [Fact]
    public async Task Weapons_CleanCommit_DoesNotRewriteFile()
    {
        string path = WriteFile("weapons.dat", WeaponAndAmmo);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        foreach (string name in new[] { "WP_BLASTER", "AMMO_BLASTER" })
        {
            await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == name));
            vm.Form!.Commit();
        }

        Assert.Equal(WeaponAndAmmo, profile.Files.Single().Document.Serialize());
        Assert.False(profile.Files.Single().HasPendingEdits);
    }

    [Fact]
    public async Task Weapons_AmmotypeSelectsTokenAndWritesNumericIndex()
    {
        string path = WriteFile("weapons.dat", WeaponAndAmmo);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "WP_BLASTER"));
        var fields = vm.Form!.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.Key);
        var ammoType = Assert.IsType<EnumFieldViewModel>(fields["ammotype"]);
        Assert.Equal("AMMO_BLASTER", ammoType.Selected?.Value);

        var powerCell = ammoType.Options.Single(o => o.Value == "AMMO_POWERCELL");
        Assert.Equal("Power Cell", powerCell.Label);
        ammoType.Selected = powerCell;
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tammotype\t3\r\n", serialized); // AMMO_POWERCELL index
        Assert.DoesNotContain("AMMO_POWERCELL\t", serialized);
        Assert.Contains("\tammomax\t300\r\n", serialized); // ammo block untouched
    }

    [Fact]
    public void Weapons_AmmotypeStoredIndexValidatesAgainstEnumCount()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var field = template.Fields.Single(f => f.Field == "ammotype");

        Assert.Null(MbchValidator.ValidateValue("ammotype", "2", field, templates.Enums.ForGame(GameKind.JA)));
        Assert.NotNull(MbchValidator.ValidateValue("ammotype", "10", field, templates.Enums.ForGame(GameKind.JA)));
        Assert.Null(MbchValidator.ValidateValue("ammotype", "10", field, templates.Enums.ForGame(GameKind.SWGL)));
        Assert.NotNull(MbchValidator.ValidateValue("ammotype", "AMMO_BLASTER", field, templates.Enums.ForGame(GameKind.JA)));
    }

    private async Task<(MainViewModel Vm, GameProfile Profile)> LoadAsync(params string[] paths)
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, paths);
        await vm.RebuildRowsAsync();
        return (vm, profile);
    }

    private static FieldViewModel Field(MainViewModel vm, string key) =>
        vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key);
}
