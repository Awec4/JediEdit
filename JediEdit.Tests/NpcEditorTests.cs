using System;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public class NpcEditorTests : TempFolderTests
{
    private string WriteNpc(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private const string TwoNpc =
        "// header comment\r\n" +
        "alora\r\n" +
        "{\r\n" +
        "\tplayerModel\talora\r\n" +
        "\tweapon\t\tWP_SABER\r\n" +
        "\tweapon\t\tWP_MELEE\r\n" +
        "\tsaberStyle\t1\r\n" +
        "\tsaberStyle\t2\r\n" +
        "\thealth\t\t100\r\n" +
        "\tclass\t\tCLASS_ALORA\r\n" +
        "\tplayerTeam\tTEAM_PLAYER\r\n" +
        "\tenemyTeam\tTEAM_ENEMY\r\n" +
        "\trank\t\tcommander\r\n" +
        "\tMB_ATT_FORCEBLOCK\t2\r\n" +
        "}\r\n" +
        "\r\n" +
        "alora_dual\r\n" +
        "{\r\n" +
        "\tplayerModel\talora\r\n" +
        "\tweapon\t\tWP_SABER\r\n" +
        "\thealth\t\t150\r\n" +
        "\tclass\t\tCLASS_ALORA\r\n" +
        "\tplayerTeam\tTEAM_PLAYER\r\n" +
        "\tenemyTeam\tTEAM_ENEMY\r\n" +
        "}\r\n";

    [Fact]
    public void Template_IsBlockEntryWithNpcFields()
    {
        var template = TestApp.Templates().FindForExtension(".npc");

        Assert.NotNull(template);
        Assert.Equal("block", template!.EntryType);
        Assert.True(template.IsBlockEntries);
        Assert.Contains(template.Fields, f => f.Field == "FP_HEAL" && f.Max == 5);
        Assert.Contains(template.Fields, f => f.Field == "FP_FEAR" && f.Games!.SequenceEqual(new[] { "swgl" }));
        Assert.Contains(template.Fields, f => f.Field == "weapon" && f.Repeated);
        Assert.Contains(template.Fields, f => f.Field == "saberStyle" && f.Repeated);
        Assert.Contains(template.Fields, f => f.Field == "MBClass");
        Assert.Contains(template.Fields, f => f.Field == "MBClass" && f.Games!.Contains("mb2"));
        Assert.Null(template.Fields.Single(f => f.Field == "health").Games);
        Assert.DoesNotContain(template.Fields, f => f.Field == "displayName");
        Assert.DoesNotContain(template.Fields, f => f.Field == "saberDamage");
    }

    [Fact]
    public void BuildEntries_ExpandsEachTopLevelBlock()
    {
        string path = WriteNpc("alora.npc", TwoNpc);
        var templates = TestApp.Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entries = profile.BuildEntries(templates).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Equal("alora", entries[0].BlockPath);
        Assert.Equal("alora_dual", entries[1].BlockPath);
        Assert.Equal("alora", entries[0].DisplayName);
        Assert.Equal("alora", entries[0].ResolveBlock()!.Key);
        Assert.Equal("alora_dual", entries[1].ResolveBlock()!.Key);
        Assert.All(entries, e => Assert.Equal(1, e.DuplicateCount));
    }

    [Fact]
    public async Task MainViewModel_ShowsNpcRowsAndGridValuesPerBlock()
    {
        string path = WriteNpc("alora.npc", TwoNpc);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);

        await vm.RebuildRowsAsync();

        Assert.Equal(2, vm.Rows.Count);
        var first = vm.Rows.Single(r => r.DisplayName == "alora");
        var second = vm.Rows.Single(r => r.DisplayName == "alora_dual");
        Assert.Equal("100", first.GridValues["health"]);
        Assert.Equal("150", second.GridValues["health"]);
        Assert.Equal("2", first.GridValues["weapon"]);
        Assert.Equal("1", second.GridValues["weapon"]);
        Assert.Equal("Alora", first.GridValues["class"]);
    }

    [Fact]
    public async Task Form_EditsOnlySelectedBlockAndPreservesOtherBlockBytes()
    {
        string path = WriteNpc("alora.npc", TwoNpc);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "alora_dual"));
        Assert.NotNull(vm.Form);
        Assert.Equal("alora_dual", vm.Form!.BlockPath);

        var health = vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "health");
        Assert.Equal("150", health.Value);
        health.Value = "250";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\thealth\t\t150\r\n", TwoNpc); // original first block untouched in fixture
        Assert.Contains("\thealth\t\t250\r\n", serialized);
        Assert.Contains("\thealth\t\t100\r\n", serialized);
        Assert.StartsWith("// header comment\r\n", serialized);
    }

    [Theory]
    [InlineData(GameKind.JA, "WP_ATST_MAIN", "WP_MIRV", "SP only")]
    [InlineData(GameKind.SWGL, "WP_CLONERIFLE", "WP_CLONE_RIFLE", "SP only")]
    [InlineData(GameKind.MB2, "WP_MIRV", "WP_CLONERIFLE", "MIRV")]
    public async Task Profile_ScopesWeaponsAndPreservesUnknownAuthoredTokens(
        GameKind game, string allowed, string excluded, string label)
    {
        const string source = "test\r\n{\r\n\tweapon wp_saber\r\n\tweapon WP_CUSTOM\r\n\tclass CLASS_CUSTOM\r\n}\r\n";
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "test", Kind = game });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [WriteNpc("test.npc", source)]);
        await vm.RebuildRowsAsync();
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var fields = vm.Form!.Sections.SelectMany(s => s.Fields);
        var attributes = Assert.IsType<FlagsFieldViewModel>(fields.Single(f => f.Key == "attribute"));
        Assert.Equal(game == GameKind.SWGL, attributes.IsVisible);
        if (game == GameKind.SWGL)
        {
            Assert.Contains(attributes.FlagItems, i => i.Value == "ATTR_INQUISITOR");
            var colors = Assert.IsType<EnumFieldViewModel>(fields.Single(f => f.Key == "lightningColor"));
            Assert.Contains(colors.Options, i => i.Value == "white" && i.Label.Contains("SP only"));
        }

        var weapons = Assert.IsType<FlagsFieldViewModel>(fields.Single(f => f.Key == "weapon"));
        Assert.Contains(weapons.FlagItems, f => f.Value == allowed && f.Label.Contains(label));
        Assert.DoesNotContain(weapons.FlagItems, f => f.Value == excluded);
        var templates = TestApp.Templates();
        var doc = FaParser.Parse($"test\n{{\nweapon {allowed}\nweapon {excluded}\n}}\n");
        var issues = FileDiagnosticsService.Scan(doc, templates.FindForExtension(".npc")!, templates.Enums.ForGame(game));
        Assert.Contains(issues, i => i.Message.Contains(excluded));
        Assert.DoesNotContain(issues, i => i.Message.Contains(allowed));
        Assert.Contains(weapons.FlagItems, f => f.Value == "WP_CUSTOM" && f.IsChecked);
        Assert.Equal("CLASS_CUSTOM", Assert.IsType<EnumFieldViewModel>(fields.Single(f => f.Key == "class")).Selected?.Value);
        vm.Form.Commit();
        Assert.Equal(source, profile.Files.Single().Document.Serialize());
        Assert.False(profile.Files.Single().HasPendingEdits);
    }

    [Fact]
    public async Task Form_RepeatedWeaponKeys_CommitAsSeparateLines()
    {
        string path = WriteNpc("alora.npc", TwoNpc);
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "alora"));
        var weapon = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "weapon");
        Assert.Equal("WP_SABER|WP_MELEE", weapon.Value);

        var flags = Assert.IsType<FlagsFieldViewModel>(weapon);
        flags.FlagItems.Single(f => f.Value == "WP_SABER").IsChecked = false;
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        string firstBlock = serialized[..serialized.IndexOf("alora_dual", StringComparison.Ordinal)];
        Assert.DoesNotContain("WP_SABER", firstBlock);
        Assert.Contains("\tweapon\t\tWP_MELEE\r\n", firstBlock);
        // Second block keeps its own weapon line.
        Assert.Contains("alora_dual\r\n{\r\n\tplayerModel\talora\r\n\tweapon\t\tWP_SABER\r\n", serialized);
    }

    [Fact]
    public void Form_RepeatedSaberStyle_AddsAndRemovesLines()
    {
        string path = WriteNpc("alora.npc", TwoNpc);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var templates = TestApp.Templates();
        var template = templates.FindForExtension(".npc")!;

        var form = new EntryFormViewModel(
            file, template, templates.Enums, profile.Assets, () => { }, blockPath: "alora");

        var styles = Assert.IsType<FlagsFieldViewModel>(
            form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "saberStyle"));
        styles.FlagItems.Single(f => f.Value == "3").IsChecked = true;
        form.Commit();

        string serialized = file.Document.Serialize();
        Assert.Contains("\tsaberStyle\t1\r\n\tsaberStyle\t2\r\n\tsaberStyle\t3\r\n", serialized);
    }

    [Fact]
    public void RepeatedKey_IsNotFlaggedAsDuplicateDiagnostic()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForExtension(".npc")!;
        var document = FaParser.Parse(TwoNpc);

        var issues = FileDiagnosticsService.Scan(document, template, templates.Enums);

        Assert.DoesNotContain(issues, i => i.Key == "weapon" && i.FixKind == DiagnosticFixKind.RemoveDuplicateKey);
        Assert.DoesNotContain(issues, i => i.Key == "saberStyle" && i.FixKind == DiagnosticFixKind.RemoveDuplicateKey);
        Assert.DoesNotContain(issues, i => i.Key == "MB_ATT_FORCEBLOCK");
    }
}
