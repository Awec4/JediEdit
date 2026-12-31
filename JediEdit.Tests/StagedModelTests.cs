using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class StagedModelTests : TempFolderTests
{
    private const string Exhaust = "*exhaust1";
    private readonly GameProfile _profile = new(new ProfileSettings());

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(bytes);
    }

    private static Dictionary<string, byte[]> ReadAll(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        });
    }

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var entry in entries) Add(zip, entry.Path, entry.Data);
        return path;
    }

    private static async Task<AssetBrowserViewModel> Browse(GameProfile profile)
    {
        var browser = new AssetBrowserViewModel(profile, templates: TestApp.Templates());
        await browser.LoadAsync(default);
        return browser;
    }

    private static void Select(AssetBrowserViewModel browser, string path) =>
        browser.Selected = browser.Rows.Single(r => r.GamePath == path);

    private static async Task Assign(AssetBrowserViewModel browser, string surface, DamageRegion region)
    {
        var editor = await browser.EditModelAsync(default);
        editor.Tab = 1;
        editor.SurfaceIndex = Array.IndexOf(editor.Surfaces, surface);
        editor.Region = region;
        editor.Assign();
        editor.Stage();
    }

    private static string[] Names(byte[] glm) => GlmReader.Read(glm).Surfaces.Select(s => s.Name).ToArray();

    [Fact]
    public async Task ValidateModelChecksStagedAnimationAndEveryLevelBeforeExport()
    {
        var token = TestContext.Current.CancellationToken;
        const string model = "models/test/model.glm", rig = "models/test/rig.gla";
        var gla = ModelFixtures.Gla((ModelFixtures.Turn(0), default), (ModelFixtures.Turn(45), default));
        var bytes = ModelFixtures.TwoLevels();
        bytes.AsSpan(72, 64).Clear();
        "/models/test/rig"u8.CopyTo(bytes.AsSpan(72));
        string pk3 = Pack("test.pk3", (model, bytes), (rig, gla));
        new FileService().LoadPk3(_profile, pk3);
        var browser = await Browse(_profile);
        Select(browser, model);
        Assert.Contains("2 detail levels", await browser.ValidateModelAsync(token));
        Select(browser, rig);
        int offset = BitConverter.ToInt32(gla, 80) + 3;
        gla[offset] = 255;
        string bad = Path.Combine(_dir, "bad.gla");
        File.WriteAllBytes(bad, gla);
        await browser.ReplaceAsync(bad, token);
        Select(browser, model);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => browser.ValidateModelAsync(token));
        Assert.Contains(rig, error.Message);
        Assert.Contains($"byte {offset}", error.Message);
        Select(browser, rig);
        browser.Revert();
        browser.Delete();
        Select(browser, model);
        await Assert.ThrowsAsync<FileNotFoundException>(() => browser.ValidateModelAsync(token));
        Select(browser, rig);
        browser.Revert();
        Select(browser, model);
        Assert.Contains("2 frames", await browser.ValidateModelAsync(token));
        var invalid = Path.Combine(_dir, "bad.glm");
        File.WriteAllBytes(invalid, bytes[..^1]);
        await browser.ReplaceAsync(invalid, token);
        error = await Assert.ThrowsAsync<InvalidDataException>(() => browser.ValidateModelAsync(token));
        Assert.Contains(model, error.Message);
        Assert.Contains("byte 160", error.Message);
        Assert.Equal(bytes, ReadAll(pk3)[model]);
    }

    [Fact]
    public async Task RenameModelEditAndUnsavedTextAreSavedTogether()
    {
        string source = ModelFixtures.WriteVehicles(Path.Combine(_dir, "source.pk3"));
        using (var zip = ZipFile.Open(source, ZipArchiveMode.Update))
        {
            Add(zip, "keep.dat", [0, 255, 4]);
            Add(zip, "old.bin", [9]);
            Add(zip, "notes.txt", "old"u8.ToArray());
        }
        byte[] archive = File.ReadAllBytes(source);
        var before = ReadAll(source);
        new FileService().LoadPk3(_profile, source);
        var notes = _profile.Files.Single(f => f.EntryPath == "notes.txt");
        notes.ReplaceDocument(FaParser.Parse("new"));
        string glm = ModelFixtures.ModelPath(ModelFixtures.UnmappedFighter);

        var browser = await Browse(_profile);
        Select(browser, "old.bin");
        browser.RenameOrMove("new.bin");
        Select(browser, glm);
        await Assign(browser, "wingl", DamageRegion.Left);
        Assert.Equal("Edit model", browser.Selected!.State);

        string target = Path.Combine(_dir, "source_edited.pk3");
        var review = browser.Review(target);
        Assert.True(review.CanSave);
        Assert.Equal(3, review.Rows.Count);
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.SaveAsync(target, canceled.Token));
        }
        Assert.False(File.Exists(target));
        Assert.Equal(3, browser.Review(target).Rows.Count);
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(archive, File.ReadAllBytes(source));
        Assert.True(notes.HasPendingEdits);

        var after = ReadAll(target);
        Assert.Contains("l_wing1_wingl", Names(after[glm]));
        Assert.Equal("new"u8.ToArray(), after["notes.txt"]);
        Assert.Equal(before["old.bin"], after["new.bin"]);
        Assert.False(after.ContainsKey("old.bin"));
        Assert.Equal(before.Count, after.Count);
        foreach (string name in before.Keys.Except([glm, "notes.txt", "old.bin"])) Assert.Equal(before[name], after[name]);

        var reopened = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(reopened, source);
        new FileService().LoadPk3(reopened, target);
        Assert.Equal(target, new AssetResolver(reopened).Resolve(glm)?.ArchivePath);
        var rows = (await Browse(reopened)).Rows.Where(r => r.GamePath == glm).ToDictionary(r => r.Member.Source, r => r.State);
        Assert.Equal(("Winner", "Shadowed"), (rows[target], rows[source]));
    }

    [Fact]
    public async Task SecondEditStartsFromTheStagedModelAndRevertRestoresIt()
    {
        string source = Pack("a.pk3", ("models/ship.glm", GlmReaderTests.Fixture(third: Exhaust)));
        var browser = new AssetBrowserViewModel(null, templates: TestApp.Templates());
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        string original = browser.Selected!.SizeText;
        await Assign(browser, "Body", DamageRegion.Left);
        browser.RenameOrMove("models/moved.glm");
        Assert.Contains("(model edit)", browser.Selected!.Description);
        var editor = await browser.EditModelAsync(TestContext.Current.CancellationToken);
        Assert.Contains("l_wing1_Body", editor.Surfaces);
        Assert.Contains("bind pose", editor.Location);
        Assert.False(editor.IsLoose);
        Assert.Throws<InvalidOperationException>(editor.Stage);
        editor.Adjust(System.Numerics.Vector3.UnitX, default);
        editor.Stage();

        string target = Path.Combine(_dir, "out.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        byte[] saved = Assert.Single(ReadAll(target), e => e.Key == "models/moved.glm").Value;
        Assert.Contains("l_wing1_Body", Names(saved));
        Assert.NotEqual(GlmReader.Read(GlmReaderTests.Fixture(third: Exhaust), TestContext.Current.CancellationToken).Surfaces[2].Vertices[2].Position,
            GlmReader.Read(saved, TestContext.Current.CancellationToken).Surfaces[2].Vertices[2].Position);

        await Assign(browser, "Body", DamageRegion.Right);
        browser.Revert();
        Assert.False(browser.HasChanges);
        Assert.Equal(original, browser.Selected!.SizeText);
        Assert.Contains("Body", (await browser.EditModelAsync(TestContext.Current.CancellationToken)).Surfaces);
    }

    [Fact]
    public async Task LooseModelIsStagedAndSavedAsACopy()
    {
        string path = Path.Combine(_dir, "ship.glm");
        byte[] original = GlmReaderTests.Fixture(third: Exhaust);
        File.WriteAllBytes(path, original);
        var browser = new AssetBrowserViewModel(null, templates: TestApp.Templates());
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        await Assign(browser, "Body", DamageRegion.Front);
        string target = Path.Combine(_dir, "ship_edited.glm");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Contains("nose_Body", Names(File.ReadAllBytes(target)));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task ChangedRowOrSourceRefusesTheStagedModel()
    {
        string source = Pack("a.pk3", ("models/ship.glm", GlmReaderTests.Fixture(third: Exhaust)));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        var editor = await browser.EditModelAsync(TestContext.Current.CancellationToken);
        editor.Adjust(System.Numerics.Vector3.UnitX, default);
        browser.RenameOrMove("models/other.glm");
        Assert.Throws<InvalidOperationException>(editor.Stage);
        browser.Revert();

        editor = await browser.EditModelAsync(TestContext.Current.CancellationToken);
        editor.Adjust(System.Numerics.Vector3.UnitX, default);
        using (var zip = ZipFile.Open(source, ZipArchiveMode.Update)) Add(zip, "more", [1]);
        Assert.Throws<IOException>(editor.Stage);
        Assert.False(browser.HasChanges);
        await Assert.ThrowsAsync<IOException>(() => browser.EditModelAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OnlyVehicleModelsAreEditable()
    {
        const string ship = "models/players/ship/model.glm";
        byte[] plain = GlmReaderTests.Fixture();
        string source = Pack("a.pk3", (ship, plain), ("models/players/man/model.glm", plain), ("models/a.md3", [1]),
            ("ext_data/vehicles/ship.veh", "Ship\n{\n name Ship\n model SHIP\n}\n"u8.ToArray()));
        new FileService().LoadPk3(_profile, source);
        var browser = await Browse(_profile);
        Select(browser, "models/a.md3");
        Assert.False(browser.CanEditModel);
        Select(browser, "models/players/man/model.glm");
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.EditModelAsync(TestContext.Current.CancellationToken));
        Select(browser, ship);
        browser.RenameOrMove("models/players/renamed/model.glm");
        // The .veh file still names the original path.
        Assert.NotNull(await browser.EditModelAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddedGlmCanBeEditedAndStaged()
    {
        string source = Pack("a.pk3", ("keep.bin", [1]));
        string input = Path.Combine(_dir, "added.glm");
        File.WriteAllBytes(input, GlmReaderTests.Fixture(third: Exhaust));
        var browser = new AssetBrowserViewModel(null, templates: TestApp.Templates());
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        await browser.AddAsync(input, "models/added.glm", TestContext.Current.CancellationToken);
        Assert.Equal("models/added.glm", browser.Selected?.GamePath);
        Assert.True(browser.CanEditModel);

        await Assign(browser, "Body", DamageRegion.Front);
        Assert.Equal("Add", browser.Selected!.State);

        string target = Path.Combine(_dir, "out.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        var after = ReadAll(target);
        Assert.Contains("nose_Body", Names(after["models/added.glm"]));
        Assert.Equal(new byte[] { 1 }, after["keep.bin"]);
    }

    [Fact]
    public async Task DuplicatedGlmCanBeEditedAndStaged()
    {
        string source = Pack("a.pk3", ("models/ship.glm", GlmReaderTests.Fixture(third: Exhaust)));
        var browser = new AssetBrowserViewModel(null, templates: TestApp.Templates());
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        browser.Duplicate("models/copy.glm");
        Assert.Equal("models/copy.glm", browser.Selected?.GamePath);
        Assert.True(browser.CanEditModel);

        await Assign(browser, "Body", DamageRegion.Left);
        Assert.Contains("(model edit)", browser.Selected!.Description);

        string target = Path.Combine(_dir, "out.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        var after = ReadAll(target);
        Assert.Contains("l_wing1_Body", Names(after["models/copy.glm"]));
        Assert.Contains("Body", Names(after["models/ship.glm"]));
        Assert.DoesNotContain("l_wing1_Body", Names(after["models/ship.glm"]));
    }

    [Fact]
    public async Task InspectorReadsTheStagedModelBytes()
    {
        byte[] glm = GlmReaderTests.Fixture(third: Exhaust);
        string source = Pack("a.pk3", ("models/ship.glm", glm));
        var browser = new AssetBrowserViewModel(null, templates: TestApp.Templates());
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        await Assign(browser, "Body", DamageRegion.Left);

        using var inspector = browser.Inspect();
        Assert.Equal(glm.Length, inspector.Length);
        // The renamed surface straddles a hex-dump row, so only its first fragment is contiguous.
        Assert.Contains("l_wing1_", inspector.Page(0, TestContext.Current.CancellationToken));
    }
}
