using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public class WeaponFlagsTests
{
    private static readonly EnumDataService Enums = TestApp.Enums();
    private static readonly FormatTemplate Template = TestApp.Templates(Enums).FindForExtension(".mbch")!;

    // Keys and names from the string table of jampgamex86.dll in the R22.7 MBII.pk3.
    private const string GameKeys =
        "WP_StunBatonFlags WP_MeleeFlags WP_SaberFlags WP_WelderFlags WP_BlasterPistolFlags WP_ClonePistolFlags " +
        "WP_MandoPistolFlags WP_HeavyPistolFlags WP_BryarOldFlags WP_BlasterFlags WP_DCCarbineFlags WP_cr2Flags " +
        "WP_E22Flags WP_DLT19Flags WP_BowcasterFlags WP_RepeaterFlags WP_CloneRifleFlags WP_t21Flags WP_sbdFlags " +
        "WP_ThrowerFlags WP_MinigunFlags WP_DEMP2Flags WP_TradBowcasterFlags WP_fa3Flags WP_CR1Flags " +
        "WP_ConcussionFlags WP_ShotgunFlags WP_FlechetteFlags WP_a280Flags WP_dlt20aFlags WP_m5Flags WP_ee3Flags " +
        "WP_ee4Flags WP_RocketLauncherFlags WP_plx1Flags WP_EqualizerFlags WP_MIRVFlags WP_MGLFlags WP_UGLFlags " +
        "WP_ImpactNadeFlags WP_RockNadeFlags WP_FragNadeFlags WP_ConcNadeFlags WP_RealTDFlags WP_ThermalFlags " +
        "WP_FireNadeFlags WP_PulseNadeFlags WP_GasNadeFlags WP_SonicNadeFlags WP_CryoNadeFlags WP_GlopNadeFlags " +
        "WP_FlashNadeFlags WP_SmokeNadeFlags WP_BactaBombFlags WP_AdhesiveNadeFlags WP_ProtonNadeFlags " +
        "WP_TripMineFlags WP_DetPackFlags WP_DisruptorFlags WP_WeldPulseFlags WP_WeldBeamFlags WP_AmbanFlags " +
        "WP_projFlags WP_cyclerFlags AB_WLaserFlags AB_WBirdsFlags AB_RocketFlags AB_TDartFlags AB_PDartFlags " +
        "AB_FLightningFlags AB_GHookFlags AB_FRepulseFlags";

    private const string GameFlags =
        "HELD_HEAL HELD_AMMOREGEN HELD_SPEED HELD_SLOW HELD_HIGHDAMAGE HELD_LOWDAMAGE HELD_KNOCKDOWN " +
        "HELD_SOFTKNOCKDOWN HELD_POISON HELD_FLAME HELD_PULSE HELD_EXPLOSIVE HELD_KNOCKBACK " +
        "HELD_KNOCKDOWNRESISTANCE HELD_DAMAGERESISTANCE HELD_DAMAGEVULNERABLE HELD_FORCEREGEN HELD_FORCEEATER " +
        "HELD_ALTRELOAD HELD_SLOWPROJ HELD_DISRUPTIFY HELD_SONIC HELD_STUN HELD_FREEZE HELD_IGNOREBLOCK " +
        "HELD_TRACKING HELD_LIFT HELD_SLIPPERY HELD_DISARM HELD_PULL HELD_CRIPPLE HELD_FORCEFOCUS " +
        "HELD_LIFESTEAL HELD_FLASH HELD_BACTA HELD_NODISARM";

    [Fact]
    public void FieldsAndValues_MatchGameTables()
    {
        var fields = Template.Fields.Where(f => f.EnumRef == "weapon_flags").ToList();
        Assert.Equal(GameKeys.Split(' ').Order(StringComparer.OrdinalIgnoreCase),
            fields.Select(f => f.Field).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        Assert.All(fields, f => Assert.True(f is { Type: "enumFlags", Collapsible: true }));
        Assert.Equal(fields.Select(f => f.Field), Template.Sections.Single(s => s.Title == "Weapon Flags").Fields);

        var values = Enums.ForGame(GameKind.MB2).GetEnum("weapon_flags")!.Values;
        Assert.Equal(GameFlags.Split(' ').Order(), values.Select(v => v.Value).Order());
        Assert.All(values, v => Assert.False(string.IsNullOrWhiteSpace(v.Description)));
    }

    [Fact]
    public void WeaponKeys_UseTheLabelsOfTheWeaponsList()
    {
        var weapons = Enums.ForGame(GameKind.MB2).GetEnum("weapons")!.Values.ToDictionary(v => v.Value, v => v.Label);
        var fields = Template.Fields.Where(f => f.EnumRef == "weapon_flags" && f.Field.StartsWith("WP_", StringComparison.Ordinal)).ToList();
        Assert.Equal(64, fields.Count);
        Assert.All(fields, f => Assert.Equal(
            weapons[System.Text.RegularExpressions.Regex.Match(f.Description!, @"\bWP_\w+").Value], f.Label));
    }

    [Theory]
    [InlineData("wp_CYCLERflags", "held_speed | HELD_STUN", null)]
    [InlineData("AB_WLaserFlags", "0", null)]
    [InlineData("WP_CyclerFlags", "HELD_FASTRELOAD", "HELD_FASTRELOAD")]
    [InlineData("WP_WlaserFlags", "HELD_TYPO", "HELD_TYPO")]
    public void Validator_ChecksFlagNames(string key, string value, string? reported)
    {
        string text = $"ClassInfo\n{{\nname \"x\"\n{key} \"{value}\"\n}}\n";
        var issues = MbchValidator.Validate(FaParser.Parse(text), Template, Enums, text)
            .Where(i => i.Field.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
        if (reported == null)
            Assert.Empty(issues);
        else
            Assert.Contains(reported, Assert.Single(issues).Message);
    }

    [Fact]
    public void CollapsedEditor_ExpandsWithoutDirtyingAndKeepsAuthoredOrder()
    {
        var field = Template.Fields.Single(f => f.Field == "WP_CyclerFlags");
        var editor = new FlagsFieldViewModel(field, "held_stun | custom|HELD_FORCEEATER", Enums, false, () => { });
        Assert.Empty(editor.VisibleFlagItems);
        Assert.Equal("Stagger, custom, Force Eater (incomplete)", editor.Summary);

        editor.IsExpanded = true;
        Assert.Same(editor.FlagItems, editor.VisibleFlagItems);
        editor.IsExpanded = false;
        Assert.Empty(editor.VisibleFlagItems);
        Assert.False(editor.IsDirty);

        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        editor.FlagItems.Single(f => f.Value == "HELD_SPEED").IsChecked = true;
        Assert.True(editor.IsDirty);
        Assert.Equal("HELD_STUN|custom|HELD_FORCEEATER|HELD_SPEED", editor.Value);
        Assert.Contains(nameof(FlagsFieldViewModel.Summary), changed);

        var classFlags = new FieldTemplate { Field = "classflags", Type = "enumFlags", EnumRef = "class_flags" };
        Assert.NotEmpty(new FlagsFieldViewModel(classFlags, "", Enums, false, () => { }).VisibleFlagItems);
    }
}
