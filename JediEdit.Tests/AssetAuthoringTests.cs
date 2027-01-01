using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using SkiaSharp;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests : TempFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly GameProfile _profile = new(new ProfileSettings());

    [Fact]
    public async Task MissingLooseModuleIsReportedAndRereadWhenItReturns()
    {
        Pack("base.pk3", ("gfx/from_module.png", []));
        var path = Path.Combine(_dir, "loose.dll");
        _profile.RegisterLooseAsset(path);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        await browser.FindUnusedAsync(Token);
        Assert.Contains(browser.Coverage, i => i.Source == path && i.Outcome == ScanOutcome.Failed);
        Assert.Contains(browser.Rows, r => r.GamePath == "gfx/from_module.png");
        File.WriteAllBytes(path, "gfx/from_module\0"u8.ToArray());
        await browser.FindUnusedAsync(Token);
        Assert.False(browser.CanRetryScan);
        Assert.Single(browser.Coverage, i => i.Source == path && i.Outcome == ScanOutcome.Scanned);
        Assert.Empty(browser.Rows);
    }

    [Fact]
    public void RepeatedSourceNamesAndUnavailableTextDoNotYieldProposals()
    {
        byte[] text = "saber\n{\n soundOn sound/on.wav\n}\n"u8.ToArray();
        Pack("a.pk3", ("x.sab", text), ("X.sab", text), ("sound/on.wav", []));
        _profile.AddFile(new GameFile([], "bad.sab", null, "bad.sab", 0) { UnavailableReason = "read failed" });
        var scan = new ReferenceIndex(TestApp.Templates()).ScanLiterals(_profile, Token);
        Assert.Contains(scan.Gaps, gap => gap.GamePath == "bad.sab" && gap.Reason == "read failed");
        Assert.Equal([0, 1], scan.Occurrences.Select(hit => hit.Source.MemberIndex));
        Assert.All(scan.Occurrences, hit => Assert.False(ReferenceIndex.CanPropose(_profile, hit)));
    }

    [Fact]
    public void PathReasonsFollowTheWinningSearchTier()
    {
        static GameFile LooseFile(string folder, int order) =>
            new([], "maps/x.siege", null, $"{folder}/maps/x.siege", order);
        static GameFile Archive(string path) => new([], "maps/x.siege", path, null, 0);
        static void Check(GameFile winner, GameFile other, string reason)
        {
            var actual = DuplicateResolver.Decide([other, winner]);
            Assert.Same(winner, actual.Winner);
            Assert.Contains(reason, actual.Reason);
        }
        var loose = LooseFile("game/MBII", 1);
        Check(loose, Archive("game/base/z.pk3"), "Mod folder");
        Check(Archive("game/MBII/a.pk3"), loose, "Archive before");
        Check(Archive("game/MBII/b.pk3"), Archive("game/MBII/a.pk3"), "Later archive");
        Check(loose, LooseFile("game/MBII", 0), "Later loose");
        Check(LooseFile("game/base", 0), Archive("game/MBII/dl_z.pk3"), "dl_");
    }

    [Fact]
    public async Task MaterialDetailsUseRendererDefinitionsAndJumpToTheExactBlock()
    {
        Pack("a.pk3", ("shaders/x.shader", "gfx/a { }\n"u8.ToArray()),
            ("shaders/x.mtr", "gfx/a { cull none }\ngfx/a { }\n"u8.ToArray()));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mtr" && r.Entry.BlockIndex == 1));
        vm.DuplicatesActive = true;
        Assert.Contains("x.shader", vm.SelectedPriority);
        Assert.Contains("Rend2", vm.SelectedPriority);
        Assert.Contains("x.mtr", vm.WinnerDetails);
        await vm.GoToWinnerAsync();
        Assert.Equal(0, vm.SelectedRow!.Entry.BlockIndex);
        Assert.Equal(".mtr", vm.SelectedRow.Extension);
        Assert.Contains(vm.DuplicateItems, d => d.Row.Extension == ".shader");
    }

    [Fact]
    public async Task HistoryEvictsByPayloadWithoutDiscardingPendingRowsAndChecksReplacementStamps()
    {
        var browser = new AssetBrowserViewModel(null) { HistoryLimit = 5 };
        await browser.BrowseAsync(Pack("test.pk3", ("a", []), ("b", [])), true, Token);
        await browser.ReplaceAsync(WriteText("one", "abc"), Token);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "b");
        string path = WriteText("two", "xyz");
        await browser.ReplaceAsync(path, Token);
        browser.UndoAsset();
        Assert.False(browser.CanUndoAsset);
        Assert.Equal("Replace", browser.Rows.Single(r => r.GamePath == "a").State);
        File.AppendAllText(path, "changed");
        Assert.Throws<IOException>(browser.RedoAsset);
        Assert.True(browser.CanRedoAsset);
        Assert.False(browser.CanRevert);
    }

    [Fact]
    public void LiteralRangesDistinguishRepeatedTokensFoldersAndChangingWinners()
    {
        string source = Pack("a.pk3", ("ext_data/sabers/a.sab",
            "blade\n{\n  soundOn \"sound/a/on.wav\"\n soundOn sound/a/on.wav\n soundLoop sound/b/on.wav\n saberModel models/hilt.glm\n soundOff sound/%s/off.wav\n}\n"u8.ToArray()),
            ("sound/a/on.wav", []), ("sound/b/on.wav", []), ("models/hilt.glm", []),
            ("effects/a.efx", "Sound\n{\n sounds\n [\n \"sound/a/on.wav\"\n sound/a/on.wav\n ]\n}\n"u8.ToArray()),
            ("shaders/a.shader", "gfx/demo\n{\n {\n  animMap 4 gfx/one.png gfx/one.png gfx/two.png\n }\n}\n"u8.ToArray()),
            ("gfx/one.png", []), ("gfx/two.png", []), ("notes.txt", "unsupported"u8.ToArray()));
        var index = new ReferenceIndex(TestApp.Templates());
        var scan = index.ScanLiterals(_profile, Token);
        Assert.Contains(scan.Gaps, g => g.Reason.Contains("Dynamic"));
        Assert.Contains(scan.Gaps, g => g.Reason.Contains("Unsupported"));
        var repeated = scan.Occurrences.Where(o => o.Source == new AssetIdentity(source, 0) &&
            o.Spelling == "sound/a/on.wav").ToArray();
        Assert.Equal(2, repeated.Select(o => o.Start).Distinct().Count());
        Assert.Equal(2, scan.Occurrences.Count(o => o.File.Extension == ".efx"));
        Assert.Equal(3, scan.Occurrences.Count(o => o.Kind == "image"));
        Assert.Equal(3, Assert.Single(scan.Occurrences, o => o.Kind == "modelPath").Winner!.Index);
        Assert.Equal(2, Assert.Single(scan.Occurrences, o => o.Spelling == "sound/b/on.wav").Winner!.Index);
        Assert.All(scan.Occurrences, hit =>
        {
            Assert.Equal(hit.Spelling, hit.File.CurrentText.Substring(hit.Start, hit.Length));
            Assert.True(ReferenceIndex.CanPropose(_profile, hit), hit.Spelling);
        });
        var original = repeated[0];
        Pack("z.pk3", ("sound/a/on.wav", []), ("SOUND/A/on.wav", []));
        Assert.False(ReferenceIndex.CanPropose(_profile, original));
        var next = index.ScanLiterals(_profile, Token).Occurrences.First(o => o.Spelling == original.Spelling);
        Assert.Equal(1, next.Winner!.Index);
        Assert.Equal(0, Assert.Single(next.Alternatives).Index);
        Assert.False(ReferenceIndex.CanPropose(_profile, next));
        var model = scan.Occurrences.Single(o => o.Kind == "modelPath");
        model.File.ReplaceDocument(model.File.ParseText(model.File.CurrentText + "// edit\n"));
        Assert.False(ReferenceIndex.CanPropose(_profile, model));
    }

    [Fact]
    public async Task ScanRejectsChangesDuringReadPreservesResultsOnCancelAndRetriesLikeFreshScan()
    {
        var archive = Pack("scan.pk3", ("one.npc", "model gfx/a"u8.ToArray()), ("gfx/a.png", []),
            ("gfx/b.png", []), ("gfx/c.png", []));
        string module = WriteText("client.dll", "gfx/b\0");
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var stamp = File.GetLastWriteTimeUtc(archive);
        await browser.FindUnusedAsync(Token, p =>
        {
            if (p.Source == archive && p.Bytes > 0) File.SetLastWriteTimeUtc(archive, stamp.AddMinutes(1));
        });
        Assert.True(browser.CanRetryScan);
        Assert.Equal(["gfx/a.png", "gfx/c.png"], browser.Rows.Select(r => r.GamePath));
        Assert.Contains(browser.Coverage, i => i.Source == module && i.Outcome == ScanOutcome.Scanned);
        Assert.Contains(browser.Coverage, i => i.Member == 0 && i.Outcome == ScanOutcome.Failed && i.Reason.Contains("changed"));
        var last = browser.Coverage;
        var rows = browser.Rows;
        File.SetLastWriteTimeUtc(archive, stamp);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            browser.FindUnusedAsync(cancel.Token, p => { if (p.Bytes > 0) cancel.Cancel(); }));
        Assert.Same(last, browser.Coverage);
        Assert.Same(rows, browser.Rows);
        await browser.FindUnusedAsync(Token);
        Assert.False(browser.CanRetryScan);
        var fresh = new AssetBrowserViewModel(_profile);
        await fresh.LoadAsync(Token);
        await fresh.FindUnusedAsync(Token);
        Assert.Equal(fresh.Coverage, browser.Coverage);
        Assert.Equal("gfx/c.png", Assert.Single(browser.Rows).GamePath);
        Assert.Equal(fresh.Rows.Select(r => r.GamePath), browser.Rows.Select(r => r.GamePath));
    }

    [Theory]
    [InlineData(".mbtc", ".mbch")]
    [InlineData(".team", ".scl")]
    public async Task MapViewUsesWinnerReportsMissingNamesAndReturnsToFilter(string team, string hero)
    {
        Pack("a.pk3", ("map.siege", "UseTeam wrong"u8.ToArray()));
        Pack("z.pk3", ("map.siege", "UseTeam red\nUseTeam absent\n"u8.ToArray()),
            ("red" + team, "Classes\n{\n class1 hero\n class2 unknown\n}\n"u8.ToArray()),
            ("hero" + hero, "ClassInfo\n{\n name hero\n}\n"u8.ToArray()));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        vm.FilterText = "map";
        var shadow = vm.Rows.Single(r => r.IsShadowed);
        await vm.TrySelectRowAsync(shadow);
        await vm.ShowMapFilesAsync(shadow);
        Assert.Equal([".siege", team, hero], vm.Rows.Select(r => r.Extension));
        Assert.True(vm.SelectedRow!.IsWinner);
        Assert.Contains("absent", vm.RelatedTitle);
        Assert.Contains("unknown", vm.RelatedTitle);
        await vm.ClearRelatedAsync();
        Assert.Equal("map", vm.FilterText);
        Assert.Same(shadow, vm.SelectedRow);
    }

    [Fact]
    public async Task DuplicateDetailsAndJumpDistinguishSameBasenamesAndMemberNumbers()
    {
        Pack("base/same.pk3", ("a/b.txt", [65]));
        string mod = Pack("MBII/same.pk3", ("a/b.txt", [66]), ("a/b.txt", [67]), ("A/B.txt", [68]), (@"a\b.txt", [69]));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        var losing = vm.Rows.First(r => r.Entry.File.SourcePk3Path == mod && r.Entry.File.ArchiveIndex == 0);
        await vm.TrySelectRowAsync(losing);
        vm.DuplicatesActive = true;
        Assert.Contains("Last member", vm.SelectedPriority);
        Assert.Contains(mod, vm.WinnerDetails);
        Assert.Contains("#4", vm.DuplicateItems[0].Location);
        vm.SelectedRowFilter = RowFilter.Shadowed;
        await vm.GoToWinnerAsync();
        Assert.Equal(3, vm.SelectedRow!.Entry.File.ArchiveIndex);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var winner = browser.Rows.First();
        Assert.True(winner.Ambiguous);
        Assert.Contains("#4", winner.Details);
        Assert.Contains("Last member", winner.Details);
    }

    [Fact]
    public async Task HistoryRestoresEachOperationAndBranchesIndependently()
    {
        string a = Pack("a.pk3", ("first", [1]));
        string b = Pack("b.pk3", ("second", [2]));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var first = browser.Rows.Single(r => r.Member.Source == a);
        var second = browser.Rows.Single(r => r.Member.Source == b);
        browser.Selected = second;
        browser.RenameOrMove("pending");
        browser.Selected = first;
        var input = WriteText("addition", "new");
        await browser.ReplaceAsync(input, Token);
        browser.RenameOrMove("changed");
        browser.Duplicate("copy");
        browser.Delete();
        await browser.AddAsync(input, "added", Token);
        browser.UndoAsset();
        browser.UndoAsset();
        Assert.Equal("copy", browser.Selected!.GamePath);
        Assert.Same(first.Change!.Payload, browser.Selected.Change!.Payload);
        browser.UndoAsset();
        browser.UndoAsset();
        Assert.Equal("first", first.GamePath);
        Assert.Equal("Replace", first.State);
        browser.UndoAsset();
        Assert.False(browser.CanUndoAsset);
        Assert.False(browser.CanSave);
        browser.RedoAsset();
        browser.Delete();
        Assert.False(browser.CanRedoAsset);
        await Assert.ThrowsAnyAsync<Exception>(() => browser.SaveAsync(a, Token));
        Assert.True(browser.CanUndoAsset);
        browser.UndoAsset();
        await browser.SaveAsync(Path.Combine(_dir, "saved.pk3"), Token);
        Assert.False(browser.CanUndoAsset || browser.CanRedoAsset);
        browser.Selected = second;
        Assert.True(browser.CanUndoAsset);
        browser.RevertSource();
        Assert.False(browser.HasChanges || browser.CanUndoAsset || browser.CanRedoAsset);
    }

    [Fact]
    public async Task HistoryEvictsWholeGroupsAndRejectsStaleRestores()
    {
        string source = Pack("a.pk3", ("first", [1]));
        var browser = new AssetBrowserViewModel(null) { HistoryLimit = 4 };
        await browser.BrowseAsync(source, true, Token);
        await browser.ReplaceAsync(WriteText("small", "abc"), Token);
        for (int i = 0; i < 33; i++) browser.RenameOrMove($"copy{i}");
        for (int i = 0; i < 32; i++) browser.UndoAsset();
        Assert.False(browser.CanUndoAsset);
        Assert.Equal("copy0", browser.Selected!.GamePath);
        var tooBig = await Assert.ThrowsAsync<AssetHistoryLimitException>(() => browser.ReplaceAsync(WriteText("big", "xyz"), Token));
        Assert.True(browser.CanRedoAsset);
        Assert.Equal(3, browser.Selected.Change!.Payload!.Length);
        tooBig.Proceed();
        Assert.False(browser.CanUndoAsset || browser.CanRedoAsset);
        Assert.True(browser.HasChanges);
        browser.Delete();
        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddDays(-1));
        Assert.Throws<IOException>(browser.UndoAsset);
        Assert.True(browser.Selected.Deleted && browser.CanUndoAsset);
    }

    private string Pack(string name, params (string Name, byte[] Bytes)[] members)
    {
        string path = Path.GetFullPath(Path.Combine(_dir, name));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var member in members)
            {
                using var stream = archive.CreateEntry(member.Name).Open();
                stream.Write(member.Bytes);
            }
        new FileService().LoadPk3(_profile, path);
        return path;
    }

    private AssetMember Loose(string name, byte[] bytes)
    {
        var path = WriteText(name, "");
        File.WriteAllBytes(path, bytes);
        return AssetMember.Loose(path, 0);
    }

    [Fact]
    public void SelectsWinnersShadowsAndCandidatesByMemberIdentity()
    {
        string a = Pack("a.pk3", ("x.md3", [1]), ("models/a.md3", [2]), (@"Models\a.MD3", [3]),
            ("models/sub/b.md3", [4]), ("models/a.glm", [5]));
        string b = Pack("z.pk3", ("X.md3", [6]));
        var loose = Loose("base/x.md3", [7]);
        _profile.RegisterLooseAsset(loose.Source);
        var inventory = new StatisticsInventory(_profile, Token);
        Assert.Equal(3, inventory.Select("**/*.MD3").Files.Count);
        Assert.Equal(2, Assert.Single(inventory.Select("models/*", "md3").Files).Member.Index);
        Assert.Empty(inventory.Select("x.*", source: a).Files);
        Assert.Empty(inventory.Select("none/**").Files);
        var all = inventory.Select("X.md3", allCopies: true);
        Assert.Equal(3, all.Files.Count);
        Assert.Equal(b, Assert.Single(all.Files, f => f.Winner).Member.Source);
        var shadow = new AssetIdentity(a, 1);
        var result = inventory.Select([shadow, shadow, new(b, 3), new(a, 8)]);
        Assert.Equal(2, result.Missing.Count);
        Assert.False(Assert.Single(result.Files).Winner);
        Assert.Equal([2], inventory.Candidate(shadow)!.Read(Token));
        Assert.Null(inventory.Candidate(new(loose.Source + ".other", null)));
        Assert.Equal([7], StatisticsInventory.LocalCandidate(loose.Source).Read(Token));
    }

    [Fact]
    public void MeasuresStoredGeometryPerLevelAndTopologyOnce()
    {
        Pack("models.pk3", ("a.glm", ModelFixtures.TwoLevels()), ("b.md3", Md3ReaderTests.Fixture()),
            ("broken.md3", [1]), ("unknown", [2]));
        var files = new StatisticsInventory(_profile, Token).Select().Files;
        var results = files.Select(f => AssetStatistics.Measure(f, Token)).ToArray();
        Assert.Empty(results[0].Issues);
        Assert.Equal([9L, 3L, 9L, 2L], results[0].Metrics.Skip(2).Select(m => m.Value));
        Assert.Equal([0, 0, 1, 1], results[0].Metrics.Skip(2).Select(m => m.Level));
        Assert.Equal([6L, 2L], results[1].Metrics.Skip(2).Select(m => m.Value));
        foreach (var report in results)
        {
            Assert.Equal(report.File.Member.Size, Assert.Single(report.Metrics, m => m.Name == "size").Value);
            Assert.True(Assert.Single(report.Metrics, m => m.Name == "compressedSize").Value > 0);
        }
        Assert.All(results.Skip(2), r => Assert.NotEmpty(r.Issues));
        var large = new StatisticsFile(Loose("large.glm", []) with { Size = AssetResolver.MaxAssetBytes + 1 }, false);
        Assert.Contains("limit", Assert.Single(AssetStatistics.Measure(large, Token).Issues));
        Assert.Throws<OperationCanceledException>(() => AssetStatistics.Measure(files[0], new(true)));
    }

    private static byte[] Map(int offset = 160, int length = 4, int version = 1)
    {
        byte[] bytes = new byte[200];
        "RBSP"u8.CopyTo(bytes);
        BitConverter.GetBytes(version).CopyTo(bytes, 4);
        BitConverter.GetBytes(offset).CopyTo(bytes, 8);
        BitConverter.GetBytes(length).CopyTo(bytes, 12);
        "{}\n\0"u8.CopyTo(bytes.AsSpan(160));
        return bytes;
    }

    [Fact]
    public void ReadsExactEntityBytesFromLooseAndCompressedMapsAndRejectsBadHeaders()
    {
        Pack("maps.pk3", ("a.bsp", Map()));
        foreach (var member in new[] { Loose("map.bsp", Map()), _profile.ArchiveMembers.Single() })
        {
            var lump = BspEntityReader.Read(member, Token);
            Assert.Same(member, lump.Source);
            Assert.Equal("{}\n\0"u8.ToArray(), lump.Bytes);
            Assert.Throws<OperationCanceledException>(() => BspEntityReader.Read(member, new(true)));
        }
        Assert.Empty(BspEntityReader.Read(Loose("empty.bsp", Map(0, 0)), Token).Bytes);
        foreach (var bytes in new[] { Map(1), Map(198), Map(int.MaxValue), Map(version: 2), Map(length: -1),
                     Map(length: 16777217), new byte[200] })
            Assert.Throws<InvalidDataException>(() => BspEntityReader.Read(Loose("bad.bsp", bytes), Token));
        Assert.Throws<EndOfStreamException>(() => BspEntityReader.Read(Loose("short.bsp", Map()[..12]), Token));
    }

    [Fact]
    public async Task SavedPngReopensWithCropAlphaAndUntouchedNeighbors()
    {
        byte[] png = GameImageDecoder.EncodePng(3, 1, [1, 2, 3, 255, 4, 5, 6, 0, 7, 8, 9, 200]);
        string input = Pack("original.pk3", ("gfx/a.png", png), ("unknown.bin", new byte[] { 1, 200, 255 }));
        byte[] before = File.ReadAllBytes(input);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(input, true, Token);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "gfx/a.png");
        using (var canceled = browser.Inspect())
        {
            var image = canceled.ReadImage(Token);
            Assert.Throws<InvalidDataException>(() => AssetInspector.Transform(image, 2, 0, 2, 1, 3, 1, 20));
            Assert.Throws<InvalidDataException>(() => AssetInspector.Transform(image, 0, 0, 1, 1, 4097, 1, 20));
            _ = AssetInspector.Transform(image, 0, 0, 1, 1, 3, 1, 20);
        }
        Assert.False(browser.HasChanges);
        using (var editor = browser.Inspect())
            editor.StagePng(AssetInspector.Transform(editor.ReadImage(Token), 1, 0, 2, 1, 4, 2, 50));
        string output = Path.Combine(_dir, "edited.pk3");
        await browser.SaveAsync(output, Token);
        Assert.Equal(before, File.ReadAllBytes(input));
        using var zip = ZipFile.OpenRead(output);
        using var neighbor = zip.GetEntry("unknown.bin")!.Open();
        using var buffer = new MemoryStream();
        await neighbor.CopyToAsync(buffer, Token);
        Assert.Equal(new byte[] { 1, 200, 255 }, buffer.ToArray());
        var fresh = new AssetBrowserViewModel(null);
        await fresh.BrowseAsync(output, true, Token);
        fresh.Selected = fresh.Rows.Single(r => r.GamePath == "gfx/a.png");
        using var reopened = fresh.Inspect();
        var result = reopened.ReadImage(Token);
        Assert.Equal((4, 2), (result.Width, result.Height));
        Assert.Equal(new byte[] { 0, 0, 100, 100, 0, 0, 100, 100 },
            result.Pixels.Where((_, index) => index % 4 == 3).ToArray());
    }

    [Fact]
    public async Task PngPreviewOnlyChangesHistoryWhenStaged()
    {
        byte[] png = GameImageDecoder.EncodePng(2, 1, [1, 2, 3, 0, 4, 5, 6, 128]);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("crop.pk3", ("a.png", png)), true, Token);
        browser.Selected = browser.Rows.Single();
        using var inspector = browser.Inspect();
        var image = inspector.ReadImage(Token);
        Assert.Equal(0, AssetInspector.Transform(image, 0, 0, 1, 1, 1, 1, 100).Pixels[3]);
        var preview = AssetInspector.Transform(image, 1, 0, 1, 1, 2, 2, 50);
        Assert.False(browser.CanUndoAsset);
        inspector.StagePng(preview);
        using var reopened = browser.Inspect();
        Assert.Equal(64, reopened.ReadImage(Token).Pixels[15]);
        browser.UndoAsset();
        using var restored = browser.Inspect();
        Assert.Equal(128, restored.ReadImage(Token).Pixels[7]);
    }

    [Fact]
    public async Task InspectorDecodesCurrentPngTgaJpegAndBmpAndRejectsMismatches()
    {
        byte[] png = GameImageDecoder.EncodePng(1, 1, [1, 2, 3, 128]);
        using var bitmap = new SKBitmap(1, 1);
        bitmap.Erase(SKColors.Red);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        byte[] tga = new byte[22];
        tga[2] = 2;
        tga[12] = tga[14] = 1;
        tga[16] = 32;
        byte[] bmp = Convert.FromHexString("424D3A000000000000003600000028000000010000000100000001001800" +
            "00000000040000000000000000000000000000000000000000000000");
        var browser = new AssetBrowserViewModel(null);
        string pack = Pack("img.pk3", ("a.png", png), ("a.bmp", bmp), ("a.jpg", jpeg.ToArray()),
            ("a.tga", tga), ("wrong.jpg", png), ("short.tga", tga[..20]));
        await browser.BrowseAsync(pack, true, Token);
        foreach (var row in browser.Rows)
        {
            browser.Selected = row;
            using var inspector = browser.Inspect();
            if (!row.GamePath.StartsWith("a."))
            {
                Assert.Throws<InvalidDataException>(() => inspector.ReadImage(Token));
                Assert.Contains("00000000", inspector.Page(0, Token));
                continue;
            }
            var image = inspector.ReadImage(Token);
            Assert.Equal((1, 1, row.GamePath is "a.png" or "a.tga"), (image.Width, image.Height, image.Transparent));
        }
        browser.Selected = browser.Rows.Single(r => r.GamePath == "a.png");
        var file = Loose("replace.png", GameImageDecoder.EncodePng(2, 1, new byte[8]));
        await browser.ReplaceAsync(file.Source, Token);
        using var staged = browser.Inspect();
        Assert.Equal(2, staged.ReadImage(Token).Width);
        var big = file with { Size = GameImageDecoder.MaxTextureBytes + 1 };
        using var limited = new AssetInspector(big, null, null, false, FileSizeLimits.Default, _ => { });
        Assert.Throws<InvalidDataException>(() => limited.ReadImage(Token));
    }

    [Fact]
    public async Task CompressedPageHistoryChecksStampsAndClearsOnStaging()
    {
        var bytes = Enumerable.Repeat((byte)'x', 80 * AssetInspector.PageSize + 1).ToArray();
        string archive = Pack("pages.pk3", ("large.txt", bytes));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(archive, true, Token);
        using var inspector = browser.Inspect();
        Assert.EndsWith("x", inspector.Page(80, Token));
        Assert.Equal(64, inspector.CachedPages);
        for (int i = 79; i > 16; i--) Assert.Contains("xxxx", inspector.Page(i, Token));
        Assert.Equal(1, inspector.StreamsOpened);
        inspector.Page(0, Token);
        Assert.Equal(2, inspector.StreamsOpened);
        inspector.ReadText(Token);
        inspector.StageText("new");
        Assert.Equal(0, inspector.CachedPages);
        Assert.Contains("new", inspector.Page(0, Token));
        using var original = new AssetInspector(_profile.ArchiveMembers.Single(), null, null, true,
            FileSizeLimits.Default, _ => { });
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        original.PageInflatedForTests = at => { if (at == 4096) cancel.Cancel(); };
        Assert.Throws<OperationCanceledException>(() => original.Page(76, cancel.Token));
        Assert.Equal(0, original.CachedPages);
        original.PageInflatedForTests = null;
        original.Page(79, Token);
        File.SetLastWriteTimeUtc(archive, DateTime.UtcNow.AddDays(-1));
        Assert.Throws<IOException>(() => original.Page(78, Token));
        Assert.Equal(0, original.CachedPages);
    }
}
