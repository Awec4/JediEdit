using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using ModelContextProtocol;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private static byte[] Image(int width) => GameImageDecoder.EncodePng(width, 2, new byte[width * 8]);

    [Fact]
    public void StatisticsCommandLineMatchesSelectionsAndKeepsJsonClean()
    {
        var archive = Pack("stats.pk3", ("icons/a.png", Image(2)), ("icons/more/b.png", Image(3)), ("other.png", Image(6)));
        var store = WriteText("profiles.json", JsonSerializer.Serialize(new[] { new ProfileSettings { Name = "P", Pk3Paths = [archive] } }));
        var candidate = Loose("candidate.png", Image(4));
        string Run(int expected, params string[] options)
        {
            using var output = new StringWriter();
            int exit = CommandLine.Run(["--stats", "P", .. options], output, store);
            Assert.True(exit == expected, output.ToString());
            return output.ToString();
        }

        string[] query = ["--role", "icons", "--percentile", "50", "--minimum", "2", "--candidate", candidate.Source, "--json"];
        var files = JsonSerializer.Deserialize<StatisticsExport>(Run(0, ["--file", "icons/a.png", "--file", "icons/more/b.png", ..query]))!;
        var glob = JsonSerializer.Deserialize<StatisticsExport>(Run(0, ["--glob", "icons/**/*.png", "--glob", "icons/a.*", ..query]))!;
        Assert.Equal(files.Rows.ToArray(), glob.Rows);
        var check = Assert.Single(files.Rows, r => r.Kind == "comparison" && r.Metric == "width");
        Assert.Equal("icons", check.Role);
        Assert.Equal(2, check.Summary!.Count);
        Assert.Equal(2, check.Summary.Threshold);
        Assert.Equal("AboveGuideline", check.Result);
        Assert.Contains("median=", Run(0, "--extension", "png"));
        Assert.Contains(CsvRows(Encoding.UTF8.GetBytes(Run(0, "--csv"))), row => row["Kind"] == "population");
        foreach (string[] invalid in new string[][] { ["--percentile", "0"], ["--minimum", "-1"], ["--csv"],
                     ["--file", "other.png", "--glob", "**"], ["--detail", "bad"], ["--skin", "../outside.skin"],
                     ["--file", "missing"], ["--file"], ["--role", "a", "--role", "b"] })
        {
            using var error = JsonDocument.Parse(Run(2, [.. invalid, "--json"]));
            Assert.Equal(2, error.RootElement.GetProperty("exitCode").GetInt32());
        }
        Assert.Contains("z.png", Run(2, "--file", "icons/a.png", "--file", "z.png", "--file", "a.png"));
        using var help = new StringWriter();
        Assert.Equal(0, CommandLine.Run(["--stats", "--help"], help));
        Assert.Contains("--minimum", help.ToString());
    }

    [Fact]
    public async Task StatisticsLabelsWinnersShadowsAndLocalCandidatesInBothLocalInterfaces()
    {
        string first = Pack("first.pk3", ("gfx/icon.png", Image(1)));
        string last = Pack("last.pk3", ("gfx/icon.png", Image(2)));
        string candidate = Loose("candidate.png", Image(3)).Source;
        var store = WriteText("profiles.json", JsonSerializer.Serialize(new[]
        {
            new ProfileSettings { Name = "P", Pk3Paths = [first, last] }
        }));
        using var output = new StringWriter();
        Assert.Equal(0, CommandLine.Run(["--stats", "P", "--all-copies", "--candidate", candidate], output, store));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.SelectedRows.Clear();
        foreach (var row in browser.Rows) browser.SelectedRows.Add(row);
        var model = browser.Statistics();
        Assert.Equal("2 selected · 2 filter matches", model.Scope);
        model.Candidate = candidate;
        await model.ScanAsync(true, Token);
        foreach (string label in new[] { "Winner", "Shadowed", "Candidate" })
        {
            Assert.Contains(label, output.ToString());
            Assert.Contains(model.Rows, r => r.Origin.StartsWith(label, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void StatisticsMcpPagesWholePopulationWithOpaqueIdentitiesAndFailureCoverage()
    {
        string path = Pack("stats.pk3", ("a.png", Image(2)), ("b.png", Image(4)), ("broken.gla", [1, 2]));
        var tools = new McpTools(new ProfileSettings { Pk3Paths = [path] }, TestApp.Templates(), _dir);
        var tool = Assert.Single(McpHost.Options(tools).ToolCollection!, t => t.ProtocolTool.Name == "asset_statistics");
        Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
        JsonElement Page(int offset, int limit)
        {
            string response = tools.Statistics(glob: "*.png", offset: offset, limit: limit, cancellation: Token);
            Assert.True(response.Length <= 16384);
            Assert.DoesNotContain(Path.GetFileName(_dir), response);
            using var document = JsonDocument.Parse(response);
            return document.RootElement.Clone();
        }
        var first = Page(0, 9);
        Assert.True(first.GetProperty("complete").GetBoolean());
        Assert.True(first.GetProperty("more").GetBoolean());
        var second = Page(first.GetProperty("nextOffset").GetInt32(), 9);
        Assert.False(second.GetProperty("more").GetBoolean());
        var rows = first.GetProperty("rows").EnumerateArray().Concat(second.GetProperty("rows").EnumerateArray()).ToArray();
        Assert.Equal(Page(0, 100).GetProperty("rows").EnumerateArray().Select(r => r.GetRawText()), rows.Select(r => r.GetRawText()));
        Assert.Equal(2, rows[0].GetProperty("summary").GetProperty("count").GetInt32());
        int id = rows.First(r => r.TryGetProperty("id", out _)).GetProperty("id").GetInt32();
        using var result = JsonDocument.Parse(tools.Statistics(extension: "png", candidateIds: [id], minimum: 1, cancellation: Token));
        Assert.Equal(1, result.RootElement.GetProperty("peerCount").GetInt32());
        using var failed = JsonDocument.Parse(tools.Statistics(extension: ".gla", cancellation: Token));
        Assert.False(failed.RootElement.GetProperty("complete").GetBoolean());
        Assert.False(failed.RootElement.GetProperty("more").GetBoolean());
        Assert.Contains(failed.RootElement.GetProperty("rows").EnumerateArray(), r => r.GetProperty("kind").GetString() == "issue");
        Assert.Throws<McpException>(() => tools.Statistics(glob: path, cancellation: Token));
        Assert.Throws<McpException>(() => tools.Statistics(glob: "../outside", cancellation: Token));
        Assert.Throws<McpException>(() => tools.Statistics(ids: [-1], cancellation: Token));
        Assert.Throws<McpException>(() => tools.Statistics(skinId: id, cancellation: Token));
        Assert.Throws<OperationCanceledException>(() => tools.Statistics(cancellation: new CancellationToken(true)));
    }

    [Fact]
    public void StatisticsMcpLimitsLargePagesWithoutLosingRowsOrTreatingPagingAsFailure()
    {
        var path = Pack("batch.pk3", Enumerable.Range(1, 15)
            .Select(i => ($"icons/{new string('a', 100)}{i}.png", Image(i))).ToArray());
        var tools = new McpTools(new ProfileSettings { Pk3Paths = [path] }, TestApp.Templates(), _dir);
        int offset = 0;
        var seen = new HashSet<int>();
        while (true)
        {
            string data = tools.Statistics(offset: offset, limit: 100, cancellation: Token);
            Assert.True(data.Length <= 16384);
            using var page = JsonDocument.Parse(data);
            var root = page.RootElement;
            Assert.True(root.GetProperty("complete").GetBoolean());
            var rows = root.GetProperty("rows");
            if (offset == 0) Assert.True(rows.GetArrayLength() < root.GetProperty("total").GetInt32());
            foreach (var row in rows.EnumerateArray())
                if (row.GetProperty("kind").GetString() == "selection") Assert.True(seen.Add(row.GetProperty("id").GetInt32()));
            offset += rows.GetArrayLength();
            if (!root.GetProperty("more").GetBoolean())
            {
                Assert.Equal(root.GetProperty("total").GetInt32(), offset);
                break;
            }
            Assert.Equal(offset, root.GetProperty("nextOffset").GetInt32());
        }
        Assert.Equal(15, seen.Count);
    }

    [Fact]
    public void StatisticsBaselineRetainsMeasurementsWithoutReadingSourcesAndReportsReleaseChanges()
    {
        string source = Pack("a.pk3", ("a.png", Image(2)), ("removed.png", Image(3)));
        StatisticsBaseline Snapshot(string release, StatisticsSelection selection) => StatisticsBaseline.Create("Icons",
            GameKind.JA, release, AssetStatistics.Run(_profile, selection, "*.png", [], new("UI", 90, 1), Token));
        var original = Snapshot("1", new StatisticsInventory(_profile, Token).Select());
        string path = Path.Combine(_dir, "baseline.json");
        original.Save(path);
        Pack("z.pk3", ("a.png", Image(2)), ("added.png", Image(9)));
        var selection = new StatisticsInventory(_profile, Token).Select();
        var current = Snapshot("2", selection with { Files = selection.Files.Where(f => f.Member.GamePath != "removed.png").ToArray() });
        Assert.ThrowsAny<IOException>(() => current.Save(path));
        File.Move(source, source + ".offline");
        using var input = File.OpenRead(path);
        var reloaded = StatisticsBaseline.Read(input);
        Assert.Equal(original.Rows.ToArray(), reloaded.Rows);
        Assert.Equal(original.Options, reloaded.Options);
        Assert.Equal("1", reloaded.Release);
        var comparison = current.Compare(reloaded);
        Assert.Contains(new BaselineChange("Added", "added.png", "UI"), comparison.Changes);
        Assert.Contains(new BaselineChange("Removed", "removed.png", "UI"), comparison.Changes);
        Assert.Contains(new BaselineChange("Changed", "a.png", "UI"), comparison.Changes);
        Assert.Equal(6, Assert.Single(comparison.Deltas, d => d.Metric == "width").Threshold);
        Assert.Throws<InvalidDataException>(() => current.Compare(reloaded with { Game = "MB2" }));
        using var unknown = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(original with { Version = 2 }));
        Assert.Throws<InvalidDataException>(() => StatisticsBaseline.Read(unknown));
        var invalid = reloaded with { Rows = reloaded.Rows.Select(r => r.Unit == "Pixels" ? r with { Unit = "Bytes" } : r).ToArray() };
        Assert.Throws<InvalidDataException>(() => current.Compare(invalid));
    }

    [Fact]
    public async Task StatisticsBrowserClearsStaleResultsAndKeepsDetailAndPackageRowsSeparate()
    {
        Pack("stats.pk3", ("models/a.glm", ModelFixtures.TwoLevels()), ("models/b.glm", ModelFixtures.TwoLevels()),
            ("models/a.skin", "body,*off\n"u8.ToArray()));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.Filter = ".glm";
        browser.ApplyFilter();
        var model = browser.Statistics(browser.Rows);
        model.Detail = "all";
        model.Skin = "models/a.skin";
        model.Candidate = Loose("candidate.glm", ModelFixtures.TwoLevels()).Source;
        await model.ScanAsync(false, Token);
        Assert.Contains(model.Rows, r => r.Row.Kind == "comparison");
        Assert.Contains(model.Rows, r => r.Row.Scope == "Surface" && r.Row.Level == 1);
        Assert.Contains(model.Rows, r => r.Row.Scope == "Package");
        Assert.Contains(model.Rows, r => r.Row.Scope == "File" && r.Row.Level == null);
        model.Sort = "Largest value";
        Assert.Equal(model.Rows.Max(r => r.Row.Value), model.Rows.First().Row.Value);
        Assert.Empty(_profile.LooseSources);
        await model.ScanAsync(true, new CancellationToken(true));
        Assert.False(model.CanExport);
        Assert.Empty(model.Rows);
        Assert.Null(model.Selected);
        Assert.Contains("cancelled", model.Status);
        browser.Filter = "nothing";
        browser.ApplyFilter();
        var empty = browser.Statistics([]);
        await empty.ScanAsync(true, Token);
        Assert.Empty(empty.Rows);
        Assert.Equal("No matching files.", empty.Status);
    }
}
