using JediEdit.Models.Fa;
using JediEdit.Services;
using JediEdit.Models.Game;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public class MbchValidatorTests
{
    private static (FaDocument Document, FormatTemplate Template, EnumDataService Enums) Setup()
    {
        var template = new TemplateService(
            Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")))
            .FindForExtension(".mbch")!;
        return (FaParser.Parse("ClassInfo\r\n{\r\n}\r\n"), template,
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));
    }

    [Fact]
    public void Resource_UsesGameTableAndKeepsAuthoredCasing()
    {
        var (_, template, enums) = Setup();
        var field = template.Fields.Single(f => f.Field == "resource");
        Assert.Equal("enum", field.Type);
        // Order and names from resourceTable in Movie Battles III bg_saga.c.
        Assert.Equal(
            ["RESOURCE_NONE", "RESOURCE_FORCE", "RESOURCE_ENERGY", "RESOURCE_BATTERY", "RESOURCE_RAGE", "RESOURCE_STAMINA",
             "RESOURCE_FUEL", "RESOURCE_SUPPLY", "RESOURCE_DEKASHIELD", "RESOURCE_DURABILITY", "RESOURCE_AGILITY"],
            enums.ForGame(GameKind.MB2).GetEnum(field.EnumRef)!.Values.Select(v => v.Value)
                // Listed by hand. The checked source does not have it.
                .Where(v => v != "RESOURCE_STABILITY"));

        var vm = new EnumFieldViewModel(field, "resource_energy", enums, false, () => { });
        Assert.Equal("RESOURCE_ENERGY", vm.Selected!.Value);
        Assert.Equal("resource_energy", vm.Value);
        Assert.False(vm.IsDirty);

        var valid = FaParser.Parse("ClassInfo\r\n{\r\n\tresource\tresource_energy\r\n}\r\n");
        Assert.DoesNotContain(MbchValidator.Validate(valid, template, enums, valid.Serialize()), i => i.Message.Contains("resources value"));
        var invalid = FaParser.Parse("ClassInfo\r\n{\r\n\tresource\tRESOURCE_MANA\r\n}\r\n");
        Assert.Contains(MbchValidator.Validate(invalid, template, enums, invalid.Serialize()), i => i.Message.Contains("RESOURCE_MANA"));
    }

    [Fact]
    public void IncompleteAttributes_AreHiddenUnlessSelectedOrExplicitlyShown()
    {
        var (_, template, enums) = Setup();
        var field = template.Fields.Single(f => f.Field == "attributes");
        string[] hidden =
        [
            "MB_ATT_DATA_SPIKES", "MB_ATT_DEKA_FIREPOWER", "MB_ATT_DROP_AMMO",
            "MB_ATT_DROP_ARMOR", "MB_ATT_DROP_BLOCK", "MB_ATT_DROP_FORCE",
            "MB_ATT_DROP_HEALTH", "MB_ATT_ELECTRO_STAFF", "MB_ATT_ET_CCTRAINING",
            "MB_ATT_FIBERCORD_WHIP", "MB_ATT_FIRERATE", "MB_ATT_FIRE_EXTINGUISHER",
            "MB_ATT_FP_BATTLEMED", "MB_ATT_FP_MULTIPLIER", "MB_ATT_FP_PROJECTION",
            "MB_ATT_GLOP_NADE", "MB_ATT_HEAT_DUMPS", "MB_ATT_IMPLODER_NADE",
            "MB_ATT_IMP_PISTOL", "MB_ATT_IONRIFLE", "MB_ATT_LASERCOVER",
            "MB_ATT_MANUALSABERTHROW", "MB_ATT_QUICKDRAW", "MB_ATT_SHIELD_NADE",
            "MB_ATT_SPY_PISTOL", "MB_ATT_SS_GREENSTYLE", "MB_ATT_STEALTH",
            "MB_ATT_STIM_AMMO", "MB_ATT_STIM_ARMOR", "MB_ATT_STIM_BLOCK",
            "MB_ATT_STIM_FORCE", "MB_ATT_STIM_HEALTH", "MB_ATT_TURN_RATE",
            "MB_ATT_VIEWBASEDDRAIN", "MB_ATT_WOOKIEE_AGILITY", "MB_ATT_WOOKIE_BALANCE"
        ];
        foreach (var scope in Enum.GetValues<GameKind>().Select(enums.ForGame).Prepend(enums))
        {
            var vm = new LevelsFieldViewModel(field, "", scope, false, () => { });
            Assert.True(vm.HasIncompleteOptions);
            Assert.Equal(hidden, vm.Rows.Where(r => !r.IsVisible).Select(r => r.Token).Order(StringComparer.Ordinal));
            Assert.True(vm.Rows.Single(r => r.Token == "MB_ATT_PISTOL").IsVisible);
            vm.ShowIncomplete = true;
            Assert.All(vm.Rows, row => Assert.True(row.IsVisible));
            Assert.False(vm.IsDirty);

            var chosen = vm.Rows.Single(r => r.Token == "MB_ATT_HEAT_DUMPS");
            chosen.Enabled = true;
            vm.ShowIncomplete = false;
            Assert.True(chosen.IsVisible);
            Assert.Equal("MB_ATT_HEAT_DUMPS", vm.Value);
            chosen.Enabled = false;
            Assert.False(chosen.IsVisible);
            Assert.Empty(vm.Value);
        }
    }

    [Fact]
    public void IncompleteAttributes_AuthoredValuesRemainValidAndBrowsingDoesNotRewrite()
    {
        var (_, template, enums) = Setup();
        const string value = "mb_att_glop_nade | MB_ATT_DATA_SPIKES,2";
        const string raw = "ClassInfo\r\n{\r\n\tattributes \"" + value + "\"\r\n}\r\n";
        var doc = FaParser.Parse(raw);
        var field = template.Fields.Single(f => f.Field == "attributes");
        var vm = new LevelsFieldViewModel(field, value, enums, false, () => { });
        Assert.Equal(2, vm.Rows.Count(r => r.Enabled));
        Assert.All(vm.Rows.Where(r => r.Enabled), row =>
        {
            Assert.True(row.IsVisible);
            Assert.EndsWith("(incomplete)", row.Label);
        });
        vm.ShowIncomplete = true;
        vm.ShowIncomplete = false;
        Assert.False(vm.IsDirty);
        Assert.False(vm.Commit(doc, "ClassInfo", enums));
        Assert.Equal(raw, doc.Serialize());
        Assert.DoesNotContain(MbchValidator.Validate(doc, template, enums, raw), i => i.Field == "attributes");
        vm.Rows.Single(r => r.Token == "MB_ATT_PISTOL").Enabled = true;
        Assert.Equal("MB_ATT_GLOP_NADE|MB_ATT_DATA_SPIKES,2|MB_ATT_PISTOL", vm.Value);
        var powers = template.Fields.Single(f => f.Field == "forcepowers");
        Assert.False(new LevelsFieldViewModel(powers, "", enums, false, () => { }).HasIncompleteOptions);
    }

    [Fact]
    public void IntField_NonNumber_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "maxhealth", "abc", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "maxhealth" && i.Message.Contains("integer"));
    }

    [Fact]
    public void FloatField_NonNumber_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "speed", "fast", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "speed");
    }

    [Fact]
    public void EnumField_UnknownToken_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "MBClass", "MB_CLASS_NOT_A_CLASS", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "MBClass");
    }

    [Fact]
    public void EnumLevels_LevelAboveMax_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", "FP_LEVITATION,9", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("exceeds maximum"));
    }

    [Fact]
    public void EnumLevels_FpAll_IsAccepted()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", "FP_ALL", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.DoesNotContain(issues, i => i.IsError && i.Field == "forcepowers");
    }

    [Theory]
    [InlineData("FP_ALL|FP_HEAL")]
    [InlineData("fp_all,2")]
    public void FpAll_RequiresAStandaloneValue(string value)
    {
        var (_, template, enums) = Setup();
        var powers = template.Fields.Single(f => f.Field == "forcepowers");
        Assert.True(MbchValidator.ValidateValue("forcepowers", value, powers, enums)?.IsError);
    }

    [Theory]
    [InlineData("FP_AL", "FP_ALL")]
    [InlineData("FP_AL|FP_HEAL", null)]
    [InlineData("fp_all,2", null)]
    public void FpAll_SuggestionsRespectStandaloneSyntax(string value, string? expected)
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", value, quoted: false);
        var issue = FileDiagnosticsService.Scan(doc, template, enums).Single(i => i.Key == "forcepowers");
        Assert.Equal(expected, issue.CanonicalValue);
    }

    [Fact]
    public void FpAll_OnlyAppearsOnTheClassForcePowersField()
    {
        var (_, template, all) = Setup();
        var enums = all.ForGame(GameKind.MB2);
        var service = new TemplateService(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"), enums);
        var powers = template.Fields.Single(f => f.Field == "forcepowers");
        var replace = template.Fields.Single(f => f.Field == "ForceInfo").Fields.Single(f => f.Field == "ForceToReplace");
        var restrict = service.FindForExtension(".sab")!.Fields.Single(f => f.Field == "forceRestrict");
        var attributes = template.Fields.Single(f => f.Field == "attributes");
        Assert.Contains("FP_ALL", service.GetFieldOptions(powers).Values);
        foreach (var field in new[] { replace, restrict, attributes })
        {
            Assert.DoesNotContain("FP_ALL", service.GetFieldOptions(field).Values);
            Assert.True(MbchValidator.ValidateValue(field.Field, "fp_all", field, enums)?.IsError);
        }

        var editor = new LevelsFieldViewModel(powers, "fp_all", enums, false, () => { });
        var allPowers = editor.Rows.Single(r => r.Token == "FP_ALL");
        var heal = editor.Rows.Single(r => r.Token == "FP_HEAL");
        Assert.True(allPowers.IsStandalone);
        Assert.False(editor.IsDirty);
        Assert.Equal("fp_all", editor.Value);
        Assert.False(heal.CanToggle);
        allPowers.Enabled = false;
        Assert.True(heal.CanToggle);
        heal.Enabled = true;
        heal.Level = "2";
        Assert.Equal("FP_HEAL,2", editor.Value);
        Assert.False(allPowers.CanToggle);
        heal.Enabled = false;
        allPowers.Enabled = true;
        Assert.Equal("FP_ALL", editor.Value);
    }

    [Theory]
    [InlineData("FP_LEVITATION,abc", "not a valid integer")]
    [InlineData("FP_LEVITATION,1,2", "not a valid integer")]
    [InlineData("FP_LEVITATION,0", "at least 1")]
    [InlineData("FP_LEVITATION,-2", "at least 1")]
    public void EnumLevels_InvalidLevelSyntax_IsError(string value, string expectedMessage)
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", value, quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "forcepowers" && i.Message.Contains(expectedMessage));
    }

    [Fact]
    public void EnumLevels_FpAllWithInvalidLevel_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", "FP_ALL,abc", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "forcepowers" && i.Message.Contains("not a valid integer"));
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    public void FloatField_NonFinite_IsError(string value)
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "speed", value, quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "speed" && i.Message.Contains("finite"));
    }

    [Fact]
    public void ClassInfoLimit_MultiByteText_UsesEncodedBytes()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "name", new string('é', 5000), quoted: true);
        string serialized = doc.Serialize();
        Assert.True(serialized.Length < MbchValidator.MbchCharacterLimit);

        var issues = MbchValidator.Validate(doc, template, enums, serialized);
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("8192") && i.Message.Contains("bytes"));
    }

    [Fact]
    public void EnumFlags_UnknownToken_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "classflags", "CFL_ACIDBLOOD|CFL_MADE_UP", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("CFL_MADE_UP"));
    }

    [Fact]
    public void QuotedValue_WithEmbeddedDoubleQuote_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "name", "Ace \"Pilot\"", quoted: true);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "name" && i.Message.Contains("double quote"));
    }

    [Fact]
    public void ClassInfoLimit_OverLimit_IsError()
    {
        var (doc, template, enums) = Setup();
        var longText = new string('a', 9000);
        doc.SetValue("ClassInfo", "name", longText, quoted: true);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("8192"));
    }

    [Theory]
    [InlineData("ClassInfo", 8192)]
    [InlineData("WeaponInfo1", 4096)]
    [InlineData("ForceInfo1", 2048)]
    public void BlockLimit_IsExclusive(string key, int limit)
    {
        var (_, template, enums) = Setup();
        var doc = FaParser.Parse($"{key}\n{{\n//{new string('a', limit - 3)}\n}}\n");
        Assert.Contains(MbchValidator.Validate(doc, template, enums, doc.Serialize()), i => i.IsError && i.Field == key);
        Assert.Contains(FileDiagnosticsService.Scan(doc, template, enums), i => i.Severity == DiagnosticSeverity.Error && i.Location == key);
    }

    [Fact]
    public void FileLimit_IsIndependentOfParsedValueLimit()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "name", new string('a', 2048), quoted: true);
        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize() + "//" + new string('a', 9000));
        Assert.Contains(issues, i => i.IsError && i.Field == "name" && i.Message.Contains("2048"));
        Assert.DoesNotContain(issues, i => i.Field == "(file)");
        Assert.Contains(MbchValidator.Validate(doc, template, enums, new string('a', 16385)),
            i => i.Field == "(file)" && i.IsError);
    }

    [Fact]
    public void ClassInfoLimit_NearLimit_IsWarning()
    {
        var (doc, template, enums) = Setup();
        var filler = new string('a', 8000);
        doc.SetValue("ClassInfo", "name", filler, quoted: true);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("approaching"));
    }

    [CorpusFact]
    public void ValidFile_ProducesNoErrors()
    {
        string source = File.ReadAllText(
            Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch"));
        var (template, enums) = (new TemplateService(
                Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
                new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"))),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));

        var doc = FaParser.Parse(source);
        var issues = MbchValidator.Validate(doc, template.FindForExtension(".mbch")!, enums, source);
        Assert.DoesNotContain(issues, i => i.IsError);
    }
}
