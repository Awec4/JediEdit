using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M9: broken-file detection (misspelled keys, duplicated keys/blocks, invalid
/// values) and the suggested fix actions. Fixes are explicit, mutate exactly the
/// reported token(s), and keep the rest of the document byte-identical.
/// </summary>
public class FileDiagnosticsTests
{
    private static readonly EnumDataService Enums =
        new(System.IO.Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));

    private static FormatTemplate MbchTemplate() =>
        new TemplateService(System.IO.Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            Enums).FindForExtension(".mbch")!;

    private const string BrokenMbch =
        "//broken\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\"broken\"\r\n" +
        "\tclassflagsx\t\tCFL_NOPICKUPS\r\n" +
        "\tclassflags\t\tCFL_NOPICKUPS\r\n" +
        "\tweapons\t\tWP_SABER|WP_MELEE\r\n" +
        "\tweapons\t\tWP_SABER|WP_MELEE\r\n" +
        "\tMBClass\t\tMB_CLASS_SODIER\r\n" +
        "\tmodel\t\t\"kyle\"\r\n" +
        "}\r\n";

    [Fact]
    public void MisspelledKey_IsFlaggedWithRenameSuggestion()
    {
        var issues = FileDiagnosticsService.Scan(FaParser.Parse(BrokenMbch), MbchTemplate(), Enums);

        var misspelled = issues.Single(i => i.Key == "classflagsx");
        Assert.Equal(DiagnosticSeverity.Error, misspelled.Severity);
        Assert.Equal(DiagnosticFixKind.RenameKey, misspelled.FixKind);
        Assert.Equal("classflags", misspelled.Suggestion);
        Assert.Contains("did you mean", misspelled.Message);
    }

    [Fact]
    public void RenameFix_ChangesOnlyTheKey()
    {
        var document = FaParser.Parse(BrokenMbch);
        var issue = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums)
            .Single(i => i.Key == "classflagsx");

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));

        string result = document.Serialize();
        Assert.Contains("classflags\t\tCFL_NOPICKUPS", result);
        Assert.DoesNotContain("classflagsx", result);
        // The other lines keep their bytes.
        Assert.Contains("\tname\t\t\"broken\"\r\n", result);
        Assert.Contains("\tmodel\t\t\"kyle\"\r\n", result);
    }

    [Fact]
    public void UnknownKeyWithoutMatch_WarnsAndOffersRemoval()
    {
        string text = BrokenMbch.Replace("classflagsx", "zzz_mystery_key");
        var document = FaParser.Parse(text);
        var issues = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums);

        var unknown = issues.Single(i => i.Key == "zzz_mystery_key");
        Assert.Equal(DiagnosticSeverity.Warning, unknown.Severity);
        Assert.Equal(DiagnosticFixKind.RemoveKey, unknown.FixKind);
        Assert.Null(unknown.Suggestion);

        Assert.True(FileDiagnosticsService.ApplyFix(document, unknown, null));
        Assert.DoesNotContain("zzz_mystery_key", document.Serialize());
    }

    [Fact]
    public void DuplicateKey_IsFlaggedAndRemoveFixKeepsFirst()
    {
        // The class parser uses the first occurrence, so removing duplicates must keep it.
        string text = BrokenMbch.Replace(
            "\tweapons\t\tWP_SABER|WP_MELEE\r\n\tweapons\t\tWP_SABER|WP_MELEE\r\n",
            "\tweapons\t\tWP_SABER|WP_MELEE\r\n\tweapons\t\tWP_BLASTER\r\n");
        var document = FaParser.Parse(text);
        var issue = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums)
            .Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateKey);

        Assert.Equal("weapons", issue.Key);
        Assert.Contains("2 times", issue.Message);

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        string result = document.Serialize();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(result, "\tweapons\t\tWP_SABER\\|WP_MELEE\r\n"));
        Assert.DoesNotContain("WP_BLASTER", result);
    }

    [Fact]
    public void InvalidEnumValue_IsFlaggedWithCanonicalFix()
    {
        var document = FaParser.Parse(BrokenMbch);
        var issue = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums)
            .Single(i => i.Key == "MBClass" && i.Severity == DiagnosticSeverity.Error);

        Assert.Equal(DiagnosticFixKind.ApplyCanonicalValue, issue.FixKind);
        Assert.Equal("MB_CLASS_SOLDIER", issue.CanonicalValue);

        Assert.True(FileDiagnosticsService.ApplyFix(document, issue, null));
        Assert.Contains("MBClass\t\tMB_CLASS_SOLDIER", document.Serialize());
    }

    [Fact]
    public void CaseInsensitiveButValidEnumValue_ProducesNoIssue()
    {
        // The game (and validator) accept case-insensitive enum tokens; only
        // genuinely invalid tokens are flagged.
        string text = BrokenMbch.Replace("MB_CLASS_SODIER", "mb_class_soldier");
        var document = FaParser.Parse(text);

        var issues = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums);

        Assert.DoesNotContain(issues, i => i.Key == "MBClass");
    }

    [Fact]
    public void DuplicateBlock_FixTargetsTheReportedBlockInstance()
    {
        string text =
            "ClassInfo\r\n{\r\n\tname\t\t\"dup\"\r\n}\r\n" +
            "WeaponInfo0\r\n{\r\n\tWeaponToReplace\t\tWP_MELEE\r\n\tclipSiz\t\t1\r\n}\r\n" +
            "WeaponInfo0\r\n{\r\n\tWeaponToReplace\t\tWP_SABER\r\n\tclipSiz\t\t2\r\n}\r\n";
        var document = FaParser.Parse(text);
        var issues = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums);

        var renameIssue = issues.Last(i => i.FixKind == DiagnosticFixKind.RenameKey && i.Key == "clipSiz");
        Assert.Equal("clipSize", renameIssue.Suggestion);
        Assert.True(FileDiagnosticsService.ApplyFix(document, renameIssue, null));

        var blocks = document.FindBlocksByPrefix("WeaponInfo0");
        Assert.Equal(2, blocks.Count);
        Assert.Contains(blocks[0].Children.OfType<FaKeyValueToken>(), t => t.Key == "clipSiz");
        Assert.Contains(blocks[1].Children.OfType<FaKeyValueToken>(), t => t.Key == "clipSize" && t.Value == "2");
    }

    [CorpusFact]
    public void CleanCorpusFile_ProducesNoErrorIssues()
    {
        // A real shipped file must not raise hard diagnostics.
        string path = System.IO.Path.Combine(
            TestPaths.ExampleFiles, "ext_data", "MB2", "character", "Arena_anakin.mbch");
        var document = FaParser.Parse(System.IO.File.ReadAllText(path));

        var issues = FileDiagnosticsService.Scan(document, MbchTemplate(), Enums);

        Assert.DoesNotContain(issues, i => i.Severity == DiagnosticSeverity.Error);
    }

    [CorpusFact]
    public void RoundTripStaysByteStable_WhenScanOnly()
    {
        string path = System.IO.Path.Combine(
            TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch");
        string source = System.IO.File.ReadAllText(path);
        var document = FaParser.Parse(source);

        FileDiagnosticsService.Scan(document, MbchTemplate(), Enums);

        Assert.Equal(source, document.Serialize());
    }

    [Theory]
    [InlineData("", "", 0)]
    [InlineData("abc", "abc", 0)]
    [InlineData("abc", "abd", 1)]
    [InlineData("kitten", "sitting", 3)]
    public void Levenshtein_ComputesDistances(string a, string b, int expected)
    {
        Assert.Equal(expected, FileDiagnosticsService.Levenshtein(a, b));
    }
}
