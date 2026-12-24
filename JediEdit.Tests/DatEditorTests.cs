using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public class DatEditorTests : IDisposable
{
    private readonly string _dir;

    public DatEditorTests()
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

    private static string FormatsDir => Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
    private static string EnumsDir => Path.Combine(TestPaths.RepoRoot, "Templates", "enums");

    private static TemplateService Templates()
    {
        var enums = new EnumDataService(EnumsDir);
        return new TemplateService(FormatsDir, enums);
    }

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
        var templates = Templates();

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
        var templates = Templates();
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
        var vm = new MainViewModel(TestPaths.RepoRoot);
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
        var vm = new MainViewModel(TestPaths.RepoRoot);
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
        var vm = new MainViewModel(TestPaths.RepoRoot);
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
        var vm = new MainViewModel(TestPaths.RepoRoot);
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
        var vm = new MainViewModel(TestPaths.RepoRoot);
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
    public void Diagnostics_ScansAnonymousDatBlocksAndKeepsCommentHeaders()
    {
        const string text =
            "// keep me\r\n{\r\n\titemname\tITM_NONE\r\n\tbogus_key\t1\r\n}\r\n";
        var templates = Templates();
        var template = templates.FindForFile("items.dat")!;
        var document = FaParser.Parse(text);

        var issue = FileDiagnosticsService.Scan(document, template, templates.Enums)
            .Single(i => i.Key == "bogus_key");
        Assert.Equal(DiagnosticFixKind.RemoveKey, issue.FixKind);

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        string result = document.Serialize();
        Assert.DoesNotContain("bogus_key", result);
        Assert.StartsWith("// keep me\r\n", result);
        Assert.Contains("\titemname\tITM_NONE\r\n", result);
    }

    [Fact]
    public void Validation_ChecksAnonymousDatBlockFields()
    {
        var templates = Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var document = FaParser.Parse("{\r\n\tweapontype\tWP_BOGUS\r\n\tfiretime\t99999\r\n}\r\n");

        var issues = MbchValidator.Validate(
            document, template, templates.Enums, document.Serialize());

        Assert.Contains(issues, i => i.Field.EndsWith(":weapontype", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Field.EndsWith(":firetime", StringComparison.Ordinal));
    }

    [Fact]
    public void Items_ClassNameOver31WarnsWithoutBlockingSave()
    {
        string longName = new('a', 32);
        string text =
            $"{{\r\n\titemname\tITM_NONE\r\n\tclassname\t{longName}\r\n}}\r\n";
        var templates = Templates();
        var template = templates.FindForFile("items.dat")!;
        var document = FaParser.Parse(text);

        Assert.Empty(LoadErrorCheck.Find(document, template));
        var warning = Assert.Single(MbchValidator.Validate(
            document, template, templates.Enums, document.Serialize()),
            i => i.Field.EndsWith(":classname", StringComparison.Ordinal));
        Assert.False(warning.IsError);
        Assert.False(warning.IsMajor);
        Assert.Contains("warns above 31", warning.Message);

        var diagnostic = Assert.Single(FileDiagnosticsService.Scan(document, template, templates.Enums),
            i => i.Location.EndsWith("classname", StringComparison.Ordinal));
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.False(diagnostic.IsMajor);
    }

    [Fact]
    public void Items_MissingOrDuplicateClassNameBlocksSave()
    {
        var templates = Templates();
        var template = templates.FindForFile("items.dat")!;

        var missing = FaParser.Parse("{\r\n\titemname\tITM_NONE\r\n}\r\n");
        var missingIssue = Assert.Single(LoadErrorCheck.Find(missing, template));
        Assert.Equal("block 1:classname", missingIssue.Field);
        Assert.True(missingIssue.IsError);
        Assert.True(missingIssue.IsMajor);

        var duplicate = FaParser.Parse(
            "{\r\n\titemname\tITM_NONE\r\n\tclassname\titem_same\r\n}\r\n" +
            "{\r\n\titemname\tITM_NONE\r\n\tclassname\tITEM_SAME\r\n}\r\n");
        var duplicateIssues = LoadErrorCheck.Find(duplicate, template)
            .Where(i => i.Field.EndsWith(":classname", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, duplicateIssues.Count);
        Assert.All(duplicateIssues, i =>
        {
            Assert.True(i.IsError);
            Assert.True(i.IsMajor);
            Assert.Contains("duplicated within this file", i.Message);
        });
    }

    [Fact]
    public void Weapons_WeaponClassOverflowBlocksSaveAndValidLengthsPass()
    {
        var templates = Templates();
        var template = templates.FindForFile("weapons.dat")!;

        string valid = $"{{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\t{new string('a', 31)}\r\n}}\r\n";
        Assert.Empty(LoadErrorCheck.Find(FaParser.Parse(valid), template));

        string overflow = $"{{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\t{new string('a', 32)}\r\n}}\r\n";
        var document = FaParser.Parse(overflow);
        var issue = Assert.Single(LoadErrorCheck.Find(document, template));
        Assert.Equal("block 1:weaponclass", issue.Field);
        Assert.True(issue.IsError);
        Assert.True(issue.IsMajor);
        Assert.Contains("32-byte allocation", issue.Message);

        var validated = MbchValidator.Validate(document, template, templates.Enums, document.Serialize());
        Assert.Single(validated, i => i.Field == "block 1:weaponclass" && i.IsError && i.IsMajor);

        var diagnostics = FileDiagnosticsService.Scan(document, template, templates.Enums);
        Assert.Single(diagnostics, i => i.Location == "block 1:weaponclass" &&
                                         i.Severity == DiagnosticSeverity.Error && i.IsMajor);
    }

    [Fact]
    public void Weapons_WeaponClassMissingDuplicateAndStockExceptions()
    {
        var templates = Templates();
        var template = templates.FindForFile("weapons.dat")!;

        var missing = FaParser.Parse(
            "{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\tweapon_blaster\r\n}\r\n" +
            "{\r\n\tweapontype\tWP_REPEATER\r\n}\r\n");
        Assert.Equal("block 2:weaponclass", Assert.Single(LoadErrorCheck.Find(missing, template)).Field);

        // Stock WP_NONE placeholder has no weaponclass; ammo blocks have no weaponclass either.
        var stockLike = FaParser.Parse(
            "{\r\n\tweapontype\tWP_NONE\r\n}\r\n" +
            "{\r\n\tammo\tAMMO_BLASTER\r\n\tammomax\t300\r\n}\r\n");
        Assert.Empty(LoadErrorCheck.Find(stockLike, template));

        var duplicate = FaParser.Parse(
            "{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\tweapon_same\r\n}\r\n" +
            "{\r\n\tweapontype\tWP_REPEATER\r\n\tweaponclass\tWEAPON_SAME\r\n}\r\n");
        var duplicateIssues = LoadErrorCheck.Find(duplicate, template)
            .Where(i => i.Field.EndsWith(":weaponclass", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, duplicateIssues.Count);
        Assert.All(duplicateIssues, i => Assert.True(i.IsMajor));

        // The stock WP_BOT_LASER block intentionally reuses weapon_bryar_pistol.
        var stockAlias = FaParser.Parse(
            "{\r\n\tweapontype\tWP_BRYAR_PISTOL\r\n\tweaponclass\tweapon_bryar_pistol\r\n}\r\n" +
            "{\r\n\tweapontype\tWP_BOT_LASER\r\n\tweaponclass\tweapon_bryar_pistol\r\n}\r\n");
        Assert.Empty(LoadErrorCheck.Find(stockAlias, template));
    }

    [Fact]
    public async Task Weapons_AmmotypeSelectsTokenAndWritesNumericIndex()
    {
        string path = WriteFile("weapons.dat", WeaponAndAmmo);
        var vm = new MainViewModel(TestPaths.RepoRoot);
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
        var templates = Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var field = template.Fields.Single(f => f.Field == "ammotype");

        Assert.Null(MbchValidator.ValidateValue("ammotype", "2", field, templates.Enums.ForGame(GameKind.JA)));
        Assert.NotNull(MbchValidator.ValidateValue("ammotype", "10", field, templates.Enums.ForGame(GameKind.JA)));
        Assert.Null(MbchValidator.ValidateValue("ammotype", "10", field, templates.Enums.ForGame(GameKind.SWGL)));
        Assert.NotNull(MbchValidator.ValidateValue("ammotype", "AMMO_BLASTER", field, templates.Enums.ForGame(GameKind.JA)));
    }

    private async Task<(MainViewModel Vm, GameProfile Profile)> LoadAsync(params string[] paths)
    {
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, paths);
        await vm.RebuildRowsAsync();
        return (vm, profile);
    }

    private static FieldViewModel Field(MainViewModel vm, string key) =>
        vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key);

    [Fact]
    public async Task RawEdit_DeletingSelectedBlock_RebuildsRows()
    {
        var (vm, profile) = await LoadAsync(WriteFile("items.dat", TwoItems));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));

        vm.ApplyEditorText(TwoItems[..TwoItems.LastIndexOf('{')]);

        var row = Assert.Single(vm.Rows);
        Assert.Equal("ITM_BATTERY_PICKUP", row.DisplayName);
        Assert.Same(row, vm.SelectedRow);
        Assert.Equal("item_battery", Field(vm, "classname").Value);
        Assert.Single(profile.Files.Single().Document.Tokens.OfType<FaBlockToken>());
    }

    [Fact]
    public async Task RawEdit_InsertingBlockAbove_KeepsSelectedItem()
    {
        var (vm, profile) = await LoadAsync(WriteFile("items.dat", TwoItems));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));

        vm.ApplyEditorText("{\r\n\titemname\tITM_MELEE\r\n\tclassname\tnew_item\r\n}\r\n" + TwoItems);

        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("ITM_MEDPAK_PICKUP", vm.SelectedRow!.DisplayName);
        Field(vm, "count").Value = "77";
        vm.Form!.Commit();
        var blocks = profile.Files.Single().Document.Tokens.OfType<FaBlockToken>().ToList();
        Assert.DoesNotContain("77", blocks[0].RawText);
        Assert.DoesNotContain("77", blocks[1].RawText);
        Assert.Contains("\tcount\t77\r\n", blocks[2].RawText);
    }

    [Fact]
    public async Task RawEdit_RebuildIgnoresSelectionWritesFromBoundControls()
    {
        var (vm, _) = await LoadAsync(WriteFile("dms.dat", "x\r\n"), WriteFile("items.dat", TwoItems));
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "items.dat");
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        // The tab strip and the grid do this while their lists are replaced.
        vm.FileTypeTabs.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
                vm.SelectedFileTypeTab = null;
        };
        vm.Rows.CollectionChanged += (_, _) => _ = vm.TrySelectRowAsync(vm.Rows.FirstOrDefault());

        vm.ApplyEditorText("{\r\n\titemname\tITM_MELEE\r\n\tclassname\tnew_item\r\n}\r\n" + TwoItems);

        Assert.Equal("items.dat", vm.SelectedFileTypeTab?.Id);
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("ITM_MEDPAK_PICKUP", vm.SelectedRow!.DisplayName);
        Assert.Equal("10", Field(vm, "count").Value);
    }

    [Fact]
    public async Task RawEdit_NotifiesGridCellsThatValuesChanged()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        var row = vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP");
        await vm.TrySelectRowAsync(row);
        var names = new List<string?>();
        row.GridValues.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.ApplyEditorText(TwoItems.Replace("ITM_MEDPAK_PICKUP", "ITM_MELEE"));

        // Avalonia indexer bindings re-read only for this exact name.
        Assert.Contains("Item", names);
        Assert.Equal("Melee", row.GridValues["itemname"]);
    }

    [Fact]
    public async Task EditingOneFileWithManyRows_CountsOneUnsavedFile()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems), WriteFile("weapons.dat", WeaponAndAmmo));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));

        vm.ApplyEditorText(TwoItems.Replace("item_medpak", "item_other"));

        Assert.Equal(2, vm.Rows.Count(r => r.IsModified));
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);
        Assert.Contains("Modified: 1", vm.StatusText);

        await vm.TrySelectRowAsync(vm.Rows.First(r => r.FileTypeId == "weapons.dat"));
        vm.ApplyEditorText("// note\r\n" + vm.Editor.Text);
        Assert.Equal("You have 2 unsaved files", vm.UnsavedIndicator);
    }

    [Fact]
    public async Task SelectingRow_PointsRawViewAtItsBlock()
    {
        const string npc = "// a\r\nfirst\r\n{\r\n\thealth 1\r\n}\r\n\r\n  second //note\r\n{\r\n\thealth 2\r\n}\r\n";
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems), WriteFile("a.npc", npc), WriteFile("dms.dat", "x"));

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        Assert.Equal(TwoItems.LastIndexOf('{'), vm.SelectedRawOffset);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP"));
        Assert.Equal(TwoItems.IndexOf('{'), vm.SelectedRawOffset);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "second"));
        Assert.Equal(npc.IndexOf("second"), vm.SelectedRawOffset);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "dms.dat"));
        Assert.Equal(0, vm.SelectedRawOffset);
    }

    [Fact]
    public async Task RawEdit_DoesNotAskRawViewToScroll()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        int before = vm.Editor.SelectionVersion;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        Assert.Equal(before + 1, vm.Editor.SelectionVersion);
        int replacing = 0;
        vm.RowsReplacing += () => replacing++;

        vm.ApplyEditorText("{\r\n\titemname\tITM_MELEE\r\n}\r\n" + TwoItems);

        Assert.Equal(before + 1, vm.Editor.SelectionVersion);
        Assert.Equal(1, replacing);
    }

    [Theory]
    [InlineData("ITM_BATTERY_PICKUP")]
    [InlineData("ITM_MEDPAK_PICKUP")]
    [InlineData("other")]
    public async Task ClickAfterRawEdit_FollowsClickedRowThroughRebuild(string name)
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems),
            WriteFile("a.npc", "first\r\n{\r\n}\r\nother\r\n{\r\n}\r\n"));
        var clicked = vm.Rows.Single(r => r.DisplayName == name);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP"));
        // Added between the two items, so only the second one moves.
        vm.Editor.Text = TwoItems.Insert(TwoItems.LastIndexOf('{'), "{\r\n\titemname\tITM_MELEE\r\n}\r\n");

        var row = vm.ApplyEditorTextBeforeClick(clicked);

        Assert.NotSame(clicked, row);
        Assert.Equal(name, row!.DisplayName);
        Assert.Contains(row, vm.Rows);
        Assert.True(await vm.TrySelectRowAsync(row));
        Assert.Same(row, vm.SelectedRow);
        Assert.Contains(vm.Rows, r => r.DisplayName == "ITM_MELEE");
    }

    [Fact]
    public async Task ClickWithoutNewBlocks_KeepsTheClickedRow()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        var clicked = vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP");
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP"));

        Assert.Same(clicked, vm.ApplyEditorTextBeforeClick(clicked));
        Assert.False(vm.HasUnsavedChanges);

        vm.Editor.Text = TwoItems.Replace("item_medpak", "item_other");
        Assert.Same(clicked, vm.ApplyEditorTextBeforeClick(clicked));
        Assert.True(vm.HasUnsavedChanges);
    }

    [Fact]
    public void Form_ForMissingAnonymousBlock_DoesNotFallBackToFirst()
    {
        var file = new GameFile(System.Text.Encoding.ASCII.GetBytes(TwoItems), "items.dat", null, null, 0);
        var templates = Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });

        var form = new EntryFormViewModel(file, templates.FindForFile("items.dat")!, templates.Enums,
            profile.Assets, () => { }, profile: profile, blockIndex: 5);

        Assert.Empty(form.Sections);
    }

    [Fact]
    public async Task StructuredDatFiles_HaveOwnTabsWithTemplateColumns()
    {
        var (vm, _) = await LoadAsync(WriteFile("Items.dat", TwoItems),
            WriteFile("weapons.dat", WeaponAndAmmo), WriteFile("dms.dat", "x\r\n"));

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "items.dat");
        Assert.Contains(vm.ActiveGridColumns, c => c.Field == "itemname");
        Assert.Equal(2, vm.Rows.Count);

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "weapons.dat");
        Assert.Contains(vm.ActiveGridColumns, c => c.Field == "ammomax");
        Assert.All(vm.Rows, r => Assert.Equal("weapons.dat", r.Entry.File.FileName));

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".dat");
        Assert.Empty(vm.ActiveGridColumns);
        Assert.Equal("dms.dat", Assert.Single(vm.Rows).Entry.File.FileName);
    }

    [Fact]
    public void RepeatedKeys_AreCheckedForLengthAndLastValueUniqueness()
    {
        var templates = Templates();
        var weapons = templates.FindForFile("weapons.dat")!;
        foreach (string lines in new[]
                 {
                     "\tweaponclass\tok\n\tweaponclass\t" + new string('a', 40) + "\n",
                     "\tweaponclass\t" + new string('a', 40) + "\n\tweaponclass\tok\n"
                 })
        {
            var document = FaParser.Parse("{\n\tweapontype\tWP_BLASTER\n" + lines + "}\n");
            Assert.True(Assert.Single(LoadErrorCheck.Find(document, weapons)).IsMajor);
            Assert.Single(FileDiagnosticsService.Scan(document, weapons, templates.Enums), i => i.IsMajor);
        }

        var items = templates.FindForFile("items.dat")!;
        const string second = "{\n\titemname\tITM_MELEE\n\tclassname\tb\n}\n";
        Assert.Equal(2, LoadErrorCheck.Find(
            FaParser.Parse("{\n\tclassname\ta\n\tclassname\tb\n}\n" + second), items).Count);
        Assert.Empty(LoadErrorCheck.Find(
            FaParser.Parse("{\n\tclassname\tb\n\tclassname\ta\n}\n" + second), items));
    }

    [Theory]
    [InlineData("")]
    [InlineData("// todo\r\n")]
    public async Task BlocklessDatFile_KeepsOneEditableRow(string body)
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", body));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.True(vm.IsRawEditable);

        vm.ApplyEditorText(body + TwoItems);
        Assert.Equal(2, vm.Rows.Count);
        Assert.NotEmpty(vm.Form!.Sections);
    }

    [Theory]
    [InlineData("weapontype", "WP_BLASTER", "weaponclass\tweapon_x")]
    [InlineData("ammo", "AMMO_BLASTER", "ammomax\t300")]
    public async Task LeadingKey_IsInsertedFirstAndWarnedAboutWhenLate(string key, string value, string other)
    {
        string body = "{\r\n// note\r\n\t" + other + "\r\n}\r\n";
        var (vm, profile) = await LoadAsync(WriteFile("weapons.dat", body));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Field(vm, key).Value = value;
        vm.Form!.Commit();

        var file = profile.Files.Single();
        Assert.Equal("{\r\n// note\r\n\t" + key + "\t" + value + "\r\n\t" + other + "\r\n}\r\n",
            file.Document.Serialize());

        var templates = Templates();
        var template = templates.FindForFile("weapons.dat")!;
        Assert.DoesNotContain(FileDiagnosticsService.Scan(file.Document, template, templates.Enums),
            i => i.Message.Contains("must be the first key"));
        var late = FaParser.Parse("{\n\t" + other + "\n\t" + key + "\t" + value + "\n}\n");
        var issue = Assert.Single(FileDiagnosticsService.Scan(late, template, templates.Enums),
            i => i.Message.Contains("must be the first key"));
        Assert.Equal(DiagnosticSeverity.Warning, issue.Severity);
    }

    [Theory]
    [InlineData("a.npc")]
    [InlineData("a.sab")]
    public void AnonymousBlocksInNamedFormats_DoNotBecomeRows(string name)
    {
        string path = WriteFile(name, "{\n}\nDA2\n{\n}\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entry = Assert.Single(profile.BuildEntries(Templates()));
        Assert.Equal("DA2", entry.BlockPath);
        Assert.Equal("DA2", entry.ResolveBlock()!.Key);
    }

    [Fact]
    public async Task CommentedBlockHeaders_AreNamedRowsAndEditInPlace()
    {
        const string body = "DA1 //saberstyle 1 blue\r\n{\r\n\thealth\t150\r\n}\r\n" +
                            "DA2\t// two\r\n\r\n// gap\r\n{\r\n\thealth\t150\r\n}\r\n";
        var (vm, profile) = await LoadAsync(WriteFile("horde.npc", body));
        Assert.Equal(["DA1", "DA2"], vm.Rows.Select(r => r.DisplayName).ToArray());
        Assert.Equal(body, profile.Files.Single().Document.Serialize());

        await vm.TrySelectRowAsync(vm.Rows[1]);
        Field(vm, "health").Value = "200";
        vm.Form!.Commit();
        int last = body.LastIndexOf("150");
        Assert.Equal(body[..last] + "200" + body[(last + 3)..], profile.Files.Single().Document.Serialize());
    }

    [Fact]
    public async Task ModelPreview_UsesTheSelectedAnonymousBlock()
    {
        var file = new GameFile(System.Text.Encoding.ASCII.GetBytes(
            "{\n\tworldmodel\tmodels/a.md3\n}\n{\n\tworldmodel\tmodels/b.md3\n}\n{\n\tcount\t1\n}\n"),
            "items.dat", null, null, 0);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var preview = new ModelPreviewViewModel((_, _, _) =>
            Task.FromException<JediEdit.Rendering.ModelPreviewScene>(new InvalidDataException())) { Active = true };

        foreach (var (index, expected) in new[] { (0, "models/a.md3"), (1, "models/b.md3"), (2, "") })
        {
            preview.SetContext(profile, new GameEntry(file) { BlockIndex = index });
            await preview.Loading;
            Assert.Equal(expected, preview.Path);
        }
    }

    [Theory]
    [InlineData("AMMO_BLASTR", "2")]
    [InlineData("ammo_blaster", "2")]
    [InlineData("AMMO_BLASTER", "2")]
    [InlineData("99", null)]
    public void AmmotypeQuickFix_WritesTheIndex(string authored, string? expected)
    {
        var templates = Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var enums = templates.Enums.ForGame(GameKind.JA);
        var document = FaParser.Parse(
            "{\n\tweapontype\tWP_BLASTER\n\tweaponclass\tx\n\tammotype\t" + authored + "\n}\n");

        var issue = Assert.Single(FileDiagnosticsService.Scan(document, template, enums));
        Assert.Equal(expected, issue.CanonicalValue);
        if (expected == null) return;

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        Assert.Contains("\tammotype\t2\n", document.Serialize());
        Assert.Empty(FileDiagnosticsService.Scan(document, template, enums));
    }

    [CorpusFact]
    public void CorpusItemsAndWeapons_ScanCleanAndRoundTrip()
    {
        string archivePath = Path.Combine(TestPaths.ExampleFiles, "base", "assets1.pk3");
        using var archive = ZipFile.OpenRead(archivePath);
        var templates = Templates();

        foreach (string name in new[] { "ext_data/items.dat", "ext_data/weapons.dat" })
        {
            var entry = archive.GetEntry(name);
            Assert.NotNull(entry);
            using var reader = new StreamReader(entry!.Open());
            string text = reader.ReadToEnd();
            var document = FaParser.Parse(text);
            Assert.Equal(text, document.Serialize());

            var template = templates.FindForFile(name);
            Assert.NotNull(template);
            var errors = FileDiagnosticsService.Scan(document, template!, templates.Enums)
                .Where(i => i.Severity == DiagnosticSeverity.Error)
                .ToList();
            Assert.Empty(errors);
        }
    }
}
