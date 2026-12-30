using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetBrowserTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.CreateEntry("textures/");
        foreach (var entry in entries)
        {
            using var output = zip.CreateEntry(entry.Path).Open();
            output.Write(entry.Data);
        }
        return path;
    }

    [Fact]
    public async Task AssetCategorySwitchesReuseMatchesAndRefreshChangedDeclarations()
    {
        var entries = Enumerable.Range(0, 2000)
            .Select(i => ($"textures/test/image{i}.PNG", new byte[] { 1 }))
            .Append(("scripts/mixed.shader", "textures/test/wall\n{\n}\ngfx/test\n{\n}\n"u8.ToArray())).ToArray();
        new FileService().LoadPk3(_profile, Pack("many.pk3", entries));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Shaders";
        var textures = browser.Categories.Single(c => c.Id == "textures");
        var graphics = browser.Categories.Single(c => c.Id == "graphics");
        browser.Category = textures;
        Assert.Equal(entries.Length, browser.Rows.Count);
        browser.Category = graphics;
        Assert.Equal("scripts/mixed.shader", Assert.Single(browser.Rows).GamePath);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5; i++)
        {
            browser.Category = textures;
            browser.Category = graphics;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        // Allow result arrays and notifications, but not a filename per row per switch.
        Assert.True(allocated < 500_000, $"Allocated {allocated:N0} bytes");

        var file = _profile.Files.Single(f => f.IsMaterialFile);
        file.ReplaceDocument(file.ParseText("textures/test/new\n{\n}\n"));
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Empty(browser.Rows);
        file.RevertToOriginal();
        browser.ApplyFilter();
        Assert.Single(browser.Rows);
    }

    [Fact]
    public async Task AssetCategoryShadowedTextDoesNotOverrideWinningEffect()
    {
        var service = new FileService();
        foreach (string name in new[] { "a.pk3", "z.pk3" })
            service.LoadPk3(_profile, Pack(name, ("effects/custom.efx", "Flash\n{\n}\n"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Id == "screen");
        browser.Selected = browser.Rows.Single(r => r.Priority == "Shadowed");
        using var inspector = browser.Inspect();
        inspector.Page(0, token);
        inspector.ReadText(token);
        Assert.True(inspector.StageText("Electricity\n{\n}\n"));
        Assert.Equal("screen", browser.Category.Id);
        Assert.Equal(2, browser.Rows.Count);
        browser.Category = browser.Categories.Single(c => c.Id == "electric");
        Assert.Empty(browser.Rows);
    }

    [Fact]
    public async Task AssetCategoryFollowsStagedLinksWithoutChangingProfile()
    {
        string path = Pack("links.pk3", ("effects/shot.efx", "FXRunner\n{\n playFX a\n}\n"u8.ToArray()),
            ("effects/a.efx", "size 1"u8.ToArray()), ("effects/b.efx", "size 2"u8.ToArray()));
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Id == "shot");
        Assert.Equal(["effects/a.efx", "effects/shot.efx"], browser.Rows.Select(r => r.GamePath));
        browser.Selected = browser.Rows.Last();
        using var inspector = browser.Inspect();
        inspector.Page(0, token);
        inspector.ReadText(token);
        Assert.True(inspector.StageText("FXRunner\n{\n playFX b\n}\n"));
        Assert.Equal(["effects/b.efx", "effects/shot.efx"], browser.Rows.Select(r => r.GamePath));
        Assert.True(browser.Category.Matches(_profile.Assets.Categories.Effect("a")));
        Assert.False(browser.Category.Matches(_profile.Assets.Categories.Effect("b")));
    }

    [Fact]
    public async Task AssetCategoryReplacesOldLinksWhenAnEditedWinnerMoves()
    {
        new FileService().LoadPk3(_profile, Pack("links.pk3",
            ("effects/shot.efx", "FXRunner\n{\n playFX a\n}\n"u8.ToArray()),
            ("effects/a.efx", "size 1"u8.ToArray()), ("effects/b.efx", "size 2"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Selected = browser.Rows.Single(r => r.GamePath == "effects/shot.efx");
        using var inspector = browser.Inspect();
        inspector.Page(0, token);
        inspector.ReadText(token);
        Assert.True(inspector.StageText("FXRunner\n{\n playFX b\n}\n"));
        browser.RenameOrMove("effects/new/shot.efx");
        browser.Category = browser.Categories.Single(c => c.Id == "shot");
        Assert.Equal(["effects/b.efx", "effects/new/shot.efx"], browser.Rows.Select(r => r.GamePath));
        Assert.True(browser.Category.Matches(_profile.Assets.Categories.Effect("a")));
    }

    [Fact]
    public async Task AssetCategoryDeletionPromotesShadowedLinksAndRemovesLastSource()
    {
        var service = new FileService();
        service.LoadPk3(_profile, Pack("a.pk3",
            ("effects/shot.efx", "Particle\n{\n impactFX b\n}\n"u8.ToArray()),
            ("effects/a.efx", "size 1"u8.ToArray()), ("effects/b.efx", "size 2"u8.ToArray())));
        service.LoadPk3(_profile, Pack("z.pk3", ("effects/shot.efx", "Particle\n{\n impactFX a\n}\n"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Effects";
        var impact = browser.Categories.Single(c => c.Id == "impact");
        browser.Selected = browser.Rows.Single(r => r.Priority == "Winner");
        browser.Delete();
        browser.Category = impact;
        Assert.Equal("effects/b.efx", Assert.Single(browser.Rows).GamePath);
        browser.Category = AssetCategory.Any;
        browser.Selected = browser.Rows.Single(r => r.GamePath == "effects/shot.efx" && !r.Deleted);
        browser.Delete();
        browser.Category = impact;
        Assert.Empty(browser.Rows);
        Assert.True(impact.Matches(_profile.Assets.Categories.Effect("a")));
    }

    [Fact]
    public async Task AssetCategoryMoveUsesOriginalContentWithDestinationName()
    {
        new FileService().LoadPk3(_profile, Pack("move.pk3",
            ("effects/custom.efx", "Electricity\n{\n}\nParticle\n{\n shader gfx/effects/gcircle\n}\n"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Effects";
        browser.RenameOrMove("effects/sonic.efx");
        foreach (string id in new[] { "electric", "shockwave" })
        {
            browser.Category = browser.Categories.Single(c => c.Id == id);
            Assert.Equal("effects/sonic.efx", Assert.Single(browser.Rows).GamePath);
        }
        Assert.False(browser.Category.Matches(_profile.Assets.Categories.Effect("custom")));
    }

    [Fact]
    public async Task AssetCategoryUsesStagedEffectContentAndRestoresOriginalOnRevert()
    {
        string path = Pack("effects.pk3", ("effects/custom.efx", "Flash\n{\n}\n"u8.ToArray()));
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Id == "screen");
        Assert.Single(browser.Rows);
        using (var inspector = browser.Inspect())
        {
            inspector.Page(0, token);
            inspector.ReadText(token);
            Assert.True(inspector.StageText("Electricity\n{\n}\n"));
        }
        Assert.Equal(AssetCategory.Any, browser.Category);
        browser.Category = browser.Categories.Single(c => c.Id == "electric");
        Assert.Single(browser.Rows);
        browser.Revert();
        Assert.Empty(browser.Rows);
        browser.Category = browser.Categories.Single(c => c.Id == "screen");
        Assert.Single(browser.Rows);
    }

    [Fact]
    public async Task AssetCategoryFiltersCombineWithSearchAndTrackStagedPaths()
    {
        string path = Pack("assets.pk3", ("models/players/scout/model.glm", [1]), ("models/weapons2/test.md3", [2]),
            ("effects/bolt/explosion.efx", "size 1"u8.ToArray()), ("ext_data/vehicles/test.veh", "test\n{\n model scout\n}"u8.ToArray()),
            ("scripts/mixed.shader", "textures/test/wall\n{\n}\nmodels/players/scout/body\n{\n}\n"u8.ToArray()),
            ("textures/test/image.png", [3]));
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Models";
        browser.Category = browser.Categories.Single(c => c.Label == "Vehicle");
        Assert.Equal("models/players/scout/model.glm", Assert.Single(browser.Rows).GamePath);
        browser.AssetType = "Shaders";
        Assert.Equal(2, browser.Rows.Count);
        browser.Category = browser.Categories.Single(c => c.Label == "Vehicle skins");
        Assert.Equal("scripts/mixed.shader", Assert.Single(browser.Rows).GamePath);
        using (var inspector = browser.Inspect())
        {
            inspector.Page(0, TestContext.Current.CancellationToken);
            string text = inspector.ReadText(TestContext.Current.CancellationToken);
            Assert.True(inspector.StageText(text.Replace("models/players/scout", "textures/metal")));
        }
        Assert.Equal(AssetCategory.Any, browser.Category);
        Assert.Equal("scripts/mixed.shader", browser.Selected?.GamePath);
        browser.Revert();
        browser.Category = browser.Categories.Single(c => c.Label == "Map textures");
        Assert.Equal(2, browser.Rows.Count);
        browser.Filter = "image";
        browser.ApplyFilter();
        Assert.Equal("textures/test/image.png", Assert.Single(browser.Rows).GamePath);
        browser.Filter = "";
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Label == "Explosion");
        Assert.Equal("effects/bolt/explosion.efx", Assert.Single(browser.Rows).GamePath);
        browser.RenameOrMove("effects/bolt/shot.efx");
        Assert.Equal("Effects", browser.AssetType);
        browser.StagedOnly = true;
        Assert.Equal("effects/bolt/shot.efx", Assert.Single(browser.Rows).GamePath);
    }

    private string ReviewText(AssetBrowserViewModel browser) =>
        string.Join("\n", browser.Review(Path.Combine(_dir, "reviewed.pk3")).Items.Select(i => i.Description));

    private static byte[] Read(ZipArchive archive, string name)
    {
        using var bytes = new MemoryStream();
        using var stream = archive.GetEntry(name)!.Open();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    [Fact]
    public async Task UnknownTextStagesAlongsideProfileEditsAndCanBeReopened()
    {
        byte[] data = [0xef, 0xbb, 0xbf, .. "é\r\nb\nc\r"u8];
        string path = Pack("mixed.pk3", ("models/a.skin", data), ("notes.txt", "old"u8.ToArray()),
            ("opaque", [0, 255]));
        var notes = Assert.Single(new FileService().LoadPk3(_profile, path).TextFiles);
        notes.ReplaceDocument(FaParser.Parse("new"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "notes.txt");
        using (var pending = browser.Inspect())
        {
            pending.Page(0, TestContext.Current.CancellationToken);
            Assert.False(pending.CanEdit);
        }
        browser.Selected = browser.Rows.Single(r => r.GamePath.EndsWith(".skin"));
        browser.RenameOrMove("models/b.skin");
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.True(asset.CanEdit);
            string original = asset.ReadText(TestContext.Current.CancellationToken);
            Assert.Equal("é\r\nb\nc\r", original);
            Assert.False(asset.StageText(original));
            Assert.True(asset.StageText(original.Replace("b", "ñ")));
        }
        Assert.Contains("text edit", ReviewText(browser));
        browser.Duplicate("models/c.skin");
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("é\r\nñ\nc\r", asset.ReadText(TestContext.Current.CancellationToken));
        }
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(target);
        byte[] expected = [0xef, 0xbb, 0xbf, .. "é\r\nñ\nc\r"u8];
        Assert.Equal(expected, Read(archive, "models/b.skin"));
        Assert.Equal(expected, Read(archive, "models/c.skin"));
        Assert.Equal("new"u8.ToArray(), Read(archive, "notes.txt"));
        Assert.Equal(new byte[] { 0, 255 }, Read(archive, "opaque"));
        using var originalArchive = ZipFile.OpenRead(path);
        Assert.Equal(data, Read(originalArchive, "models/a.skin"));
    }

    [Fact]
    public async Task HexPagesRespectEntryIndexAndPartialFinalRow()
    {
        byte[] bytes = new byte[AssetInspector.PageSize * 2 + 3];
        bytes[AssetInspector.PageSize] = 42;
        "A~"u8.CopyTo(bytes.AsSpan(bytes.Length - 3));
        string path = Pack("binary.pk3", ("same", [1]), ("same", bytes));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.Member.Index == 2);
        using var asset = browser.Inspect();
        Assert.Equal(2, asset.LastPage);
        Assert.StartsWith("00000000  00", asset.Page(0, TestContext.Current.CancellationToken));
        Assert.False(asset.CanEdit);
        Assert.Throws<OperationCanceledException>(() => asset.Page(1, new CancellationToken(true)));
        string last = asset.Page(2, TestContext.Current.CancellationToken);
        Assert.StartsWith("00002000  41 7E 00", last);
        Assert.EndsWith("A~.", last);
        Assert.StartsWith("00001000  2A", asset.Page(1, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => asset.Page(3, TestContext.Current.CancellationToken));
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task TextProbeChecksEntireInputOnlyOnRequest()
    {
        string path = Pack("probe.pk3", ("early", [0]), ("late", [.. Enumerable.Repeat((byte)65, 4096), 0]),
            ("bad", [0xff, 0xfe, 65]), ("other.dat", "text"u8.ToArray()), ("items.dat", "ok"u8.ToArray()));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, TestContext.Current.CancellationToken);
        foreach (var row in browser.Rows)
        {
            browser.Selected = row;
            using var asset = browser.Inspect();
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal(row.GamePath is "late" or "bad" or "items.dat", asset.CanEdit);
            if (!asset.CanEdit)
                Assert.Throws<InvalidOperationException>(() => asset.ReadText(TestContext.Current.CancellationToken));
            else if (row.GamePath != "items.dat")
                Assert.Throws<InvalidDataException>(() => asset.ReadText(TestContext.Current.CancellationToken));
        }
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task InspectAddedFileRetainsUtf8AcrossAsciiOnlyStagedVersion()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("empty.pk3"), true, TestContext.Current.CancellationToken);
        Assert.False(browser.CanInspect);
        await browser.AddAsync(WriteText("external", "é"), "scripts/new.script", TestContext.Current.CancellationToken);
        using (var first = browser.Inspect())
        {
            first.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("é", first.ReadText(TestContext.Current.CancellationToken));
            Assert.True(first.StageText("ascii"));
        }
        using (var second = browser.Inspect())
        {
            second.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("ascii", second.ReadText(TestContext.Current.CancellationToken));
            Assert.True(second.StageText("漢"));
        }
        string target = Path.Combine(_dir, "new.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal("漢"u8.ToArray(), Read(archive, "scripts/new.script"));
    }

    [Fact]
    public async Task StaleSourceReleasesOpenReplacementBeforeInspectorCloses()
    {
        string path = WriteText("source", "original");
        string input = WriteText("input", "replacement");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        using var asset = browser.Inspect();
        asset.Page(0, TestContext.Current.CancellationToken);
        File.AppendAllText(path, "changed");
        Assert.Throws<IOException>(() => asset.Page(0, TestContext.Current.CancellationToken));
        using var exclusive = File.Open(input, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedStagingTracksCurrentBytesAndRestoresOpeningChanges(bool priorChanges)
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("edit.pk3", ("file", "source"u8.ToArray())), true, TestContext.Current.CancellationToken);
        if (priorChanges)
        {
            browser.RenameOrMove("renamed");
            await browser.ReplaceAsync(WriteText("input", "replacement"), TestContext.Current.CancellationToken);
        }
        string details = browser.Selected!.Details;
        using var asset = browser.Inspect();
        asset.Page(0, TestContext.Current.CancellationToken);
        string original = asset.ReadText(TestContext.Current.CancellationToken);
        Assert.True(asset.StageText("X"));
        Assert.Equal("X", asset.OriginalText);
        Assert.False(asset.StageText("X"));
        Assert.Equal(1L, asset.Length);
        Assert.StartsWith("00000000  58", asset.Page(0, TestContext.Current.CancellationToken));
        Assert.Equal("X", asset.ReadText(TestContext.Current.CancellationToken));
        Assert.True(asset.StageText(original));
        Assert.False(asset.StageText(original));
        Assert.Equal(original, asset.ReadText(TestContext.Current.CancellationToken));
        Assert.Equal(priorChanges, browser.HasChanges);
        Assert.Equal(details, browser.Selected!.Details);
    }

    [Fact]
    public async Task OversizedLooseFileAllowsDirectJumpToLastByteAndRejectsStaleReads()
    {
        string path = WriteText("large", new string('x', AssetInspector.PageSize));
        using (var stream = File.OpenWrite(path))
        {
            stream.Position = FileService.MaxTextEntryBytes;
            stream.WriteByte(255);
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.False(asset.CanEdit);
            Assert.StartsWith("01000000  FF", asset.Page(asset.LastPage, TestContext.Current.CancellationToken));
        }
        File.AppendAllText(path, "changed");
        using var stale = browser.Inspect();
        Assert.Throws<IOException>(() => stale.Page(0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LooseUnknownTextEnforcesLegacyEncodingAndSavesOnlyToCopy()
    {
        string path = WriteText("readme", "text");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("text", asset.ReadText(TestContext.Current.CancellationToken));
            Assert.Throws<System.Text.EncoderFallbackException>(() => asset.StageText("漢"));
            Assert.True(asset.StageText("café"));
        }
        string target = Path.Combine(_dir, "copy");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 99, 97, 102, 233 }, File.ReadAllBytes(target));
        Assert.Equal("text", File.ReadAllText(path));
    }

    [Fact]
    public async Task StructuralEditsRoundTripTogetherWithoutChangingSource()
    {
        byte[] intact = [0, 255, 128, 42];
        string source = Pack("assets.pk3", ("info.txt", "before\r\n"u8.ToArray()),
            ("textures/old", [1]), ("gone", [4]), ("keep", intact));
        byte[] original = File.ReadAllBytes(source);
        var text = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        text.ReplaceDocument(FaParser.Parse("after\r\n"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "info.txt");
        browser.RenameOrMove(@"scripts\briefing.txt");
        browser.Duplicate("scripts/copy.txt");
        browser.Selected = browser.Rows.Single(r => r.GamePath == "textures/old");
        await browser.ReplaceAsync(WriteText("input", "replacement"), TestContext.Current.CancellationToken);
        browser.RenameOrMove("textures/new");
        browser.Duplicate("textures/duplicate");
        Assert.False(browser.CanExport);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "gone");
        browser.Delete();
        Assert.False(browser.CanEditPath);
        Assert.True(browser.CanExport);
        await browser.AddAsync(WriteText("skin", "model,shader"), "models/test.skin", TestContext.Current.CancellationToken);
        Assert.Equal("models/test.skin", browser.Selected?.GamePath);
        Assert.Contains("Delete #4 gone", ReviewText(browser));
        Assert.Contains("info.txt → scripts/briefing.txt", ReviewText(browser));
        string output = Path.Combine(_dir, "edited.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        Assert.False(browser.HasChanges);
        Assert.Equal(4, browser.Rows.Count);
        Assert.True(text.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var zip = ZipFile.OpenRead(output);
        Assert.Null(zip.GetEntry("info.txt"));
        Assert.Null(zip.GetEntry("textures/old"));
        Assert.Null(zip.GetEntry("gone"));
        Assert.Equal("after\r\n"u8.ToArray(), Read(zip, "scripts/briefing.txt"));
        Assert.Equal("after\r\n"u8.ToArray(), Read(zip, "scripts/copy.txt"));
        Assert.Equal("replacement"u8.ToArray(), Read(zip, "textures/new"));
        Assert.Equal("replacement"u8.ToArray(), Read(zip, "textures/duplicate"));
        Assert.Equal("model,shader"u8.ToArray(), Read(zip, "models/test.skin"));
        Assert.Equal(intact, Read(zip, "keep"));
        var reopened = new AssetBrowserViewModel(null);
        await reopened.BrowseAsync(output, true, TestContext.Current.CancellationToken);
        Assert.Equal(6, reopened.Rows.Count);
        Assert.All(reopened.Rows, r => Assert.Equal("Only copy", r.State));
    }

    [Fact]
    public async Task DeletingWinnerExposesOtherSourceAndRevertRestoresPriority()
    {
        string first = Pack("a.pk3", ("path", [1]));
        string second = Pack("z.pk3", ("PATH", [2]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(first, true, TestContext.Current.CancellationToken);
        await browser.BrowseAsync(second, true, TestContext.Current.CancellationToken);
        Assert.Equal("Winner", browser.Selected?.Priority);
        browser.Delete();
        Assert.Contains(first, ReviewText(browser));
        Assert.Equal("Only copy", browser.Rows.Single(r => r.Member.Source == first).Priority);
        browser.Revert();
        Assert.Equal("Winner", browser.Selected?.Priority);
        Assert.False(browser.HasChanges);
        browser.Duplicate("copy");
        browser.Selected = browser.Rows.Single(r => r.Member.Source == second && !r.IsNew);
        browser.Delete();
        string output = Path.Combine(_dir, "new.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(output);
        Assert.Null(zip.GetEntry("PATH"));
        Assert.Equal(new byte[] { 2 }, Read(zip, "copy"));
    }

    [Fact]
    public async Task VacatedNamesCanBeReusedAndWholeSourceRevertHandlesConflicts()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("a.pk3", ("a", [1])), true, TestContext.Current.CancellationToken);
        browser.Duplicate("extra");
        await browser.BrowseAsync(Pack("b.pk3", ("b", [2])), true, TestContext.Current.CancellationToken);
        var original = browser.Selected!;
        browser.RenameOrMove("moved/b");
        browser.Duplicate("B");
        browser.Selected = original;
        Assert.Throws<InvalidDataException>(browser.Revert);
        Assert.Throws<InvalidDataException>(() => browser.RenameOrMove("b"));
        Assert.Equal("moved/b", original.GamePath);
        browser.RevertSource();
        Assert.True(browser.HasChanges);
        Assert.Equal("b", original.GamePath);
        browser.StagedOnly = true;
        Assert.Equal("extra", Assert.Single(browser.Rows).GamePath);
        browser.Delete();
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task UnsafeOrConflictingNamesFailBeforeStagingAndCaseOnlyRenameWorks()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("a.pk3", ("a", [1]), ("folder/b", [2])), true, TestContext.Current.CancellationToken);
        foreach (string path in new[] { "", "../x", "a//b", "/x", @"C:\x", "con.txt", "x.", "x ",
                     "a/..", @"folder\B", "FOLDER", "folder/b/sub", "sub/aux.cfg", "bad\nname" })
        {
            Assert.Throws<InvalidDataException>(() => browser.RenameOrMove(path));
            Assert.Throws<InvalidDataException>(() => browser.Duplicate(path));
        }
        Assert.Throws<InvalidDataException>(() => browser.Duplicate("A"));
        Assert.False(browser.HasChanges);
        browser.RenameOrMove("A");
        string output = Path.Combine(_dir, "renamed.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal(new byte[] { 1 }, Read(zip, "A"));
        Assert.Null(zip.GetEntry("a"));
    }

    [Fact]
    public async Task ReopenAfterDeletingLastMemberAndRejectStaleEmptyInventory()
    {
        string source = Pack("last.pk3", ("last", [1]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        browser.Delete();
        string empty = Path.Combine(_dir, "empty.pk3");
        await browser.SaveAsync(empty, TestContext.Current.CancellationToken);
        var loaded = new FileService().LoadPk3(_profile, empty);
        Assert.Equal(0, loaded.TotalEntries);
        var reopened = new AssetBrowserViewModel(null);
        await reopened.BrowseAsync(empty, true, TestContext.Current.CancellationToken);
        Assert.True(Assert.Single(reopened.Rows).IsRoot);
        using (var zip = ZipFile.Open(empty, ZipArchiveMode.Update)) zip.CreateEntry("added-elsewhere");
        var stale = new AssetBrowserViewModel(_profile);
        await stale.LoadAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => stale.AddAsync(WriteText("test", "x"), "new", TestContext.Current.CancellationToken));
        Assert.False(stale.HasChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExplicitDirectoriesRejectFilePathsBeforeStaging(bool useProfile)
    {
        string source = Pack("a.pk3", ("sample", [1]));
        using (var zip = ZipFile.Open(source, ZipArchiveMode.Update)) zip.CreateEntry(@"extra\empty\");
        var browser = new AssetBrowserViewModel(useProfile ? _profile : null);
        if (useProfile)
        {
            Assert.Equal(1, new FileService().LoadPk3(_profile, source).TotalEntries);
            await browser.LoadAsync(TestContext.Current.CancellationToken);
        }
        else await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        Assert.Single(browser.Rows);
        Assert.Throws<InvalidDataException>(() => browser.Duplicate("TEXTURES"));
        Assert.Throws<InvalidDataException>(() => browser.RenameOrMove("extra"));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            browser.AddAsync(WriteText("input", "hello"), "extra/EMPTY", TestContext.Current.CancellationToken));
        Assert.False(browser.HasChanges);
        browser.Duplicate("textures/allowed");
        string output = Path.Combine(_dir, "out.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var saved = ZipFile.OpenRead(output);
        Assert.NotNull(saved.GetEntry("textures/"));
        Assert.Equal(new byte[] { 1 }, Read(saved, "textures/allowed"));
    }

    [Fact]
    public async Task AddedAndDuplicatedImportsKeepDistinctDescriptionsAndPayloads()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("empty.pk3"), true, TestContext.Current.CancellationToken);
        await browser.AddAsync(WriteText("source", "one"), "new", TestContext.Current.CancellationToken);
        Assert.Equal("Add new (replacement)", browser.Selected?.Description);
        browser.Duplicate("copy");
        Assert.Equal("Duplicate", browser.Selected?.State);
        Assert.Equal("Duplicate new → copy (replacement)", browser.Selected?.Description);
        await browser.ReplaceAsync(WriteText("alt", "two"), TestContext.Current.CancellationToken);
        browser.RenameOrMove("moved");
        Assert.Contains("Duplicate (replacement) new → moved", ReviewText(browser));
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(target);
        Assert.Equal("one"u8.ToArray(), Read(zip, "new"));
        Assert.Equal("two"u8.ToArray(), Read(zip, "moved"));
    }

    [Theory]
    [InlineData("ORIGINAL")]
    [InlineData("source.pk3")]
    public async Task StructuralEditsKeepMatchingOriginalPathAndSourceFilters(string filter)
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("source.pk3", ("original", [1])), true, TestContext.Current.CancellationToken);
        browser.Filter = filter;
        browser.ApplyFilter();
        var row = browser.Selected;
        browser.RenameOrMove("moved");
        Assert.Equal(filter, browser.Filter);
        Assert.Same(row, browser.Selected);
        browser.Delete();
        Assert.Equal(filter, browser.Filter);
        Assert.Same(row, Assert.Single(browser.Rows));
    }

    [Fact]
    public async Task RepairChecksOnlyOutputPathsAndRetainsTheSelectedMembersBytes()
    {
        string source = Pack("bad.pk3", ("../bad", [1]), ("../move", [2]), ("Same", [3]),
            ("same", [4]), ("folder", [5]), ("folder/child", [6]));
        byte[] original = File.ReadAllBytes(source);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        void Select(string name) => browser.Selected = browser.Rows.Single(r => r.Member.Name == name);
        Select("../bad");
        browser.Delete();
        browser.Revert();
        Assert.False(browser.HasChanges);
        browser.Delete();
        Select("../move");
        browser.RenameOrMove("safe");
        Select("Same");
        Assert.False(browser.CanReplace);
        browser.RenameOrMove("distinct");
        browser.Revert();
        Assert.Equal("Ambiguous", browser.Selected?.State);
        browser.RenameOrMove("distinct");
        string target = Path.Combine(_dir, "fixed.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Select("folder");
        browser.Delete();
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var saved = ZipFile.OpenRead(target);
        Assert.Null(saved.GetEntry("../bad"));
        Assert.Null(saved.GetEntry("../move"));
        Assert.Null(saved.GetEntry("folder"));
        Assert.Equal(new byte[] { 2 }, Read(saved, "safe"));
        Assert.Equal(new byte[] { 3 }, Read(saved, "distinct"));
        Assert.Equal(new byte[] { 4 }, Read(saved, "same"));
        Assert.Equal(new byte[] { 6 }, Read(saved, "folder/child"));
    }

    [Fact]
    public async Task RepairCannotApplyOneDirtyTextEditToTwoMembers()
    {
        string source = Pack("ambiguous.pk3", ("a.txt", [65]), ("A.txt", [66]));
        var files = new FileService().LoadPk3(_profile, source).TextFiles;
        files[0].ReplaceDocument(FaParser.Parse("edited"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.RenameOrMove("unique.txt");
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
    }

    [Fact]
    public async Task EmptyArchiveAcceptsImportsAndChangedInputCannotPublish()
    {
        string path = Pack("empty.pk3");
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(browser.CanAdd);
        Assert.False(browser.CanExport);
        Assert.False(browser.CanEditPath);
        string input = WriteText("input", "original");
        await browser.AddAsync(input, "file", TestContext.Current.CancellationToken);
        browser.RenameOrMove("ui/test.menu");
        browser.Duplicate("copy");
        browser.Delete();
        File.AppendAllText(input, "changed");
        string output = Path.Combine(_dir, "new.pk3");
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(output, TestContext.Current.CancellationToken));
        Assert.True(browser.HasChanges);
        Assert.False(File.Exists(output));
        browser.StagedOnly = true;
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal("originalchanged"u8.ToArray(), Read(zip, "ui/test.menu"));
        Assert.Null(zip.GetEntry("copy"));
    }

    [Fact]
    public async Task LooseFilesAndDirtyTextCannotBeDeleted()
    {
        var browser = new AssetBrowserViewModel(_profile);
        await browser.BrowseAsync(WriteText("loose", "a"), false, TestContext.Current.CancellationToken);
        Assert.False(browser.CanEditPath);
        Assert.Throws<InvalidOperationException>(browser.Delete);
        Assert.Throws<InvalidOperationException>(() => browser.Duplicate("other"));
        string path = Pack("dirty.pk3", ("dirty.txt", "old"u8.ToArray()));
        var file = Assert.Single(new FileService().LoadPk3(_profile, path).TextFiles);
        file.ReplaceDocument(FaParser.Parse("edited"));
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.Member.Archived);
        Assert.Throws<InvalidOperationException>(browser.Delete);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task ProfileLoadCanRetryAfterCancellationAndKeepsStagedRowsOnRepeat()
    {
        string archive = Pack("assets.pk3", ("a", [1]), ("b", [2]));
        string loose = WriteText("loose", "original");
        var files = new FileService();
        files.LoadPk3(_profile, archive);
        files.LoadLooseFiles(_profile, [loose]);
        var browser = new AssetBrowserViewModel(_profile);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            browser.LoadAsync(new CancellationToken(true)));
        await Task.WhenAll(browser.LoadAsync(TestContext.Current.CancellationToken), browser.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Equal(3, browser.Rows.Count);
        await browser.ReplaceAsync(loose, TestContext.Current.CancellationToken);
        var staged = browser.Selected;
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, browser.Rows.Count);
        Assert.Same(staged, browser.Selected);
        Assert.True(browser.CanRevert);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            browser.BrowseAsync(Path.Combine(_dir, ".", "assets.pk3"), true, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BrowseNormalizesAliasesBeforeSelectingOrRejectingDuplicates(bool archive)
    {
        string path = archive ? Pack("a.pk3", ("a", [1])) : WriteText("a", "data");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(WriteText("first", "first"), false, TestContext.Current.CancellationToken);
        await browser.BrowseAsync(Path.Combine(_dir, ".", Path.GetFileName(path)), archive, TestContext.Current.CancellationToken);
        Assert.Equal(Path.GetFullPath(path), browser.Selected?.Member.Source);
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.BrowseAsync(path, archive, TestContext.Current.CancellationToken));
        Assert.Equal(2, browser.Rows.Count);
    }

    [Fact]
    public async Task StagingRevertAndSaveNotifyComputedState()
    {
        var browser = new AssetBrowserViewModel(null);
        Assert.False(browser.CanReplace);
        await browser.BrowseAsync(WriteText("input", "old"), false, TestContext.Current.CancellationToken);
        Assert.True(browser.CanReplace);
        var changes = new List<bool>();
        var summaries = new List<string>();
        browser.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(browser.HasChanges)) changes.Add(browser.HasChanges);
            if (args.PropertyName == nameof(browser.Summary)) summaries.Add(browser.Summary);
        };
        string replacement = WriteText("replacement", "new");
        await browser.ReplaceAsync(replacement, TestContext.Current.CancellationToken);
        browser.Revert();
        await browser.ReplaceAsync(replacement, TestContext.Current.CancellationToken);
        await browser.SaveAsync(Path.Combine(_dir, "copy"), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { true, false, true, false }, changes);
        Assert.Collection(summaries,
            value => Assert.EndsWith("1 staged", value),
            value => Assert.EndsWith("0 staged", value),
            value => Assert.EndsWith("1 staged", value),
            value => Assert.EndsWith("0 staged", value));
    }

    [Fact]
    public async Task MixedArchiveSavePreservesOriginalAndUntouchedBytes()
    {
        byte[] payload = [0, 255, 128, 42];
        string source = Pack("a.pk3", ("textures/Alpha", payload), ("b.odd", []),
            ("c.dat", payload), ("info.txt", "old\r\n"u8.ToArray()));
        byte[] original = File.ReadAllBytes(source);
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        file.ReplaceDocument(FaParser.Parse("new\r\n"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(4, browser.Rows.Count);
        browser.Filter = "ALPHA";
        browser.ApplyFilter();
        Assert.Equal(1, Assert.Single(browser.Rows).Member.Index);
        await browser.ReplaceAsync(WriteText("one", "first"), TestContext.Current.CancellationToken);
        string exported = Path.Combine(_dir, "export");
        await browser.ExportAsync(exported, TestContext.Current.CancellationToken);
        Assert.Equal(payload, File.ReadAllBytes(exported));
        browser.Filter = "b.odd";
        browser.ApplyFilter();
        await browser.ReplaceAsync(WriteText("two", "second"), TestContext.Current.CancellationToken);
        Assert.Contains("info.txt", ReviewText(browser));
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.False(browser.HasChanges);
        Assert.True(file.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var zip = ZipFile.OpenRead(target);
        Assert.Equal("first"u8.ToArray(), Read(zip, "textures/Alpha"));
        Assert.Equal("second"u8.ToArray(), Read(zip, "b.odd"));
        Assert.Equal(payload, Read(zip, "c.dat"));
        Assert.Equal("new\r\n"u8.ToArray(), Read(zip, "info.txt"));
        Assert.NotNull(zip.GetEntry("textures/"));
    }

    [Fact]
    public async Task LooseBinaryPathsPersistAndSaveSeparately()
    {
        string dat = WriteText("binary.dat", "\0\0\0\0");
        string other = WriteText("custom", "raw");
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.OpenPathsAsync([], [dat, other]);
        Assert.Equal(new[] { dat, other }, _profile.Settings.LoosePaths);
        Assert.Empty(_profile.Files);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        await browser.ReplaceAsync(other, TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Last();
        await browser.ReplaceAsync(dat, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(other, TestContext.Current.CancellationToken));
        string target = Path.Combine(_dir, "copy");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(File.ReadAllBytes(dat), File.ReadAllBytes(target));
        Assert.Equal("raw", File.ReadAllText(other));
        browser.StagedOnly = true;
        Assert.Equal(dat, Assert.Single(browser.Rows).Member.Source);
        browser.Revert();
        Assert.Empty(browser.Rows);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public void SuggestedPk3NameWinsOverItsSource()
    {
        string source = Path.Combine(_dir, "MBII", "name.pk3");
        string suggested = AssetBrowserViewModel.SuggestSaveName(source);
        Assert.Equal("name_edited.pk3", suggested);
        Assert.True(Pk3Ordering.Compare(Path.Combine(_dir, "MBII", suggested), source) > 0);
        Assert.Equal("model_edited.glm", AssetBrowserViewModel.SuggestSaveName("model.glm"));
    }

    [Theory]
    [InlineData("textures/a.tga", "textures/a.tga")]
    [InlineData("textures/a.tga", "Textures/A.tga")]
    [InlineData("textures/a.tga", "textures\\a.tga")]
    public async Task LastMemberAtOnePathIsReadAndListedFirst(string first, string last)
    {
        string source = Pack("a.pk3", (first, [1]), ("textures/a.jpg", [2]), (last, [3]));
        new FileService().LoadPk3(_profile, source);

        Assert.Equal([3], new AssetResolver(_profile).ReadBytes("textures/a.tga", cancellation: TestContext.Current.CancellationToken));
        // The extension lookup keeps its order: another format is not a duplicate.
        Assert.True(_profile.Assets.TryGetImageSource("textures/a", out var image));
        Assert.Equal(last, image.EntryName);

        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        var rows = browser.Rows.Where(r => r.State == "Ambiguous").ToArray();
        // Pack writes a folder entry first.
        Assert.Equal([3, 1], rows.Select(r => r.Member.Index));
    }

    [Fact]
    public async Task PriorityUsesVirtualFoldersArchiveOrderAndLooseAddOrder()
    {
        var files = new FileService();
        string a = WriteText("first/textures/a", "a");
        string b = WriteText("second/textures/A", "b");
        files.LoadLooseFiles(_profile, [a, b]);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Path.GetFullPath(b), browser.Rows[0].Member.Source);
        Assert.Equal("Winner", browser.Rows[0].State);
        string z = Pack("z.pk3", ("textures/a", []));
        await browser.BrowseAsync(z, true, TestContext.Current.CancellationToken);
        await browser.BrowseAsync(Pack("a.pk3", ("Textures/A", [])), true, TestContext.Current.CancellationToken);
        Assert.Equal(z, browser.Rows[0].Member.Source);
        Assert.All(browser.Rows.Skip(1), row => Assert.Equal("Shadowed", row.State));
    }

    [Fact]
    public async Task UnchangedAndRestoredAmbiguousPathsDoNotIntroduceNewConflicts()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("duplicate.pk3", ("dir/A", [1]), ("dir/a", [2])), true, TestContext.Current.CancellationToken);
        var original = browser.Rows.Single(row => row.GamePath == "dir/A");
        browser.Selected = original;
        browser.RenameOrMove(@"dir\A");
        Assert.False(browser.HasChanges);
        Assert.Throws<InvalidDataException>(() => browser.RenameOrMove("dir/a"));
        browser.RenameOrMove("unique");
        browser.RenameOrMove("unique");
        Assert.True(browser.CanRevert);
        browser.RenameOrMove(@"dir\A");
        Assert.False(browser.HasChanges);
        Assert.Same(original, browser.Selected);
        Assert.Equal("Ambiguous", original.State);
    }

    [Fact]
    public async Task AmbiguousNamesAreIndividuallyExportableButNotReplaceable()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("dup.pk3", ("A", [1]), ("a", [2]), ("a", [3])), true, TestContext.Current.CancellationToken);
        foreach (var row in browser.Rows)
        {
            browser.Selected = row;
            Assert.Equal("Ambiguous", row.State);
            Assert.False(browser.CanReplace);
            string target = Path.Combine(_dir, $"out{row.Member.Index}");
            await browser.ExportAsync(target, TestContext.Current.CancellationToken);
            Assert.Equal(row.Member.Index, (int)File.ReadAllBytes(target)[0]);
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.ReplaceAsync(target, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task FailedAndCanceledSavesRetainReplacementAndDiscardTemporaryFiles()
    {
        string source = Pack("source.pk3", ("original", [1]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        string change = WriteText("replacement", "new");
        await browser.ReplaceAsync(change, TestContext.Current.CancellationToken);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.SaveAsync(target, new CancellationToken(true)));
        var modified = File.GetLastWriteTimeUtc(change);
        File.WriteAllText(change, "alt");
        File.SetLastWriteTimeUtc(change, modified);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        await browser.ReplaceAsync(change, TestContext.Current.CancellationToken);
        File.AppendAllText(source, "changed");
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.True(browser.CanRevert);
    }

    [Fact]
    public async Task BadChecksumDoesNotPublishCorruptExportOrRepackedArchive()
    {
        string path = Pack("bad.pk3", ("broken", [1, 2, 3]), ("other", [4]));
        byte[] bytes = File.ReadAllBytes(path);
        int name = bytes.AsSpan().LastIndexOf("broken"u8);
        // The CRC is at offset 16 of the 46-byte ZIP central-directory header.
        bytes[name - 46 + 16] ^= 1;
        File.WriteAllBytes(path, bytes);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, TestContext.Current.CancellationToken);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.ExportAsync(target, TestContext.Current.CancellationToken));
        browser.Selected = browser.Rows.Last();
        await browser.ReplaceAsync(WriteText("input", "new"), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task RefusesUnsafeArchiveAndConflictingTextEdit()
    {
        string source = Pack("a.pk3", ("note.txt", "old"u8.ToArray()), ("../escape", []));
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Filter = "note";
        browser.ApplyFilter();
        string input = WriteText("input", "new");
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        file.ReplaceDocument(FaParser.Parse("dirty"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.ReplaceAsync(input, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task LooseTexturesAndSoundsAreRestoredWithTheProfile()
    {
        string texture = WriteText("textures/wall.png", "image");
        string sound = WriteText("sound/hit.wav", "audio");
        var settings = new ProfileSettings { Name = "restart" };
        var first = TestApp.CreateViewModel(profiles: [settings]);
        first.SetActiveProfile(new GameProfile(settings));
        await first.OpenPathsAsync([], [texture, sound]);

        string json = System.Text.Json.JsonSerializer.Serialize(settings);
        var stored = System.Text.Json.JsonSerializer.Deserialize<ProfileSettings>(json)!;
        var second = TestApp.CreateViewModel(new AppSettings { LastProfileId = stored.Id }, [stored]);
        await second.InitializeAsync();

        // The app opens the browser this way, but the member is not public.
        var browser = (AssetBrowserViewModel)typeof(MainViewModel).GetMethod("CreateAssetBrowser",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(second, [null])!;
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new[] { sound, texture }.Select(Path.GetFullPath), browser.Rows.Select(r => r.Member.Source).Order());
    }

    [Fact]
    public async Task FastTypingAppliesOnlyLastFilterAndKeepsMatchingSelection()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("many.pk3", ("a.bin", [1]), ("b.bin", [2]), ("c.dat", [3])), true, TestContext.Current.CancellationToken);
        var selected = browser.Selected = browser.Rows.Single(r => r.GamePath == "b.bin");
        int changes = 0;
        browser.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(browser.Rows)) changes++; };
        foreach (string filter in new[] { "c.dat", ".", ".b", ".bi", ".bin" }) browser.Filter = filter;
        await browser.PendingFilter;
        Assert.Equal(1, changes);
        Assert.Equal(["a.bin", "b.bin"], browser.Rows.Select(r => r.GamePath));
        Assert.Same(selected, browser.Selected);
        browser.Filter = "c.dat";
        browser.ApplyFilter();
        Assert.Equal("c.dat", Assert.Single(browser.Rows).GamePath);
        await browser.PendingFilter;
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task DelayedFilterReportsFailureAndAcceptsMoreTyping()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("filter.pk3", ("a.bin", [1]), ("b.bin", [2])), true, TestContext.Current.CancellationToken);
        static void Fail(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(AssetBrowserViewModel.Rows))
                throw new InvalidOperationException("Cannot update rows");
        }
        browser.PropertyChanged += Fail;
        browser.Filter = "a.bin";
        await browser.PendingFilter;
        Assert.Contains("Cannot update rows", browser.Status);
        browser.PropertyChanged -= Fail;
        browser.Filter = "b.bin";
        await browser.PendingFilter;
        Assert.Equal("b.bin", Assert.Single(browser.Rows).GamePath);
    }
}
