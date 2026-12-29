using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>AUD-16: every diagnostic carries a stable JE code from one catalog.
/// The form, the scan, the save check and MCP validation must agree on the
/// code for the same problem, and the documented list must match the catalog.</summary>
public sealed class DiagnosticCodeTests
{
    private static readonly EnumDataService Enums = TestApp.Enums();
    private static readonly TemplateService Templates = TestApp.Templates(Enums);
    private static readonly FormatTemplate Mbch = Templates.FindForExtension(".mbch")!;

    private static readonly Dictionary<string, string> GroupOfCode =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["1"] = "Syntax",
            ["2"] = "Structure",
            ["3"] = "Value",
            ["4"] = "Reference",
            ["5"] = "Load error",
        };

    /// <summary>The last number given out in each group. Raise it when adding a code. Never lower
    /// it: a removed code moves to <see cref="DiagnosticCodes.Retired"/>.</summary>
    private static readonly int[] LastIssued = [1011, 2014, 3037, 4025, 5013];

    [Fact]
    public void CatalogCodes_AreUniqueAndGrouped()
    {
        var entries = DiagnosticCodes.All;
        Assert.NotEmpty(entries);
        Assert.Equal(entries.Count, entries.Select(e => e.Code).Distinct(StringComparer.Ordinal).Count());

        Assert.All(entries, e => Assert.Equal(GroupOfCode[e.Code[2].ToString()], e.Group));

        foreach (var group in entries.GroupBy(e => e.Group))
        {
            Assert.All(group, e => Assert.Matches(@"^JE[1-5]\d{3}$", e.Code));
            Assert.All(group, e => Assert.False(string.IsNullOrWhiteSpace(e.Description),
                $"missing description for {e.Code}"));
        }
    }

    [Fact]
    public void IssuedCodes_StayActiveOrRetired()
    {
        var issued = LastIssued.SelectMany(last =>
            Enumerable.Range(last / 1000 * 1000 + 1, last % 1000).Select(n => $"JE{n}"));

        // A code in both lists, a reused number or a dropped code makes the lists differ.
        Assert.Equal(issued, DiagnosticCodes.All.Select(e => e.Code)
            .Concat(DiagnosticCodes.Retired).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CatalogConstants_MatchCatalogEntries()
    {
        var constants = typeof(DiagnosticCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);

        Assert.Equal(constants.Count, DiagnosticCodes.All.Count);
        Assert.All(constants, pair => Assert.Contains(pair.Value,
            DiagnosticCodes.All.Select(e => e.Code)));
    }

    [Fact]
    public void EveryCatalogCode_IsUsedOutsideTheCatalog()
    {
        string services = Path.Combine(TestPaths.RepoRoot, "Services");
        var source = new StringBuilder();
        foreach (string file in Directory.EnumerateFiles(services, "*.cs", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "DiagnosticCodes.cs")
                continue;
            source.Append(File.ReadAllText(file));
        }

        string text = source.ToString();
        foreach (var entry in DiagnosticCodes.All)
        {
            string name = typeof(DiagnosticCodes)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Single(f => f.IsLiteral && (string)f.GetRawConstantValue()! == entry.Code)
                .Name;
            Assert.Contains($"DiagnosticCodes.{name}", text);
        }
    }

    [Fact]
    public void DocumentedCodes_MatchTheCatalog()
    {
        string docs = File.ReadAllText(
            Path.Combine(TestPaths.RepoRoot, "docs", "diagnostic-codes.md"));
        var rows = Regex.Matches(docs, @"^\| (JE[1-5]\d{3}) \| (.+) \|\r?$", RegexOptions.Multiline)
            .Select(m => (Code: m.Groups[1].Value, Description: m.Groups[2].Value))
            .ToList();

        Assert.Equal(
            DiagnosticCodes.All.Select(e => (e.Code, e.Description)).ToList(),
            rows.Select(r => (r.Code, r.Description)).ToList());
    }

    private const string BlankName = "ClassInfo\n{\nname \"\"\n}\n";

    private static (EntryFormViewModel Form, GameFile File) OpenMbch(string text)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.MB2 });
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "a.mbch", null, "a.mbch", 0);
        profile.AddFile(file);
        var form = new EntryFormViewModel(file, Mbch, Enums, profile.Assets, () => { }, profile: profile);
        return (form, file);
    }

    [Fact]
    public void FormScanSaveAndMcp_GiveTheSameCodeForARequiredField()
    {
        var document = FaParser.Parse(BlankName);

        // Form path: the validator behind the form summary.
        var validated = MbchValidator.Validate(document, Mbch, Enums, document.Serialize());
        var formIssue = Assert.Single(validated, i => i.Field == "ClassInfo:name");
        Assert.Equal(DiagnosticCodes.RequiredFieldBlankOrMissing, formIssue.Code);

        var (form, file) = OpenMbch(BlankName);
        form.Commit();
        Assert.Contains(DiagnosticCodes.RequiredFieldBlankOrMissing, form.ValidationSummary);

        // Scan path: the diagnostics pane source.
        var scanned = FileDiagnosticsService.Scan(document, Mbch, Enums);
        var scanIssue = Assert.Single(scanned, i => i.Location == "ClassInfo:name");
        Assert.Equal(DiagnosticCodes.RequiredFieldBlankOrMissing, scanIssue.Code);
        Assert.Equal(DiagnosticCodes.RequiredFieldBlankOrMissing,
            new DiagnosticIssueProxy(scanIssue).Code);

        // Save path: the preflight shared by every save.
        var problems = SavePreflight.FindBlockingProblems([file], Templates);
        Assert.Contains(problems, p => p.Contains(DiagnosticCodes.RequiredFieldBlankOrMissing)
                                       && p.Contains("ClassInfo:name"));

        // MCP path: validate_assets returns the code with the message.
        var tools = new McpTools(new ProfileSettings { Kind = GameKind.MB2 }, Templates, Path.GetTempPath());
        using var result = JsonDocument.Parse(tools.Validate([new McpAsset("a.mbch", BlankName)]));
        var errors = result.RootElement.GetProperty("Errors").ToString();
        Assert.Contains(DiagnosticCodes.RequiredFieldBlankOrMissing, errors);
        Assert.Contains("ClassInfo:name", errors);
    }

    [Theory]
    [InlineData("maxhealth 100 abc", DiagnosticCodes.ValueTruncatedAtSpace)]
    [InlineData("maxhealth abc def", DiagnosticCodes.ValueTruncatedAtSpace)]
    [InlineData("maxhealth 100 maxarmor 50", DiagnosticCodes.SharedLine)]
    [InlineData("maxhealth \"100\" maxarmor 50", DiagnosticCodes.SharedLine)]
    [InlineData("model \"a \"b\" c\"", DiagnosticCodes.StrayTextAfterQuote)]
    [InlineData("maxhealth abc", DiagnosticCodes.InvalidInteger)]
    public void FormAndScan_GiveTheSameCodesForAValue(string line, string code)
    {
        var document = FaParser.Parse($"ClassInfo\n{{\nname \"a\"\n{line}\n}}\n");

        var form = MbchValidator.Validate(document, Mbch, Enums, document.Serialize());
        var scan = FileDiagnosticsService.Scan(document, Mbch, Enums);

        Assert.Contains(scan, i => i.Code == code);
        Assert.Equal(
            scan.Select(i => (i.Code, IsError: i.Severity == DiagnosticSeverity.Error)).Order(),
            form.Select(i => (i.Code, i.IsError)).Order());
    }

    [Fact]
    public void FormAndScan_ReportABraceThatTouchesAValueOnce()
    {
        var document = FaParser.Parse("ClassInfo\n{\nname \"a\"\nmaxhealth 100}\n");

        var form = MbchValidator.Validate(document, Mbch, Enums, document.Serialize());
        var scan = FileDiagnosticsService.Scan(document, Mbch, Enums);

        Assert.Single(form, i => i.Code == DiagnosticCodes.GluedClosingBrace);
        Assert.Single(scan, i => i.Code == DiagnosticCodes.GluedClosingBrace);
    }

    [Fact]
    public void ValueChecks_CarryTheirValueCodes()
    {
        var field = new FieldTemplate { Field = "maxhealth", Type = "int", Min = 0, Max = 100 };

        var below = MbchValidator.ValidateValue(field.Field, "-1", field, Enums);
        Assert.NotNull(below);
        Assert.Equal(DiagnosticCodes.RangeBelowMinimum, below.Code);

        var above = MbchValidator.ValidateValue(field.Field, "101", field, Enums);
        Assert.NotNull(above);
        Assert.Equal(DiagnosticCodes.RangeAboveMaximum, above.Code);

        var notNumber = MbchValidator.ValidateValue(field.Field, "abc", field, Enums);
        Assert.NotNull(notNumber);
        Assert.Equal(DiagnosticCodes.InvalidInteger, notNumber.Code);
    }

    [Fact]
    public void Scan_UnknownKey_UsesTheUnknownKeyCode()
    {
        var document = FaParser.Parse("ClassInfo\n{\nname \"a\"\nnosuchkey 1\n}\n");
        var issues = FileDiagnosticsService.Scan(document, Mbch, Enums);
        var issue = Assert.Single(issues, i => i.Key == "nosuchkey");
        Assert.Equal(DiagnosticCodes.UnknownKey, issue.Code);
    }
}
