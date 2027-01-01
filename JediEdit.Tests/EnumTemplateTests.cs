using JediEdit.Services;
using JediEdit.Models.Game;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public class EnumTemplateTests
{
    [Fact]
    public void LevelHelpUsesAnEmDash()
    {
        var value = new EnumValue("skill", "Skill", Levels: [new(1, null, "Effect", null)]);
        Assert.Equal("Level 1 \u2014 Effect", Assert.Single(value.HelpLines()));
    }

    [Fact]
    public void AttributeDocumentation_DistinguishesRankedConditionalAndUnverifiedEffects()
    {
        var enums = TestApp.Enums()
            .ForGame(GameKind.MB2);
        var attributes = enums.GetEnum("attributes")!.Values.ToDictionary(v => v.Value);
        Assert.Equal(305, attributes.Count);
        Assert.DoesNotContain(attributes.Values, v => v.Label == v.Value && string.IsNullOrWhiteSpace(v.Description));
        Assert.Contains("rankArmourRegenCap", attributes["MB_ATT_ARMOUR_REGEN_CAP"].Levels![1].Effect);
        Assert.Contains("immediately", attributes["MB_ATT_REMOTE_DETONATE"].Levels![2].Effect);
        Assert.Contains("saber1", attributes["MB_ATT_SABER"].Description);
        Assert.Contains("disabled", attributes["MB_ATT_QUICKDRAW"].Description);
        Assert.Contains("No gameplay effect was verified", attributes["MB_ATT_DROP_HEALTH"].Description);
        Assert.Null(attributes["MB_ATT_DROP_HEALTH"].Levels);
        Assert.Null(attributes["MB_ATT_CLOAK"].MaxRank);

        var field = new FieldTemplate { Field = "attributes", Type = "enumLevels", EnumRef = "attributes" };
        var editor = new LevelsFieldViewModel(field, "mb_att_cloak,2 | custom", enums, false, () => { });
        Assert.Contains("MB_ATT_CLOAK", editor.Rows[0].HelpText);
        Assert.Contains("Running is allowed", editor.Rows[0].HelpText);
        Assert.Equal("custom", editor.Rows[1].HelpText);
        Assert.Contains("Level 4", editor.Rows.Single(r => r.Token == "MB_ATT_FP_STASIS").HelpText);
        Assert.False(editor.IsDirty);
    }

    [Theory]
    [InlineData("attributes")]
    [InlineData("class_flags")]
    [InlineData("classes")]
    [InlineData("force_powers")]
    [InlineData("holdables")]
    [InlineData("powerups")]
    [InlineData("resources")]
    [InlineData("saber_styles")]
    [InlineData("saber_style_perks")]
    [InlineData("weapon_flags")]
    [InlineData("weapons")]
    public void Mb2Enums_LoadWithValues(string id)
    {
        var enums = TestApp.Enums();
        Assert.NotEmpty(enums.ForGame(GameKind.MB2).GetEnum(id)!.Values);
    }

    [Fact]
    public void EnumFiles_ContainExpectedTokens()
    {
        var enums = TestApp.Enums();

        Assert.NotNull(enums.GetEnum("weapons")!.Values.FirstOrDefault(v => v.Value == "WP_BLASTER"));
        Assert.All(["WP_CR1_BLAST", "WP_ADHESIVE_NADE"], w =>
        {
            Assert.Contains(enums.ForGame(GameKind.MB2).GetEnum("weapons")!.Values, v => v.Value == w);
            Assert.DoesNotContain(enums.ForGame(GameKind.JA).GetEnum("weapons")!.Values, v => v.Value == w);
            Assert.Contains(enums.GetEnum("attributes")!.Values,
                v => v.Value == w.Replace("WP_", "MB_ATT_") && !v.IsIncomplete);
        });
        Assert.NotNull(enums.GetEnum("attributes")!.Values.FirstOrDefault(v => v.Value == "MB_ATT_PISTOL"));
        Assert.NotNull(enums.GetEnum("classes")!.Values.FirstOrDefault(v => v.Value == "MB_CLASS_JEDI"));
        Assert.NotNull(enums.GetEnum("class_flags")!.Values.FirstOrDefault(v => v.Value == "CFL_NOPICKUPS"));
        Assert.DoesNotContain(enums.GetEnum("force_powers")!.Values, v => v.Value == "FP_ALL");
        Assert.NotNull(enums.GetEnum("saber_styles")!.Values.FirstOrDefault(v => v.Value == "SS_MEDIUM"));

        var pistol = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_PISTOL");
        Assert.Equal("Pistol", pistol.Label);
        Assert.NotNull(pistol.Levels);
        Assert.Equal(3, pistol.Levels!.Count);

        var ugl = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_UGL");
        Assert.Null(ugl.MaxRank);

        var heal = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_FP_HEAL");
        Assert.Equal("Force Heal", heal.Label);
        Assert.Equal(3, heal.Levels!.Count);

        var soldier = enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_SOLDIER");
        Assert.Equal("Soldier", soldier.Label);
        Assert.False(string.IsNullOrWhiteSpace(soldier.Description));
        Assert.Equal("Imperial Medic", enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_IMPMEDIC").Label);
    }

    [Fact]
    public void ForcePowers_AreDescribedForEachGame()
    {
        var enums = TestApp.Enums();
        Dictionary<string, EnumValue> Powers(GameKind game) =>
            enums.ForGame(game).GetEnum("force_powers")!.Values.ToDictionary(v => v.Value);

        var (ja, swgl, mb) = (Powers(GameKind.JA), Powers(GameKind.SWGL), Powers(GameKind.MB2));
        Assert.All([.. ja.Values, .. swgl.Values, .. mb.Values],
            v => Assert.False(string.IsNullOrWhiteSpace(v.Description), v.Value));
        // The same power works differently in each game.
        Assert.Equal(3, new[] { ja, swgl, mb }.Select(p => p["FP_HEAL"].Levels![0].Effect).Distinct().Count());
        Assert.Equal(ja["FP_TEAM_HEAL"].Description, swgl["FP_TEAM_HEAL"].Description);

        // MB2 reuses the attribute text. Force power levels stop at 3, while the attribute has a fourth rank.
        var attributes = enums.GetEnum("attributes")!.Values.ToDictionary(v => v.Value);
        Assert.Equal(attributes["MB_ATT_FP_GRIP"].Description, mb["FP_GRIP"].Description);
        Assert.Equal(attributes["MB_ATT_FP_GRIP"].Levels, mb["FP_GRIP"].Levels);
        Assert.Equal("Grip", mb["FP_GRIP"].Label);
        Assert.Equal(4, attributes["MB_ATT_FP_STASIS"].Levels!.Count);
        Assert.Equal(3, mb["FP_STASIS"].Levels!.Count);
        Assert.Equal(["FP_BATTLEMED", "FP_PROJECTION"], mb.Values.Where(v => v.IsIncomplete).Select(v => v.Value));
        // Level 0 is a valid choice with its own effect.
        Assert.Equal([0, 1, 2, 3], mb["FP_SABER_DEFENSE"].Levels!.Select(l => l.Level));
    }

    [Fact]
    public void GameLists_ResolveIndependentlyAndKeepModeHints()
    {
        var enums = TestApp.Enums();
        var ja = enums.ForGame(GameKind.JA);
        var mb = enums.ForGame(GameKind.MB2);
        var swgl = enums.ForGame(GameKind.SWGL);
        Assert.DoesNotContain(ja.GetEnum("weapons")!.Values, v => v.Value is "WP_CLONERIFLE" or "WP_MIRV");
        Assert.Contains(ja.GetEnum("weapons")!.Values, v => v.Value == "WP_BRYAR_OLD" && v.Mode == "mp");
        Assert.Contains(swgl.GetEnum("weapons")!.Values, v => v.Value == "WP_CLONERANDOM" && v.Mode == "sp");
        Assert.DoesNotContain(mb.GetEnum("weapons")!.Values, v => v.Value is "WP_NUM_WEAPONS" or "WP_ATST_MAIN");
        Assert.Contains(mb.GetEnum("weapons")!.Values, v => v.Value == "WP_FA3_FLECHETTE");
        Assert.Contains(mb.GetEnum("attributes")!.Values, v => v.Value == "MB_ATT_TEMP_PSHIELD");
        Assert.Contains(mb.GetEnum("classes")!.Values, v => v.Value == "MB_CLASS_OPERATIVE" && v.Label == "Operative");
        Assert.Contains(mb.GetEnum("force_powers")!.Values, v => v.Value == "FP_SUMMON");
        Assert.Contains(mb.GetEnum("npc_classes")!.Values, v => v.Value == "CLASS_ADEPT");
        Assert.Contains(mb.GetEnum("npc_classes")!.Values, v => v.Value == "CLASS_ALORA" && v.Mode == null);
        Assert.Contains(mb.GetEnum("npc_teams")!.Values, v => v.Value == "TEAM_PLAYER");
        Assert.DoesNotContain(mb.GetEnum("npc_teams")!.Values, v => v.Value is "player" or "NPCTEAM_PLAYER");
        Assert.Contains(ja.GetEnum("npc_teams")!.Values, v => v.Value == "player" && v.Mode == "sp");
        Assert.Contains(swgl.GetEnum("force_powers")!.Values, v => v.Value == "FP_FEAR" && v.Mode == "sp");
        Assert.DoesNotContain(ja.GetEnum("force_powers")!.Values, v => v.Value is "FP_FEAR" or "FP_ALL");
        Assert.DoesNotContain(ja.GetEnum("veh_types")!.Values, v => v.Value == "VH_DEKA");
        Assert.Contains(swgl.GetEnum("sab_saber_types")!.Values, v => v.Value == "SABER_INQUISITOR");
        Assert.Equal(["SABER_SINGLE", "SABER_STAFF"], mb.GetEnum("sab_saber_types")!.Values.Select(v => v.Value));
        Assert.Contains(ja.GetEnum("npc_saber_styles")!.Values, v => v.Value == "4" && v.Label == "Desann Style");
    }

    [Fact]
    public void Mb2Lists_FollowTheGameNameTables()
    {
        var enums = TestApp.Enums();
        var mb = enums.ForGame(GameKind.MB2);
        Dictionary<string, EnumValue> Values(string id) => mb.GetEnum(id)!.Values.ToDictionary(v => v.Value);

        Assert.Equal(Values("attributes")["MB_ATT_FP_DARKRAGE"].Description, Values("force_powers")["FP_DARKRAGE"].Description);
        Assert.False(Values("attributes")["MB_ATT_FP_DARKRAGE"].IsIncomplete);
        Assert.Contains("MB_RES_STABILITY", Values("resources")["RESOURCE_STABILITY"].Regeneration!.RankAttributes!);
        Assert.True(Values("attributes").ContainsKey("MB_RES_STABILITY"));

        // Two names share one weapon id.
        Assert.True(Values("weapons").ContainsKey("WP_BRYAR_PISTOL"));
        Assert.Contains("WP_BRYAR_PISTOL", Values("weapons")["WP_BLASTER_PISTOL"].Description);

        // These names stay selectable as incomplete because existing files can contain them.
        Assert.Equal(["MB_CLASS_IMPMEDIC", "MB_CLASS_REBMEDIC"],
            Values("classes").Values.Where(v => v.IsIncomplete).Select(v => v.Value));
        Assert.True(Values("holdables")["HI_YSALIMIRI"].IsIncomplete);
    }

    [Fact]
    public void ItemLists_OnlyShowNamesTheGameParses()
    {
        var enums = TestApp.Enums();
        HashSet<string> Tokens(GameKind game, string id) =>
            enums.ForGame(game).GetEnum(id)!.Values.Select(v => v.Value).ToHashSet();

        Assert.All(new[] { "HI_HEALTHDISP", "HI_AMMODISP" }, token =>
        {
            Assert.Contains(token, Tokens(GameKind.JA, "holdables"));
            Assert.DoesNotContain(token, Tokens(GameKind.MB2, "holdables"));
        });
        Assert.Contains("HI_STIMPACK", Tokens(GameKind.MB2, "holdables"));
        Assert.DoesNotContain("HI_STIMPACK", Tokens(GameKind.JA, "holdables"));
        Assert.Contains("PW_PSHIELD", Tokens(GameKind.MB2, "powerups"));
        Assert.DoesNotContain("PW_PSHIELD", Tokens(GameKind.JA, "powerups"));
    }

    [Fact]
    public void AttributeRankLimits_AreOnlySetWhereTheGameHasOne()
    {
        var limits = TestApp.Enums().ForGame(GameKind.MB2).GetEnum("attributes")!.Values
            .Where(v => v.MaxRank != null).ToDictionary(v => v.Value, v => v.MaxRank);
        Assert.Equal(9, limits.Count);
        Assert.Equal(5, limits["MB_ATT_FLECHETTE_ALT_NUM"]);
        Assert.Equal(5, limits["MB_ATT_MGL_BURST"]);
        Assert.Equal(21, limits["MB_ATT_UGL_BURST"]);
        // Every UGL rank adds a frag grenade in Open mode.
        Assert.DoesNotContain("MB_ATT_UGL", limits.Keys);
    }

    [Fact]
    public void ClassDefaults_MatchTheGameClassData()
    {
        var classes = TestApp.Enums().ForGame(GameKind.MB2).GetEnum("classes")!.Values.ToDictionary(v => v.Value);
        Assert.Equal(["EAS_HI_DODGE", "EAS_HI_DASH"], classes["MB_CLASS_COMMANDER"].DefaultSpecials!);
        Assert.Equal(["EAS_HI_DODGE", "EAS_HI_STIMPACK"], classes["MB_CLASS_ELITETROOPER"].DefaultSpecials!);
        Assert.Equal(["EAS_HI_OVERCLOCK"], classes["MB_CLASS_SHOCKTROOPER"].DefaultSpecials!);
        Assert.Equal(["EAS_HI_TEMP_PSHIELD", "EAS_HI_TEMP_CLOAK"], classes["MB_CLASS_OPERATIVE"].DefaultSpecials!);
        Assert.Equal(["EAS_NONE", "EAS_HI_KICK", "EAS_HI_KICK"], classes["MB_CLASS_BOUNTY_HUNTER"].DefaultSpecials!);
        Assert.Equal(["EAS_HI_POISON", "EAS_HI_TRACKER"], classes["MB_CLASS_BOUNTY_HUNTER"].DefaultMeleeSpecials!);
        Assert.Empty(classes["MB_CLASS_WOOKIE"].DefaultSpecials!);
        Assert.Equal(["EAS_HI_FURY", "EAS_HI_BARGE"], classes["MB_CLASS_WOOKIE"].DefaultMeleeSpecials!);
        Assert.Equal(["MB_CLASS_ARCTROOPER", "MB_CLASS_BOUNTY_HUNTER", "MB_CLASS_JEDI", "MB_CLASS_SITH", "MB_CLASS_WOOKIE"],
            classes.Values.Where(c => c.DefaultMeleeSpecials != null).Select(c => c.Value).Order());
        Assert.Equal("RESOURCE_NONE", classes["MB_CLASS_SHOCKTROOPER"].DefaultResource);
        Assert.Equal("RESOURCE_NONE", classes["MB_CLASS_OPERATIVE"].DefaultResource);
    }
}
