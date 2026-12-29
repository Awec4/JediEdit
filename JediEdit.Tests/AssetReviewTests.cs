using System.IO.Compression;
using System.Security.Cryptography;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetReviewTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private string Pack(string name, params (string Path, string Text)[] entries)
    {
        string path = Path.GetFullPath(Path.Combine(_dir, name));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var entry in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(entry.Path).Open());
                writer.Write(entry.Text);
            }
        }
        new FileService().LoadPk3(_profile, path);
        return path;
    }

    private async Task<AssetBrowserViewModel> Browse()
    {
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(default);
        return browser;
    }

    private static void Select(AssetBrowserViewModel browser, string source, string path) =>
        browser.Selected = browser.Rows.Single(r => r.Member.Source == source && r.GamePath == path);

    [Fact]
    public async Task HundredChangesWithOneBasenameKeepTheirPathsApart()
    {
        string source = Pack("a.pk3", Enumerable.Range(0, 100).Select(i => ($"textures/{i:00}/stone.tga", $"{i}")).ToArray());
        string input = WriteText("input", "replacement");
        var browser = await Browse();
        foreach (var row in browser.Rows.ToArray())
        {
            browser.Selected = row;
            await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        }

        string target = Path.Combine(_dir, "a_edited.pk3");
        var review = browser.Review(target);
        Assert.True(review.CanSave);
        Assert.Equal(100, review.Rows.Count);
        Assert.Equal(100, review.Rows.Select(r => r.Paths).Distinct().Count());
        string hash = Convert.ToHexString(SHA256.HashData("replacement"u8));
        Assert.All(review.Rows, r =>
        {
            Assert.Equal(hash, r.Sha256);
            Assert.Contains($"Projected winner of {r.NewPath}: the output", r.Description);
        });
        Assert.Contains(source, review.Saved.Description);
        Assert.Contains(target, review.Saved.Description);
    }

    [Fact]
    public async Task OutputNameAndFolderDecideTheProjectedWinner()
    {
        string source = Pack("MBII/m.pk3", ("a.bin", "1"));
        var browser = await Browse();
        await browser.ReplaceAsync(WriteText("input", "2"), TestContext.Current.CancellationToken);

        string Winner(string target) => Assert.Single(browser.Review(Path.Combine(_dir, target)).Rows).Winners;
        Assert.Equal("Projected winner of a.bin: the output", Winner("MBII/m_edited.pk3"));
        // Each of these loses to the source: an earlier name, a base folder and a downloaded pk3.
        foreach (string target in new[] { "MBII/a.pk3", "base/z.pk3", "MBII/dl_z.pk3" })
            Assert.Equal($"Projected winner of a.bin: {source}. Without that source: the output", Winner(target));
        // The same name in another folder has no defined order.
        Assert.Contains("undecided", Winner("other/m.pk3"));
    }

    [Fact]
    public async Task SourcesWithOneFileNameAreGroupedByFullPathAndOnlyOneIsSaved()
    {
        string first = Pack("one/same.pk3", ("a.bin", "1"));
        string second = Pack("two/same.pk3", ("b.bin", "2"));
        var browser = await Browse();
        Select(browser, first, "a.bin");
        browser.RenameOrMove("a2.bin");
        Select(browser, second, "b.bin");
        browser.RenameOrMove("b2.bin");

        string target = Path.Combine(_dir, "out.pk3");
        var review = browser.Review(target);
        Assert.Equal(second, review.Source);
        Assert.Equal("b.bin → b2.bin", Assert.Single(review.Rows).Paths);
        var other = Assert.Single(review.StillStaged);
        Assert.Equal(first, other.Location);
        Assert.Equal("a.bin → a2.bin", Assert.Single(other.Rows).Paths);

        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.True(browser.HasChanges);
        Select(browser, first, "a2.bin");
        Assert.Empty(browser.Review(Path.Combine(_dir, "next.pk3")).StillStaged);
    }

    [Fact]
    public async Task RemovedWinnerNamesTheCopyThatRemains()
    {
        string first = Pack("a.pk3", ("a.bin", "1"));
        string second = Pack("b.pk3", ("a.bin", "2"), ("only.bin", "3"));
        var browser = await Browse();
        Select(browser, second, "a.bin");
        browser.Delete();
        Select(browser, second, "only.bin");
        browser.Delete();
        var review = browser.Review(Path.Combine(_dir, "b_edited.pk3"));
        // The source still supplies the path unless it is removed.
        Assert.Contains($"{second}. Without that source: {first}", review.Rows.Single(r => r.OldPath == "a.bin").Winners);
        Assert.Contains($"{second}. Without that source: no loaded copy", review.Rows.Single(r => r.OldPath == "only.bin").Winners);
        Assert.Contains("References are not rewritten", review.Notes);
    }

    [Fact]
    public async Task UnsavedTextFollowsItsMoveAndComparesWithoutReverting()
    {
        Pack("a.pk3", ("notes.txt", "old"), ("a.bin", "1"));
        var file = Assert.Single(_profile.Files);
        file.ReplaceDocument(FaParser.Parse("changed"));
        var browser = await Browse();
        browser.Selected = browser.Rows.Single(r => r.GamePath == "notes.txt");
        browser.RenameOrMove("docs/notes.txt");
        var review = browser.Review(Path.Combine(_dir, "a_edited.pk3"));
        Assert.True(review.CanSave);
        Assert.Contains("stay unsaved", review.Notes);
        var text = review.Rows.Single(r => r.Text != null);
        Assert.Same(file, text.Text);
        Assert.Equal("notes.txt → docs/notes.txt", text.Paths);
        Assert.Equal("3 B → 7 B", text.Size);
        var comparison = browser.Compare(file, TestContext.Current.CancellationToken).AsReadOnly();
        Assert.NotEmpty(comparison.Changes);
        Assert.False(comparison.CanRevert);
    }

    [Fact]
    public async Task LoadBlockingTextProblemsBlockTheReview()
    {
        Pack("a.pk3", ("class.mbch", "ClassInfo\n{\nname One\n}\n"), ("a.bin", "1"));
        var file = Assert.Single(_profile.Files);
        file.ReplaceDocument(FaParser.Parse("ClassInfo\n{\nname \"\"\n}\n"));
        var browser = await Browse();
        browser.Selected = browser.Rows.Single(r => r.GamePath == "a.bin");
        browser.RenameOrMove("a2.bin");

        string target = Path.Combine(_dir, "a_edited.pk3");
        var review = browser.Review(target);
        Assert.False(review.CanSave);
        Assert.Contains(review.Problems, p => p.Contains("class.mbch") && p.Contains("ClassInfo:name"));
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.True(browser.HasChanges);

        file.ReplaceDocument(FaParser.Parse("ClassInfo\n{\nname Two\n}\n"));
        Assert.True(browser.Review(target).CanSave);
    }

    [Fact]
    public async Task ConflictsBlockTheReviewAndRetrySucceeds()
    {
        string source = Pack("a.pk3", ("a.bin", "1"));
        string input = WriteText("input", "2");
        var browser = await Browse();
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        Assert.False(browser.Review(source).CanSave);
        Assert.False(browser.Review(Path.Combine(_dir, "a.zip")).CanSave);

        string target = Path.Combine(_dir, "a_edited.pk3");
        File.WriteAllText(input, "changed");
        var review = browser.Review(target);
        Assert.False(review.CanSave);
        Assert.Contains(input, Assert.Single(review.Rows).Conflict);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.True(browser.HasChanges);

        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        Assert.True(browser.Review(target).CanSave);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.SaveAsync(target, canceled.Token));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.False(browser.HasChanges);
        using var zip = ZipFile.OpenRead(target);
        using var reader = new StreamReader(zip.GetEntry("a.bin")!.Open());
        Assert.Equal("changed", reader.ReadToEnd());
    }

    [Fact]
    public async Task UntouchedDuplicateMembersAreReportedBeforeSaving()
    {
        Pack("a.pk3", ("x.bin", "1"), ("X.bin", "2"), ("y.bin", "3"));
        var browser = await Browse();
        browser.Selected = browser.Rows.Single(r => r.GamePath == "y.bin");
        browser.Delete();
        string target = Path.Combine(_dir, "a_edited.pk3");
        var review = browser.Review(target);
        Assert.False(review.CanSave);
        Assert.Contains("Conflicting archive path", Assert.Single(review.Problems));
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));

        browser.Selected = browser.Rows.Single(r => r.Member.Name == "X.bin");
        browser.Delete();
        Assert.True(browser.Review(target).CanSave);
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LooseCopyIsProjectedAtThePathOfItsNewName()
    {
        string source = Path.Combine(_dir, "MBII", "textures", "a.tga");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "1");
        _profile.RegisterLooseAsset(source);
        var browser = await Browse();
        await browser.ReplaceAsync(WriteText("input", "2"), TestContext.Current.CancellationToken);
        var row = Assert.Single(browser.Review(Path.Combine(_dir, "MBII", "textures", "a_edited.tga")).Rows);
        Assert.Contains("The output is textures/a_edited.tga in the game.", row.Winners);
        Assert.Contains($"Projected winner of textures/a.tga: {source}", row.Winners);
    }
}
