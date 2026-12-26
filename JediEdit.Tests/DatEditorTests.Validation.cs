using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

public partial class DatEditorTests
{
    [Fact]
    public void Diagnostics_ScansAnonymousDatBlocksAndKeepsCommentHeaders()
    {
        const string text =
            "// keep me\r\n{\r\n\titemname\tITM_NONE\r\n\tbogus_key\t1\r\n}\r\n";
        var templates = TestApp.Templates();
        var template = templates.FindForFile("items.dat")!;
        var document = FaParser.Parse(text);

        var issue = FileDiagnosticsService.Scan(document, template, templates.Enums)
            .Single(i => i.Key == "bogus_key");
        Assert.Equal(DiagnosticFixKind.RemoveKey, issue.FixKind);

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        string result = document.Serialize();
        Assert.DoesNotContain("bogus_key", result);
        Assert.StartsWith("// keep me\r\n", result);
        Assert.Contains("\titemname\tITM_NONE\r\n", result);
    }

    [Fact]
    public void Validation_ChecksAnonymousDatBlockFields()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var document = FaParser.Parse("{\r\n\tweapontype\tWP_BOGUS\r\n\tfiretime\t99999\r\n}\r\n");

        var issues = MbchValidator.Validate(
            document, template, templates.Enums, document.Serialize());

        Assert.Contains(issues, i => i.Field.EndsWith(":weapontype", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Field.EndsWith(":firetime", StringComparison.Ordinal));
    }

    [Fact]
    public void Items_ClassNameOver31WarnsWithoutBlockingSave()
    {
        string longName = new('a', 32);
        string text =
            $"{{\r\n\titemname\tITM_NONE\r\n\tclassname\t{longName}\r\n}}\r\n";
        var templates = TestApp.Templates();
        var template = templates.FindForFile("items.dat")!;
        var document = FaParser.Parse(text);

        Assert.Empty(LoadErrorCheck.Find(document, template));
        var warning = Assert.Single(MbchValidator.Validate(
            document, template, templates.Enums, document.Serialize()),
            i => i.Field.EndsWith(":classname", StringComparison.Ordinal));
        Assert.False(warning.IsError);
        Assert.False(warning.IsMajor);
        Assert.Contains("warns above 31", warning.Message);

        var diagnostic = Assert.Single(FileDiagnosticsService.Scan(document, template, templates.Enums),
            i => i.Location.EndsWith("classname", StringComparison.Ordinal));
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.False(diagnostic.IsMajor);
    }

    [Fact]
    public void Items_MissingOrDuplicateClassNameBlocksSave()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("items.dat")!;

        var missing = FaParser.Parse("{\r\n\titemname\tITM_NONE\r\n}\r\n");
        var missingIssue = Assert.Single(LoadErrorCheck.Find(missing, template));
        Assert.Equal("block 1:classname", missingIssue.Field);
        Assert.True(missingIssue.IsError);
        Assert.True(missingIssue.IsMajor);

        var duplicate = FaParser.Parse(
            "{\r\n\titemname\tITM_NONE\r\n\tclassname\titem_same\r\n}\r\n" +
            "{\r\n\titemname\tITM_NONE\r\n\tclassname\tITEM_SAME\r\n}\r\n");
        var duplicateIssues = LoadErrorCheck.Find(duplicate, template)
            .Where(i => i.Field.EndsWith(":classname", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, duplicateIssues.Count);
        Assert.All(duplicateIssues, i =>
        {
            Assert.True(i.IsError);
            Assert.True(i.IsMajor);
            Assert.Contains("duplicated within this file", i.Message);
        });
    }

    [Fact]
    public void Weapons_WeaponClassOverflowBlocksSaveAndValidLengthsPass()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;

        string valid = $"{{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\t{new string('a', 31)}\r\n}}\r\n";
        Assert.Empty(LoadErrorCheck.Find(FaParser.Parse(valid), template));

        string overflow = $"{{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\t{new string('a', 32)}\r\n}}\r\n";
        var document = FaParser.Parse(overflow);
        var issue = Assert.Single(LoadErrorCheck.Find(document, template));
        Assert.Equal("block 1:weaponclass", issue.Field);
        Assert.True(issue.IsError);
        Assert.True(issue.IsMajor);
        Assert.Contains("32-byte allocation", issue.Message);

        var validated = MbchValidator.Validate(document, template, templates.Enums, document.Serialize());
        Assert.Single(validated, i => i.Field == "block 1:weaponclass" && i.IsError && i.IsMajor);

