using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class EditorAnalysisTests : TempFolderTests
{
    [Fact]
    public void StatisticsSeparateUnknownZeroInvalidDefaultsOverridesAndRepeatedBlocks()
    {
        var templates = TestApp.Templates();
        var service = new FieldStatistics(templates);
        var profile = TestApp.LoadLoose(Enumerable.Range(0, 7).Select(i => WriteText($"{i}.mbch",
            "ClassInfo\n{\n name c" + i + "\n" + (i < 4 ? $" maxhealth {(i < 2 ? 10 : 20)}\n" : "") +
            (i == 4 ? " maxarmor 0\n" : i == 5 ? " maxarmor bad\n" : "") +
            " weapons \"WP_SABER | WP_BLASTER\"\n attributes MB_ATT_SABER_DAMAGE\n}\n" +
            (i == 0 ? "WeaponInfo1\n{\n customAmmo 10\n}\nWeaponInfo2\n{\n customAmmo 30\n}\n" : ""))).ToArray());
        var entries = service.Select(profile, ".mbch").ToList();
        entries[6].IsShadowed = true;
        var reports = service.Analyze(entries, inherited: (_, path) => path == "maxarmor" ? "42" : null);
        Assert.Empty(service.Analyze([]));
        var health = reports.Single(r => r.Path == "maxhealth").Authored;
        Assert.Equal(6, health.Entries);
        Assert.Equal(4, health.SampleSize);
        Assert.Equal(2, health.Missing);
        Assert.Equal(15, health.Numbers!.Median);
        Assert.Equal(15, health.Numbers.Mean);
        Assert.Equal(25, health.Numbers.Variance);
        Assert.Equal(5, health.Numbers.StandardDeviation);
        Assert.Equal(10, health.Numbers.InterquartileRange);
        Assert.Equal(new double[] { 10, 20 }, health.Numbers.Modes);
        var armor = reports.Single(r => r.Path == "maxarmor");
        Assert.Equal(1, armor.Authored.Invalid);
        Assert.Equal(4, armor.Authored.Missing);
        Assert.Equal(4, armor.Effective.Inherited);
        Assert.Equal(1, armor.Effective.Frequencies["0"]);
        var ammo = reports.Single(r => r.Path == "WeaponInfo.customAmmo").Authored;
        Assert.Equal(1, ammo.Entries);
        Assert.Equal(2, ammo.SampleSize);
        Assert.Equal(20, ammo.Numbers!.Mean);
        Assert.Equal(1, reports.Single(r => r.Path == "weapons").Authored.Inclusion["WP_SABER"]);
        Assert.Equal(6, reports.Single(r => r.Path == "attributes").Authored.Levels["MB_ATT_SABER_DAMAGE"][3]);
        Assert.Equal(7, service.Analyze(entries, true).First().Authored.Entries);
        Assert.All(entries, e => Assert.Null(e.File.EditedText));
    }

    [Fact]
    public void OmittedSiegeDefaultsAreEffectiveOnly()
    {
        var profile = TestApp.LoadLoose(WriteText("one.scl", "ClassInfo\n{\n maxhealth 100\n weapons WP_SABER\n}\n"));
        var service = new FieldStatistics(TestApp.Templates());
        var report = service.AnalyzeProfile(profile, ".scl");
        Assert.Equal(1, report.Single(r => r.Path == "maxhealth").Authored.ExplicitDefaults);
        var start = report.Single(r => r.Path == "starthealth");
        Assert.Null(start.Authored.Numbers);
        Assert.Equal(100, start.Effective.Numbers!.Mean);
    }

    [Fact]
    public async Task ThemesPersistOverlapAndReevaluateWithExplicitOverrides()
    {
        const string source = "ClassInfo\n{\n weapons WP_SABER\n maxarmor 150\n forcepowers FP_PUSH,2\n}\n";
        string path = WriteText("one.mbch", source);
        string? saved = null;
        var vm = TestApp.CreateViewModel(settingsSaver: s => { saved = JsonSerializer.Serialize(s); return true; });
        vm.Open(path);
        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        Assert.Equal(3, vm.EntryThemes.Count(t => t.Matches(row.Entry)));
        vm.ThemeName = "Force tank";
        vm.ThemeRules = "maxarmor >= 100\nforcepowers has FP_PUSH";
        vm.ExcludeSelected();
        vm.SaveEntryTheme();
        Assert.Empty(vm.Rows);
        var reopened = TestApp.CreateViewModel(SettingsStore.LoadFromText(saved));
        reopened.Open(WriteText("other.mbch", source));
        reopened.EditingTheme = reopened.EntryThemes.Single(t => t.Name == "Force tank");
        reopened.ApplyEntryTheme();
        Assert.Contains("Missing member", reopened.ThemeMessage);
        var other = reopened.Rows.Single();
        await reopened.TrySelectRowAsync(other);
        reopened.Form!.Field("maxarmor").Value = "20";
        reopened.Form!.Commit();
        Assert.Empty(reopened.Rows);
        reopened.ClearFilters();
        await reopened.TrySelectRowAsync(other);
        reopened.IncludeSelected();
        reopened.SaveEntryTheme();
        Assert.Single(reopened.Rows);
    }

    [Fact]
    public void SwitchingThemesKeepsEachDraftAndSavingResetsTheNewDraft()
    {
        var vm = TestApp.CreateViewModel();
        vm.ThemeName = "Unfinished";
        vm.EditingTheme = vm.EntryThemes[0];
        vm.ThemeRules = "maxhealth >= 100";
        vm.ThemeIncludes = "missing.mbch";
        vm.EditingTheme = vm.EntryThemes[1];
        vm.NewEntryTheme();
        Assert.Equal("Unfinished", vm.ThemeName);
        vm.SaveEntryTheme();
        vm.NewEntryTheme();
        Assert.Empty(vm.ThemeName);
        vm.EditingTheme = vm.EntryThemes[0];
        Assert.Equal("maxhealth >= 100", vm.ThemeRules);
        Assert.Equal("missing.mbch", vm.ThemeIncludes);
    }

    [Fact]
    public void SettingsNormalizeKeysAndRetainOnlyStructurallyCompleteGenerators()
    {
        var settings = SettingsStore.LoadFromText("""
            {
              "PowerProfiles":{".SCL":{"Format":"SCL","Components":{"maxhealth":{"Weight":2}}},"NPC":null},
              "Power":{"MaxArchetypes":7},
              "Generators":[null,{},{"Preset":{"Name":"Bad","Rules":null}},
                {"Preset":{"Name":"Bad","Rules":{"health":null}}},
                {"Preset":{"Name":"Bad","Rules":{"health":{"Ranges":[null]}}}},
                {"Preset":{"Name":"Bad","Rules":{"health":{"Choices":[null]}}}},
                {"Preset":{"Name":"Good","Rules":{"maxhealth":{}}}}]
            }
            """);
        Assert.Equal("Good", Assert.Single(settings.Generators).Preset.Name);
        Assert.True(settings.SkippedInvalidEntries);
        Assert.Equal(["mbch", "npc", "scl", "veh", "wpn"], settings.PowerProfiles.Keys.Order());
        Assert.Equal(7, settings.Power.MaxArchetypes);
        Assert.Equal("scl", settings.ForFormat(".ScL").Format);
        Assert.Equal(2, settings.ForFormat("scl").Components["maxhealth"].Weight);
        Assert.Equal("npc", settings.ForFormat("NPC").Format);
        Assert.Equal(5, new AppSettings().PowerProfiles.Count);
    }

    [Fact]
    public void PartialSettingsRecoveryPreservesTheOriginalBeforeResaving()
    {
        const string damaged = """
            {"EditorFontSize":17,"Generators":[null],"EntryThemes":[null],
             "Power":{"MaxArchetypes":2},"PowerProfiles":{"MBCH":{"MaxArchetypes":7}}}
            """;
        string path = WriteText("settings.json", damaged);
        var settings = SettingsStore.LoadFile(path, out string? warning);
        Assert.NotNull(warning);
        Assert.Equal(17, settings.EditorFontSize);
        Assert.Equal(7, settings.Power.MaxArchetypes);
        Assert.Empty(settings.Generators);
        Assert.Empty(settings.EntryThemes);
        Assert.True(JsonStore.Save(path, settings));
        Assert.Equal(damaged, File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void EmptyDistributionsExplainUndefinedRangeAndPercentile()
    {
        var empty = new NumericDistribution(0, [], 0, []);
        Assert.Throws<InvalidOperationException>(() => empty.Range);
        Assert.Throws<InvalidOperationException>(() => empty.Median);
    }

    [Fact]
    public async Task LegacyPowerMigratesAndNewSettingsInvalidateAnOpenPreview()
    {
        var settings = SettingsStore.LoadFromText("""{"Power":{"Components":{"maxhealth":{"Weight":2,"Cap":500}}}}""");
        settings.PowerProfiles["future"] = new() { MaxArchetypes = 42 };
        var vm = TestApp.CreateViewModel(settings);
        var file = vm.Open(WriteText("p.mbch", "ClassInfo\n{\n maxhealth 100\n}\n")).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Equal(210, PowerEstimate.Estimate(".mbch", file.Document, settings.Power));
        Assert.Null(PowerEstimate.Estimate(".npc", file.Document, settings.Power));
        var draft = vm.Form!.CreateRandomizer();
        var health = draft.Fields.Single(f => f.Key == "maxhealth");
        health.Selected = true;
        health.Minimum = health.Maximum = "90";
        draft.Preview();
        Assert.True(draft.CanApply, draft.Result);
        var dialog = new SettingsDialogViewModel(settings, [], null);
        dialog.Power.ResetToDefaults();
        var updated = dialog.BuildSettings();
        Assert.Equal(42, updated.PowerProfiles["future"].MaxArchetypes);
        vm.ApplySettings(updated, null);
        Assert.False(draft.Apply());
        Assert.Null(file.EditedText);
        var corrupt = SettingsStore.LoadFromText("""{"PowerProfiles":{"mbch":{"Components":null}}}""");
        corrupt.Power.Normalize();
        Assert.Equal(20, PowerEstimate.Estimate(".mbch", file.Document, corrupt.Power));
    }
}
