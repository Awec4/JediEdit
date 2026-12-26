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
        Assert.Equal("FP_SEE,2", vm.Value);

        heal.Enabled = true;
        // The bare authored token must NOT be rewritten as "FP_HEAL,1".
        Assert.Equal("FP_HEAL|FP_SEE,2", vm.Value);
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

        Assert.Equal("FP_ALL|FP_HEAL", vm.Value);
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
