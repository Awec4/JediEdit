using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Toggling one flag or level keeps the authored form of the others.</summary>
public sealed class FlagsAndLevelsFieldTests
{
    [Fact]
    public void LevelsToggle_PreservesBareTokensAndExplicitLevels()
    {
        var enums = TestApp.Enums();
        var template = new FieldTemplate { Field = "forcepowers", Label = "Force Powers", Type = "enumLevels", EnumRef = "force_powers" };
        var vm = new LevelsFieldViewModel(template, "fp_heal|fp_see,2", enums, isTopLevel: false, changed: () => { });

        // Authored lowercase tokens bind to the canonical enum values.
        var heal = vm.Rows.Single(r => r.Token == "FP_HEAL");
        Assert.False(heal.HasExplicitLevel);
        var see = vm.Rows.Single(r => r.Token == "FP_SEE");
        Assert.True(see.HasExplicitLevel);

        heal.Enabled = false;
        Assert.Equal("fp_see,2", vm.Value);

        heal.Enabled = true;
        // The bare authored token must NOT be rewritten as "fp_heal,1".
        Assert.Equal("fp_heal|fp_see,2", vm.Value);
    }

    [Fact]
    public void LevelsToggle_DoesNotRewriteFpAll()
    {
        var enums = TestApp.Enums();
        var template = new FieldTemplate { Field = "forcepowers", Label = "Force Powers", Type = "enumLevels", EnumRef = "force_powers" };
        var vm = new LevelsFieldViewModel(template, "FP_ALL|fp_heal", enums, isTopLevel: false, changed: () => { });

        var heal = vm.Rows.Single(r => r.Token == "FP_HEAL");
        heal.Enabled = false;
        heal.Enabled = true;

        Assert.Equal("FP_ALL|fp_heal", vm.Value);
    }

    private const string MixedList = "fp_heal , 2 | Local_Power,7|Fp_Speed|FP_SEE,|fp_heal,1";

    private static LevelsFieldViewModel Levels(string value, string field = "forcepowers") => new(
        TestApp.Templates().FindForExtension(".mbch")!.Fields.Single(f => f.Field == field),
        value, TestApp.Enums().ForGame(JediEdit.Models.Game.GameKind.MB2), false, () => { });

    [Fact]
    public void LevelsBrowsing_LeavesFileUntouched()
    {
        string raw = "ClassInfo\r\n{\r\n\tforcepowers\t\"" + MixedList + "\"\r\n}\r\n";
        var doc = JediEdit.Models.Fa.FaParser.Parse(raw);
        var vm = Levels(MixedList);
        vm.ShowIncomplete = true;
        vm.ShowIncomplete = false;
        Assert.Equal(["2", "7", "1", "1", "1"], vm.Rows.Where(r => r.Enabled).Select(r => r.Level));
        Assert.False(vm.IsDirty);
        Assert.False(vm.Commit(doc, "ClassInfo", TestApp.Enums()));
        Assert.Equal(raw, doc.Serialize());
    }

    [Theory]
    [InlineData("FP_SPEED", false, null, "fp_heal , 2 | Local_Power,7|FP_SEE,|fp_heal,1")]
    [InlineData("FP_SPEED", true, "3", "fp_heal , 2 | Local_Power,7|Fp_Speed,3|FP_SEE,|fp_heal,1")]
    [InlineData("Local_Power", true, "4", "fp_heal , 2 | Local_Power,4|Fp_Speed|FP_SEE,|fp_heal,1")]
    [InlineData("FP_PUSH", true, null, MixedList + "|FP_PUSH")]
    [InlineData("FP_PUSH", true, "", MixedList + "|FP_PUSH,1")]
    public void LevelsEdit_ChangesOnlyTheTouchedEntry(string token, bool enabled, string? level, string expected)
    {
        var vm = Levels(MixedList);
        var row = vm.Rows.Single(r => r.Token == token);
        if (level != null) row.Level = level;
        row.Enabled = enabled;
        Assert.Equal(expected, vm.Value);
    }

    [Fact]
    public void LevelsEdit_KeepsTheSpacingAroundTheList()
    {
        const string raw = "ClassInfo\r\n{\r\n\tforcepowers\t\" fp_heal|FP_SPEED,2|fp_see \"\r\n}\r\n";
        var doc = JediEdit.Models.Fa.FaParser.Parse(raw);
        var vm = Levels(" fp_heal|FP_SPEED,2|fp_see ");
        vm.Rows.Single(r => r.Token == "FP_SPEED").Level = "3";
        Assert.True(vm.Commit(doc, "ClassInfo", TestApp.Enums()));
        Assert.Equal(raw.Replace("FP_SPEED,2", "FP_SPEED,3"), doc.Serialize());
    }

    [Fact]
    public void BareAttribute_ShowsRank3AndStaysBareUntilItsRankChanges()
    {
        const string raw = "ClassInfo\r\n{\r\n\tattributes\t\"mb_att_pistol|LOCAL\"\r\n}\r\n";
        var doc = JediEdit.Models.Fa.FaParser.Parse(raw);
        var vm = Levels("mb_att_pistol|LOCAL", "attributes");
        Assert.All(vm.Rows, r => Assert.Equal("3", r.Level));
        Assert.False(vm.Commit(doc, "ClassInfo", TestApp.Enums()));
        Assert.Equal(raw, doc.Serialize());

        var pistol = vm.Rows.Single(r => r.Token == "MB_ATT_PISTOL");
        pistol.Level = "1";
        Assert.True(vm.Commit(doc, "ClassInfo", TestApp.Enums()));
        Assert.Equal(raw.Replace("pistol", "pistol,1"), doc.Serialize());
        pistol.Level = "";
        Assert.Equal("mb_att_pistol,3|LOCAL", vm.Value);
    }

    [Theory]
    [InlineData(null, "MB_ATT_PISTOL")]
    [InlineData("1", "MB_ATT_PISTOL,1")]
    public void NewAttribute_WritesTheDisplayedRank(string? level, string expected)
    {
        var vm = Levels("", "attributes");
        var row = vm.Rows.Single(r => r.Token == "MB_ATT_PISTOL");
        Assert.Equal("3", row.Level);
        row.Enabled = true;
        if (level != null) row.Level = level;
        Assert.Equal(expected, vm.Value);
    }

    [Fact]
    public void LevelsEdit_CanRemoveARepeatedEntry()
    {
        var vm = Levels(MixedList);
        vm.Rows.Last(r => r.Token == "FP_HEAL").Enabled = false;
        Assert.Equal("fp_heal , 2 | Local_Power,7|Fp_Speed|FP_SEE,", vm.Value);
    }

    [Fact]
    public void FlagsToggle_PreservesAuthoredOrder()
    {
        var enums = TestApp.Enums();
        var template = new FieldTemplate { Field = "classflags", Label = "Class Flags", Type = "enumFlags", EnumRef = "class_flags" };
        var vm = new FlagsFieldViewModel(template, "cfl_nopickups|cfl_acidblood", enums, isTopLevel: false, changed: () => { });

        // Toggling the second-authored flag must not reorder the first one behind it.
        var acid = vm.FlagItems.Single(i => i.Value == "CFL_ACIDBLOOD");
        acid.IsChecked = false;
        Assert.Equal("CFL_NOPICKUPS", vm.Value);
        acid.IsChecked = true;
        Assert.Equal("CFL_NOPICKUPS|CFL_ACIDBLOOD", vm.Value);
    }
}
