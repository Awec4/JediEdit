using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task ThemeGallery_FollowsSystemWhileOpenWithoutChangingTheBrowsedTile() => Run(() =>
    {
        var signal = new Appearance { Variant = PlatformThemeVariant.Dark };
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null,
            applyPreview: (_, _) => Assert.Fail("Browsing must not apply a palette.")) { Appearance = signal };
        var window = new SettingsDialog { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var gallery = Find<ListBox>(window, l => l.Name == "Gallery");
        var dark = vm.SelectedTile;
        var system = vm.Tiles[0];
        Assert.Contains("Dark", system.AccessibleName);
        gallery.Focus();
        Press(window, PhysicalKey.ArrowDown);
        var browsed = gallery.SelectedItem;
        signal.Variant = PlatformThemeVariant.Light;
        signal.Notify();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Light", vm.Tiles[0].AccessibleName);
        Assert.NotSame(system.Panel, vm.Tiles[0].Panel);
        Assert.Same(dark, vm.SelectedTile);
        Assert.Same(browsed, gallery.SelectedItem);
        Assert.True(gallery.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(window.IsVisible);
        Assert.Equal(0, signal.Listeners);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeLibrary_StaleDeletionKeepsReplacementAndOriginalChoice() => Run(() =>
    {
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null, applyPreview: (_, _) => { })
            { Library = new ThemeLibrary(_dir) };
        vm.SaveTheme(Ocean(), false);
        var other = new ThemeLibrary(_dir);
        other.Save(Ocean() with { Name = "Replacement" }, true);
        Assert.Contains("Reload", Assert.Throws<IOException>(vm.DeleteTheme).Message);
        Assert.Equal(Ocean().ChoiceId, vm.ThemeId);
        vm.ReloadThemes();
        Assert.Equal("Replacement", vm.CurrentFile.Name);
        vm.DeleteTheme();
        Assert.Empty(vm.Library.Files);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeLibrary_NestedCancelRestoresLatestDefinitionOrDarkAfterDeletion() => RunThemeSession(app =>
    {
        var library = new ThemeLibrary(_dir);
        var session = new ThemeSession(app, new Appearance(), ThemeManager.LoadPalette) { Library = library };
        var original = Ocean();
        library.Save(original, false);
        var vm = new SettingsDialogViewModel(new AppSettings { Theme = original.ChoiceId }, [], null,
            applyPreview: (id, _) => Assert.Null(session.Apply(id))) { Library = library };
        var editor = new ThemeEditorViewModel(vm.CurrentFile, false);
        editor.Colors.Single(c => c.Key == "BgWindow").Hex = "#101010";
        vm.SaveTheme(editor.Draft, true);
        vm.ThemeId = "light";
        vm.RevertPreview();
        Assert.Equal(original.ChoiceId, vm.ThemeId);
        Assert.Equal("#101010", ThemeFile.Hex(ActivePalette(app), "BgWindow"));
        vm.DeleteTheme();
        vm.RevertPreview();
        Assert.Equal(original.ChoiceId, vm.ThemeId);
        Assert.Equal("dark", vm.SelectedTile.Theme.Id);
        Assert.Equal("dark", session.Selection.Choice.Id);
        Assert.Empty(library.Files);
    });

    [Fact]
    public Task ThemeStartup_ExplainsOnlySavedFileAndPreservesPreferenceUntilExplicitChoice() => RunThemeSession(app =>
    {
        var ocean = Ocean();
        var settings = new AppSettings { Theme = ocean.ChoiceId, ReduceDecoration = true };
        var library = new ThemeLibrary(_dir);
        var session = new ThemeSession(app, new Appearance(), ThemeManager.LoadPalette) { Library = library };
        WriteText("neighbor.json", "{");
        string? warning = session.ApplyStartup(settings);
        Assert.Contains("File not found", warning);
        Assert.DoesNotContain("neighbor", warning);
        var vm = new SettingsDialogViewModel(settings, [], null, applyPreview: (id, _) => session.Apply(id, true))
            { Library = library };
        Assert.Equal("dark", vm.SelectedTile.Theme.Id);
        Assert.True(vm.SelectedTile.Active);
        Assert.Equal(ocean.ChoiceId, vm.BuildSettings().Theme);
        var path = WriteText(ocean.Id + ".json", """{"version":99}""");
        Assert.Contains("version", session.ApplyStartup(settings));
        Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
        library.Save(ocean, true);
        Assert.Null(session.ApplyStartup(settings));
        Assert.Equal("#081822", ThemeFile.Hex(ActivePalette(app), "BgWindow"));
        Assert.False(ActivePalette(app).ContainsKey("ThemeMotif"));
        File.Delete(path);
        vm.ReloadThemes();
        var dialog = new SettingsDialog { DataContext = vm };
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var gallery = Find<ListBox>(dialog, b => b.Name == "Gallery");
        gallery.Focus();
        Press(dialog, PhysicalKey.Space);
        Assert.Equal("dark", vm.BuildSettings().Theme);
        dialog.Close();
    });

    [Fact]
    public Task ThemeEditor_ReportsAllFailedPairsAndProtectsHighContrastPrimaryText() => Run(() =>
    {
        var editor = new ThemeEditorViewModel(Ocean() with { BaseTheme = "high-contrast-dark", Colors = new() }, false);
        var original = editor.Preview;
        editor.Colors.Single(c => c.Key == "FgPrimary").Hex = "#888888";
        Assert.False(editor.CanSave);
        Assert.Contains("Fails · FgPrimary on BgWindow", editor.Ratios);
        Assert.Contains("Fails · FgPrimary on BgField", editor.Ratios);
        Assert.Contains("TextControlBorderBrushFocused on EditedTint", editor.Ratios);
        Assert.Same(original, editor.Preview);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeEditor_PlainLightSampleIgnoresActiveDarkDecoration() => RunThemeSession(app =>
    {
        ThemeManager.Apply(app, "light");
        var plain = new SettingsDialog();
        plain.DataContext = new SettingsDialogViewModel(new AppSettings(), [], null, applyPreview: (_, _) => { });
        plain.Show();
        var expected = Find<Button>(plain, b => b.Name == "OkButton").CornerRadius;
        plain.Close();

        ThemeManager.Apply(app, "sith");
        var settings = new SettingsDialogViewModel(new AppSettings { Theme = "sith" }, [], null);
        var draft = new ThemeEditorViewModel(Ocean() with { BaseTheme = "light", Style = "plain", Colors = new() }, false);
        var editor = new ThemeEditorDialog(settings, draft);
        editor.Show();
        Dispatcher.UIThread.RunJobs();
        var sample = Find<Button>(editor, b => b.Content as string == "Normal");
        Assert.Equal(ThemeVariant.Light, sample.ActualThemeVariant);
        Assert.Equal(ThemeVariant.Dark, editor.ActualThemeVariant);
        Assert.Equal(expected, sample.CornerRadius);
        draft.Style = "elf";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new CornerRadius(8), sample.CornerRadius);
        draft.Style = "plain";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(expected, sample.CornerRadius);
        editor.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal("sith", settings.ThemeId);
        Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
        ThemeManager.Apply(app, "dark");
    });
}
