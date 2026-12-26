using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class MbchTemplateTests
{
    [Fact]
    public void ResolvedTemplate_MatchesOriginalInlineSchema()
    {
        var root = Path.Combine(TestPaths.RepoRoot, "Templates");
        var service = new TemplateService(Path.Combine(root, "formats"),
            new EnumDataService(Path.Combine(root, "enums")));
        var template = service.FindForExtension(".mbch")!;
        Assert.Equal(736, template.Fields.Count);
        Assert.Equal(87, template.Fields.Single(f => f.Field == "WeaponInfo").Fields.Count);
        Assert.Equal(16, template.Fields.Single(f => f.Field == "ForceInfo").Fields.Count);

        // Reviewed resolved template, including field and tab order.
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(template);
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(json));
        Assert.Equal("2BEE8E4D6E71D027CCC5F2D1A1D22E877F7E0C56BAC0EA8F8BB60DEB65112B7C", fingerprint);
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

        // Comprehensive field list per the plan.
        Assert.True(template.Fields.Count(f => f.Type != "blockList") >= 200,
            $"expected >= 200 ClassInfo fields, got {template.Fields.Count(f => f.Type != "blockList")}");

        // Plan's form tabs are present.
        var titles = template.Sections.Select(s => s.Title).ToList();
        foreach (string expected in new[] { "Identity", "Model / Appearance", "Weapons", "Force Powers", "Attributes", "Class Flags", "Custom Build", "Description" })
        {
            Assert.Contains(expected, titles);
        }

        // Grid columns per plan §M2.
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

        // Code-verified types and ranges from Movie Battles III bg_saga.c.
        Assert.Contains(template.Fields, f => f.Field == "rankModelScale" && f.Type == "string");
        Assert.Contains(template.Fields, f => f.Field == "sabercolor" && f.Type == "float");
        Assert.Contains(template.Fields, f => f.Field == "saberstyle_1" && f.Type == "enumFlags");
        Assert.Contains(template.Fields, f => f.Field == "saber1_20" && f.Type == "fileRef");
        Assert.Contains(template.Fields, f => f.Field == "userRGB_3" && f.Type == "int");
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
}
