using System.Text.Json;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class EditorWorkflowTests : TempFolderTests
{
    private static RandomField Set(ClassRandomizer draft, string id, string value)
    {
        var field = draft.AllFields.Single(r => r.Id == id);
        field.Selected = true;
        field.Minimum = field.Maximum = value;
        return field;
    }

    [Theory]
    [InlineData("mbch")]
    [InlineData("scl")]
    public async Task ExtremeWeightsSaturateAndCannotBypassTheCap(string format)
    {
        var settings = new AppSettings();
        settings.ForFormat(format).Components["maxhealth"].Weight = 1e308;
        var vm = TestApp.CreateViewModel(settings);
        var file = vm.Open(WriteText("a." + format, "ClassInfo\n{\n maxhealth 100\n}\n")).Files.Single();
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        Assert.Equal(int.MaxValue, PowerEstimate.Estimate(row.Entry, settings));
        Assert.Equal(int.MaxValue.ToString(), row.PowerEstimate);
        var draft = vm.Form!.CreateRandomizer();
        Set(draft, "maxhealth", "110");
        draft.Cap = "1000";
        draft.Preview();
        Assert.False(draft.Apply());
        Assert.Null(file.EditedText);
    }

    [Fact]
    public void ZeroRegenWithAnExtremeWeightKeepsTheOtherContributions()
    {
        var power = new PowerProfile();
        power.Components["forceregen"].Weight = 1e308;
        var document = FaParser.Parse("ClassInfo\n{\n maxhealth 100\n forceregen 0\n}\n");
        Assert.Equal(10, PowerEstimate.ComputeHeuristicScore(document, power));
    }

    [Fact]
    public void FailedPresetReplacementCanBeRetriedAgainstTheOriginal()
    {
        var original = new GenerationPreset("Original", new() { ["maxhealth"] = new() });
        var settings = new AppSettings { Generators = [new(null, original)] };
        bool save = false;
        var vm = TestApp.CreateViewModel(settings, settingsSaver: _ => save);
        var renamed = original with { Name = "Renamed" };
        Assert.NotNull(vm.SaveGenerator(null, original, renamed));
        Assert.Same(original, Assert.Single(settings.Generators).Preset);
        save = true;
        Assert.Null(vm.SaveGenerator(null, original, renamed));
        Assert.Same(renamed, Assert.Single(settings.Generators).Preset);
    }

    [Fact]
    public async Task PresetImportLimitsFileTypeAndSize()
    {
        var path = WriteText("sample.json", "{}");
        Assert.Equal("{}", await Views.EditorExchange.ReadPresetFile(path));
        await Assert.ThrowsAsync<IOException>(() => Views.EditorExchange.ReadPresetFile(WriteText("sample.txt", "{}")));
        await Assert.ThrowsAsync<IOException>(() => Views.EditorExchange.ReadPresetFile(
            WriteText("huge.json", new string(' ', FileSizeLimits.MiB + 1))));
    }

    [Theory]
    [InlineData("=1+2", "'=1+2")]
    [InlineData("  @foo", "'  @foo")]
    [InlineData("\t+1-2", "'\t+1-2")]
    [InlineData("-1/2", "'-1/2")]
    [InlineData("-1.75", "-1.75")]
    [InlineData("+1e3", "+1e3")]
    public void CsvEscapesFormulasButKeepsSignedNumbers(string group, string expected)
    {
        var report = new StatisticsReport("Selection", "Authored", "All", group, "Second", 0, 0, 0, []);
        Assert.Contains($"\"{expected}\",\"0\"", report.Csv());
        Assert.Equal(group, JsonSerializer.Deserialize<StatisticsReport>(report.Json())!.LeftName);
    }

    [Fact]
    public async Task NpcPowerTracksTheSelectedDefinitionAndRejectsOverBudgetChanges()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("pair.npc", "First\n{\n health 100\n reactions 1\n weapon WP_BLASTER\n weapon WP_THERMAL|wp_blaster\n}\n" +
            "Second\n{\n health 100\n reactions 4\n runSpeed 200\n FP_PUSH 2\n saber missing\n}\n"));
        var first = vm.Rows.Single(r => r.Entry.BlockPath == "First");
        var second = vm.Rows.Single(r => r.Entry.BlockPath == "Second");
        Assert.Equal("25", first.PowerEstimate);
        Assert.Equal("38", second.PowerEstimate);
        await vm.TrySelectRowAsync(second);
        var file = second.Entry.File;
        var settings = new SettingsDialogViewModel(vm.Settings, [], null, file.Document, extension: ".npc",
            targetBlock: second.Entry.ResolveBlock(), assets: profile.Assets);
        Assert.Equal(38, settings.Balance.Score);
        Assert.Equal(12, settings.Balance.Contributions["reactions"]);
        Assert.Contains("Unresolved saber 'missing'", settings.Balance.Breakdown);
        var other = new PowerSettingsViewModel(vm.Settings.ForFormat("npc"), file.Document, first.Entry.ResolveBlock());
        Assert.Equal(3, other.Contributions["reactions"]);
        Assert.Empty(other.Notes);
        var draft = vm.Form!.CreateRandomizer();
        Set(draft, "health", "150");
        draft.Cap = "42";
        draft.Preview();
        Assert.False(draft.Apply());
        Assert.Null(file.EditedText);
        draft.Cap = "43";
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Equal("25", first.PowerEstimate);
        Assert.Equal("43", second.PowerEstimate);
    }

    [Fact]
    public void VehiclePowerUsesRoleUnitsAndCountsLinkedWeaponsOnlyOnce()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("ships.veh",
            "A\n{\n type VH_FIGHTER\n armor 1100\n speedMax 2950\n shields 0\n weap1 laser\n weap2 LASER\n turret1Weap laser\n}\n" +
            "B\n{\n type VH_FIGHTER\n armor 1100\n speedMax 2950\n shields 500\n weap1 laser\n}\n" +
            "C\n{\n type VH_WALKER\n armor 3300\n speedMax 305\n}\n"));
        var file = profile.Files.Single();
        var rows = vm.Rows.ToDictionary(r => r.Entry.BlockPath!);
        Assert.Equal("60", rows["A"].PowerEstimate);
        Assert.Equal("75", rows["B"].PowerEstimate);
        Assert.Equal("50", rows["C"].PowerEstimate);
        var settings = new SettingsDialogViewModel(vm.Settings, [], null, file.Document, extension: ".veh",
            targetBlock: rows["A"].Entry.ResolveBlock(), assets: profile.Assets);
        Assert.Contains("Unresolved weap1 'laser'", settings.Balance.Breakdown);
        Assert.Equal(0, settings.Balance.Contributions["shields"]);
        settings.Vehicle.Components.First().Weight = "40";
        settings.Npc.Components.First().Weight = "2";
        Assert.Equal(70, PowerEstimate.Estimate(rows["A"].Entry, settings.BuildSettings()));
        settings.Vehicle.ResetToDefaults();
        Assert.Equal("2", settings.Npc.Components.First().Weight);
        Assert.Equal(60, settings.Vehicle.Score);
        Assert.Null(file.EditedText);
    }

    [Fact]
    public async Task SiegeUsesIndependentWeightsAndOptionalCap()
    {
        var vm = TestApp.CreateViewModel();
        const string source = "ClassInfo\n{\n name test\n maxhealth 100\n starthealth 60\n maxarmor 40\n weapons WP_SABER\n" +
            " forcepowers \"fp_push | FP_PULL,0\"\n saberstyle SS_FAST\n classflags CFL_STATVIEWER\n}\n";
        var file = vm.Open(WriteText("class.scl", source)).Files.Single();
        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        // 80 * .20 + 40 * .15 + 10 + 3 * 3 + 4 + 2
        Assert.Equal(47, PowerEstimate.Estimate(row.Entry, vm.Settings));
        Assert.Equal("47", row.PowerEstimate);
        var draft = vm.Form!.CreateRandomizer();
        Assert.Empty(draft.Cap);
        Set(draft, "maxhealth", "200");
        draft.Cap = "56";
        draft.Preview();
        Assert.False(draft.Apply());
        Assert.Null(file.EditedText);
        draft.Cap = "57";
        draft.Preview();
        Assert.True(draft.Apply(), draft.Result);
        Assert.Equal("57", row.PowerEstimate);
        Assert.Equal(source.Replace("100", "200"), vm.Editor.Text);
        Assert.Equal(20, PowerEstimate.Estimate(".scl", file.ParseText("ClassInfo\n{\n weapons 0\n forcepowers 0\n}\n")));
        Assert.Equal(182, PowerEstimate.Estimate(".scl", file.ParseText("ClassInfo\n{\n weapons 0\n forcepowers FP_ALL\n}\n")));
        var settings = new SettingsDialogViewModel(vm.Settings, [], null, file.Document, extension: ".scl");
        Assert.Same(settings.Siege, settings.Balance);
        settings.Power.Components.First().Weight = "4";
        settings.Siege.Components.First().Weight = "1";
        Assert.Equal(161, settings.Siege.Score);
        var changed = settings.BuildSettings();
        Assert.Equal(161, PowerEstimate.Estimate(row.Entry, changed));
        Assert.Equal(4, changed.Power.Components["maxhealth"].Weight);
        settings.Siege.ResetToDefaults();
        Assert.Equal(57, PowerEstimate.Estimate(row.Entry, settings.BuildSettings()));
        Assert.Equal(4, settings.BuildSettings().Power.Components["maxhealth"].Weight);
    }

    [Theory]
    [InlineData("VH_FIGHTER", 1200, 500, 300, 10)]
    [InlineData("VH_SPEEDER", 800, 150, 200, 20)]
    [InlineData("VH_WALKER", 250, 350, 80, 12)]
    [InlineData("VH_DEKA", 250, 350, 80, 12)]
    [InlineData("VH_ANIMAL", 400, 50, 100, 25)]
    [InlineData("VH_FLIER", 400, 50, 100, 25)]
    public void VehicleRoleSetsMovementAndShieldRanges(string role, int speed, int shields, int acceleration, int turn)
    {
        var profile = TestApp.LoadLoose(WriteText("one.veh", $"unit\n{{\n type {role}\n}}\n"));
        var file = profile.Files.Single();
        var draft = TestApp.CreateForm(profile, file, file.Document.FindBlock("unit")).CreateRandomizer();
        var fields = draft.Fields.ToDictionary(f => f.Key);
        Assert.Equal((-speed / 4).ToString(), fields["speedMin"].Minimum);
        Assert.Equal((speed / 4).ToString(), fields["speedIdle"].Maximum);
        Assert.Equal((speed / 2).ToString(), fields["speedMax"].Minimum);
        Assert.Equal(speed.ToString(), fields["speedMax"].Maximum);
        Assert.Equal(shields.ToString(), fields["shields"].Maximum);
        Assert.Equal(acceleration.ToString(), fields["acceleration"].Maximum);
        Assert.Equal(turn.ToString(), fields["turningSpeed"].Maximum);
    }

    [Fact]
    public void VehiclePreservesAssetsAndOrdersSignedSpeedsPerType()
    {
        const string source = "ship\n{\n type VH_FIGHTER\n speedMin -100\n speedIdle 50\n speedMax 800\n armor 100\n" +
            " shields 20\n model star\n soundOn boot\n weap1 turret\n anim pilot\n}\nother\n{\n type VH_WALKER\n armor 80\n}\n";
        var profile = TestApp.LoadLoose(WriteText("ship.veh", source));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file, file.Document.FindBlock("ship"));
        Assert.True(form.ShowRandomizer);
        var draft = form.CreateRandomizer();
        var walker = TestApp.CreateForm(profile, file, file.Document.FindBlock("other")).CreateRandomizer();
        Assert.NotEqual(walker.Fields.Single(r => r.Key == "speedMax").Maximum, draft.Fields.Single(r => r.Key == "speedMax").Maximum);
        var idle = Set(draft, "speedIdle", "900");
        draft.Preview();
        Assert.False(draft.Apply());
        idle.Selected = false;
        Set(draft, "speedMin", "-150");
        Set(draft, "shields", "60");
        draft.Seed = "113";
        draft.Cap = "0";
        draft.Preview();
        Assert.False(draft.Apply());
        Assert.Contains("cap", draft.Result);
        draft.Cap = "";
        draft.Preview();
        string preview = draft.Result;
        draft.Preview();
        Assert.Equal(preview, draft.Result);
        Assert.Equal(source, file.CurrentText);
        Assert.True(draft.Apply(), draft.Result);
        Assert.Equal(source.Replace("-100", "-150").Replace("shields 20", "shields 60"), file.CurrentText);
    }

    [Fact]
    public void WeaponTargetsNestedAttacksWithoutMaterializingInheritedFields()
    {
        const string other = "{\n weaponclass other\n attackDefinition main\n {\n  damage 22\n }\n}\n";
        const string source = "{\n weaponclass first\n baseweapon old\n weaponmodel gun\n attackDefinition main\n {\n  damage 5 // keep\n }\n}\n" + other;
        var profile = TestApp.LoadLoose(WriteText("gun.wpn", source));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file, file.Document.Tokens.OfType<FaBlockToken>().First());
        Assert.True(form.ShowRandomizer);
        var draft = form.CreateRandomizer();
        Assert.DoesNotContain(draft.Fields, f => f.Key == "ammomax");
        Set(draft, "main.damage", "25");
        var time = Set(draft, "alt.fireTime", "10001");
        draft.Preview();
        Assert.False(draft.Apply());
        Assert.Equal(source, file.CurrentText);
        time.Minimum = time.Maximum = "10000";
        Set(draft, "alt.spread", "0.15");
        draft.Preview();
        Assert.Equal(source, file.CurrentText);
        Assert.True(draft.Apply(), draft.Result);
        Assert.EndsWith(other, file.CurrentText);
        Assert.Contains("baseweapon old\n weaponmodel gun", file.CurrentText);
        Assert.Contains("damage 25 // keep", file.CurrentText);
        var attacks = file.ParseText(file.CurrentText).Tokens.OfType<FaBlockToken>().First().Children.OfType<FaBlockToken>().ToArray();
        Assert.Equal(["main", "alt"], attacks.Select(a => a.HeaderValue));
        Assert.Single(attacks[0].Children.OfType<FaKeyValueToken>());
        Assert.Equal(["10000", "0.15"], attacks[1].Children.OfType<FaKeyValueToken>().Select(v => v.Value));
    }

    [Fact]
    public async Task SavedGeneratorsRoundTripIsolateScopesAndRejectInvalidImports()
    {
        string? json = null;
        var vm = TestApp.CreateViewModel(settingsSaver: s => { json = JsonSerializer.Serialize(s); return true; });
        var profile = vm.Open(WriteText("a.mbch", "ClassInfo\n{\n name a\n maxhealth 30\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var draft = vm.Form!.CreateRandomizer();
        Assert.Equal(["Duelist", "Marksman", "Tank", "Support"], draft.Starters().Select(p => p.Name));
        foreach (var starter in draft.Starters()) draft.ValidatePreset(starter);
        var health = Set(draft, "maxhealth", "90");
        health.Maximum = "120";
        health.Step = "10";
        draft.Cap = "999";
        draft.Seed = "201";
        var saved = draft.Capture("custom");
        var exported = ClassRandomizer.Export(saved);
        var parsed = draft.Import(exported);
        draft.LoadPreset(parsed);
        draft.Preview();
        Assert.True(draft.CanApply, draft.Result);
        string result = draft.Result;
        Assert.Null(vm.SaveGenerator(null, null, parsed));
        Assert.NotNull(vm.SaveGenerator(null, null, parsed with { Name = "CUSTOM" }));
        Assert.Null(vm.SaveGenerator(profile.Settings.Id, null, parsed));
        Assert.ThrowsAny<JsonException>(() => draft.Import("{"));
        Assert.Throws<ArgumentException>(() => draft.Import(ClassRandomizer.Export(saved with { Version = 2 })));
        Assert.Throws<ArgumentException>(() => draft.Import(exported.Replace("maxhealth", "unknownField")));
        Assert.Empty(vm.Presets.Items);
        Assert.Null(profile.Files.Single().EditedText);
        var reopened = TestApp.CreateViewModel(SettingsStore.LoadFromText(json));
        reopened.Open(WriteText("b.mbch", "ClassInfo\n{\n name a\n maxhealth 30\n}\n"));
        await reopened.TrySelectRowAsync(reopened.Rows.Single());
        Assert.Empty(reopened.SavedGenerators(reopened.ActiveProfileSettings!.Id, "mbch"));
        var global = reopened.SavedGenerators(null, "mbch").Single();
        var replay = reopened.Form!.CreateRandomizer();
        replay.LoadPreset(global);
        replay.Preview();
        Assert.Equal(result, replay.Result);
        Assert.Equal("201", replay.Seed);
        Assert.Null(reopened.SaveGenerator(null, global, null));
        Assert.Single(reopened.SavedGenerators(profile.Settings.Id, "mbch"));
    }

    [Fact]
    public void ReportCountsOverlappingSelectionsOnceAndExportsDisplayedDistributions()
    {
        var templates = TestApp.Templates();
        var profile = TestApp.LoadLoose(Enumerable.Range(0, 4).Select(i =>
            WriteText($"a{i}.mbch", $"ClassInfo\n{{\n weapons WP_SABER\n maxhealth {(i < 2 ? 10 : 20)}\n" +
                (i == 0 ? " maxarmor 100\n" : "") + "}\n")).ToArray());
        var rows = profile.BuildEntries(templates).ToArray();
        StatisticsReport Run(GameEntry[] entries) => StatisticsReport.Create(templates, templates.Enums, entries,
            "Selection", EntryTheme.Examples[0], EntryTheme.Examples[2], false, false);
        var report = Run([.. rows, rows[0]]);
        Assert.Equal((4, 1, 4), (report.LeftCount, report.RightCount, report.CombinedCount));
        var health = report.Fields.Single(f => f.Field == "mbch.maxhealth");
        Assert.Contains("modes 10, 20", health.Combined.Details);
        Assert.Equal(2, health.Combined.Distribution.Length);
        Assert.Contains("1/4", report.Fields.Single(f => f.Field == "mbch.maxarmor").Combined.Summary);
        Assert.Contains(health.Combined.Details, report.Csv());
        Assert.Equal(health.Combined.Summary, JsonSerializer.Deserialize<StatisticsReport>(report.Json())!.Fields.Single(f => f.Field == health.Field).Combined.Summary);
        Assert.Empty(Run([]).Fields);
        Assert.Contains("Combined", Run([]).Csv());
        Assert.Contains("Authored", Run([]).Json());
    }

    [Fact]
    public async Task AutoFillPreviewsOnlyPeersAndRejectsStaleInputs()
    {
        var vm = TestApp.CreateViewModel();
        string Source(int health) => $"ClassInfo\n{{\n weapons WP_SABER\n maxhealth {health} // keep\n}}\n";
        vm.Open(WriteText("one.mbch", Source(70)), WriteText("two.mbch", Source(90)), WriteText("three.mbch", Source(110)));
        var row = vm.Rows.Single(r => r.Entry.File.FileName == "one.mbch");
        await vm.TrySelectRowAsync(row);
        AutoFill Preview(string mode = "Balanced")
        {
            var draft = new AutoFill(vm, vm.Form!);
            var field = draft.Fields.Single(f => f.Id == "maxhealth");
            draft.Preview(field, draft.Themes.Single(), false, mode, "33", "10");
            Assert.Contains("2 samples", draft.Summary);
            Assert.NotEmpty(draft.Alternatives);
            return draft;
        }
        var first = Preview("Target power");
        Assert.Equal("110", first.Alternatives.First().Value);
        Assert.Equal(Source(70), vm.Editor.Text);
        vm.Power.Components["maxhealth"].Weight = 1;
        Assert.False(first.Accept(first.Alternatives.First()));
        vm.Power.Components["maxhealth"].Weight = 0.1;
        var second = Preview();
        vm.Settings.EntryThemes = [.. vm.EntryThemes, new("New", "mbch", "maxhealth >= 100", [], [])];
        Assert.False(second.Accept(second.Alternatives.First()));
        var typical = Preview("Typical value");
        Assert.Equal("32", typical.DefaultTarget);
        Assert.True(typical.Accept(typical.Alternatives.First()), typical.Summary);
        Assert.Equal(Source(100), vm.Editor.Text);
        Assert.Equal("100", row.GridValues["maxhealth"]);
    }

    [Fact]
    public async Task WideAutoFillFindsATargetBelowTheCurrentMidpoint()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("peers.npc", "A\n{\n health 300\n}\nB\n{\n health 100\n}\nC\n{\n health 500\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.BlockPath == "A"));
        var draft = new AutoFill(vm, vm.Form!);
        draft.Preview(draft.Fields.Single(f => f.Key == "health"), null, true, "Target power", "20", "1");
        Assert.Equal(20, draft.Alternatives.First().Score);
        Assert.False(vm.Form!.HasPendingEdits);
    }

    [Fact]
    public async Task NpcAutoFillUsesPeerPowerAndRequiresExplicitBroadening()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("one.npc", "A\n{\n health 80\n}\nB\n{\n health 91\n}\nC\n{\n health 99\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.BlockPath == "A"));
        var draft = new AutoFill(vm, vm.Form!);
        Assert.Equal(["Balanced", "Typical value", "Target power"], draft.Modes);
        var field = draft.Fields.Single(f => f.Key == "health");
        draft.Preview(field, null, false, "Typical value", "", "1");
        Assert.Empty(draft.Alternatives);
        draft.Preview(field, null, true, "Typical value", "", "10");
        Assert.Contains("No legal", draft.Summary);
        draft.Preview(field, null, true, "Typical value", "", "1");
        var candidate = draft.Alternatives.First();
        Assert.Equal("95", candidate.Value);
        Assert.Equal(10, candidate.Score);
        draft.Preview(field, null, true, "Target power", "9", "1");
        candidate = draft.Alternatives.First();
        Assert.Equal(9, candidate.Score);
        vm.SelectedRow!.Entry.File.MarkEdited();
        Assert.False(draft.Accept(candidate));
    }
}
