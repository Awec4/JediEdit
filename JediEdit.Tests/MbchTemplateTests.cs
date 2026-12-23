using System.Text.Json;
using JediEdit.Services;
using JediEdit.Tests.EnumVendoring;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// mbch.json template generation (plan §M2). The committed
/// Templates/formats/mbch.json is generated from the vendored
/// Vendor/mbii-foundry/schemas/mbch_schema.json; regenerate with JEDITEDIT_REGEN_MBCH=1.
/// </summary>
public class MbchTemplateTests
{
    private static string TemplatePath => Path.Combine(TestPaths.RepoRoot, "Templates", "formats", "mbch.json");

    [Fact]
    public void Template_ExistsAndLoads()
    {
        Assert.True(File.Exists(TemplatePath), "Templates/formats/mbch.json missing");

        var service = new TemplateService(
            Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));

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
        Assert.DoesNotContain(weaponInfo.Fields, f => f.Field == "firingAnim");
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
        Assert.Contains(template.Fields, f => f.Field == "SS_FastPerks");
        Assert.Contains(template.Fields, f => f.Field == "c_att_21" && f.Quoted && f.VisibleWhen?.Field == "isCustomBuild");
        Assert.Contains(template.Fields, f => f.Field == "c_att_exclusive");
        Assert.DoesNotContain(template.Fields, f => f.Field is "forceblocking" or "APmodifier" or "modelscale_1");
    }

    [CorpusFact]
    public void Template_CoversCorpusKeys()
    {
        var service = new TemplateService(
            Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));
        var template = service.FindForExtension(".mbch")!;

        var classInfoFields = template.Fields
            .Where(f => f.Type != "blockList")
            .Select(f => f.Field)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var weaponInfoFields = template.Fields.Single(f => f.Field == "WeaponInfo").Fields
            .Select(f => f.Field).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var forceInfoFields = template.Fields.Single(f => f.Field == "ForceInfo").Fields
            .Select(f => f.Field).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in ExampleFileLocator.FindTextFiles(TestPaths.ExampleFiles)
                     .Where(f => f.EndsWith(".mbch", StringComparison.OrdinalIgnoreCase)))
        {
            var document = JediEdit.Models.Fa.FaParser.Parse(File.ReadAllText(file));
            var classInfo = document.FindBlock("ClassInfo");
            if (classInfo == null)
            {
                continue;
            }

            foreach (var token in classInfo.Children.OfType<JediEdit.Models.Fa.FaKeyValueToken>())
            {
                if (!IsValidFaIdentifier(token.Key) || IsDescriptionLeak(token) || IsCorpusOnlyKey(token.Key))
                {
                    // Junk from broken multiline descriptions / keys the MB2
                    // class parser never reads; the raw token layer preserves
                    // them byte-exactly.
                    continue;
                }

                if (!classInfoFields.Contains(token.Key) && service.FindDynamicField(template, token.Key) == null)
                {
                    missing.Add($"ClassInfo.{token.Key} ({Path.GetFileName(file)})");
                }
            }

            foreach (var block in document.Tokens.OfType<JediEdit.Models.Fa.FaBlockToken>())
            {
                var target = block.Key.StartsWith("WeaponInfo", StringComparison.Ordinal) ? weaponInfoFields
                    : block.Key.StartsWith("ForceInfo", StringComparison.OrdinalIgnoreCase) ? forceInfoFields
                    : null;
                if (block.Key.Equals("ClassInfo", StringComparison.OrdinalIgnoreCase) || target == null)
                {
                    continue;
                }

                foreach (var token in block.Children.OfType<JediEdit.Models.Fa.FaKeyValueToken>())
                {
                    if (!IsValidFaIdentifier(token.Key) || IsCorpusOnlyKey(token.Key))
                    {
                        continue;
                    }

                    if (!target.Contains(token.Key))
                    {
                        missing.Add($"{block.Key}.{token.Key} ({Path.GetFileName(file)})");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "Keys not covered by the template:\n" + string.Join("\n", missing));
    }

    /// <summary>Valid FA identifier: letter or underscore start, letters/digits/underscores after.</summary>
    private static bool IsValidFaIdentifier(string key)
    {
        if (string.IsNullOrEmpty(key) || !(char.IsLetter(key[0]) || key[0] == '_'))
        {
            return false;
        }

        return key.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    private static readonly HashSet<string> JunkKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "model1", "skin1", "uishader1", "saber_1",
        "MB_CLASS_HERO", // stray token from a broken MBClass line
        // Corpus-only keys the Movie Battles III parser does not read.
        "forceblocking", "APmodifier", "BPmodifier", "FPMult", "health",
        "classlimit", "idleAnim", "resourceCap",
        "IsDroid",
        // Inside WeaponInfo blocks (not read by ParseWeaponOverrides).
        "firingAnim", "MissileModel2", "MissileLoop0", "MissileHitDroid",
        "OverchargeEffect", "AltChargeEffect", "AltFlashSound", "ProjSpeedModifier",
        "DroidImpact", "FleshImpact", "WallImpact", "WallImpactEnhanced",
        "WallImpactEnhanced2",
        // Valid in WeaponInfo but sometimes misplaced in ForceInfo blocks.
        "FlashSound0", "SelectSound"
    };

    private static bool IsCorpusOnlyKey(string key) =>
        JunkKeys.Contains(key) ||
        System.Text.RegularExpressions.Regex.IsMatch(
            key, @"^modelscale_\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Files with unbalanced description quotes leak prose lines into ClassInfo
    /// as fake keys ("Bounces  on surfaces, 100% more..."). Real fields never
    /// have prose values; the raw token layer keeps them byte-exact either way.
    /// </summary>
    private static bool IsDescriptionLeak(JediEdit.Models.Fa.FaKeyValueToken token)
    {
        string value = token.Value;
        return value.Contains('"') ||
               value.Contains('%') && value.Contains(' ') ||
               value.Length > 60 && value.Contains(' ');
    }

    [Fact]
    public void Regeneration_IsIdempotent()
    {
        string vendor = TestPaths.VendorDirectory;

        string outputPath = Path.Combine(Path.GetTempPath(), "jediedit-tests", "mbch-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            MbchTemplateGenerator.Generate(vendor, outputPath);
            string regenerated = File.ReadAllText(outputPath);
            string committed = File.Exists(TemplatePath) ? File.ReadAllText(TemplatePath) : string.Empty;

            Assert.True(
                Normalized(regenerated) == Normalized(committed),
                "Templates/formats/mbch.json is out of date; regenerate with JEDITEDIT_REGEN_MBCH=1.");
        }
        finally
        {
            try
            {
                File.Delete(outputPath);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>Regeneration entry point: run with JEDITEDIT_REGEN_MBCH=1.</summary>
    [Fact]
    public void VendorStep()
    {
        if (Environment.GetEnvironmentVariable("JEDITEDIT_REGEN_MBCH") != "1")
        {
            return;
        }

        string vendor = TestPaths.VendorDirectory;
        MbchTemplateGenerator.Generate(vendor, TemplatePath);
    }

    private static string Normalized(string json) =>
        JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(json));
}
