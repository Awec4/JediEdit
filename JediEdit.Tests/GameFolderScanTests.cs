using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed class GameFolderScanTests : TempFolderTests
{
    internal static void Pack(string path, params string[] names)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (string name in names) zip.CreateEntry(name);
    }

    [Fact]
    public void ProfileDialogDefaultsOffAndPreservesDetachedEdits()
    {
        var dialog = new ProfileDialogViewModel(null) { Name = "Game" };
        Assert.False(dialog.BuildSettings().SuggestGameAssets);
        dialog.SuggestGameAssets = true;
        var settings = dialog.BuildSettings();
        var edit = new ProfileDialogViewModel(settings);
        Assert.True(edit.BuildSettings().SuggestGameAssets);
        edit.SuggestGameAssets = false;
        Assert.False(edit.BuildSettings().SuggestGameAssets);
        Assert.True(settings.SuggestGameAssets);
    }

    [Fact]
    public void ArchiveAndLoosePathsMatchOpenedNames()
    {
        string[] names = ["models/players/Example/model.glm", "models/players/Example/red.skin",
            "models/X.md3", "gfx/P.png", "sound/y.wav", "effects/z.efx", "maps/Test.bsp"];
        var index = new AssetIndex();
        foreach (string name in names) index.AddFromArchiveEntry(name);
        Pack(Path.Combine(_dir, "base", "game.PK3"), names);
        Pack(Path.Combine(_dir, "extra.pk3"), "../bad.wav", "scripts/test.shader", "foo.sab");
        WriteText("broken.pk3", "bad zip");
        WriteText("other/ignored/file.wav", "");
        var scan = GameFolderScan.Read(_dir, TestContext.Current.CancellationToken);
        Assert.Equal(1, scan.Skipped);
        Assert.Equal(names.Length, scan.Count);
        foreach (string name in names) WriteText("custom/" + name, "");
        File.Delete(Path.Combine(_dir, "base", "game.PK3"));
        var loose = GameFolderScan.Read(_dir, TestContext.Current.CancellationToken);
        foreach (var kind in Enum.GetValues<AssetKind>().Where(kind => index.GetNames(kind).Count > 0))
        {
            Assert.Equal(index.GetNames(kind), scan.Names(kind)!.Order(StringComparer.OrdinalIgnoreCase));
            Assert.Equal(index.GetNames(kind), loose.Names(kind)!.Order(StringComparer.OrdinalIgnoreCase));
        }
        Assert.Equal(1, GameFolderScan.Read(Path.Combine(_dir, "missing"), TestContext.Current.CancellationToken).Skipped);
    }

    [Fact]
    public async Task ScannedSoundsDoNotResolveOrClearDiagnostics()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("effects/test.efx", "FxRunner\n{\n sound sound/a.wav\n}\n"));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        var issues = vm.DiagnosticIssues.Select(i => i.Message).ToArray();
        Assert.Contains("Missing sound 'sound/a.wav'.", issues);
        Pack(Path.Combine(_dir, "new.pk3"), "sound/a.wav");
        profile.Settings.GameDirectory = _dir;
        profile.Settings.SuggestGameAssets = true;
        await vm.StartSuggestionScan(true);
        Assert.NotNull(profile.Assets.Suggestions.For("sound").Names);
        Assert.Empty(profile.Assets.GetNames(AssetKind.Sound));
        Assert.Null(profile.Assets.FindArchiveSource("sound/a.wav"));
        vm.RebuildRows();
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.Equal(issues, vm.DiagnosticIssues.Select(i => i.Message));
    }
}

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task GameFolderScan_RefreshesOpenPickerAndKeepsFreeText() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new() { Name = "Test", GameDirectory = _dir, SuggestGameAssets = true });
        profile.Assets.Add(AssetKind.Sound, "sound/open.wav");
        vm.SetActiveProfile(profile);
        await vm.SuggestionScan;
        var field = new RefFieldViewModel(new FieldTemplate { Field = "sound", Type = "soundRef" },
            "custom", profile.Assets, false, () => { });
        var window = new Window { Content = new FieldEditorHost { Content = new ContentControl { Content = field } } };
        window.Show();
        try
        {
            var picker = Find<FilterableDropdown>(window);
            string path = Path.Combine(_dir, "new.pk3");
            GameFolderScanTests.Pack(path, "sound/new.wav", "sound/OPEN.wav");
            await vm.StartSuggestionScan(true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("custom", field.Value);
            Assert.Equal(["sound/new.wav", "sound/open.wav"], picker.ItemsSource!.Cast<string>());
            picker.Focus();
            Press(window, PhysicalKey.F4);
            var list = Find<ListBox>(Find<Popup>(picker).Child!);
            Assert.Contains("not opened in this profile", Find<TextBlock>(list, t => t.Text?.Contains("new.wav") == true).Text);
            Press(window, PhysicalKey.ArrowDown);
            Press(window, PhysicalKey.Enter);
            Assert.Equal("sound/new.wav", field.Value);
            File.Delete(path);
            await vm.StartSuggestionScan(true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("sound/open.wav", Assert.Single(picker.ItemsSource!.Cast<string>()));
            Assert.Equal("sound/new.wav", field.Value);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task GameFolderScan_ProfileToolsRefreshAndDisable() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name x\n"));
        try
        {
            var editor = new ProfileDialogViewModel(vm.ActiveProfileSettings)
                { SuggestGameAssets = true, GameDirectory = _dir };
            var enabled = editor.BuildSettings();
            vm.ApplySettings(vm.Settings, enabled, [enabled]);
            await vm.SuggestionScan;
            WriteText("sound/added.wav", "");
            var tools = Find<Button>(window, b => Equals(b.Content, "Profile tools"));
            var menu = Assert.IsType<MenuFlyout>(tools.Flyout);
            menu.ShowAt(tools);
            Dispatcher.UIThread.RunJobs();
            var refresh = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Refresh game folder suggestions"));
            Assert.True(refresh.IsVisible);
            Assert.Same(vm.RefreshSuggestionsCommand, refresh.Command);
            refresh.Command!.Execute(null);
            await vm.SuggestionScan;
            Assert.Contains("Found 1 asset name", vm.StatusText);
            menu.Hide();
            var disabled = new ProfileDialogViewModel(enabled) { SuggestGameAssets = false }.BuildSettings();
            vm.ApplySettings(vm.Settings, disabled, [disabled]);
            Assert.False(vm.SuggestGameAssets);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task GameFolderScan_SwitchDiscardsPendingResults() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        WriteText("sound/a.wav", "");
        var first = new GameProfile(new() { Name = "First", GameDirectory = _dir, SuggestGameAssets = true });
        vm.SetActiveProfile(first);
        var pending = vm.SuggestionScan;
        var second = new GameProfile(new() { Name = "Second", GameDirectory = _dir });
        vm.SetActiveProfile(second);
        await pending;
        Assert.Null(first.Assets.Suggestions.For("sound").Names);
        Assert.Null(second.Assets.Suggestions.For("sound").Names);
    });
}
