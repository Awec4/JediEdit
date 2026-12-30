using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetTargetTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var entry in entries)
            {
                using var output = zip.CreateEntry(entry.Path).Open();
                output.Write(entry.Data);
            }
        }
        new FileService().LoadPk3(_profile, path);
        return path;
    }

    private async Task<AssetBrowserViewModel> Browse()
    {
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(default);
        return browser;
    }

    private static async Task<AssetTarget> Choose(AssetBrowserViewModel browser, Func<AssetRow, bool> match)
    {
        browser.Selected = browser.Rows.Single(match);
        return await browser.ChooseTargetAsync(default);
    }

    [Fact]
    public async Task EachKindOfMemberGetsItsEditorAndNothingChanges()
    {
        var glm = GlmReaderTests.Fixture();
        string path = Pack("a.pk3", ("notes.txt", "text"u8.ToArray()), ("models/good.glm", glm),
            ("models/cut.glm", glm[..200]), ("models/wrong.md3", glm), ("sound/a.wav", [1]), ("binary.cfg", [0, 1, 0, 2]));
        byte[] original = File.ReadAllBytes(path);
        var browser = await Browse();

        var text = await Choose(browser, r => r.GamePath == "notes.txt");
        Assert.Equal(AssetEditorKind.Text, text.Kind);
        Assert.Same(_profile.Files.Single(f => f.EntryPath == "notes.txt"), text.File);
        var model = await Choose(browser, r => r.GamePath == "models/good.glm");
        Assert.Equal(AssetEditorKind.Model, model.Kind);
        Assert.Equal("models/good.glm", model.ModelPath);
        foreach (string name in new[] { "models/cut.glm", "models/wrong.md3", "sound/a.wav", "binary.cfg" })
        {
            var target = await Choose(browser, r => r.GamePath == name);
            Assert.Equal((name, AssetEditorKind.Inspector), (name, target.Kind));
            Assert.NotEmpty(target.Reason);
        }

        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.DoesNotContain(_profile.Files, f => f.HasPendingEdits);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task ShadowedTextOpensItsOwnCopyButShadowedModelsAreInspected()
    {
        var glm = GlmReaderTests.Fixture();
        string first = Pack("a.pk3", ("notes.txt", "old"u8.ToArray()), ("models/a.glm", glm));
        string second = Pack("b.pk3", ("notes.txt", "new"u8.ToArray()), ("models/a.glm", glm));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        vm.RebuildRows();
        var browser = vm.CreateAssetBrowser();
        await browser.LoadAsync(TestContext.Current.CancellationToken);

        var target = await Choose(browser, r => r.GamePath == "notes.txt" && r.Member.Source == first);
        AssetTarget? shown = null;
        vm.AssetOpened += t => shown = t;
        await vm.OpenAssetAsync(target);
        Assert.Equal(first, vm.SelectedRow?.Entry.File.SourcePk3Path);
        Assert.Same(target, shown);

        Assert.Equal(AssetEditorKind.Inspector, (await Choose(browser, r => r.GamePath == "models/a.glm" && r.Member.Source == first)).Kind);
        var winner = await Choose(browser, r => r.GamePath == "models/a.glm" && r.Member.Source == second);
        await vm.OpenAssetAsync(winner);
        Assert.True(vm.SelectionPreview.TabActive);
        Assert.Equal("models/a.glm", vm.ModelPreview.Path);
    }

    [Fact]
    public async Task UnopenedLooseWinnerInTheGameFolderKeepsThePreviewFromShowingAnotherCopy()
    {
        string game = Path.Combine(_dir, "MBII");
        string loose = Path.Combine(game, "models", "a.glm");
        Directory.CreateDirectory(Path.GetDirectoryName(loose)!);
        File.WriteAllBytes(loose, GlmReaderTests.Fixture());
        Directory.CreateDirectory(Path.Combine(_dir, "base"));
        _profile.UpdateSettings(new ProfileSettings { GameDirectory = game });
        Pack(Path.Combine("base", "a.pk3"), ("models/a.glm", GlmReaderTests.Fixture()));
        var browser = await Browse();
        Assert.Equal("Only copy", browser.Rows.Single().Priority);
        Assert.Equal(AssetEditorKind.Inspector, (await Choose(browser, _ => true)).Kind);
    }

    [Fact]
    public async Task AmbiguousMembersReachTheInspector()
    {
        Pack("a.pk3", ("notes.txt", "one"u8.ToArray()), ("NOTES.txt", "two"u8.ToArray()));
        var browser = await Browse();
        foreach (var row in browser.Rows.ToArray())
            Assert.Equal(AssetEditorKind.Inspector, (await Choose(browser, r => r == row)).Kind);
    }

    [Fact]
    public async Task StagedChangesAndSessionSourcesKeepTheBrowserOpen()
    {
        Pack("a.pk3", ("notes.txt", "one"u8.ToArray()), ("other", [1]));
        string session = Path.Combine(_dir, "session.pk3");
        using (var zip = ZipFile.Open(session, ZipArchiveMode.Create)) zip.CreateEntry("session.txt");
        var browser = await Browse();
        await browser.BrowseAsync(session, true, TestContext.Current.CancellationToken);
        var target = await Choose(browser, r => r.GamePath == "session.txt");
        Assert.Equal(AssetEditorKind.Blocked, target.Kind);
        Assert.Contains("profile first", target.Reason);

        browser.Selected = browser.Rows.Single(r => r.GamePath == "notes.txt");
        browser.RenameOrMove("renamed.txt");
        target = await Choose(browser, r => r.GamePath == "renamed.txt");
        Assert.Equal(AssetEditorKind.Blocked, target.Kind);
        Assert.Contains("staged changes", target.Reason);
        Assert.Equal(AssetEditorKind.Inspector, (await Choose(browser, r => r.GamePath == "other")).Kind);
        browser.RevertSource();
    }

    [Fact]
    public async Task BrowsableMapOpensItsMainWindowRow()
    {
        Pack("a.pk3", ("maps/a.bsp", [.."RBSP"u8, 0, 1]));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        vm.RebuildRows();
        var browser = vm.CreateAssetBrowser();
        await browser.LoadAsync(TestContext.Current.CancellationToken);

        var target = await Choose(browser, r => r.GamePath == "maps/a.bsp");
        Assert.Equal(AssetEditorKind.Text, target.Kind);
        Assert.Same(_profile.Files.Single(f => f.EntryPath == "maps/a.bsp"), target.File);

        await vm.OpenAssetAsync(target);
        Assert.Equal(".bsp", vm.SelectedRow?.Extension);
    }

    [Fact]
    public async Task TextWithoutAMainWindowRowGoesToTheInspector()
    {
        Pack("a.pk3", ("notes.txt", "one"u8.ToArray()));
        var browser = new AssetBrowserViewModel(_profile, hasEntry: _ => false);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        var target = await Choose(browser, r => r.GamePath == "notes.txt");
        Assert.Equal(AssetEditorKind.Inspector, target.Kind);
        Assert.Contains("no row", target.Reason);
    }
}
