using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M11: user-editable power heuristic. The default profile reproduces the
/// pre-M11 hard-coded formula exactly (golden replica below); a custom profile
/// changes the score; corrupt settings/profiles fall back to defaults; the
/// settings-dialog editor keeps the last good value on invalid input; the grid
/// Power column recomputes when the profile changes.
/// </summary>
public class PowerProfileTests : IDisposable
{
    private readonly string _dir;

    public PowerProfileTests()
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

    private string WriteFile(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private static string Wrap(string fields) => "ClassInfo\r\n{\r\n" + fields + "}\r\n";

    // ---- Pre-M11 reference: the formula as hard-coded before M11 --------------

    private static IEnumerable<FaToken> ChildTokens(FaDocument document)
    {
        var classInfo = document.FindBlock("ClassInfo");
        return classInfo?.Children ?? [];
    }

    private static string GetValue(FaDocument document, string key) =>
        document.Tokens
            .Concat(ChildTokens(document))
            .OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?.Value ?? string.Empty;

    private static int GetInt(FaDocument document, string key) =>
        int.TryParse(GetValue(document, key).Trim(), out int value) ? value : 0;

    private static float GetFloat(FaDocument document, string key) =>
        float.TryParse(GetValue(document, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
            ? value
            : 1f;

    private static int CountTokens(string pipeSeparated) => SplitPipe(pipeSeparated).Count();

    private static IEnumerable<string> SplitPipe(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t.Length > 0 && t != "0" && !t.Equals("WP_NONE", StringComparison.OrdinalIgnoreCase));

    private static int ParseLevel(string token, int defaultValue)
    {
        int comma = token.IndexOf(',');
        if (comma < 0)
        {
            return defaultValue;
        }

        return int.TryParse(token[(comma + 1)..].Trim(), out int level) && level > 0 ? level : defaultValue;
    }

    private static int LegacyHeuristicScore(FaDocument document)
    {
        double score = 0;

        score += Math.Min(GetInt(document, "maxhealth"), 500) * 0.10;
        score += Math.Min(GetInt(document, "maxarmor"), 400) * 0.08;
        score += Math.Min(GetInt(document, "forcepool"), 300) * 0.20;
        score += Math.Min(GetFloat(document, "forceregen"), 10) * 10;

        score += CountTokens(GetValue(document, "weapons")) * 12;
        score += CountTokens(GetValue(document, "holdables")) * 6;
        score += CountTokens(GetValue(document, "powerups")) * 4;

        foreach (string token in SplitPipe(GetValue(document, "forcepowers")))
        {
            int level = ParseLevel(token, defaultValue: 3);
            score += level * 14;
        }

        foreach (string token in SplitPipe(GetValue(document, "attributes")))
        {
            int level = ParseLevel(token, defaultValue: 1);
            score += level * 8;
        }

        string classFlags = GetValue(document, "classflags");
        score += CountTokens(classFlags) * 5;

        score += (GetFloat(document, "APmultiplier") - 1.0) * 30;
        score += (GetFloat(document, "BPmultiplier") - 1.0) * 25;

        return (int)Math.Round(score);
    }

    public static IEnumerable<object[]> ScoreBodies() => new[]
    {
        "maxhealth 500\r\nmaxarmor 400\r\nforcepool 300\r\nforceregen 10\r\n" +
        "weapons WP_SABER|WP_BLASTER\r\nholdables HI_JETPACK\r\npowerups PW_A|PW_B|PW_C\r\n" +
        "forcepowers FP_PUSH,3|FP_PULL\r\nattributes MB_ATT_PISTOL,2|MB_ATT_BLASTER\r\n" +
        "classflags CF_A|CF_B|CF_C\r\nAPmultiplier 1.5\r\nBPmultiplier 0.8",
        "maxhealth 115",
        "maxhealth 145",
        "forceregen 3.3",
        "forceregen 7.5\r\nAPmultiplier 0.8\r\nBPmultiplier 2.25",
        "weapons WP_NONE|0|WP_SABER\r\nforcepowers FP_X,abc|FP_Y,0|FP_Z,-2",
        "maxhealth 99999\r\nmaxarmor 99999\r\nforcepool 99999\r\nforceregen 999",
        "maxhealth abc\r\nforceregen xyz",
        "forcepowers FP_A,1|FP_B,2|FP_C,3|FP_D\r\nattributes MB_ATT_A,1|MB_ATT_B",
        ""
    }.Select(body => new object[] { body });

    [Theory]
    [MemberData(nameof(ScoreBodies))]
    public void Defaults_ReproducePreM11Scores(string body)
    {
        var document = FaParser.Parse(Wrap(body));

        Assert.Equal(LegacyHeuristicScore(document), PowerEstimate.ComputeHeuristicScore(document));
        Assert.Equal(
            PowerEstimate.ComputeHeuristicScore(document),
            PowerEstimate.ComputeHeuristicScore(document, new PowerProfile()));
        Assert.Equal(
            PowerEstimate.ComputeHeuristicScore(document),
            PowerEstimate.ComputeHeuristicScore(document, PowerProfile.CreateDefault()));
    }

    [Fact]
    public void Defaults_GoldenScores()
    {
        var document = FaParser.Parse(Wrap(
            "maxhealth 500\r\nmaxarmor 400\r\nforcepool 300\r\nforceregen 10\r\n" +
            "weapons WP_SABER|WP_BLASTER\r\nholdables HI_JETPACK\r\npowerups PW_A|PW_B|PW_C\r\n" +
            "forcepowers FP_PUSH,3|FP_PULL\r\nattributes MB_ATT_PISTOL,2|MB_ATT_BLASTER\r\n" +
            "classflags CF_A|CF_B|CF_C\r\nAPmultiplier 1.5\r\nBPmultiplier 0.8\r\n"));

        // 50 + 32 + 60 + 100 + 24 + 6 + 12 + 84 + 24 + 15 + 15 - 5 = 417
        // (missing forceregen would contribute 10, but this doc has 10 → 100).
        Assert.Equal(417, PowerEstimate.ComputeHeuristicScore(document));

        // Banker's rounding is preserved (with the +10 forceregen fallback):
        // 115*0.10 + 10 = 21.5 → 22, 145*0.10 + 10 = 24.5 → 24.
        Assert.Equal(22, PowerEstimate.ComputeHeuristicScore(FaParser.Parse(Wrap("maxhealth 115\r\n"))));
        Assert.Equal(24, PowerEstimate.ComputeHeuristicScore(FaParser.Parse(Wrap("maxhealth 145\r\n"))));

        // Missing forceregen parses as 1.0 → 1 * 10; everything else is 0.
        Assert.Equal(10, PowerEstimate.ComputeHeuristicScore(FaParser.Parse(Wrap(string.Empty))));
    }

    [Fact]
    public void CustomProfile_ChangesScore()
    {
        var document = FaParser.Parse(Wrap("maxhealth 500\r\nweapons WP_SABER|WP_BLASTER\r\n"));
        int baseline = PowerEstimate.ComputeHeuristicScore(document);
        Assert.Equal(84, baseline); // 500*0.10 + 2*12 + 10 (forceregen fallback) = 84

        var zeroWeapons = new PowerProfile();
        zeroWeapons.Components["weapons"].Weight = 0;
        Assert.Equal(60, PowerEstimate.ComputeHeuristicScore(document, zeroWeapons));

        var heavyHealth = new PowerProfile();
        heavyHealth.Components["maxhealth"].Weight = 1;
        Assert.Equal(534, PowerEstimate.ComputeHeuristicScore(document, heavyHealth));
    }

    [Fact]
    public void CustomProfile_CapLimitsRawValue()
    {
        var document = FaParser.Parse(Wrap("maxhealth 500\r\n"));

        var capped = new PowerProfile();
        capped.Components["maxhealth"].Cap = 100;
        Assert.Equal(20, PowerEstimate.ComputeHeuristicScore(document, capped)); // 100*0.10 + 10

        var uncapped = new PowerProfile();
        uncapped.Components["maxhealth"].Cap = null;
        Assert.Equal(60, PowerEstimate.ComputeHeuristicScore(document, uncapped)); // 500*0.10 + 10
    }

    [Fact]
    public void CustomProfile_DefaultLevelUsedForBareTokens()
    {
        var document = FaParser.Parse(Wrap("forcepowers FP_PUSH|FP_PULL,2\r\n"));
        Assert.Equal(80, PowerEstimate.ComputeHeuristicScore(document)); // (3 + 2) * 14 + 10

        var lowDefault = new PowerProfile();
        lowDefault.Components["forcepowers"].DefaultLevel = 1;
        Assert.Equal(52, PowerEstimate.ComputeHeuristicScore(document, lowDefault)); // (1 + 2) * 14 + 10
    }

    [Fact]
    public void Budget_UsesProfileSlotsAndArchetypes()
    {
        const string doc =
            "ClassInfo\r\n{\r\n" +
            "\tisCustomBuild\t\t1\r\n" +
            "\tmbPoints\t\t\t20\r\n" +
            "\thasCustomSpec\t\t2\r\n" +
            "\tc_att_skill_5\t\tMB_ATT_PISTOL\r\n" +
            "\tc_att_ranks_5\t\t0,4,10\r\n" +
            "\tc_att_skill_15\t\tMB_ATT_FUEL\r\n" +
            "\tc_att_ranks_15\t\t5\r\n" +
            "}\r\n";

        // Defaults: 2 archetypes × 15 slots = 30 → both slots count (14 + 5).
        var defaultBudget = PowerEstimate.ComputeBudget(FaParser.Parse(doc));
        Assert.Equal(2, defaultBudget.SlotsUsed);
        Assert.Equal(19, defaultBudget.PointsSpent);

        // MaxArchetypes 2 keeps hasCustomSpec 2; SlotsPerArchetype 7 shrinks the
        // grid to 2 × 7 = 14 slots, so slot 15 falls outside it.
        var narrow = new PowerProfile { SlotsPerArchetype = 7, MaxArchetypes = 2 };
        var narrowBudget = PowerEstimate.ComputeBudget(FaParser.Parse(doc), narrow);
        Assert.Equal(1, narrowBudget.SlotsUsed);
        Assert.Equal(14, narrowBudget.PointsSpent);

        // MaxArchetypes 1 clamps hasCustomSpec 2 → one archetype of 15 slots.
        var single = new PowerProfile { MaxArchetypes = 1 };
        var singleBudget = PowerEstimate.ComputeBudget(FaParser.Parse(doc), single);
        Assert.Equal(1, singleBudget.SlotsUsed);
        Assert.Equal(14, singleBudget.PointsSpent);
    }

    // ---- Corrupt profiles fall back to defaults -------------------------------

    [Fact]
    public void CorruptProfile_FallsBackToDefaults()
    {
        var document = FaParser.Parse(Wrap("maxhealth 500\r\nmaxarmor 400\r\n"));
        int expected = PowerEstimate.ComputeHeuristicScore(document);

        // Unparsable settings text → default AppSettings → default profile.
        var fromCorruptFile = SettingsStore.LoadFromText("{ not json !!!");
        Assert.Equal(expected, PowerEstimate.ComputeHeuristicScore(document, fromCorruptFile.Power));

        // A stored profile with junk values computes with catalog defaults per
        // component; components missing from the dictionary use defaults too.
        var corrupt = SettingsStore.LoadFromText(
            "{\"Power\":{\"Components\":{\"maxhealth\":{\"Weight\":-3,\"Cap\":400},\"weapons\":{\"Weight\":99}}}}");
        Assert.Equal(expected, PowerEstimate.ComputeHeuristicScore(document, corrupt.Power));

        // Non-numeric weight text makes the whole settings file corrupt → defaults.
        var hardCorrupt = SettingsStore.LoadFromText(
            "{\"Power\":{\"Components\":{\"maxhealth\":{\"Weight\":\"oops\"}}}}");
        Assert.Equal("dark", hardCorrupt.Theme);
        Assert.Equal(expected, PowerEstimate.ComputeHeuristicScore(document, hardCorrupt.Power));

        // Normalize repairs the profile: every catalog id present, junk reset,
        // valid values kept, slot bounds clamped.
        corrupt.Power.Normalize();
        Assert.Equal(expected, PowerEstimate.ComputeHeuristicScore(document, corrupt.Power));
        foreach (var definition in PowerComponentCatalog.Definitions)
        {
            Assert.True(corrupt.Power.Components.ContainsKey(definition.Id), $"missing {definition.Id}");
        }

        Assert.Equal(PowerComponentCatalog.Definitions[0].Weight, corrupt.Power.Components["maxhealth"].Weight);
        Assert.Equal(PowerComponentCatalog.Definitions[0].Cap, corrupt.Power.Components["maxhealth"].Cap);
        Assert.Equal(99, corrupt.Power.Components["weapons"].Weight); // valid value kept

        var clamped = SettingsStore.LoadFromText("{\"Power\":{\"SlotsPerArchetype\":0,\"MaxArchetypes\":-2}}");
        clamped.Power.Normalize();
        Assert.Equal(PowerProfile.DefaultSlotsPerArchetype, clamped.Power.SlotsPerArchetype);
        Assert.Equal(PowerProfile.DefaultMaxArchetypes, clamped.Power.MaxArchetypes);
    }

    [Fact]
    public void SettingsStore_RoundTripsPowerProfile()
    {
        var settings = new AppSettings();
        settings.Power.Components["maxhealth"].Weight = 0.5;
        settings.Power.Components["maxhealth"].Cap = 200;
        settings.Power.Components["forcepowers"].DefaultLevel = 2;
        settings.Power.SlotsPerArchetype = 12;

        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        var loaded = SettingsStore.LoadFromText(json);

        Assert.Equal(0.5, loaded.Power.Components["maxhealth"].Weight);
        Assert.Equal(200, loaded.Power.Components["maxhealth"].Cap);
        Assert.Equal(2, loaded.Power.Components["forcepowers"].DefaultLevel);
        Assert.Equal(12, loaded.Power.SlotsPerArchetype);

        // Untouched components keep their catalog defaults.
        Assert.Equal(0.08, loaded.Power.Components["maxarmor"].Weight, 12);
        Assert.Equal(400, loaded.Power.Components["maxarmor"].Cap);
    }

    // ---- Settings-dialog power editor -----------------------------------------

    [Fact]
    public void PowerEditor_InvalidInput_KeepsLastGoodValue()
    {
        var vm = new PowerSettingsViewModel(new PowerProfile(), null);
        var row = vm.Components.Single(r => r.Id == "maxhealth");

        row.Weight = "abc";
        Assert.Equal("0.1", row.Weight);
        row.Weight = "-2";
        Assert.Equal("0.1", row.Weight);
        row.Weight = "0.3";
        Assert.Equal(0.3, vm.BuildProfile().Components["maxhealth"].Weight);

        row.Cap = "abc";
        Assert.Equal("500", row.Cap);
        row.Cap = "";
        Assert.Null(vm.BuildProfile().Components["maxhealth"].Cap);
        row.Cap = "200";
        Assert.Equal(200, vm.BuildProfile().Components["maxhealth"].Cap);

        var forceRow = vm.Components.Single(r => r.Id == "forcepowers");
        forceRow.DefaultLevel = "abc";
        Assert.Equal("3", forceRow.DefaultLevel);
        forceRow.DefaultLevel = "1";
        Assert.Equal(1, vm.BuildProfile().Components["forcepowers"].DefaultLevel);
    }

    [Fact]
    public void PowerEditor_PreviewTracksEditsAndReset()
    {
        var document = FaParser.Parse(Wrap("maxhealth 500\r\n"));
        var vm = new PowerSettingsViewModel(new PowerProfile(), document);
        Assert.Equal("score 60", vm.Preview); // 500*0.10 + 10 (forceregen fallback)

        vm.Components.Single(r => r.Id == "maxhealth").Weight = "1";
        Assert.Equal("score 510", vm.Preview);

        vm.ResetToDefaults();
        Assert.Equal("score 60", vm.Preview);
        Assert.Equal(PowerComponentCatalog.Definitions[0].Weight, vm.BuildProfile().Components["maxhealth"].Weight);
    }

    [Fact]
    public void PowerEditor_NoSelection_ShowsPlaceholder()
    {
        var vm = new PowerSettingsViewModel(new PowerProfile(), null);
        Assert.Equal("(no entry selected)", vm.Preview);
    }

    [Fact]
    public void SettingsDialogViewModel_BuildsSettingsWithEditedPowerProfile()
    {
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null);
        vm.Power.Components.Single(r => r.Id == "weapons").Weight = "99";

        var built = vm.BuildSettings();

        Assert.Equal(99, built.Power.Components["weapons"].Weight);
        Assert.Equal(PowerProfile.DefaultSlotsPerArchetype, built.Power.SlotsPerArchetype);
    }

    // ---- Grid recompute on profile change --------------------------------------

    [Fact]
    public void GridPowerColumn_RecomputesOnProfileChange()
    {
        string path = WriteFile("a.mbch", Wrap("name\t\t\"powergrid\"\r\nmaxhealth\t\t500\r\nmaxarmor\t\t400\r\n"));
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings(), [], settingsSaver: _ => true);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        vm.RebuildRows();

        var row = vm.Rows.Single();
        int baseline = PowerEstimate.ComputeHeuristicScore(row.Entry.File.Document);
        Assert.Equal(baseline.ToString(CultureInfo.CurrentCulture), row.GridValues["powerEstimate"]);

        var updated = new AppSettings();
        updated.Power.Components["maxhealth"].Weight = 1;
        vm.ApplySettings(updated, null);

        // 500*1 + 400*0.08 + 10 (forceregen fallback)
        Assert.Equal("542", row.GridValues["powerEstimate"]);
        Assert.Same(updated, vm.Settings);
    }
}
