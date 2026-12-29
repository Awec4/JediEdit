using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>AUD-22: connected-field relations shown as form notes. Toggling the
/// controlling field shows and clears the note, and no value is written or removed.</summary>
public class ConnectedFieldTests
{
    private static readonly EnumDataService Enums = TestApp.Enums();
    private static readonly TemplateService Templates = TestApp.Templates(Enums);

    private static (EntryFormViewModel Form, GameFile File) Open(string name, string text)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.MB2 });
        var file = new GameFile(Encoding.UTF8.GetBytes(text), name, null, name, 0);
        profile.AddFile(file);
        var template = Templates.FindForExtension(Path.GetExtension(name))!;
        var form = new EntryFormViewModel(file, template, Enums, profile.Assets, () => { }, profile: profile);
        return (form, file);
    }

    private static FieldViewModel SectionField(EntryFormViewModel form, string key) =>
        form.Sections.SelectMany(s => s.Fields).First(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static FormBlockInstanceViewModel WeaponInstance(EntryFormViewModel form, int index) =>
        form.BlockLists.Single(b => b.BlockName == "WeaponInfo").Instances[index];

    private static string Mbch(string classLines, string weaponLines = "") =>
        "ClassInfo\r\n{\r\n\tname\t\"A\"\r\n" + classLines + "}\r\n" + weaponLines;

    // ---- WeaponInfo animations --------------------------------------------------

    [Fact]
    public void Animations_WarnPerInstanceWhileOverridesAreOff()
    {
        string raw = Mbch("",
            "WeaponInfo0\r\n{\r\n\thasAnimOverrides\t0\r\n\tanimStand\tBOTH_STAND1\r\n}\r\n" +
            "WeaponInfo1\r\n{\r\n\thasAnimOverrides\t1\r\n\tanimStand\tBOTH_STAND2\r\n}\r\n");
        var (form, file) = Open("a.mbch", raw);

        var off = WeaponInstance(form, 0);
        var on = WeaponInstance(form, 1);
        var offAnim = off.Fields.Single(f => f.Key == "animStand");
        var onAnim = on.Fields.Single(f => f.Key == "animStand");
        Assert.Contains("Ignored while Custom Animations is off", offAnim.Note);
        Assert.Equal("hasAnimOverrides", offAnim.RelationTarget!.Key);
        Assert.Same(off.Fields.Single(f => f.Key == "hasAnimOverrides"), offAnim.RelationTarget);
        Assert.Equal("", onAnim.Note);

        // Toggling the switch off and on again updates only that instance.
        var gate = Assert.IsType<BoolFieldViewModel>(off.Fields.Single(f => f.Key == "hasAnimOverrides"));
        gate.Checked = true;
        Assert.Equal("", offAnim.Note);
        gate.Checked = false;
        Assert.Contains("Ignored while Custom Animations is off", offAnim.Note);
        Assert.Equal("", onAnim.Note);

        // Browsing committed nothing beyond the explicit toggle above; restoring it
        // and committing leaves every authored animation token in place.
        gate.Checked = true;
        form.Commit();
        Assert.Contains("animStand\tBOTH_STAND1", file.Document.Serialize());
        Assert.Contains("animStand\tBOTH_STAND2", file.Document.Serialize());
    }

    [Fact]
    public void Animations_WarnWhenTheSwitchIsMissingButNotWhenAnimIsEmpty()
    {
        string raw = Mbch("",
            "WeaponInfo0\r\n{\r\n\tanimStand\tBOTH_STAND1\r\n}\r\n" +
            "WeaponInfo1\r\n{\r\n\tanimReady\tBOTH_STAND2\r\n}\r\n");
        var (form, _) = Open("a.mbch", raw);
        Assert.Contains("Ignored while Custom Animations is off",
            WeaponInstance(form, 0).Fields.Single(f => f.Key == "animStand").Note);
        // No authored animation, so nothing is being ignored.
        Assert.Equal("", WeaponInstance(form, 0).Fields.Single(f => f.Key == "animReady").Note);
    }

    [Fact]
    public void Animations_NoteFollowsARawEdit()
    {
        string raw = Mbch("",
            "WeaponInfo0\r\n{\r\n\thasAnimOverrides\t0\r\n\tanimStand\tBOTH_STAND1\r\n}\r\n");
        var (form, file) = Open("a.mbch", raw);
        var anim = WeaponInstance(form, 0).Fields.Single(f => f.Key == "animStand");
        Assert.Contains("Ignored while Custom Animations is off", anim.Note);

        file.Document.SetValue("WeaponInfo0", "hasAnimOverrides", "1", quoted: false);
        form.RebuildFromDocument();
        var rebuilt = WeaponInstance(form, 0).Fields.Single(f => f.Key == "animStand");
        Assert.Equal("", rebuilt.Note);
        string before = file.Document.Serialize();
        form.Commit();
        Assert.Equal(before, file.Document.Serialize());
    }

    [Fact]
    public void TypeCharge_ShowsInheritedNoteOnlyWhenMissing()
    {
        string raw = Mbch("",
            "WeaponInfo0\r\n{\r\n}\r\n" +
            "WeaponInfo1\r\n{\r\n\ttypeCharge\t1\r\n}\r\n" +
            "WeaponInfo2\r\n{\r\n\thasAnimOverrides\t1\r\n\ttypeCharge\t2\r\n}\r\n");
        var (form, _) = Open("a.mbch", raw);

        FieldViewModel Charge(int index) => WeaponInstance(form, index).Fields.Single(f => f.Key == "typeCharge");
        Assert.Equal("Inherited from the base weapon.", Charge(0).Note);
        // Present but the animation switch is missing: the anim relation applies instead.
        Assert.Contains("Ignored while Custom Animations is off", Charge(1).Note);
        Assert.Equal("", Charge(2).Note);
    }

    // ---- Vehicle splash pair ----------------------------------------------------

    private static string Vwp(string lines) => "w1\r\n{\r\n\tname\t\"w1\"\r\n" + lines + "}\r\n";

    [Fact]
    public void Splash_PositiveDamageWithExplicitZeroRadiusNotesBothWays()
    {
        var (form, _) = Open("a.vwp", Vwp("\tsplashDamage\t10\r\n\tsplashRadius\t0\r\n"));
        var damage = SectionField(form, "splashDamage");
        var radius = SectionField(form, "splashRadius");
        Assert.Contains("no radius", radius.Note);
        Assert.Equal("splashDamage", radius.RelationTarget!.Key);
        Assert.Same(damage, radius.RelationTarget);
        Assert.Equal("", damage.Note);

        var (reverse, _) = Open("a.vwp", Vwp("\tsplashDamage\t0\r\n\tsplashRadius\t5\r\n"));
        Assert.Contains("no damage", SectionField(reverse, "splashDamage").Note);
        Assert.Equal("", SectionField(reverse, "splashRadius").Note);
    }

    [Theory]
    [InlineData("\tsplashDamage\t10\r\n")]
    [InlineData("\tsplashRadius\t0\r\n")]
    [InlineData("\tsplashDamage\t0\r\n\tsplashRadius\t0\r\n")]
    [InlineData("\tsplashDamage\t10\r\n\tsplashRadius\t5\r\n")]
    [InlineData("")]
    public void Splash_MissingOrMatchingValuesGiveNoNote(string lines)
    {
        var (form, _) = Open("a.vwp", Vwp(lines));
        Assert.Equal("", SectionField(form, "splashDamage").Note);
        Assert.Equal("", SectionField(form, "splashRadius").Note);
    }

    [Fact]
    public void Splash_NoteClearsWhenTheZeroIsEditedAway()
    {
        string raw = Vwp("\tsplashDamage\t10\r\n\tsplashRadius\t0\r\n");
        var (form, file) = Open("a.vwp", raw);
        var radius = SectionField(form, "splashRadius");
        Assert.Contains("no radius", radius.Note);
        // The note itself wrote nothing: the authored zero is still on disk.
        Assert.Equal(raw, file.Document.Serialize());
        radius.Value = "5";
        Assert.Equal("", radius.Note);
        Assert.Equal("", SectionField(form, "splashDamage").Note);
    }

    // ---- Saber second colour ------------------------------------------------------

    [Fact]
    public void SecondBladeColour_NotesWhileSecondSaberIsMissing()
    {
        string raw = Mbch("\tsabercolor\t0.6\r\n\tsaber2color\t0.7\r\n");
        var (form, file) = Open("a.mbch", raw);
        var colour = SectionField(form, "saber2color");
        Assert.Contains("No second saber", colour.Note);
        Assert.Equal("saber2", colour.RelationTarget!.Key);
        Assert.Same(SectionField(form, "saber2"), colour.RelationTarget);
        Assert.Equal("", SectionField(form, "sabercolor").Note);

        SectionField(form, "saber2").Value = "saber2.sab";
        Assert.Equal("", colour.Note);
        form.Commit();
        // The colour token itself was never removed.
        Assert.Contains("saber2color", file.Document.Serialize());
    }

    [Fact]
    public void SecondBladeColour_VariantNotesAgainstItsOwnSaber()
    {
        string raw = Mbch("\tsaber2color_1\t0.7\r\n");
        var (form, _) = Open("a.mbch", raw);
        var colour = SectionField(form, "saber2color_1");
        Assert.Contains("No second saber", colour.Note);
        Assert.Equal("saber2_1", colour.RelationTarget!.Key);
        Assert.Same(SectionField(form, "saber2_1"), colour.RelationTarget);
    }

    // ---- Rank fallbacks -----------------------------------------------------------

    [Fact]
    public void RankFallback_ShowsTheBaseValueForEachMissingRank()
    {
        string raw = Mbch("\tmaxhealth\t100\r\n\trankHealth\t120,,140\r\n");
        var (form, _) = Open("a.mbch", raw);
        var rank = SectionField(form, "rankHealth");
        Assert.Equal("Rank 2 is missing: it uses Maximum Health (100).", rank.Note);
        Assert.Equal("maxhealth", rank.RelationTarget!.Key);

        // Editing the base value updates the inherited slot.
        SectionField(form, "maxhealth").Value = "250";
        Assert.Equal("Rank 2 is missing: it uses Maximum Health (250).", rank.Note);

        rank.Value = "120,130,140";
        Assert.Equal("", rank.Note);
    }

    [Fact]
    public void RankFallback_WhenTheWholeListIsMissing()
    {
        string raw = Mbch("\tmaxhealth\t100\r\n");
        var (form, _) = Open("a.mbch", raw);
        Assert.Equal("Ranks 1, 2 and 3 are missing: they use Maximum Health (100).",
            SectionField(form, "rankHealth").Note);
    }

    [Fact]
    public void RankFallback_WithoutABaseValueNamesTheBaseField()
    {
        string raw = Mbch("\trankHealth\t120,,140\r\n");
        var (form, _) = Open("a.mbch", raw);
        Assert.Equal("Rank 2 is missing: it uses Maximum Health.",
            SectionField(form, "rankHealth").Note);
    }

    [Fact]
    public void RankFallback_JumpSwitchesToTheBaseFieldsTab()
    {
        string raw = Mbch("\tmaxhealth\t100\r\n\trankHealth\t120,,140\r\n");
        var (form, _) = Open("a.mbch", raw);
        var rank = SectionField(form, "rankHealth");
        var statsTab = form.Sections.Single(s => s.Fields.Any(f => f.Key == "maxhealth"));
        Assert.True(form.JumpToRelation(rank));
        Assert.Same(statsTab, form.SelectedTab);
    }

    [Fact]
    public void Relations_BrowsingWritesNothing()
    {
        string raw = Mbch("\tmaxhealth\t100\r\n\trankHealth\t120,,140\r\n\tsaber2color\t0.7\r\n",
            "WeaponInfo0\r\n{\r\n\tanimStand\tBOTH_STAND1\r\n}\r\n");
        var (form, file) = Open("a.mbch", raw);
        form.Commit();
        Assert.Equal(raw, file.Document.Serialize());
    }
}
