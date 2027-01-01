using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private static async Task<AssetUsageReport> VerifyFullScan(AssetBrowserViewModel browser)
    {
        var incremental = await browser.UsageReportAsync(Token);
        await browser.FindUnusedAsync(Token, full: true);
        Assert.Equal(0, browser.ReusedInputs);
        Assert.Equal(incremental.Json(), (await browser.UsageReportAsync(Token)).Json());
        return incremental;
    }

    [Fact]
    public async Task IncrementalScanReusesEachInputKindAndDropsRemovedAndReplacedReferences()
    {
        string archive = Pack("scan.pk3", ("links/one.skin", "body,gfx/a\n"u8.ToArray()),
            ("gfx/a.png", []), ("gfx/b.png", []), ("gfx/c.png", []), ("gfx/d.png", []));
        string loose = WriteText("loose.skin", "body,gfx/b\n");
        _profile.RegisterLooseAsset(loose);
        string code = WriteText("src/test.cpp", "RegisterShader(\"gfx/c\");");
        _profile.Settings.AssetSourceDirectories = [Path.GetDirectoryName(code)!];
        _profile.Settings.AssetModules = [WriteText("module.bin", "gfx/d\0")];
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        var original = await browser.UsageReportAsync(Token);
        Assert.DoesNotContain(original.Files, f => f.Path.StartsWith("gfx/") && f.Flagged);
        var reads = new HashSet<string>();
        await browser.FindUnusedAsync(Token, p => { if (p.Bytes > 0) reads.Add(p.Source); });
        Assert.Empty(reads);
        Assert.Equal(4, browser.ReusedInputs);
        Assert.Equal(original.Json(), (await browser.UsageReportAsync(Token)).Json());

        File.WriteAllText(code, "// registration removed");
        await browser.FindUnusedAsync(Token);
        Assert.Equal(3, browser.ReusedInputs);
        Assert.Contains((await VerifyFullScan(browser)).Files, f => f.Path == "gfx/c.png" && f.Flagged);
        _profile.Settings.AssetExclusions = "gfx/c.png | script";
        await browser.FindUnusedAsync(Token);
        Assert.Equal(4, browser.ReusedInputs);
        Assert.DoesNotContain((await VerifyFullScan(browser)).Files, f => f.Path.StartsWith("gfx/") && f.Flagged);

        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
        {
            zip.GetEntry("links/one.skin")!.Delete();
            using var stream = zip.CreateEntry("links/one.skin").Open();
            stream.Write("body,gfx/b\n"u8);
        }
        new FileService().LoadPk3(_profile, archive);
        var reloaded = new AssetBrowserViewModel(_profile);
        await reloaded.LoadAsync(Token);
        await reloaded.FindUnusedAsync(Token);
        Assert.Equal(3, reloaded.ReusedInputs);
        Assert.Contains((await VerifyFullScan(reloaded)).Files, f => f.Path == "gfx/a.png" && f.Flagged);
        _profile.Settings.Kind = GameKind.MB2;
        await reloaded.FindUnusedAsync(Token);
        Assert.Equal(0, reloaded.ReusedInputs);
    }

    [Fact]
    public async Task StagingAndRevertingNeverReplayStaleEdgesAndCancellationPreservesTheCache()
    {
        Pack("edit.pk3", ("links/a.skin", "body,gfx/last\n"u8.ToArray()), ("gfx/last.png", []));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            browser.FindUnusedAsync(cancel.Token, _ => cancel.Cancel(), full: true));
        await browser.FindUnusedAsync(Token);
        Assert.Equal(1, browser.ReusedInputs);
        browser.UnusedOnly = false;
        var skin = browser.Rows.Single(r => r.GamePath == "links/a.skin");
        browser.Selected = skin;
        using (var inspector = browser.Inspect())
        {
            inspector.Page(0, Token);
            inspector.ReadText(Token);
            Assert.True(inspector.StageText("body,gfx/other\n"));
        }
        await browser.FindUnusedAsync(Token);
        Assert.Contains((await VerifyFullScan(browser)).Files, f => f.Path == "gfx/last.png" && f.Flagged);
        browser.Selected = skin;
        browser.Revert();
        await browser.FindUnusedAsync(Token);
        Assert.DoesNotContain((await VerifyFullScan(browser)).Files, f => f.Path == "gfx/last.png" && f.Flagged);
    }

    [Fact]
    public void OverlappingFormatsAndUsageExplanationsHaveStableOrdering()
    {
        var names = new GameAssetNames(null);
        names.AddFormat("custom/item1%d.png");
        names.AddFormat("custom/item%d.png");
        Assert.Equal(["custom/item%d.png", "custom/item1%d.png"], names.MatchesFor("custom/item12.png").Select(m => m.Rule));
        var explanation = new AssetExplanation();
        explanation.Add(new("z", "z", null), "last");
        explanation.Add(new("a", "a", null), "first");
        string text = explanation.ToString();
        Assert.True(text.IndexOf("first", StringComparison.Ordinal) < text.IndexOf("last", StringComparison.Ordinal));
    }

    [Fact]
    public void CacheKeepsOnlyInputsThatFitWithinThirtyTwoMiB()
    {
        var cache = new UsageCache();
        var key = new UsageKey("a", "a", null, default, 0, "asset", null, 100);
        var scan = new UsageCache.Scan(cache, false);
        var data = new AssetUsage.References(0, [], [], [new("path", new string('a', 1024 * 1024 - 256))], []);
        for (int i = 0; i < 33; i++) scan.Put(key with { Member = i }, data);
        scan.Commit();
        var next = new UsageCache.Scan(cache, false);
        Assert.NotNull(next.Get(key with { Member = 31 }));
        Assert.Null(next.Get(key with { Member = 32 }));
        next.Commit();
        Assert.Null(new UsageCache.Scan(cache, false).Get(key with { Member = 0 }));
    }

    [Fact]
    public void LogRejectsOversizeInputAndKeepsValidRecordsAroundLegacyBytes()
    {
        using var large = File.Create(Path.Combine(_dir, "large.log"));
        large.SetLength(16L * FileSizeLimits.MiB + 1);
        Assert.Contains("16 MiB", Assert.Throws<InvalidDataException>(() => RuntimeLoad.Read(large, "log", Token)).Message);
        using var input = new MemoryStream([.. "LOAD a.png\nconsole "u8, 0xff, .. "\nLOAD b"u8, 0xff, .. "\nLOAD c.png"u8]);
        var loads = RuntimeLoad.Read(input, "log", Token);
        Assert.Equal(2, loads.Count);
        Assert.Equal(1, loads["a.png"].Line);
        Assert.Equal(4, loads["c.png"].Line);
    }

    [Fact]
    public void MapReaderChecksTheEntireArchivedPayload()
    {
        string path = Path.Combine(_dir, "corrupt.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = archive.CreateEntry("maps/a.bsp", CompressionLevel.NoCompression).Open())
            stream.Write(Map());
        new FileService().LoadPk3(_profile, path);
        var member = Assert.Single(_profile.ArchiveMembers);
        var bytes = File.ReadAllBytes(path);
        bytes[bytes.AsSpan().IndexOf("RBSP"u8) + 199] ^= 1;
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, member.Stamp.Modified);
        Assert.Contains("checksum", Assert.Throws<InvalidDataException>(() => BspEntityReader.Read(member, Token)).Message);
    }

    [Fact]
    public void CacheRejectsCorruptDataAndOldScannerVersions()
    {
        byte[] data = "{}"u8.ToArray();
        var entry = new UsageCache.Entry(data, PayloadCrc32.Append(0, data));
        data[0] = 0;
        Assert.Null(entry.Decode());
        var cache = new UsageCache();
        var key = new UsageKey("a", "a", null, default, 0, "asset", null, 100);
        var write = new UsageCache.Scan(cache, false);
        write.Put(key, new(0, [], [], [], []));
        write.Commit();
        var read = new UsageCache.Scan(cache, false);
        Assert.Null(read.Get(key with { Version = key.Version - 1 }));
        Assert.NotNull(read.Get(key));
    }

    [Fact]
    public async Task RuntimeLoadsReachDisconnectedChainsAndCyclesWithoutTreatingMissingLoadsAsProof()
    {
        Pack("graph.pk3", ("links/start.skin", "body,links/mid.skin\n"u8.ToArray()),
            ("links/mid.skin", "body,gfx/end\n"u8.ToArray()), ("gfx/end.png", []),
            ("links/a.skin", "body,links/b.skin\n"u8.ToArray()), ("links/b.skin", "body,links/a.skin\n"u8.ToArray()),
            ("entry.npc", "model links/root.skin"u8.ToArray()), ("links/root.skin", "body,gfx/root\n"u8.ToArray()),
            ("gfx/root.png", []), ("gfx/alone.png", []));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        var review = await browser.ChainsAsync(Token);
        Assert.Contains("2 groups", review.Summary);
        Assert.Contains(review.Changes, s => s.Contains("links/a.skin → links/b.skin") && s.Contains("graph.pk3"));
        Assert.Contains(review.Changes, s => s.Contains("links/b.skin → links/a.skin"));
        Assert.Contains(review.Changes, s => s.Contains("links/mid.skin → gfx/end.png"));
        Assert.DoesNotContain(review.Changes, s => s.Contains("root") || s.Contains("alone"));
        Assert.Contains(browser.Rows, r => r.GamePath == "links/start.skin");
        string log = WriteText("session.log", "console\nFS_FOpenFileRead: LINKS/start.skin (found in 'base')\nLOAD links/a.skin\n");
        await browser.ImportLoadsAsync(log, Token);
        Assert.Empty((await browser.ChainsAsync(Token)).Changes);
        Assert.Equal("gfx/alone.png", Assert.Single(browser.Rows).GamePath);
        var report = await browser.UsageReportAsync(Token);
        Assert.Equal(2, report.Observations.Length);
        Assert.Contains("Observed load", report.Csv());
        Assert.Contains(report.Files.Single(f => f.Path == "links/start.skin").Evidence, s => s.Contains("line 2"));
        Assert.Contains(report.Files.Single(f => f.Path == "links/a.skin").Evidence, s => s.Contains("links/b.skin"));
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(report.Json()));
        Assert.Equal(report.Json(), AssetUsageReport.Read(input).Json());
        foreach (string invalid in new[] { "no loads", "LOAD gfx/root.png\nLOAD", "LOAD gfx/alone.png\nLOAD ../x", "FS_FOpenFileRead: bad" })
        {
            string path = WriteText("bad.log", invalid);
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.ImportLoadsAsync(path, Token));
            Assert.Equal(2, browser.Observations().Changes.Count);
        }
        browser.ClearLoads();
        Assert.Contains(browser.Rows, r => r.GamePath == "links/start.skin");
        _profile.Settings.AssetModules = [Path.Combine(_dir, "missing.dll")];
        await browser.FindUnusedAsync(Token);
        Assert.Contains("Incomplete coverage", (await browser.ChainsAsync(Token)).Summary);
    }
}
