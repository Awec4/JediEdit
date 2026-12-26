using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class GlossaryTests
{
    private static readonly TemplateService Templates = TestApp.Templates();

    private static GlossaryViewModel Open(GameKind? game = GameKind.MB2, GlossaryTarget? target = null) =>
        new(Templates, game is { } kind ? Templates.Enums.ForGame(kind) : Templates.Enums, target);

    private static IEnumerable<string?> Topics(GlossaryViewModel vm) => vm.Topics.Select(t => t.Id);

    [Fact]
    public void Topics_AreTheListsTheActiveGamesFormsUse()
    {
        var mb2 = Open();
        Assert.Contains("class_flags", Topics(mb2));
        Assert.Contains("attributes", Topics(mb2));
        Assert.DoesNotContain("swgl_attributes", Topics(mb2));
        Assert.Equal("Movie Battles II", mb2.GameName);

        var ja = Open(GameKind.JA);
        Assert.Contains("class_flags", Topics(ja));
        // Only .mbch files use these, although the enum data is not limited to MB2.
        Assert.DoesNotContain("attributes", Topics(ja));
        Assert.DoesNotContain("classes", Topics(ja));

        Assert.Contains("swgl_attributes", Topics(Open(GameKind.SWGL)));
        Assert.Contains("swgl_attributes", Topics(Open(null)));
    }

    [Fact]
    public void Values_ComeFromTheGamesOwnList()
    {
        foreach (var game in Enum.GetValues<GameKind>())
        {
            var vm = Open(game, new GlossaryTarget("force_powers"));
            var expected = Templates.Enums.ForGame(game).GetEnum("force_powers")!.Values.Select(v => v.Value);
            Assert.Equal(expected, vm.Rows.Select(r => r.Token).Where(t => t is not ("FP_ALL" or "0")));
        }

        // Shorthands that only one field accepts are explained too.
        Assert.Contains(Open(target: new("force_powers")).Rows, r => r.Token == "FP_ALL" && r.IsDocumented);
    }

    [Fact]
    public void Details_UseTheEnumTextAndLevels()
    {
        var value = Templates.Enums.ForGame(GameKind.MB2).GetEnum("attributes")!.Values
            .First(v => v.Levels is { Count: > 1 } && v.MaxRank > 0);
        var entry = Open(target: new("attributes", value.Value)).Selected!;
        Assert.Equal(value.Value, entry.Token);
        Assert.Contains(value.Description!, entry.Details);
        Assert.All(value.Levels!, l => Assert.Contains(l.Effect!, entry.Details));
        Assert.Contains($"Highest rank: {value.MaxRank}", entry.Details);
    }

    [Fact]
    public void UndocumentedValues_AreShownAndCounted()
    {
        var vm = Open(target: new("saber_styles", "ss_none"));
        Assert.False(vm.Selected!.IsDocumented);
        Assert.Equal("This value has no description yet.", vm.Selected.Details);
        Assert.EndsWith("No description", vm.Selected.ToString());
        int all = vm.Rows.Count;
        int missing = vm.Rows.Count(r => !r.IsDocumented);
        Assert.Equal($"{all} values, {missing} without a description", vm.Summary);

        vm.DocumentedOnly = true;
        Assert.Equal(all - missing, vm.Rows.Count);
        Assert.True(vm.Selected!.IsDocumented);
        Assert.True(Open().Rows[0].IsDocumented);
    }

    [Fact]
    public void Search_FindsNamesBeforeExplanations()
    {
        var vm = Open(target: new("attributes"));
        vm.Filter = "FORCE block";
        Assert.NotEmpty(vm.Rows);
        Assert.All(vm.Rows, r => Assert.Contains("block", r.Label + r.Token + r.Details, StringComparison.OrdinalIgnoreCase));
        var named = vm.Rows.Select(r => new[] { "force", "block" }.All(w =>
            (r.Label + "\n" + r.Token).Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        Assert.Equal(named.OrderByDescending(n => n), named);
        Assert.Contains(false, named);
        Assert.Same(vm.Rows[0], vm.Selected);

        // The placeholder is not part of the data.
        vm.SelectedTopic = vm.Topics[0];
        vm.Filter = "no description yet";
        Assert.DoesNotContain(vm.Rows, r => !r.IsDocumented);
    }

    [Fact]
    public void Search_KeepsTheSelectionAndSuggestsOtherTopics()
    {
        var vm = Open(target: new("saber_styles", "SS_FAST"));
        var fast = vm.Selected;
        vm.Filter = "ss_fast";
        Assert.Same(fast, vm.Selected);
        vm.Filter = "cfl_";
        Assert.Empty(vm.Rows);
        Assert.Null(vm.Selected);
        Assert.StartsWith("No matches in Saber styles.", vm.Summary);
        vm.SelectedTopic = vm.Topics[0];
        Assert.All(vm.Rows, r => Assert.Equal("class_flags", r.Topic.Id));
        Assert.NotEmpty(vm.Rows);
    }

    [Fact]
    public void Target_OpensUnlistedValuesAndListsOfAnotherGame()
    {
        var vm = Open(target: new("class_flags", "cfl_custom"));
        Assert.Equal("class_flags", vm.SelectedTopic.Id);
        Assert.StartsWith("'cfl_custom' is not a listed value.", vm.Summary);
        var opened = vm.SelectedTopic;
        vm.SelectedTopic = vm.Topics[0];
        Assert.DoesNotContain("cfl_custom", vm.Summary);
        vm.SelectedTopic = opened;
        vm.Filter = "cfl_";
        Assert.DoesNotContain("cfl_custom", vm.Summary);

        // An .mbch file can be open in a Jedi Academy profile.
        var other = Open(GameKind.JA, new("attributes", "MB_ATT_BLASTER"));
        Assert.Equal("MB_ATT_BLASTER", other.Selected!.Token);
        Assert.Equal("attributes", other.SelectedTopic.Id);
    }

    [Fact]
    public void Fields_TargetTheirCurrentValueOrAnOption()
    {
        var enums = Templates.Enums.ForGame(GameKind.MB2);
        FieldViewModel Create(string type, string? enumRef, string value) => FieldViewModelFactory.Create(
            new FieldTemplate { Field = "f", Type = type, EnumRef = enumRef }, value, enums, new AssetIndex(), false, () => { });

        Assert.Equal(new("classes", "MB_CLASS_JEDI"), Create("enum", "classes", "mb_class_jedi").GlossaryTargetFor() is { } t
            ? t with { Value = t.Value!.ToUpperInvariant() } : null);
        var flags = Assert.IsType<FlagsFieldViewModel>(Create("enumFlags", "saber_styles", "SS_STAFF|SS_FAST"));
        Assert.Equal(new("saber_styles", "SS_STAFF"), flags.GlossaryTargetFor());
        Assert.Equal(new("saber_styles", "SS_FAST"), flags.GlossaryTargetFor(flags.FlagItems[1]));
        var levels = Assert.IsType<LevelsFieldViewModel>(Create("enumLevels", "force_powers", "fp_push,2"));
        Assert.Equal(new("force_powers", "FP_PUSH"), levels.GlossaryTargetFor());
        var bits = Assert.IsType<BitmaskFieldViewModel>(Create("bitmask", "classes_allowed", "6"));
        Assert.Equal(new("classes_allowed", "2"), bits.GlossaryTargetFor());
        Assert.Equal(new("classes_allowed", "4"), bits.GlossaryTargetFor(bits.Bits[2]));

        Assert.False(Create("string", null, "x").HasGlossary);
        Assert.Null(Create("string", "missing", "x").GlossaryTargetFor());
        Assert.False(flags.IsDirty);
        Assert.False(flags.IsReference);
    }
}
