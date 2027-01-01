using System.Globalization;
using System.Text;
using System.Text.Json;
using JediEdit.Services;
using JediEdit.ViewModels;
using Microsoft.VisualBasic.FileIO;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private static List<Dictionary<string, string>> CsvRows(byte[] data)
    {
        using var csv = new TextFieldParser(new MemoryStream(data), new UTF8Encoding(false, true))
            { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        csv.SetDelimiters(",");
        var header = csv.ReadFields()!;
        var rows = new List<Dictionary<string, string>>();
        while (!csv.EndOfData)
        {
            var fields = csv.ReadFields()!;
            Assert.Equal(header.Length, fields.Length);
            rows.Add(header.Zip(fields).ToDictionary(p => p.First, p => p.Second));
        }
        return rows;
    }

    [Fact]
    public void StatisticsExportRoundTripsAcrossLocalesWithMissingDataAndStableOrdering()
    {
        const string path = "models/é,\"quoted\".glm";
        Pack("models.pk3", (path, ModelFixtures.TwoLevels()));
        var file = new StatisticsInventory(_profile, Token).Select().Files.Single();
        var measured = AssetStatistics.Measure(file, Token) with { Role = "player, \"red\"" };
        var peers = Enumerable.Range(1, 20).Select(i => new AssetMeasurements(
            new(file.Member with { Source = $"peer{i}.pk3" }, true),
            [new("size", MeasurementUnit.Bytes, i)], []) { Role = measured.Role }).ToArray();
        var comparison = AssetStatistics.Compare(peers, [measured]);
        var inventory = new StatisticsSelection([file], [new("missing.pk3", 3)], ["Incomplete scan"]);
        const string selection = "models/**, \"red\"";
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var first = StatisticsExport.Create(selection, inventory, peers, comparison);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var second = StatisticsExport.Create(selection, inventory, peers.Reverse(), comparison);
            Assert.Equal(first.Json(), second.Json());
            Assert.Equal(first.Csv(), second.Csv());
            var parsed = JsonSerializer.Deserialize<StatisticsExport>(second.Json())!;
            Assert.Equal(1, parsed.Version);
            Assert.False(parsed.Complete);
            Assert.Equal(first.Rows.ToArray(), parsed.Rows.ToArray());
            Assert.Contains(parsed.Rows, r => r.Kind == "issue" && r.Source == "missing.pk3" && r.Member == 3);
            Assert.Contains(parsed.Rows, r => r.Scope == "Surface" && r.Surface == 1 && r.Level == 1);
            var result = new StatisticsResult(parsed.Rows.Single(r => r.Kind == "summary" && r.Metric == "size")
                with { Value = 1234.5m }, null, false);
            Assert.Equal("1,234.50", result.Value);
            Assert.Contains("median 10.5", result.Details);
            var csv = CsvRows(second.Csv());
            Assert.Equal(parsed.Rows.Count, csv.Count);
            Assert.All(csv, row => Assert.Equal(selection, row["Selection"]));
            var summary = Assert.Single(csv, row => row["Kind"] == "summary" && row["Metric"] == "size");
            Assert.Equal(path, summary["Path"]);
            Assert.Equal(measured.Role, summary["Role"]);
            Assert.Equal("10.5", summary["Median"]);
            Assert.Equal("19", summary["Threshold"]);
            Assert.Equal("Bytes", summary["Unit"]);
            Assert.Equal("95", summary["Percentile"]);
            Assert.Equal("20", summary["Minimum"]);
            Assert.Contains(csv, row => row["Kind"] == "comparison" && row["Result"] == "Inconclusive" &&
                row["Metric"] == "vertices" && row["Median"] == "" && row["Value"] == "9");
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public async Task UsageExportsEveryMemberAndCoverageIncludingDuplicatesAndEscapesSpreadsheetFormulas()
    {
        _profile.Settings.Name = "=unsafe,\"profile\"";
        Pack("a.pk3", ("a.skin", "body,gfx/used\n"u8.ToArray()), ("gfx/used.png", [1, 2]),
            ("gfx/unused.png", []), ("gfx/unused.png", [1]), ("@hidden.txt", []), ("models/players/test/head.jpg", []));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        var report = await browser.UsageReportAsync(Token);
        Assert.True(report.Complete);
        Assert.Equal(_profile.Settings.Id, report.ProfileId);
        Assert.Equal(6, report.Files.Length);
        Assert.Equal([2, 3], report.Files.Where(f => f.Path == "gfx/unused.png").Select(f => f.Member!.Value));
        var used = report.Files.Single(f => f.Path == "gfx/used.png");
        Assert.True(used.References > 0);
        Assert.Equal(2, used.Bytes);
        Assert.False(used.Flagged);
        Assert.Contains(used.Evidence, text => text.Contains("a.skin"));
        Assert.Contains(report.Files, f => f.Exclusions.Length != 0 && !f.Flagged);
        Assert.Contains(report.Coverage, i => i.Path == "a.skin" && i.Outcome == "Scanned");
        using var data = new MemoryStream(Encoding.UTF8.GetBytes(report.Json()));
        var restored = AssetUsageReport.Read(data);
        Assert.Equal(report.Json(), restored.Json());
        Assert.Empty(report.Compare(restored).Changes);
        var rows = CsvRows(Encoding.UTF8.GetBytes(report.Csv()));
        Assert.All(rows, r => Assert.Equal("'=unsafe,\"profile\"", r["Profile"]));
        Assert.Contains(rows, r => r["Path"] == "'@hidden.txt");
        Assert.Contains(rows, r => r["Kind"] == "asset" && r["Evidence"].Contains("a.skin"));
        Assert.Contains(rows, r => r["Kind"] == "coverage" && r["Outcome"] == "Scanned");
        Assert.Equal(report.Coverage.Length + report.Files.Length, rows.Count);
        using var bad = new MemoryStream("{\"Version\":2}"u8.ToArray());
        Assert.Throws<InvalidDataException>(() => AssetUsageReport.Read(bad));
    }

    [Fact]
    public void UsageComparisonSeparatesInventoryAndFindingsAndQualifiesIncompleteOrChangedRules()
    {
        static UsageFile FileRow(string name, int index, bool flagged) =>
            new("pack.pk3", index, name, 1, flagged, flagged ? [] : ["used"], []);
        var baseline = new AssetUsageReport(1, null, "first", new("JA", false, 1024, 1), true,
            [FileRow("removed", 0, true), FileRow("same", 1, true), FileRow("same", 2, false)],
            [new("pack.pk3", 4, "test.skin", "Scanned", "")]);
        var next = baseline with
        {
            Profile = "next",
            Files = [FileRow("same", 0, false), FileRow("same", 1, true), FileRow("new", 2, true)]
        };
        var result = next.Compare(baseline);
        Assert.Equal(4, result.Changes.Count);
        Assert.Contains("1 newly flagged · 1 resolved · 1 added · 1 removed", result.Summary);
        var incomplete = baseline with { Complete = false, Coverage = [new("pack.pk3", 4, "test.skin", "Failed", "missing")] };
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(incomplete.Json()));
        var uncertain = next.Compare(AssetUsageReport.Read(input));
        Assert.Contains("0 newly flagged · 0 resolved", uncertain.Summary);
        Assert.Contains("2 to review", uncertain.Summary);
        Assert.Contains(uncertain.Changes, c => c.Contains("Previous coverage") && c.Contains("Failed"));
        var rules = (next with { Rules = next.Rules with { IncludePlayers = true } }).Compare(baseline);
        Assert.Contains(rules.Changes, c => c.StartsWith("Rules changed"));
        Assert.Contains("2 to review", rules.Summary);
    }
}
