using System.IO.Compression;
using System.Text;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    [Fact]
    public async Task SkinReviewUsesStagedTextAndGroupsAcceptedMaterialsAcrossMembers()
    {
        const string first = "// gfx/old\r\n  body , \"gfx\\old\"   // keep gfx/old\r\nboots,gfx/old\r\nhat,*off\r\ntag_arm,gfx/old\r\n";
        const string second = "face,gfx/other.png\n";
        const string staged = "face,gfx/old.png\n// staged\n";
        byte[] Bytes(string text) => [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text)];
        Pack("a.pk3", ("models/one.skin", Bytes(first)), ("models/two.skin", Bytes(second)),
            ("gfx/old.png", [1]), ("gfx/other.png", [2]));
        Pack("b.pk3", ("models/external.skin", Bytes("torso,gfx/old\n")));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var one = browser.Rows.Single(r => r.GamePath == "models/one.skin");
        var two = browser.Selected = browser.Rows.Single(r => r.GamePath == "models/two.skin");
        using (var inspector = browser.Inspect())
        {
            inspector.Page(0, Token);
            Assert.Equal(second, inspector.ReadText(Token));
            inspector.StageText(staged);
        }
        var old = two.Change;
        var target = browser.Selected = browser.Rows.Single(r => r.GamePath == "gfx/old.png");
        browser.RenameOrMove("gfx/new.png");
        var review = await browser.ReviewReferencesAsync(Token);
        Assert.Equal(4, review.Items.Count);
        Assert.Single(review.Items, i => !i.Editable);
        foreach (var item in review.Items.Where(i => i.Editable && i.Hit.Spelling != "gfx/old")) item.Accepted = true;
        browser.ApplyReferences(review);
        Assert.False(browser.CanUndoReferences);
        Assert.Equal(first.Replace(@"gfx\old", @"gfx\new"), one.StagedText!.CurrentText);
        Assert.Equal(staged.Replace("gfx/old", "gfx/new"), two.StagedText!.CurrentText);
        Assert.Equal(3, browser.Review(Path.Combine(_dir, "new.pk3")).Rows.Count);
        Assert.Same(target, browser.Selected);
        Assert.Single((await browser.ReviewReferencesAsync(Token)).Items, i => i.Editable);
        browser.UndoAsset();
        Assert.Null(one.Change);
        Assert.Same(old, two.Change);
        Assert.Equal("gfx/new.png", target.GamePath);
        browser.RedoAsset();
        string output = Path.Combine(_dir, "new.pk3");
        await browser.SaveAsync(output, Token);
        using var archive = ZipFile.OpenRead(output);
        using var stream = archive.GetEntry("models/one.skin")!.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        Assert.Equal(Bytes(first.Replace(@"gfx\old", @"gfx\new")), memory.ToArray());
    }

    [Fact]
    public async Task SkinReviewDeclinesAmbiguousWinnersAndStaleStagedRevisions()
    {
        Pack("two.pk3", ("a.skin", "face,gfx/t\nface,gfx/safe\n"u8.ToArray()), ("gfx/t.png", []),
            ("GFX/t.PNG", []), ("gfx/safe.png", []));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "GFX/t.PNG");
        browser.RenameOrMove("gfx/fixed.png");
        var ambiguous = await browser.ReviewReferencesAsync(Token);
        Assert.False(Assert.Single(ambiguous.Items).Editable);
        var safe = browser.Selected = browser.Rows.Single(r => r.GamePath == "gfx/safe.png");
        browser.RenameOrMove("gfx/other.png");
        var review = await browser.ReviewReferencesAsync(Token);
        Assert.Single(review.Items).Accepted = true;
        var skin = browser.Selected = browser.Rows.Single(r => r.GamePath == "a.skin");
        using var inspector = browser.Inspect();
        inspector.Page(0, Token);
        inspector.StageText(inspector.ReadText(Token) + "// new edit\n");
        browser.Selected = safe;
        Assert.Throws<InvalidOperationException>(() => browser.ApplyReferences(review));
        Assert.Contains("// new edit", skin.StagedText!.CurrentText);
    }

    [Fact]
    public async Task SkinHistoryBudgetIsCheckedBeforeAnyDocumentOrSkinChanges()
    {
        Pack("low.pk3", ("a.skin", "face,gfx/t\n"u8.ToArray()), ("gfx/t.png", []),
            ("shaders/t.shader", "gfx/s\n{\n {\n map gfx/t.png\n }\n}\n"u8.ToArray()));
        var browser = new AssetBrowserViewModel(_profile) { HistoryLimit = 1 };
        await browser.LoadAsync(Token);
        var skin = browser.Rows.Single(r => r.GamePath == "a.skin");
        browser.Selected = browser.Rows.Single(r => r.GamePath == "gfx/t.png");
        browser.RenameOrMove("gfx/new.png");
        var review = await browser.ReviewReferencesAsync(Token);
        Assert.Equal(2, review.Items.Count);
        foreach (var item in review.Items) item.Accepted = true;
        var limit = Assert.Throws<AssetHistoryLimitException>(() => browser.ApplyReferences(review));
        Assert.Null(skin.Change);
        Assert.False(browser.CanUndoReferences);
        limit.Proceed();
        Assert.Equal("face,gfx/new\n", skin.StagedText!.CurrentText);
        Assert.False(browser.CanUndoAsset);
        Assert.True(browser.CanUndoReferences);
        browser.UndoReferences();
        Assert.NotNull(skin.Change);
    }
}
