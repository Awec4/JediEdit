using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

// Independent examples and evidence IDs are in docs/mbch-behavior.md.
public sealed class MbchContractTests : TempFolderTests
{
    [Fact]
    public void Loadout_ResolvesEachTokenThroughItsOwnField()
    {
        var enums = TestApp.Enums().ForGame(GameKind.MB2);
        var template = TestApp.Templates().FindForExtension(".mbch")!;
        (string Key, string List, string Token)[] examples =
        [
            ("MBClass", "classes", "MB_CLASS_SOLDIER"),
            ("classflags", "class_flags", "CFL_STATVIEWER"),
            ("weapons", "weapons", "WP_BLASTER"),
            ("forcepowers", "force_powers", "FP_PUSH"),
            ("attributes", "attributes", "MB_ATT_PISTOL"),
            ("holdables", "holdables", "HI_SEEKER"),
            ("powerups", "powerups", "PW_CLOAKED"),
            ("saberstyle", "saber_styles", "SS_FAST")
        ];

        foreach (var (key, list, token) in examples)
        {
            var field = MbchValidator.FindField(template, key);
            Assert.NotNull(field);
            Assert.Equal(list, field.EnumRef);
            Assert.Contains(enums.GetEnum(list)!.Values, v => v.Value == token);
            Assert.Null(MbchValidator.ValidateValue(key, token, field, enums));
        }
    }

    [Theory]
    [InlineData(GameKind.JA, "WP_BLASTER", "FP_PUSH")]
    [InlineData(GameKind.SWGL, "WP_CLONERIFLE", "FP_DESTRUCTION")]
    [InlineData(GameKind.MB2, "WP_MIRV", "FP_SUMMON")]
    public void GameLists_ResolveWeaponAndPowerForEachGame(GameKind game, string weapon, string power)
    {
        var enums = TestApp.Enums().ForGame(game);
        var templates = TestApp.Templates();
        var npc = templates.FindForExtension(".npc")!;
        var saber = templates.FindForExtension(".sab")!;
        var weaponField = MbchValidator.FindField(npc, "weapon")!;
        var powerField = MbchValidator.FindField(saber, "forceRestrict")!;
        Assert.Contains(enums.GetEnum(weaponField.EnumRef)!.Values, v => v.Value == weapon);
        Assert.Contains(enums.GetEnum(powerField.EnumRef)!.Values, v => v.Value == power);
        if (game == GameKind.JA)
        {
            var siegeClass = templates.FindForExtension(".scl")!;
            Assert.Equal("weapons", MbchValidator.FindField(siegeClass, "weapons")?.EnumRef);
            Assert.Equal("force_powers", MbchValidator.FindField(siegeClass, "forcepowers")?.EnumRef);
            Assert.DoesNotContain(enums.GetEnum("weapons")!.Values, v => v.Value == "WP_CLONERIFLE");
            Assert.DoesNotContain(enums.GetEnum("force_powers")!.Values, v => v.Value == "FP_DESTRUCTION");
        }
    }

    [Fact]
    public void ReleaseAttribute_IsAvailableToMb2ClassAuthors()
    {
        var enums = TestApp.Enums().ForGame(GameKind.MB2);
        Assert.Contains(enums.GetEnum("attributes")!.Values, v => v.Value == "MB_ATT_SLAVE");
    }

    [Theory]
    [InlineData("WP_CR1_BLAST", "MB_ATT_CR1_BLAST")]
    [InlineData("WP_ADHESIVE_NADE", "MB_ATT_ADHESIVE_NADE")]
    public void R227Loadout_ResolvesBothEquipmentAndPurchaseToken(string weapon, string attribute)
    {
        var enums = TestApp.Enums().ForGame(GameKind.MB2);
        Assert.Contains(enums.GetEnum("weapons")!.Values, v => v.Value == weapon);
        Assert.Contains(enums.GetEnum("attributes")!.Values, v => v.Value == attribute);
    }

    [Fact]
    public void ClassMetadata_DistinguishesMissingAndEmptyDefaultsAndAllowsOverrides()
    {
        WriteText("classes.json", """
            {"Id":"classes","Values":[
                {"Value":"UNRESEARCHED"},
                {"Value":"EMPTY","DefaultSpecials":[]},
                {"Value":"DIVER","DefaultSpecials":["SWIM"],"DefaultResource":"AIR"}
            ]}
            """);
        WriteText("attributes.json", """
            {"Id":"attributes","Values":[
                {"Value":"FINS","SpecialBinding":{"Specials":["SWIM"]}}
            ]}
            """);
        WriteText("resources.json", """
            {"Id":"resources","Values":[{"Value":"AIR"},{"Value":"FUEL"}]}
            """);
        var enums = new EnumDataService(_dir).ForGame(GameKind.MB2);
        static FaDocument Diver(string kind, string extra = "") =>
            FaParser.Parse($"ClassInfo\n{{\nMBClass {kind}\nattributes FINS,1\n{extra}\n}}");

        var unknown = Diver("UNRESEARCHED");
        Assert.Empty(ClassSpecialBindings.Check(unknown, enums));
        Assert.Null(ResourceRegeneration.Calculate(unknown, enums));
        Assert.False(Assert.Single(ClassSpecialBindings.Check(Diver("EMPTY"), enums)).IsError);
        var equipped = Diver("DIVER");
        Assert.Empty(ClassSpecialBindings.Check(equipped, enums));
        Assert.Equal("AIR", ResourceRegeneration.Calculate(equipped, enums)?.Resource);
        var modified = Diver("DIVER", "special1 FLY\nresource FUEL");
        Assert.False(Assert.Single(ClassSpecialBindings.Check(modified, enums)).IsError);
        Assert.Equal("FUEL", ResourceRegeneration.Calculate(modified, enums)?.Resource);
    }

