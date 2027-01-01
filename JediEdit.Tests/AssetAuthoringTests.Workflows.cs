using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using ModelContextProtocol;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private string StatsCli(string store, int expected, params string[] arguments)
    {
        using var output = new StringWriter();
        int exit = CommandLine.Run(["--stats", "P", "--json", .. arguments], output, store);
        Assert.True(exit == expected, output.ToString());
        return output.ToString();
    }

    [Fact]
    public void SavedThresholdsAreAdvisoryUntilRequestedAndErrorsTakePriority()
    {
        string archive = Pack("release.pk3", ("a.png", Image(2)));
        string store = WriteText("profiles.json", JsonSerializer.Serialize(new[] { new ProfileSettings { Name = "P", Pk3Paths = [archive] } }));
        string path = Path.Combine(_dir, "baseline.json");
        string[] save = ["--save-baseline", path, "--name", "Icons", "--release", "1", "--minimum", "1"];
        StatsCli(store, 0, save);
        var snapshot = StatisticsBaseline.Load(path);
        Assert.Equal("profile", snapshot.Selection);
        Assert.DoesNotContain(Path.GetFileName(_dir), File.ReadAllText(path));
        var width = Assert.Single(snapshot.Rows, r => r.Kind == "population" && r.Metric == "width");
        foreach (var invalid in new[] { width.Summary! with { Median = -1 }, width.Summary! with { Threshold = 0 },
                     width.Summary! with { P90 = 1 }, width.Summary! with { Count = 2 } })
        {
            var altered = snapshot with { Rows = snapshot.Rows.Select(r => r == width ? r with { Summary = invalid } : r).ToArray() };
            using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(altered));
            Assert.Throws<InvalidDataException>(() => StatisticsBaseline.Read(stream));
        }
        using (var large = File.Create(Path.Combine(_dir, "oversize.json")))
        {
            large.SetLength(128L * FileSizeLimits.MiB + 1);
            Assert.Contains("128 MiB", Assert.Throws<InvalidDataException>(() => StatisticsBaseline.Read(large)).Message);
        }
        StatsCli(store, 2, save);
        string pass = Loose("pass.png", Image(2)).Source;
        string fail = Loose("fail.png", Image(9)).Source;
        string bad = Loose("bad.png", [1, 2]).Source;
        string[] check = ["--baseline", path, "--fail-on-exceed", "--candidate"];
        string sparse = Path.Combine(_dir, "sparse.json");
        StatsCli(store, 0, "--save-baseline", sparse, "--name", "Sparse", "--release", "1");
        File.Move(archive, archive + ".moved");
        Assert.Contains("Insufficient peers", StatsCli(store, 2, "--baseline", sparse, "--fail-on-exceed", "--candidate", fail));
        StatsCli(store, 0, "--baseline", path, "--candidate", fail);
        StatsCli(store, 0, [.. check, pass]);
        Assert.Contains("AboveGuideline", StatsCli(store, 1, [.. check, fail]));
        var mixed = JsonSerializer.Deserialize<StatisticsExport>(StatsCli(store, 2, [.. check, fail, "--candidate", bad]))!;
        Assert.Equal(2, mixed.ExitCode);
        Assert.Contains(mixed.Rows, r => r.Kind == "issue");
        Assert.Contains(mixed.Rows, r => r.Result == "AboveGuideline");
        Assert.Contains("Insufficient peers", StatsCli(store, 2, [.. check, Loose("unknown.xyz", [1]).Source]));
        StatsCli(store, 2, "--fail-on-exceed", "--candidate", pass);
        StatsCli(store, 2, "--fail-on-exceed", "--baseline", path);
    }

    [Fact]
    public async Task AppBaselineDrivesIdenticalCliAndMcpDeltasAndCandidateFlags()
    {
        string archive = Pack("icons.pk3", ("a.png", Image(2)), ("b.png", Image(6)));
        string candidate = Loose("candidate.png", Image(5)).Source;
        var settings = new ProfileSettings { Name = "P", Pk3Paths = [archive], LoosePaths = [candidate] };
        string store = WriteText("profiles.json", JsonSerializer.Serialize(new[] { settings }));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var model = browser.Statistics(browser.Rows.Where(r => r.GamePath == "a.png"));
        model.Minimum = "1";
        model.BaselineName = "Icons";
        model.Release = "R1";
        await model.ScanAsync(false, Token);
        string path = Path.Combine(_dir, "app.json");
        model.SaveBaseline(path);
        model.LoadBaseline(path);
        Assert.Contains("Icons · R1", model.ActiveBaseline);
        model.Candidate = candidate;
        await model.ScanAsync(true, Token);
        var cli = JsonSerializer.Deserialize<StatisticsExport>(StatsCli(store, 0, "--baseline", path,
            "--glob", "*.png", "--candidate", candidate))!;
        static bool Compare(StatisticsRow r) => r.Kind is "delta" or "change" or "comparison";
        var expected = model.Report!.Rows.Where(Compare).ToArray();
        Assert.Contains(expected, r => r.Kind == "delta" && r.Metric == "width" && r.Value == 4);
        Assert.Contains(expected, r => r.Result == "AboveGuideline");
        Assert.Equal(expected, cli.Rows.Where(Compare));
        var tools = new McpTools(settings, TestApp.Templates(), _dir);
        using var lookup = JsonDocument.Parse(tools.Statistics(glob: "**/candidate.png", cancellation: Token));
        int id = lookup.RootElement.GetProperty("rows").EnumerateArray().First(r => r.TryGetProperty("id", out _)).GetProperty("id").GetInt32();
        string json = File.ReadAllText(path);
        using var page = JsonDocument.Parse(tools.Statistics(glob: "*.png", candidateIds: [id], baselineJson: json,
            limit: 100, cancellation: Token));
        Assert.False(page.RootElement.GetProperty("more").GetBoolean());
        var actual = page.RootElement.GetProperty("rows").Deserialize<StatisticsRow[]>(JsonSerializerOptions.Web)!;
        Assert.Equal(expected.Select(r => (r.Kind, r.Metric, r.Value, r.Result)), actual.Where(Compare).Select(r => (r.Kind, r.Metric, r.Value, r.Result)));
        var portable = tools.Statistics(glob: "a.png", snapshotName: "Icons", release: "1", cancellation: Token);
        Assert.DoesNotContain(Path.GetFileName(_dir), portable);
        Assert.DoesNotContain("Changed", tools.Statistics(glob: "a.png", baselineJson: portable, cancellation: Token));
        Assert.Contains("response limit", Assert.Throws<McpException>(() =>
            tools.Statistics(snapshotName: new string('a', 16385), release: "2", cancellation: Token)).Message);
        Assert.Throws<McpException>(() => tools.Statistics(baselineJson: path, cancellation: Token));
        Assert.Contains("exceeds", Assert.Throws<McpException>(() =>
            tools.Statistics(baselineJson: new string('a', 1048577), cancellation: Token)).Message);
    }

    [Fact]
    public async Task ProfileExclusionsPreserveOriginsOverlapsAndTemporaryOverrides()
    {
        var editor = new ProfileDialogViewModel(null) { Name = "First" };
        foreach (string invalid in new[] { "../gfx | reason", "gfx/***.png | reason", "gfx/*", "gfx/* | " })
        {
            editor.Exclusions = invalid;
            Assert.False(editor.IsValid);
        }
        editor.Exclusions = "gfx/A.png | local\nshared gfx/**/*.png | runtime\n# gfx/b.jpg | disabled";
        Assert.True(editor.IsValid);
        var first = JsonSerializer.Deserialize<ProfileSettings>(JsonSerializer.Serialize(editor.BuildSettings()))!;
        Assert.Equal(editor.Exclusions, new ProfileDialogViewModel(first).Exclusions);
        var second = new ProfileSettings { Name = "Second", AssetExclusions = "gfx/b.jpg | other" };
        string archive = Pack("rules.pk3", ("gfx/a.png", []), ("gfx/b.jpg", []));
        async Task<AssetBrowserViewModel> Scan(ProfileSettings settings)
        {
            var profile = new GameProfile(settings);
            new FileService().LoadPk3(profile, archive);
            var browser = new AssetBrowserViewModel(profile) { RuleProfiles = [first, second] };
            await browser.LoadAsync(Token);
            await browser.FindUnusedAsync(Token);
            return browser;
        }
        var browser = await Scan(first);
        Assert.Equal("gfx/b.jpg", Assert.Single(browser.Rows).GamePath);
        var report = await browser.UsageReportAsync(Token);
        Assert.Equal(2, report.Files.Single(f => f.Path == "gfx/a.png").Exclusions.Length);
        Assert.Contains("Shared · First", report.Csv());
        Assert.Contains(browser.ExclusionReview().Changes, c => c.Contains("Disabled") && c.Contains("1 matches"));
        browser.IgnoreExclusions = true;
        Assert.Equal(2, browser.Rows.Count);
        Assert.Empty((await browser.UsageReportAsync(Token)).Rules.CustomExclusions);
        browser.IgnoreExclusions = false;
        Assert.Single(browser.Rows);
        var other = await Scan(second);
        Assert.Empty(other.Rows);
        var rules = (await other.UsageReportAsync(Token)).Rules.CustomExclusions;
        Assert.Contains("Shared · First", rules);
        Assert.DoesNotContain("local", rules);
        Assert.Contains("Profile · Second", rules);
    }
}