        var diagnostics = FileDiagnosticsService.Scan(document, template, templates.Enums);
        Assert.Single(diagnostics, i => i.Location == "block 1:weaponclass" &&
                                         i.Severity == DiagnosticSeverity.Error && i.IsMajor);
    }

    [Fact]
    public void Weapons_WeaponClassMissingDuplicateAndStockExceptions()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;

        var missing = FaParser.Parse(
            "{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\tweapon_blaster\r\n}\r\n" +
            "{\r\n\tweapontype\tWP_REPEATER\r\n}\r\n");
        Assert.Equal("block 2:weaponclass", Assert.Single(LoadErrorCheck.Find(missing, template)).Field);

        // Stock WP_NONE placeholder has no weaponclass; ammo blocks have no weaponclass either.
        var stockLike = FaParser.Parse(
            "{\r\n\tweapontype\tWP_NONE\r\n}\r\n" +
            "{\r\n\tammo\tAMMO_BLASTER\r\n\tammomax\t300\r\n}\r\n");
        Assert.Empty(LoadErrorCheck.Find(stockLike, template));

        var duplicate = FaParser.Parse(
            "{\r\n\tweapontype\tWP_BLASTER\r\n\tweaponclass\tweapon_same\r\n}\r\n" +
            "{\r\n\tweapontype\tWP_REPEATER\r\n\tweaponclass\tWEAPON_SAME\r\n}\r\n");
        var duplicateIssues = LoadErrorCheck.Find(duplicate, template)
            .Where(i => i.Field.EndsWith(":weaponclass", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, duplicateIssues.Count);
        Assert.All(duplicateIssues, i => Assert.True(i.IsMajor));

        // The stock WP_BOT_LASER block intentionally reuses weapon_bryar_pistol.
        var stockAlias = FaParser.Parse(
            "{\r\n\tweapontype\tWP_BRYAR_PISTOL\r\n\tweaponclass\tweapon_bryar_pistol\r\n}\r\n" +
            "{\r\n\tweapontype\tWP_BOT_LASER\r\n\tweaponclass\tweapon_bryar_pistol\r\n}\r\n");
        Assert.Empty(LoadErrorCheck.Find(stockAlias, template));
    }

    [Fact]
    public void RepeatedKeys_AreCheckedForLengthAndLastValueUniqueness()
    {
        var templates = TestApp.Templates();
        var weapons = templates.FindForFile("weapons.dat")!;
        foreach (string lines in new[]
                 {
                     "\tweaponclass\tok\n\tweaponclass\t" + new string('a', 40) + "\n",
                     "\tweaponclass\t" + new string('a', 40) + "\n\tweaponclass\tok\n"
                 })
        {
            var document = FaParser.Parse("{\n\tweapontype\tWP_BLASTER\n" + lines + "}\n");
            Assert.True(Assert.Single(LoadErrorCheck.Find(document, weapons)).IsMajor);
            Assert.Single(FileDiagnosticsService.Scan(document, weapons, templates.Enums), i => i.IsMajor);
        }

        var items = templates.FindForFile("items.dat")!;
        const string second = "{\n\titemname\tITM_MELEE\n\tclassname\tb\n}\n";
        Assert.Equal(2, LoadErrorCheck.Find(
            FaParser.Parse("{\n\tclassname\ta\n\tclassname\tb\n}\n" + second), items).Count);
        Assert.Empty(LoadErrorCheck.Find(
            FaParser.Parse("{\n\tclassname\tb\n\tclassname\ta\n}\n" + second), items));
    }

    [Theory]
    [InlineData("AMMO_BLASTR", "2")]
    [InlineData("ammo_blaster", "2")]
    [InlineData("AMMO_BLASTER", "2")]
    [InlineData("99", null)]
    public void AmmotypeQuickFix_WritesTheIndex(string authored, string? expected)
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var enums = templates.Enums.ForGame(GameKind.JA);
        var document = FaParser.Parse(
            "{\n\tweapontype\tWP_BLASTER\n\tweaponclass\tx\n\tammotype\t" + authored + "\n}\n");

        var issue = Assert.Single(FileDiagnosticsService.Scan(document, template, enums));
        Assert.Equal(expected, issue.CanonicalValue);
        if (expected == null) return;

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        Assert.Contains("\tammotype\t2\n", document.Serialize());
        Assert.Empty(FileDiagnosticsService.Scan(document, template, enums));
    }
}
