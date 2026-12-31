using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Fields that name a weapon take the classes of loaded .wpn files in SWGL.</summary>
public sealed class WeaponReferenceTests : TempFolderTests
{
    private const string Npc = "trooper\r\n{\r\n\tweapon\tweapon_dlt_19\r\n\tweapon\tweapon_gone\r\n\tweapon\tWP_BLASTER\r\n}\r\n";
    private const string Dlt = "{\n\tweaponclass weapon_DLT_19\n\tbaseweapon weapon_blaster\n}\n";

    private readonly MainViewModel _vm = TestApp.CreateViewModel();

    private async Task<GameProfile> Load(GameKind game, params (string Name, string Text)[] files)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = game });
        _vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, files.Select(f => WriteText(f.Name, f.Text)).ToArray());
        await _vm.RebuildRowsAsync();
        return profile;
    }

    private async Task<FieldViewModel> Field(string row, string key)
    {
        Assert.True(await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.DisplayName == row)));
        return _vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key);
    }

    private async Task<string[]> ReferencesTo(string row, string extension)
    {
        Assert.True(await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.DisplayName == row && r.Extension == extension)));
        _vm.ReferencesActive = true;
        await _vm.ReferenceSearch;
        return _vm.ReferenceItems.Select(i => $"{i.Name}: {i.Fields}").Order(StringComparer.Ordinal).ToArray();
    }

    private static List<DiagnosticIssue> Scan(string file, string text, GameKind game) => FileDiagnosticsService.Scan(
        FaParser.Parse(text), TestApp.Templates().FindForFile(file)!, TestApp.Enums().ForGame(game)).ToList();

    [Fact]
    public async Task RepeatedWeaponInOneValue_HasSeparateSourceSpans()
    {
        const string text = "trooper\n{\n\tweapon \"weapon_dlt_19 | weapon_DLT_19\"\n}\n";
        await Load(GameKind.SWGL, ("a.npc", text), ("dlt.wpn", Dlt));
        await ReferencesTo("weapon_DLT_19", ".wpn");
        var occurrences = Assert.Single(_vm.ReferenceItems).Occurrences;
        Assert.Equal(["weapon_dlt_19", "weapon_DLT_19"],
            occurrences.Select(o => text.Substring(o.Match.Start, o.Match.Length)));
    }

    [Fact]
    public async Task Npc_OffersLoadedWeaponsAndKeepsUntouchedLines()
    {
        var profile = await Load(GameKind.SWGL, ("a.npc", Npc), ("dlt.wpn", Dlt),
            ("more.wpn", "{\n\tweaponclass weapon_new\n}\n{\n\tweaponclass weapon_concussion_rifle\n}\n"));
        var weapons = Assert.IsType<FlagsFieldViewModel>(await Field("trooper", "weapon"));

        Assert.Equal(["weapon_dlt_19", "weapon_gone (not loaded)", "Blaster"],
            weapons.FlagItems.Where(i => i.IsChecked).Select(i => i.Label));
        // The file's own spelling stands for the loaded weapon, and WP_CONCUSSION for the stock class.
        Assert.Single(weapons.FlagItems, i => i.Value.Equals("weapon_dlt_19", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(weapons.FlagItems, i => i.Value == "weapon_concussion_rifle");

        weapons.FlagItems.Single(i => i.Value == "weapon_new").IsChecked = true;
        _vm.Form!.Commit();
        string text = profile.Files.Single(f => f.Extension == ".npc").Document.Serialize();
        Assert.Contains("\tweapon\tweapon_dlt_19\r\n\tweapon\tweapon_gone\r\n\tweapon\tWP_BLASTER\r\n", text);
        Assert.Contains("weapon_new", text);
    }

    [Theory]
    [InlineData(GameKind.JA)]
    [InlineData(GameKind.MB2)]
    public async Task OtherGames_OnlyHaveBuiltInWeapons(GameKind game)
    {
        await Load(game, ("a.npc", Npc), ("weapons.dat", Dlt),
            ("items.dat", "{\n\titemname ITM_BLASTER_PICKUP\n\ttag weapon_DLT_19\n}\n"));
        var weapons = Assert.IsType<FlagsFieldViewModel>(await Field("trooper", "weapon"));

        Assert.False(weapons.IsReference);
        Assert.DoesNotContain(weapons.FlagItems, i => i.Value == "weapon_DLT_19");
        Assert.Contains(Scan("a.npc", Npc, game), i => i.Message.Contains("weapon_dlt_19"));
        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.Entry.File.EntryPath == "weapons.dat"));
        Assert.False(_vm.ShowReferencesTab);
    }

    [Fact]
    public async Task ItemTag_OffersLoadedWeapons()
    {
        await Load(GameKind.SWGL, ("dlt.wpn", Dlt),
            ("items.dat", "{\n\titemname ITM_BLASTER_PICKUP\n\tclassname weapon_x\n\ttag WP_BLASTER\n}\n"));
        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.Extension == ".dat"));
        var tag = Assert.IsType<EnumFieldViewModel>(
            _vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "tag"));

        Assert.Contains(tag.Options, o => o.Value == "weapon_DLT_19");
        Assert.Equal("weapon_blaster", Assert.Single(_vm.Form.ReferencesIn(tag)).Name);
        tag.Selected = tag.Options.Single(o => o.Value == "weapon_DLT_19");
        Assert.True(tag.CanGoToReference);
        Assert.False(tag.HasError);
        tag.Selected = tag.Options.Single(o => o.Value == "AMMO_BLASTER");
        Assert.False(tag.CanGoToReference);
    }

    [Fact]
    public async Task BaseWeapon_SuggestsLoadedAndStockWeapons()
    {
        await Load(GameKind.SWGL, ("dlt.wpn", Dlt), ("b.wpn", "{\n\tweaponclass weapon_b\n\tbaseweapon weapon_DLT_19\n}\n"));
        var field = Assert.IsType<RefFieldViewModel>(await Field("weapon_b", "baseweapon"));

        Assert.Contains("weapon_DLT_19", field.Suggestions);
        Assert.Contains("weapon_blaster", field.Suggestions);
        await _vm.Form!.GoToReferenceAsync(Assert.Single(_vm.Form.ReferencesIn(field)));
        Assert.Equal("weapon_DLT_19", _vm.SelectedRow!.DisplayName);
    }

    [Fact]
    public void Checks_AcceptWeaponClassesInSwgl()
    {
        Assert.Empty(Scan("a.npc", Npc, GameKind.SWGL));
        Assert.DoesNotContain(Scan("b.wpn", "{\n\tweaponclass weapon_b\n\tbaseweapon weapon_DLT_19\n}\n", GameKind.SWGL),
            i => i.Key == "baseweapon");
        // The game compares base weapons with classes only.
        Assert.Contains(Scan("b.wpn", "{\n\tweaponclass weapon_b\n\tbaseweapon WP_BLASTER\n}\n", GameKind.SWGL),
            i => i.Key == "baseweapon");
        Assert.Contains(Scan("a.npc", "x\n{\n\tweapon WP_NOPE\n}\n", GameKind.SWGL), i => i.Message.Contains("WP_NOPE"));
    }

    [Fact]
    public async Task ClassWithoutPrefix_WorksForNpcsButNotForItems()
    {
        const string npc = "x\n{\n\tweapon blaster_x\n}\n";
        const string item = "{\n\titemname ITM_BLASTER_PICKUP\n\tclassname a\n\ttag blaster_x\n}\n";
        const string weapon = "{\n\tweaponclass blaster_x\n}\n";
        await Load(GameKind.SWGL, ("x.wpn", weapon), ("a.npc", npc), ("items.dat", item));

        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(Scan("x.wpn", weapon, GameKind.SWGL)).Severity);
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(Scan("a.npc", npc, GameKind.SWGL)).Severity);
        Assert.Equal(DiagnosticSeverity.Error, Scan("items.dat", item, GameKind.SWGL).Single(i => i.Key == "tag").Severity);
        Assert.Equal(["x: Weapons"], await ReferencesTo("blaster_x", ".wpn"));
        var weapons = Assert.IsType<FlagsFieldViewModel>(await Field("x", "weapon"));
        Assert.Equal("blaster_x", weapons.FlagItems.Single(i => i.IsChecked).Label);
        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.Extension == ".dat"));
        var tag = Assert.IsType<EnumFieldViewModel>(_vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "tag"));
        Assert.Contains("unlisted", tag.Selected!.Label);
    }

    [Fact]
    public async Task BaseWeapon_NotesAWeaponThatIsNotLoaded()
    {
        await Load(GameKind.SWGL, ("dlt.wpn", Dlt), ("b.wpn", "{\n\tweaponclass weapon_b\n\tbaseweapon weapon_DLT19\n}\n"));
        var field = await Field("weapon_b", "baseweapon");
        Assert.True(field.HasNote);
        field.Value = "weapon_dlt_19";
        Assert.False(field.HasNote);
        field.Value = "weapon_blaster";
        Assert.False(field.HasNote);
        field.Value = "WP_BLASTER";
        Assert.True(field.HasNote);
    }

    [Fact]
    public async Task References_ConnectWeaponsWithTheirUsers()
    {
        await Load(GameKind.SWGL, ("dlt.wpn", Dlt), ("z6.wpn", "{\n\tweaponclass weapon_z6\n}\n"),
            ("blaster.wpn", "{\n\tweaponclass weapon_blaster\n}\n"),
            ("weapons.dat", "{\n\tweapontype WP_BLASTER\n\tweaponclass weapon_blaster\n}\n"),
            ("a.npc", Npc + "clone\n{\n\tweapon WP_CLONERANDOM\n}\n"),
            ("map.ent", "{\n\"classname\" \"NPC_spawner\"\n\"NPC_Weapon\" \"weapon_DLT_19\"\n}\n"),
            ("map2.ent", "{\n\"classname\" \"NPC_spawner\"\n\"NPC_Weapon\" \"weapon_clonerandom\"\n}\n"));

        Assert.Equal(["map.ent: NPC_Weapon", "trooper: Weapons"], await ReferencesTo("weapon_DLT_19", ".wpn"));
        Assert.Equal(["trooper: Weapons", "weapon_DLT_19: Base Weapon"], await ReferencesTo("weapon_blaster", ".wpn"));
        Assert.Equal(["clone: Weapons", "map2.ent: NPC_Weapon"], await ReferencesTo("weapon_z6", ".wpn"));

        // A .wpn file changes the stock weapon after weapons.dat.
        var weapons = await Field("trooper", "weapon");
        await _vm.Form!.GoToReferenceAsync(_vm.Form.ReferencesIn(weapons).Single(r => r.Name == "weapon_blaster"));
        Assert.Equal(("weapon_blaster", ".wpn"), (_vm.SelectedRow!.DisplayName, _vm.SelectedRow.Extension));
    }

    [Fact]
    public void BuiltInTokens_NameAWeaponClassOfTheGame()
    {
        var enums = TestApp.Enums().ForGame(GameKind.SWGL);
        var classes = enums.GetEnum("swgl_weapon_classes")!.Values.Select(v => v.Value).ToHashSet();
        var field = new FieldTemplate { Field = "weapon", Type = "enum", RefKind = "weapon" };
        var unknown = enums.GetEnum("weapons")!.Values.Select(v => v.Value)
            .Where(v => v.StartsWith("WP_") && v is not ("WP_CLONERANDOM" or "WP_BRYAR_OLD"))
            .SelectMany(v => AssetReferences.Parse(field, "weapon", v)).Select(r => r.Name).Where(n => !classes.Contains(n));
        Assert.Empty(unknown);
        Assert.Empty(AssetReferences.Parse(field, "weapon", "WP_NONE"));
    }
}
