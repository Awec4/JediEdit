using JediEdit.Models.Fa;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public class ClassSpecialBindingTests
{
    private static readonly EnumDataService Enums =
        new(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));

    private static List<ValidationIssue> Check(string classInfo) =>
        ClassSpecialBindings.Check(FaParser.Parse("ClassInfo\r\n{\r\n" + classInfo + "\r\n}\r\n"), Enums).ToList();

    [Theory]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_SELFEXPLODE,2", "EAS_HI_SELFEXPLODE")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes \"MB_ATT_PISTOL,1 | mb_att_barge , 1\"", "EAS_HI_BARGE")]
    // EAS_NONE or another special replaces the class default.
    [InlineData("MBClass MB_CLASS_WOOKIE\nattributes MB_ATT_BARGE,1\nspecial2 EAS_NONE", "EAS_HI_BARGE")]
    [InlineData("MBClass MB_CLASS_HERO\nattributes MB_ATT_DASH,1\nspecial2 EAS_HI_KICK", "EAS_HI_DASH")]
    // HUD keys do not bind an ability.
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_POISON_DART,1\nspecial1HUD HUD_POISONDART", "EAS_HI_POISON")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_SHOCKWAVE,1", "EAS_HI_SHOCKWAVE")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nisCustomBuild 1\nc_att_skill_3 \"MB_ATT_BARGE\"", "EAS_HI_BARGE")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nisCustomBuild 1\nc_att_21 \"MB_ATT_DASH|Dash|3,3|Text\"", "EAS_HI_DASH")]
    public void UnboundAbility_IsWarning(string classInfo, string special)
    {
        var issue = Assert.Single(Check(classInfo));
        Assert.False(issue.IsError);
        Assert.Contains(special, issue.Message);
    }

    [Theory]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_BARGE,1\nspecial4 eas_hi_barge")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_SELFEXPLODE,1\nmeleespecial2 \"EAS_HI_SELFEXPLODE\"")]
    [InlineData("MBClass mb_class_wookie\nattributes MB_ATT_BARGE,1")]
    [InlineData("MBClass MB_CLASS_DROIDEKA\nattributes MB_ATT_SHOCKWAVE,1")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_FLAMETHROWER,1\nspecial1 EAS_HI_ICE")]
    [InlineData("MBClass MB_CLASS_MANDALORIAN\nattributes MB_ATT_WRISTLASER,1|MB_ATT_FLAMETHROWER,1\nspecial2 EAS_HI_DASH")]
    [InlineData("MBClass MB_CLASS_MANDALORIAN\nattributes MB_ATT_ROCKET,1|MB_ATT_WHISTLINGBIRD,1\nspecial1 EAS_HI_WHISTLING_BIRDS")]
    // Unknown default slots, passive abilities, items and unused point-buy entries.
    [InlineData("MBClass MB_CLASS_SHOCKTROOPER\nattributes MB_ATT_DASH,1")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_ATT_CLOAK,1|MB_ATT_STAMINA,1|MB_ATT_PETCONTROL|MB_ATT_FP_SUMMON,1")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nisCustomBuild 0\nc_att_skill_3 MB_ATT_BARGE")]
    public void BoundOrIndependentAbility_HasNoWarning(string classInfo) => Assert.Empty(Check(classInfo));

    [Fact]
    public void TemplateBindings_ReferToKnownClassesAndAttributes()
    {
        var mb2 = Enums.ForGame(JediEdit.Models.Game.GameKind.MB2);
        var attributes = mb2.GetEnum("attributes")!.Values;
        var classes = mb2.GetEnum("classes")!.Values;
        var bindings = attributes.Where(v => v.SpecialBinding != null).Select(v => v.SpecialBinding!).ToList();

        Assert.Equal(18, bindings.Count);
        var specials = mb2.GetEnum("class_specials")!.Values.Select(v => v.Value).ToHashSet();
        Assert.All(bindings.SelectMany(b => b.Specials), s => Assert.Contains(s, specials));
        Assert.All(bindings.SelectMany(b => b.Unless ?? []), u =>
        {
            Assert.True(u.Class == null || classes.Any(c => c.Value == u.Class));
            Assert.True(u.Attribute == null || attributes.Any(a => a.Value == u.Attribute));
        });
        Assert.All(classes.SelectMany(c => c.DefaultSpecials ?? []), s => Assert.Contains(s, specials));
        Assert.Equal(["MB_CLASS_OPERATIVE", "MB_CLASS_SHOCKTROOPER"],
            classes.Where(c => c.DefaultSpecials == null).Select(c => c.Value));
    }

    [Fact]
    public void SpecialFields_UseEnumAndMarkIncompleteValuesWithoutRewriting()
    {
        var template = new TemplateService(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"), Enums)
            .FindForExtension(".mbch")!;
        const string raw = "ClassInfo\r\n{\r\nname x\r\nspecial1 eas_hi_dash\r\nmeleespecial2 \"EAS_HI_SBD_ZOOM\"\r\nspecial3 EAS_HI_MELEE\r\n}\r\n";
        var doc = FaParser.Parse(raw);

        for (int slot = 1; slot <= 4; slot++)
        {
            Assert.Equal("class_specials", MbchValidator.FindField(template, $"special{slot}")!.EnumRef);
            Assert.Equal("class_specials", MbchValidator.FindField(template, $"meleeSpecial{slot}")!.EnumRef);
        }

        var issue = Assert.Single(MbchValidator.Validate(doc, template, Enums, raw), i => i.IsError);
        Assert.Equal("special3", issue.Field);

        EnumFieldViewModel Editor(string key, string value) =>
            new(MbchValidator.FindField(template, key)!, value, Enums, false, () => { });
        var zoom = Editor("meleeSpecial2", "EAS_HI_SBD_ZOOM");
        Assert.EndsWith("(incomplete)", zoom.Selected!.Label);
        var dash = Editor("special1", "eas_hi_dash");
        Assert.Equal("Dash", dash.Selected!.Label);
        Assert.False(dash.Commit(doc, "ClassInfo", Enums));
        Assert.Equal(raw, doc.Serialize());
        dash.Selected = dash.Options.Single(o => o.Value == "EAS_HI_DODGE");
        Assert.True(dash.Commit(doc, "ClassInfo", Enums));
        Assert.Equal(raw.Replace("eas_hi_dash", "EAS_HI_DODGE"), doc.Serialize());
    }

    [Fact]
    public void Warning_AppearsInFormValidationAndFileDiagnostics()
    {
        string root = Path.Combine(TestPaths.RepoRoot, "Templates");
        var enums = new EnumDataService(Path.Combine(root, "enums"));
        var template = new TemplateService(Path.Combine(root, "formats"), enums).FindForExtension(".mbch")!;
        var doc = FaParser.Parse("ClassInfo\r\n{\r\nMBClass MB_CLASS_SOLDIER\r\nattributes MB_ATT_BARGE,1\r\n}\r\n");
        string before = doc.Serialize();

        Assert.Contains(MbchValidator.Validate(doc, template, enums, before),
            i => !i.IsError && i.Field == "attributes" && i.Message.Contains("EAS_HI_BARGE"));
        Assert.Contains(FileDiagnosticsService.Scan(doc, template, enums),
            i => i.Severity == DiagnosticSeverity.Warning && i.Message.Contains("EAS_HI_BARGE"));
        Assert.Equal(before, doc.Serialize());
    }
}
