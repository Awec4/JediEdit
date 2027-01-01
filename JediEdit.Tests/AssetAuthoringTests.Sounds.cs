using JediEdit.Models.Game;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed partial class AssetAuthoringTests
{
    private async Task<(AssetBrowserViewModel Browser, SoundReferencesViewModel Sounds)> FindSounds(string? select = null,
        string? source = null)
    {
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(Token);
        if (select != null)
            browser.Selected = browser.Rows.First(r => r.GamePath == select && (source == null || r.Member.Source == source));
        return (browser, await browser.FindSoundsAsync(Token));
    }

    private static SoundItem[] Show(SoundReferencesViewModel sounds, SoundView view)
    {
        sounds.ViewIndex = (int)view;
        return sounds.Items.ToArray();
    }

    [Fact]
    public async Task SoundReferencesLabelWinnersMissingAmbiguousAndUnused()
    {
        string low = Pack("a.pk3", ("a.sab",
            "blade\n{\n soundOn \"sound/a/on.wav\"\n soundOff sound/a/on.wav\n soundLoop sound/gone.wav\n}\n"u8.ToArray()),
            ("b.sab", "blade\n{\n soundOn sound/twice.wav\n soundLoop sound/plain.mp3\n}\n"u8.ToArray()),
            ("sound/a/on.wav", []), ("sound/plain.mp3", []), ("sound/idle.wav", []),
            ("sound/twice.wav", []), ("SOUND/twice.wav", []));
        string high = Pack("z.pk3", ("sound/a/on.wav", []));
        var (_, sounds) = await FindSounds();
        Assert.False(sounds.HasSelected);
        var uses = Show(sounds, SoundView.All);
        Assert.Equal(5, uses.Length);
        // The same name twice in one block stays two separate uses.
        var repeated = uses.Where(u => u.Name == "sound/a/on.wav").ToArray();
        Assert.Equal(2, repeated.Select(u => u.Hit!.Start).Distinct().Count());
        Assert.All(repeated, u =>
        {
            Assert.Equal(SoundReferencesViewModel.Overridden, u.Status);
            Assert.Equal(high, u.Hit!.Winner!.Source);
        });
        Assert.Equal(SoundReferencesViewModel.Found, Assert.Single(uses, u => u.Name == "sound/plain.mp3").Status);
        Assert.Equal([SoundReferencesViewModel.Ambiguous, SoundReferencesViewModel.Missing],
            Show(sounds, SoundView.Problems).Select(u => u.Status).Order());
        Assert.Equal("sound/idle.wav", Assert.Single(Show(sounds, SoundView.Unused)).Name);
        Assert.False(sounds.CanGo);

        // A losing copy reports what its path is used for and which copy plays.
        (_, sounds) = await FindSounds("sound/a/on.wav", low);
        Assert.Equal(2, sounds.Items.Count);
        Assert.Contains("Overridden by z.pk3", sounds.Summary);
        (_, sounds) = await FindSounds("sound/a/on.wav", high);
        Assert.Equal(2, sounds.Items.Count);
        Assert.Contains("This copy wins", sounds.Summary);
        (_, sounds) = await FindSounds("sound/idle.wav");
        Assert.Empty(sounds.Items);
        Assert.Contains("No known use", sounds.Summary);
    }

    [Fact]
    public async Task SoundReferencesReportPartialCoverageAndFilter()
    {
        Pack("a.pk3", ("a.sab", "blade\n{\n soundOn sound/%s/on.wav\n soundOff sound/off.wav\n soundLoop sound/gone.wav\n}\n"u8.ToArray()),
            ("sound/off.wav", []), ("sound/idle.wav", []), ("notes.txt", "sound/idle.wav"u8.ToArray()));
        _profile.AddFile(new GameFile([], "bad.sab", null, "bad.sab", 0) { UnavailableReason = "read failed" });
        var (_, sounds) = await FindSounds();
        var gaps = Show(sounds, SoundView.Unchecked);
        Assert.Contains(gaps, g => g.Name == "sound/%s/on.wav" && g.Detail.Contains("Dynamic"));
        Assert.Contains(gaps, g => g.Name == "bad.sab" && g.Detail.Contains("read failed"));
        Assert.Contains(gaps, g => g.Name == "notes.txt");
        Assert.DoesNotContain(gaps, g => g.Name == "sound/gone.wav");
        Assert.Single(Show(sounds, SoundView.Unused));
        Assert.Contains($"{gaps.Length} inputs or names were not checked", sounds.Summary);
        Show(sounds, SoundView.All);
        sounds.Filter = "OFF";
        Assert.Equal("sound/off.wav", Assert.Single(sounds.Items).Name);
        Assert.Contains("1 of 2", sounds.Summary);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.FindSoundsAsync(cancel.Token));
    }

    [Fact]
    public async Task SoundUseOpensItsExactRangeAndRejectsAStaleOne()
    {
        byte[] text = "one\r\n{\r\n soundOn sound/on.wav\r\n}\r\ntwo\r\n{\r\n soundOn \"sound\\on.wav\"\r\n}\r\n"u8.ToArray();
        Pack("a.pk3", ("a.sab", text), ("sound/on.wav", []));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        var (_, sounds) = await FindSounds("sound/on.wav");
        var hit = sounds.Items.Single(u => u.Hit!.Spelling == "sound\\on.wav").Hit!;
        var target = new AssetTarget(AssetEditorKind.Text, "", hit.File) { Occurrence = hit };
        await vm.OpenAssetAsync(target);
        Assert.Equal(1, vm.SelectedRow!.Entry.BlockIndex);
        Assert.Equal(hit.Length, vm.SelectedRawLength);
        Assert.Equal(text, hit.File.ToBytes());
        Assert.False(hit.File.HasPendingEdits);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.BlockIndex == 0));
        hit.File.ReplaceDocument(hit.File.ParseText("// moved\r\n" + hit.File.CurrentText));
        await vm.OpenAssetAsync(target);
        Assert.Equal(0, vm.SelectedRow!.Entry.BlockIndex);
        Assert.Contains("no longer available", vm.StatusText);
    }
}
