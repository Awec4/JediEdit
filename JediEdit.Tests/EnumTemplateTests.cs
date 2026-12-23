using JediEdit.Services;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public class EnumTemplateTests
{
    [Theory]
    [InlineData("attributes")]
    [InlineData("class_flags")]
    [InlineData("classes")]
    [InlineData("force_powers")]
    [InlineData("holdables")]
    [InlineData("powerups")]
    [InlineData("saber_styles")]
    [InlineData("weapons")]
    public void Mb2Enums_LoadWithValues(string id)
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
        Assert.NotEmpty(enums.ForGame(GameKind.MB2).GetEnum(id)!.Values);
    }

    [Fact]
    public void EnumFiles_ContainExpectedTokens()
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));

        Assert.NotNull(enums.GetEnum("weapons")!.Values.FirstOrDefault(v => v.Value == "WP_BLASTER"));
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
        Assert.Equal(3, ugl.MaxRank);

        var heal = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_FP_HEAL");
        Assert.Equal("Force Heal", heal.Label);
        Assert.Equal(3, heal.Levels!.Count);

        var soldier = enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_SOLDIER");
        Assert.Contains("Soldier", soldier.Description);
        Assert.Equal("Imperial Medic", enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_IMPMEDIC").Label);
    }

    [Fact]
    public void GameLists_ResolveIndependentlyAndKeepModeHints()
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
        var ja = enums.ForGame(GameKind.JA);
        var mb = enums.ForGame(GameKind.MB2);
        var swgl = enums.ForGame(GameKind.SWGL);
        Assert.DoesNotContain(ja.GetEnum("weapons")!.Values, v => v.Value is "WP_CLONERIFLE" or "WP_MIRV");
        Assert.Contains(ja.GetEnum("weapons")!.Values, v => v.Value == "WP_BRYAR_OLD" && v.Mode == "mp");
        Assert.Contains(swgl.GetEnum("weapons")!.Values, v => v.Value == "WP_CLONERANDOM" && v.Mode == "sp");
        Assert.DoesNotContain(mb.GetEnum("weapons")!.Values, v => v.Value is "WP_NUM_WEAPONS" or "WP_ATST_MAIN");
        Assert.Contains(mb.GetEnum("weapons")!.Values, v => v.Value == "WP_FA3_FLECHETTE");
        Assert.Contains(mb.GetEnum("attributes")!.Values, v => v.Value == "MB_ATT_TEMP_PSHIELD");
        Assert.Contains(mb.GetEnum("classes")!.Values, v => v.Value == "MB_CLASS_OPERATIVE" && v.Description == "Operative class.");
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
}
