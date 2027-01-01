using System.IO.Compression;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private static string[] Sets(params string[] paths) => SoundVariants.Group(paths, p => p)
        .Select(s => $"{s.Name}: {string.Join(' ', s.Items.Select(i => i.Name.Number))}").ToArray();

    [Fact]
    public void GroupsVariantsByFolderAndTheNameAroundOneNumber()
    {
        Assert.Equal(["sound/a/step#: 1 2 10"], Sets("sound/a/step10.wav", "sound/a/Step2.mp3", "sound/a/step01.wav", "sound/b/step3.wav"));
        // Digits that stay the same belong to the name.
        Assert.Equal(["r2d2/talk#_44k: 1 2"], Sets("r2d2/talk1_44k.wav", "r2d2/talk2_44k.wav", "r2d2/r2d2.wav"));
        Assert.Equal(["a/hit1_#: 1 2", "a/hit2_#: 1 2"], Sets("a/hit1_1.wav", "a/hit1_2.wav", "a/hit2_1.wav", "a/hit2_2.wav"));
        Assert.Equal(["a/x#a: 1 2"], Sets("a/x1a.wav", "a/x2a.wav", "a/x3b.wav"));
        // One number in two formats is no set, and neither is a date.
        Assert.Empty(Sets("a/b1.wav", "a/b1.mp3", "a/20260101120000.wav", "a/20260101120001.wav", "a1/x.wav", "a2/x.wav"));
    }

    [Fact]
    public void ListsGapsAsRangesAndShufflesRepeatably()
    {
        var set = Assert.Single(SoundVariants.Group(["s1.wav", "s2.wav", "s4.wav", "s900000000.wav"], p => p));
        Assert.Equal([(3, 3), (5, 899_999_999)], set.Gaps());

        int[] first = SoundVariants.Shuffle(4, 7).Take(400).ToArray();
        Assert.Equal(first, SoundVariants.Shuffle(4, 7).Take(400));
        Assert.NotEqual(first, SoundVariants.Shuffle(4, 8).Take(400));
        Assert.All(first.Chunk(4), round => Assert.Equal([0, 1, 2, 3], round.Order()));
        Assert.All(first.Zip(first.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.Equal([0, 0, 0], SoundVariants.Shuffle(1, 1).Take(3));
        Assert.Empty(SoundVariants.Shuffle(0, 1));
    }

    private async Task<AssetBrowserViewModel> BrowseSounds(params (string, byte[])[] members)
    {
        Pack("sounds.pk3", members);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        browser.Selected = browser.Rows.First(r => r.GamePath == members[0].Item1);
        return browser;
    }

    [Fact]
    public async Task ComparesVariantsAndFlagsGapsRepeatsAndBrokenFiles()
    {
        var browser = await BrowseSounds(("s/b1.wav", SoundPlayerTests.Wav(1)), ("s/a1.wav", SoundPlayerTests.Wav(1)),
            ("s/b2.wav", SoundPlayerTests.Wav(0.5, 8192)), ("s/b04.wav", [.. SoundPlayerTests.Wav(1), .. "junk"u8]),
            ("s/b4.mp3", new byte[500]), ("s/a2.wav", SoundPlayerTests.Wav(1)));
        using var variants = browser.FindVariants();
        Assert.Equal(["s/a#", "s/b#"], variants.Sets.Select(s => s.ToString()));
        Assert.Equal("s/b#", variants.SelectedSet!.Name);
        Assert.Equal("4 sounds, numbers 1 to 4. Missing 3. Numbers have different widths.", variants.Summary);
        await variants.Measuring;
        // The same recording counts even if the files differ.
        Assert.Equal(["1.000 s · Peak -6.0 dBFS · RMS -6.0 dBFS (±0.0 dB from the median) · Same recording as b04.wav",
            "0.500 s · Peak -12.0 dBFS · RMS -12.0 dBFS (-6.0 dB from the median)",
            "1.000 s · Peak -6.0 dBFS · RMS -6.0 dBFS (±0.0 dB from the median) · Same recording as b1.wav · Same number as b4.mp3"],
            variants.Items.Take(3).Select(i => i.Details));
        Assert.True(variants.Items[3].HasProblem);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlaysASetOnOneDeviceWithPausesAndSkipsBrokenSounds(bool random)
    {
        Pack("sounds.pk3", ("s1.wav", SoundPlayerTests.Wav(1, 4096)), ("s2.wav", new byte[100]), ("s3.wav", SoundPlayerTests.Wav(1, 16384)),
            ("s4.wav", SoundPlayerTests.Wav(1, 8192)));
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        var clock = new SoundPlayerTests.Clock();
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(Token);
        var rows = browser.Rows.ToArray();
        using var variants = new SoundVariantsViewModel(SoundVariants.Group(rows, r => r.GamePath), null, new()
        {
            Volume = 1,
            Output = () => { var output = new SoundPlayerTests.FakeOutput(); outputs.Add(output); return output; }
        }, (_, _) => { }, clock) { Interval = 0.5m, IsRandom = random, Seed = 3 };
        await variants.Measuring;
        variants.Toggle();
        Assert.Equal("Stop", variants.PlayLabel);
        await variants.Starting;
        await variants.Player.Opening;
        var played = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            played.Add(variants.Selected!.FileName);
            float level = outputs.Single().Pump(0.5)[0];
            Assert.Equal(variants.Selected.FileName switch { "s1.wav" => 0.125f, "s3.wav" => 0.5f, _ => 0.25f }, level, 0.001f);
            outputs[0].Pump(0.7);
            variants.Player.Tick();
            await variants.Loading;
            // The device drains first, then the pause begins.
            clock.Advance(0.6);
            outputs[0].Pump(0.01);
            variants.Player.Tick();
            Assert.Equal(played[^1], variants.Selected.FileName);
            if (i == 2) break;
            Assert.True(variants.Player.IsPlaying);
            Assert.Equal(0, outputs[0].Pump(0.01)[0]);
            clock.Advance(0.2);
            variants.Player.Tick();
        }
        Assert.False(variants.Player.IsPlaying);
        Assert.Equal("Play set", variants.PlayLabel);
        if (random) Assert.Equal(["s1.wav", "s3.wav", "s4.wav"], played.Order());
        else Assert.Equal(["s1.wav", "s3.wav", "s4.wav"], played);

        variants.IsRepeating = true;
        variants.Toggle();
        await variants.Starting;
        variants.Toggle();
        Assert.False(variants.Player.IsPlaying);
        variants.Selected = variants.Items[1];
        variants.PlaySelected();
        await variants.Starting;
        Assert.Equal("None of these sounds can be played.", variants.Player.Message);
        Assert.Equal("Play set", variants.PlayLabel);
        await variants.Player.Opening;
        await variants.Player.Closing;
        Assert.All(outputs, o => Assert.True(o.Disposed));
    }

    [Fact]
    public async Task RenumbersASetInOneStepEvenIfNamesMoveOn()
    {
        var browser = await BrowseSounds(("s/b2.wav", [2]), ("s/b3.wav", [3]), ("s/b7.wav", [7]), ("s/b010.wav", [10]), ("s/c.txt", [0]));
        using var variants = browser.FindVariants();
        Assert.Equal(("2", "3"), (variants.StartNumber, variants.Digits));
        variants.Digits = "1";
        variants.StartNumber = "3";
        Assert.Equal("b2.wav → b3.wav\nb3.wav → b4.wav\nb7.wav → b5.wav\nb010.wav → b6.wav", variants.RenameText);
        Assert.False(browser.HasChanges);
        Assert.True(variants.StageRenames());
        string[] Names() => browser.Rows.Select(r => r.GamePath).ToArray();
        Assert.Equal(["s/b3.wav", "s/b4.wav", "s/b5.wav", "s/b6.wav", "s/c.txt"], Names());
        string target = Path.Combine(_dir, "renamed.pk3");
        await browser.SaveAsync(target, Token);
        using (var zip = ZipFile.OpenRead(target))
            foreach (var (name, value) in new[] { ("s/b3.wav", 2), ("s/b4.wav", 3), ("s/b5.wav", 7), ("s/b6.wav", 10) })
                using (var stream = zip.GetEntry(name)!.Open()) Assert.Equal(value, stream.ReadByte());
    }

    [Fact]
    public async Task UndoesAndRedoesAllRenamesTogether()
    {
        var browser = await BrowseSounds(("s/b1.wav", [1]), ("s/b2.wav", [2]), ("s/b3.wav", [3]));
        using (var variants = browser.FindVariants())
        {
            variants.StartNumber = "2";
            Assert.True(variants.StageRenames());
        }
        string[] Names() => browser.Rows.Select(r => $"{r.Member.GamePath}>{r.GamePath}").ToArray();
        string[] renamed = ["s/b1.wav>s/b2.wav", "s/b2.wav>s/b3.wav", "s/b3.wav>s/b4.wav"];
        Assert.Equal(renamed, Names());
        browser.UndoAsset();
        Assert.Equal(["s/b1.wav>s/b1.wav", "s/b2.wav>s/b2.wav", "s/b3.wav>s/b3.wav"], Names());
        Assert.False(browser.HasChanges);
        browser.RedoAsset();
        Assert.Equal(renamed, Names());
        // Numbering them back removes the changes.
        using var back = browser.FindVariants();
        back.StartNumber = "1";
        Assert.True(back.StageRenames());
        Assert.False(browser.HasChanges);
    }

    [Theory]
    [InlineData("2", new[] { 0, 1, 2 }, "s/b2.wav s/b3.wav s/b4.wav")]
    [InlineData("2", new[] { 2, 1, 0 }, "s/b2.wav s/b3.wav s/b4.wav")]
    [InlineData("10", new[] { 1, 0, 2 }, "s/b10.wav s/b11.wav s/b12.wav")]
    public async Task UpdatesReferencesOfARenumberedSetInAnyOrder(string first, int[] order, string expected)
    {
        const string text = "blade\n{\n soundOn s/b1.wav\n soundLoop s/b2.wav\n soundOff s/b3.wav\n}\n";
        var browser = await BrowseSounds(("s/b1.wav", [1]), ("s/b2.wav", [2]), ("s/b3.wav", [3]),
            ("a.sab", System.Text.Encoding.ASCII.GetBytes(text)));
        using (var variants = browser.FindVariants())
        {
            variants.StartNumber = first;
            Assert.True(variants.StageRenames());
        }
        var rows = browser.Rows.Where(r => r.Member.GamePath.EndsWith(".wav")).OrderBy(r => r.Member.GamePath).ToArray();
        var file = _profile.Files.Single(f => f.EntryPath == "a.sab");
        async Task Update(int i)
        {
            browser.Selected = rows[i];
            var review = await browser.ReviewReferencesAsync(Token);
            Assert.Single(review.Items, item => item.Editable).Accepted = true;
            browser.ApplyReferences(review);
        }
        foreach (int i in order) await Update(i);
        string[] names = expected.Split(' ');
        Assert.Equal($"blade\n{{\n soundOn {names[0]}\n soundLoop {names[1]}\n soundOff {names[2]}\n}}\n", file.CurrentText);

        // Undoing one step restores which names are already updated.
        browser.UndoReferences();
        await Update(order[2]);
        Assert.Contains($"soundOn {names[0]}\n soundLoop {names[1]}\n soundOff {names[2]}\n", file.CurrentText);
        foreach (int _ in order) browser.UndoReferences();
        Assert.Equal(text, file.CurrentText);
    }

    [Fact]
    public async Task ReferencesOfARenumberedSetStayReadOnlyWhenTheirMeaningIsUnclear()
    {
        var browser = await BrowseSounds(("s/b1.wav", [1]), ("s/b2.wav", [2]),
            ("a.sab", "blade\n{\n soundOn s/b1.wav\n soundLoop s/b2.wav\n}\n"u8.ToArray()));
        var (one, two) = (browser.Rows.Single(r => r.GamePath == "s/b1.wav"), browser.Rows.Single(r => r.GamePath == "s/b2.wav"));
        using (var variants = browser.FindVariants())
        {
            variants.StartNumber = "2";
            Assert.True(variants.StageRenames());
        }
        browser.Selected = one;
        var review = await browser.ReviewReferencesAsync(Token);
        Assert.Single(review.Items).Accepted = true;
        browser.ApplyReferences(review);
        var file = review.Items[0].Hit.File;
        file.ReplaceDocument(file.ParseText("// note\n" + file.CurrentText));
        browser.Selected = two;
        review = await browser.ReviewReferencesAsync(Token);
        Assert.Equal(2, review.Items.Count);
        Assert.All(review.Items, item => Assert.Contains("document changed", item.Reason));
    }

    [Fact]
    public async Task RefusesRenamesThatCollideOrHaveNoNumber()
    {
        var browser = await BrowseSounds(("s/b1.wav", [1]), ("s/b2.wav", [2]), ("s/b7.wav/x.txt", [0]), ("s/b0000000099.wav", [9]));
        using var variants = browser.FindVariants();
        Assert.Equal("The files already have these numbers.", variants.RenameText);
        variants.StartNumber = "6";
        Assert.Equal("Path conflicts with s/b7.wav/x.txt in this PK3.", variants.RenameText);
        Assert.False(variants.StageRenames());
        foreach (string wrong in new[] { "", "-1", "x", "999999999" })
        {
            variants.StartNumber = wrong;
            Assert.Equal("Enter a first number and 1 to 9 digits.", variants.RenameText);
        }
        variants.StartNumber = "1";
        variants.Digits = "2";
        Assert.Equal("b1.wav → b01.wav\nb2.wav → b02.wav", variants.RenameText);
        Assert.False(browser.HasChanges);

        string loose = Loose("l1.wav", [1]).Source, second = Loose("l2.wav", [2]).Source;
        var session = new AssetBrowserViewModel(null);
        await session.BrowseAsync(loose, false, Token);
        await session.BrowseAsync(second, false, Token);
        using var files = session.FindVariants();
        files.StartNumber = "5";
        Assert.Contains("loose file", files.RenameText);
        Assert.False(files.CanRename);
    }
}