    [Fact]
    public void LevelEdit_LeavesAnOmittedRankBareAndKeepsUnknownEntries()
    {
        var enums = TestApp.Enums().ForGame(GameKind.MB2);
        var template = TestApp.Templates().FindForExtension(".mbch")!;
        var field = MbchValidator.FindField(template, "attributes")!;
        var editor = new LevelsFieldViewModel(field, "MB_ATT_PISTOL|LOCAL,2|MB_ATT_IMPACT_NADE,1",
            enums, false, () => { });
        editor.Rows.Single(r => r.Token == "MB_ATT_IMPACT_NADE").Level = "2";
        Assert.Equal("MB_ATT_PISTOL|LOCAL,2|MB_ATT_IMPACT_NADE,2", editor.Value);
    }

    [Fact]
    public void ReleaseFields_KeepCompactCostsAndExclusiveGroupsAsWritten()
    {
        const string input = """
            ClassInfo
            {
                name "North"
                isCustomBuild 1
                c_att_3 "MB_ATT_IMPACT_NADE|Arc|-1,6|^2Slow fuse"
                c_att_exclusive "3,5|7,8"
                WP_BLASTERFlags HELD_PULSE
            }
            """;
        var enums = TestApp.Enums().ForGame(GameKind.MB2);
        Assert.Contains(enums.GetEnum("attributes")!.Values, v => v.Value == "MB_ATT_IMPACT_NADE");
        var templates = TestApp.Templates();
        var template = templates.FindForExtension(".mbch")!;
        Assert.Equal("weapon_flags", templates.FindDynamicField(template, "WP_BLASTERFlags")?.EnumRef);
        var profile = TestApp.LoadLoose(WriteText("north.mbch", input));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);
        Assert.Equal("MB_ATT_IMPACT_NADE|Arc|-1,6|^2Slow fuse", form.Field("c_att_3").Value);
        Assert.Equal("3,5|7,8", form.Field("c_att_exclusive").Value);
        form.Commit();
        Assert.Equal(input, file.CurrentText);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public void OverrideEdit_OnlyUpdatesTheSelectedNumberedBlock()
    {
        const string input = """
            ClassInfo
            {
                name "Lantern"
            }
            WeaponInfo0
            {
                WeaponToReplace WP_BLASTER
                WeaponBasedOff WP_MELEE
            }
            WeaponInfo1
            {
                WeaponToReplace WP_SABER
                WeaponBasedOff WP_MELEE
                extraKey "keep this"
            }
            ForceInfo0
            {
                ForceToReplace FP_PUSH
            }
            """;
        var profile = TestApp.LoadLoose(WriteText("lantern.mbch", input));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);
        var blocks = form.BlockLists.SelectMany(list => list.Instances).ToArray();
        var force = blocks.Single(b => b.Title == "ForceInfo0");
        Assert.Contains(force.Fields, f => f.Key.Equals("ForceToReplace", StringComparison.OrdinalIgnoreCase)
            && f.Value == "FP_PUSH");
        var second = blocks.Single(b => b.Title == "WeaponInfo1");
        second.Fields.Single(f => f.Key.Equals("WeaponToReplace", StringComparison.OrdinalIgnoreCase)).Value = "WP_MELEE";
        form.Commit();
        Assert.Equal(input.Replace("WP_SABER", "WP_MELEE"), file.CurrentText);
    }

    [Theory]
    [InlineData(true, "\r\n")]
    [InlineData(false, "\n")]
    public async Task EditingHealth_PreservesLoadoutBytesAndRefreshesGrid(bool utf8Bom, string newline)
    {
        const string source = """
            ClassInfo
            {
                name "Café"
                maxhealth 100
                attributes "mb_att_pistol | MOD_LOCAL,2"
                classflags "cfl_statviewer | CFL_LOCAL"
                forcepowers "fp_push | fp_see,2"
                extension "keep me"
            }
            description "Written by the player"
            """;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding encoding = utf8Bom ? new UTF8Encoding(true) : Encoding.GetEncoding(1252);
        byte[] Bytes(string text) => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
        string input = source.ReplaceLineEndings(newline);
        string path = Path.Combine(_dir, "cafe.mbch");
        File.WriteAllBytes(path, Bytes(input));
        var vm = TestApp.CreateViewModel();
        vm.Open(path);
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        var form = vm.Form!;
        var levels = Assert.IsType<LevelsFieldViewModel>(form.Field("attributes"));
        Assert.Contains(levels.Rows, r => r.Enabled && r.Token == "MOD_LOCAL" && r.Level == "2");
        foreach (var tab in form.AllTabs) form.SelectedTab = tab;
        form.Commit();
        Assert.False(row.Entry.File.HasPendingEdits);
        Assert.Equal(Bytes(input), row.Entry.File.ToBytes());

        form.Field("maxhealth").Value = "127";
        form.Commit();
        string edited = input.Replace("100", "127");
        Assert.Equal(edited, vm.Editor.Text);
        Assert.Equal("127", row.MaxHealth);
        Assert.Equal(Bytes(edited), row.Entry.File.ToBytes());

        string raw = edited.Replace("127", "93");
        vm.ApplyEditorText(raw);
        Assert.Equal("93", vm.Form!.Field("maxhealth").Value);
        Assert.Equal("93", row.MaxHealth);
        vm.Form!.Commit();
        Assert.Equal(Bytes(raw), row.Entry.File.ToBytes());
    }

    [Theory]
    [InlineData(1, 1, 6, 2)]
    [InlineData(2, 2, 11, -3)]
    public void Budget_AccountsForFreeRanksAndConfiguredSlotBoundaries(
        int archetypes, int slots, int cost, int remaining)
    {
        string input = $$"""
            ClassInfo
            {
                isCustomBuild 1
                mbPoints 8
                hasCustomSpec {{archetypes}}
                c_att_skill_0 MB_ATT_PISTOL
                c_att_ranks_0 "-1,0,6"
                c_att_ranks_1 "91"
                c_att_skill_3 MB_ATT_IMPACT_NADE
                c_att_ranks_3 "2,invalid,3"
                c_att_skill_4 MB_ATT_SLAVE
                c_att_ranks_4 "70"
            }
            """;
        var profile = new PowerProfile { SlotsPerArchetype = 2, MaxArchetypes = 2 };
        var document = FaParser.Parse(input);
        var result = PowerEstimate.ComputeBudget(document, profile);
        Assert.True(result.IsCustomBuild);
        Assert.Equal(8, result.PointsTotal);
        Assert.Equal(slots, result.SlotsUsed);
        Assert.Equal(cost, result.PointsSpent);
        Assert.Equal(remaining, result.PointsRemaining);
        Assert.Equal(input, document.Serialize());
    }

    [Fact]
    public void Heuristic_UsesConfiguredRankAndCapWithoutChangingBudget()
    {
        var document = FaParser.Parse("ClassInfo\n{\nattributes FINS|SONAR,4\nmbPoints 11\n}");
        var profile = new PowerProfile();
        foreach (var component in profile.Components.Values) component.Weight = 0;
        var attributes = profile.Components["attributes"];
        attributes.Weight = 3;
        attributes.DefaultLevel = 2;
        attributes.Cap = 3;
        Assert.Equal(15, PowerEstimate.ComputeHeuristicScore(document, profile));
        Assert.Equal(11, PowerEstimate.ComputeBudget(document, profile).PointsRemaining);
    }

    [Fact]
    public void EmptyDescription_DoesNotInventLoreOrModifyTheDocument()
    {
        const string input = "ClassInfo\n{\nname \"Drift\"\n}\ndescription \"\"\n";
        var document = FaParser.Parse(input);
        string summary = DescriptionGenerator.Generate(document, TestApp.Enums().ForGame(GameKind.MB2));
        Assert.Contains("Drift", summary);
        Assert.Empty(DescriptionGenerator.ExtractExistingLore(summary, "Drift"));
        Assert.Equal(input, document.Serialize());
    }

    [Fact]
    public void ExplicitGeneration_PreservesMarkedLoreOnceAcrossRepeatedEdits()
    {
        const string input = """
            ClassInfo
            {
                name "Reef"
                weapons "WP_BLASTER|WP_LOCAL"
            }
            description "Details:
            ^3Wait for dusk.
            Follow the tide."
            """;
        var profile = TestApp.LoadLoose(WriteText("reef.mbch", input));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);
        form.Commit();
        Assert.Equal(input, file.CurrentText);
        form.RegenerateDescription();
        string first = file.CurrentText;
        Assert.NotEqual(input, first);
        Assert.Contains("^3Wait for dusk.\nFollow the tide.", first.ReplaceLineEndings("\n"));
        Assert.Equal(first.IndexOf("Follow the tide.", StringComparison.Ordinal),
            first.LastIndexOf("Follow the tide.", StringComparison.Ordinal));
        form.RegenerateDescription();
        Assert.Equal(first, file.CurrentText);
    }
}
