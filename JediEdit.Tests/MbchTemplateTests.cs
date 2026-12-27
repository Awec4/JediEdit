using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public class MbchTemplateTests
{
    [Fact]
    public void ResolvedTemplate_MatchesReviewedFingerprint()
    {
        var root = Path.Combine(TestPaths.RepoRoot, "Templates");
        var service = new TemplateService(Path.Combine(root, "formats"),
            new EnumDataService(Path.Combine(root, "enums")));
        var template = service.FindForExtension(".mbch")!;
        Assert.Equal(737, template.Fields.Count);
        Assert.Equal(87, template.Fields.Single(f => f.Field == "WeaponInfo").Fields.Count);
        Assert.Equal(16, template.Fields.Single(f => f.Field == "ForceInfo").Fields.Count);

        // Reviewed resolved template, including field and tab order.
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(template);
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(json));
        Assert.Equal("D0248169F63721697DF4D6C2473320589059D0735FF130E6854385852F9555E8", fingerprint);
    }

    private static string TemplatePath => Path.Combine(TestPaths.RepoRoot, "Templates", "formats", "mbch.json");

    [Fact]
    public void Template_ExistsAndLoads()
    {
        Assert.True(File.Exists(TemplatePath), "Templates/formats/mbch.json missing");

        var service = TestApp.Templates();

        var template = service.FindForExtension(".mbch");
        Assert.NotNull(template);
        Assert.Equal("file", template.EntryType);
        Assert.Equal("name", template.EntryNameField);

        Assert.True(template.Fields.Count(f => f.Type != "blockList") >= 200,
            $"expected >= 200 ClassInfo fields, got {template.Fields.Count(f => f.Type != "blockList")}");

        var titles = template.Sections.Select(s => s.Title).ToList();
        foreach (string expected in new[] { "Identity", "Model / Appearance", "Weapons", "Force Powers", "Attributes", "Class Flags", "Custom Build", "Description" })
        {
            Assert.Contains(expected, titles);
        }

        Assert.Equal(
            ["name", "MBClass", "model", "skin", "maxhealth", "maxarmor", "forcepool", "weapons", "powerEstimate"],
            template.Grid.Columns.Select(c => c.Field).ToList());

        // blockList fields exist with per-block fields.
        var weaponInfo = template.Fields.Single(f => f.Field == "WeaponInfo");
        Assert.Equal("blockList", weaponInfo.Type);
        Assert.Equal("WeaponInfo", weaponInfo.BlockName);
        Assert.Contains(weaponInfo.Fields, f => f.Field == "WeaponToReplace" && f.EnumRef == "weapons");
        Assert.True(weaponInfo.Fields.Single(f => f.Field == "WeaponName").Quoted);
        foreach (string old in new[] { "idleAnim", "firingAnim" })
            Assert.Contains("Deprecated", weaponInfo.Fields.Single(f => f.Field == old).Label);
        Assert.False(template.Fields.Single(f => f.Field == "special1").Quoted);
        var forceInfo = template.Fields.Single(f => f.Field == "ForceInfo");
        Assert.Equal("blockList", forceInfo.Type);
        Assert.Contains(forceInfo.Fields, f => f.Field == "ForceToReplace" && f.EnumRef == "force_powers");
        Assert.DoesNotContain(forceInfo.Fields, f => f.Field == "FlashSound0");

        // Code-verified types and ranges from MB2 .dll.
        Assert.Contains(template.Fields, f => f.Field == "rankModelScale" && f.Type == "string");
        Assert.Contains(template.Fields, f => f.Field == "sabercolor" && f.Type == "float");
        Assert.Contains(template.Fields, f => f.Field == "saberstyle_1" && f.Type == "enumFlags");
        Assert.Contains(template.Fields, f => f.Field == "saber1_20" && f.Type == "fileRef");
        Assert.Contains(template.Fields, f => f.Field == "userRGB_3" && f.Type == "bool");
        Assert.Contains(template.Fields, f => f.Field == "c_att_skill_44" && f.Type == "string");
        Assert.Contains(template.Fields, f => f.Field == "spinEnabled" && f.Type == "bool");
        Assert.Contains(template.Fields, f => f.Field == "petCamShader" && f.Type == "shaderRef");
        Assert.Contains(template.Fields, f => f.Field == "WP_FA3Flags");
        Assert.Equal(
            ["SS_FastPerks", "SS_MediumPerks", "SS_StrongPerks", "SS_DesannPerks", "SS_TavionPerks", "SS_DualPerks", "SS_StaffPerks"],
            template.Fields.Where(f => f.EnumRef == "saber_style_perks" && f.Type == "enumFlags").Select(f => f.Field));
        Assert.Contains(template.Fields, f => f.Field == "c_att_21" && f.Quoted && f.VisibleWhen?.Field == "isCustomBuild");
        Assert.Contains(template.Fields, f => f.Field == "c_att_exclusive");
        Assert.DoesNotContain(template.Fields, f => f.Field is "forceblocking" or "APmodifier" or "modelscale_1");
    }

    private static FormatTemplate Mbch => TestApp.Templates().FindForExtension(".mbch")!;

    [Fact]
    public void Sections_ShowEveryFieldOnceWithItsOwnLabel()
    {
        var template = Mbch;
        var shown = template.Sections.SelectMany(s => s.Fields).ToList();
        Assert.Equal(shown.Count, shown.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(template.Fields.Where(f => f.Type != "blockList").Select(f => f.Field).Order(), shown.Order());
        foreach (var fields in new[] { template.Fields }.Concat(template.Fields.Where(f => f.Type == "blockList").Select(f => f.Fields)))
            Assert.Empty(fields.GroupBy(f => f.Label).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    // Tables and parser code of the class parser in the R22.7 MB2 .dll files.
    [Theory]
    [InlineData("special1HUD", "HUD_TEMPCLOAK", true)]
    [InlineData("special2HUD", "hud_realtd", true)]
    [InlineData("special1HUD", "gfx/hud/cloak", false)]
    [InlineData("meleeMoves", "M_PUNCH|m_block", true)]
    [InlineData("meleeMoves", "M_HEADBUTT", false)]
    [InlineData("held_freeze_stacks", "15000", true)]
    [InlineData("held_freeze_stacks", "15001", false)]
    [InlineData("runForward", "BOTH_RUN1", true)]
    [InlineData("runForward", "BOTH_NOT_A_RUN", false)]
    [InlineData("petCamTint", "1, 0.5, 0, 1", true)]
    public void Values_FollowTheGameTables(string key, string value, bool accepted)
    {
        var enums = TestApp.Enums().ForGame(GameKind.MB2);
        var field = Mbch.Fields.Single(f => f.Field == key);
        Assert.Equal(accepted, MbchValidator.ValidateValue(key, value, field, enums) == null);
    }

    [Fact]
    public void SwitchesThatAreOnByDefault_StayOutOfTheFileUntilChanged()
    {
        const string raw = "ClassInfo\n{\nname \"North\"\n}\n";
        foreach (var field in new[] { Mbch.Fields.Single(f => f.Field == "spinEnabled") }
                     .Concat(Mbch.Fields.Single(f => f.Field == "WeaponInfo").Fields.Where(f => f.Field is "primFireEnabled" or "altFireEnabled")))
        {
            var doc = FaParser.Parse(raw);
            var enums = TestApp.Enums();
            var editor = Assert.IsType<BoolFieldViewModel>(FieldViewModelFactory.Create(
                field, field.Default!, enums, new AssetIndex(), false, () => { }));
            Assert.True(editor.Checked);
            Assert.False(editor.Commit(doc, "ClassInfo", enums));
            Assert.Equal(raw, doc.Serialize());
            editor.Checked = false;
            Assert.True(editor.Commit(doc, "ClassInfo", enums));
            Assert.Contains(field.Field + " 0", doc.Serialize().Replace('\t', ' '));
        }
    }
}
