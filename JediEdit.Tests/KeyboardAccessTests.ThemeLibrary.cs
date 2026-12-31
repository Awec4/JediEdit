using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    private static ThemeFile Ocean() => new(1, Guid.Parse("85ccbe2a-e13c-4024-9496-a16ec55deb29"), "Ocean",
        "dark", "sith", new() { ["BgWindow"] = "#081822", ["Accent"] = "#36D9C4" });

    [Fact]
    public Task ThemeLibrary_OceanRoundTripRestartAndRecovery() => RunThemeSession(app =>
    {
        var library = new ThemeLibrary(Path.Combine(_dir, "themes"));
        var session = new ThemeSession(app, new Appearance(), ThemeManager.LoadPalette) { Library = library };
        var ocean = Ocean();
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null,
            applyPreview: (id, _) => Assert.Null(session.Apply(id))) { Library = library };
        Assert.Contains("empty", vm.LibraryStatus);
        vm.SaveTheme(ocean, false);
        Assert.Equal(ocean.ChoiceId, vm.BuildSettings().Theme);
        Assert.Equal("#081822", ThemeFile.Hex(ActivePalette(app), "BgWindow"));
        Assert.Equal(new CornerRadius(0, 6, 0, 6), vm.SelectedTile.Radius);
        vm.RevertPreview();
        Assert.Equal("dark", vm.ThemeId);
        var restart = new ThemeLibrary(Path.Combine(_dir, "themes"));
        restart.Reload();
        session.Library = restart;
        var selected = new SettingsDialogViewModel(new AppSettings { Theme = ocean.ChoiceId }, [], null,
            applyPreview: (id, _) => session.Apply(id)) { Library = restart };
        selected.ReloadThemes();
        var original = ActivePalette(app);
        string path = Path.Combine(_dir, "portable.json");
        restart.Export(path, restart.Find(ocean.ChoiceId)!, false);
        Assert.Throws<IOException>(() => restart.Export(path, ocean, false));
        var portable = ThemeLibrary.Read(path);
        Assert.Equal(12, portable.Colors.Count);
        var clean = new ThemeLibrary(Path.Combine(_dir, "clean"));
        clean.Save(portable, false);
        Assert.Throws<IOException>(() => clean.Save(portable, false));
        var copy = clean.Find(portable.ChoiceId)!;
        Assert.Equal(ThemeStyle.Sith, copy.Info.Style);
        var resources = copy.Build(false);
        foreach (var (key, value) in original)
            if (value is ISolidColorBrush brush)
                Assert.Equal(brush.Color, Assert.IsAssignableFrom<ISolidColorBrush>(resources[key]).Color);
        clean.Save(copy with { Name = "../renamed" }, true);
        clean.Reload();
        Assert.Equal("../renamed", clean.Find(copy.ChoiceId)!.Name);
        clean.Delete(copy.ChoiceId);
        Assert.Empty(clean.Files);

        string active = Path.Combine(_dir, "themes", ocean.Id + ".json");
        string json = File.ReadAllText(active);
        foreach (string problem in new[] { "{", json.Replace("dark", "missing") })
        {
            File.WriteAllText(active, problem);
            selected.ReloadThemes();
            Assert.Contains(ocean.Id.ToString(), Assert.Single(restart.Problems));
            Assert.Equal(problem, File.ReadAllText(active));
            Assert.Equal(ocean.ChoiceId, selected.BuildSettings().Theme);
            Assert.Equal(ThemeFile.Hex(ThemeManager.LoadPalette("dark"), "BgWindow"), ThemeFile.Hex(ActivePalette(app), "BgWindow"));
        }
        File.Delete(active);
        selected.ReloadThemes();
        Assert.Contains("Restore", selected.LibraryStatus);
        File.WriteAllText(active, json);
        selected.ReloadThemes();
        Assert.True(selected.CanEditTheme);
        Assert.Equal("#081822", ThemeFile.Hex(ActivePalette(app), "BgWindow"));
        selected.DeleteTheme();
        Assert.Equal("dark", selected.ThemeId);
        Assert.False(File.Exists(active));
    });

    [Fact]
    public Task ThemeLibrary_AllBasesKeepVariantAndDerivedStatesInBothModes() => Run(() =>
    {
        foreach (var theme in ThemeManager.All)
        {
            var file = new ThemeFile(1, Guid.NewGuid(), theme.DisplayName, theme.Id, null, new());
            Assert.Equal(theme.Variant, file.Info.Variant);
            Assert.Equal(theme.Style, file.Info.Style);
            var portable = file.Portable();
            var normal = portable.Build(false);
            var reduced = portable.Build(true);
            Assert.Equal(theme.Style != ThemeStyle.Plain, normal.ContainsKey("ThemeMotif"));
            Assert.False(reduced.ContainsKey("ThemeMotif"));
            foreach (string key in ThemeFile.Keys.Append("SelectionFill").Append("FocusStroke"))
                Assert.Equal(ThemeFile.Hex(normal, key), ThemeFile.Hex(reduced, key));
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeLibrary_QuarantinesBadNeighborsAndRejectsUnsafeValues() => Run(() =>
    {
        var file = Ocean();
        var library = new ThemeLibrary(_dir);
        library.Save(file, false);
        File.Copy(Path.Combine(_dir, file.Id + ".json"), Path.Combine(_dir, "duplicate.json"));
        WriteText("oversized.json", new string(' ', 65537));
        WriteText("markup.json", """{"x:Class":"Foo"}""");
        library.Reload();
        Assert.Single(library.Files);
        Assert.Equal(3, library.Problems.Count());
        foreach (var invalid in new[] { file with { Version = 2 }, file with { Name = " " },
            file with { Id = Guid.Empty }, file with { BaseTheme = file.ChoiceId },
            file with { Style = "elf" }, file with { Style = "missing" },
            file with { Colors = new() { ["Accent"] = "#fff" } },
            file with { Colors = new() { ["ThemeHeadingFont"] = "file://bad" } } })
            Assert.Throws<InvalidDataException>(() => invalid.Build(false));
        var unavailable = new ThemeLibrary(WriteText("blocked", "file"));
        unavailable.Reload();
        Assert.NotEmpty(unavailable.Problems);
        Assert.Throws<IOException>(() => unavailable.Save(file, false));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeEditor_InvalidDraftResetAndEscapePreserveSavedSelection() => Run(() =>
    {
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null, applyPreview: (_, _) => { })
            { Library = new ThemeLibrary(_dir) };
        var editor = new ThemeEditorViewModel(Ocean(), false);
        var window = new ThemeEditorDialog(vm, editor);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var preview = editor.Preview;
        var accent = editor.Colors.Single(c => c.Key == "Accent");
        accent.Hex = "#000000";
        Assert.False(editor.CanSave);
        Assert.Contains("Accent on", editor.Error);
        Assert.Same(preview, editor.Preview);
        accent.Hex = "#12";
        Assert.False(editor.CanSave);
        editor.Reset(false);
        Assert.Empty(editor.Draft.Colors);
        Assert.True(editor.CanSave);
        editor.Reset(true);
        Assert.Equal("#36D9C4", accent.Hex);
        Assert.Contains("FgPrimary on BgWindow", editor.Ratios);
        accent.Red = 55;
        Assert.Equal("#37D9C4", accent.Hex);
        editor.Name = "unsaved";
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(window.IsVisible);
        Assert.Empty(vm.Library.Files);
        Assert.Equal("dark", vm.ThemeId);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeEditor_KeyboardSaveRenameAndDelete() => Run(() =>
    {
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null, applyPreview: (_, _) => { })
            { Library = new ThemeLibrary(_dir) };
        var window = new SettingsDialog { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        static void Activate(Window owner, string caption)
        {
            Assert.True(Find<Button>(owner, b => b.Content as string == caption).Focus());
            owner.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            owner.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        static void Type(Window owner, string name, string text)
        {
            var field = Find<TextBox>(owner, b => AccessibleName(b) == name);
            Assert.True(field.Focus());
            Press(owner, PhysicalKey.A, RawInputModifiers.Control);
            owner.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();
        }

        Activate(window, "New copy");
        var editor = Assert.IsType<ThemeEditorDialog>(Assert.Single(window.OwnedWindows));
        Type(editor, "Theme name", "Ocean");
        var styles = Find<ComboBox>(editor);
        styles.Focus();
        var model = Assert.IsType<ThemeEditorViewModel>(editor.DataContext);
        for (int i = 0; i < Array.IndexOf(model.Styles, "sith"); i++) Press(editor, PhysicalKey.ArrowDown);
        Type(editor, "BgWindow", "#081822");
        Activate(editor, "Save theme");
        var saved = Assert.Single(vm.Library.Files);
        Assert.Equal("Ocean", saved.Name);
        Assert.Equal("sith", saved.Style);
        Assert.Equal("#081822", saved.Colors["BgWindow"]);
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(_dir, "exports")).FullName, "shared.json");
        window.PickExport = _ => Task.FromResult<string?>(path);
        window.PickImport = () => Task.FromResult<string?>(path);
        Activate(window, "Export");
        Assert.Equal(12, ThemeLibrary.Read(path).Colors.Count);
        vm.Library = new ThemeLibrary(Path.Combine(_dir, "clean"));
        Activate(window, "Reload");
        Activate(window, "Import");
        editor = Assert.IsType<ThemeEditorDialog>(Assert.Single(window.OwnedWindows));
        Activate(editor, "Save theme");
        Assert.Equal(saved.ChoiceId, vm.ThemeId);
        Assert.Equal(12, vm.CurrentFile.Colors.Count);
        Activate(window, "Import");
        editor = Assert.IsType<ThemeEditorDialog>(Assert.Single(window.OwnedWindows));
        Activate(editor, "Save with new ID");
        Assert.NotEqual(saved.ChoiceId, vm.ThemeId);
        Assert.Equal(2, vm.Library.Files.Count());
        Activate(window, "Delete");
        Activate(Assert.IsType<ConfirmDialog>(Assert.Single(window.OwnedWindows)), "Delete theme");
        vm.ThemeId = saved.ChoiceId;
        Activate(window, "Edit / rename");
        editor = Assert.IsType<ThemeEditorDialog>(Assert.Single(window.OwnedWindows));
        Type(editor, "Theme name", "Tide");
        Activate(editor, "Save theme");
        var replace = Assert.IsType<ConfirmDialog>(Assert.Single(editor.OwnedWindows));
        Assert.True(replace.IsDestructive);
        Assert.True(Find<Button>(replace, b => b.IsCancel).IsDefault);
        Assert.Contains("Ocean", replace.Message);
        Activate(replace, "Replace theme");
        Assert.Equal(saved.ChoiceId, vm.ThemeId);
        Assert.Equal("Tide", vm.CurrentFile.Name);
        Activate(window, "Delete");
        var delete = Assert.IsType<ConfirmDialog>(Assert.Single(window.OwnedWindows));
        Assert.True(delete.IsDestructive);
        Assert.Contains(saved.Id.ToString(), delete.Message);
        Activate(delete, "Cancel");
        Assert.Equal(saved.ChoiceId, vm.ThemeId);
        Assert.Single(vm.Library.Files);
        Activate(window, "Delete");
        Activate(Assert.IsType<ConfirmDialog>(Assert.Single(window.OwnedWindows)), "Delete theme");
        Assert.Empty(vm.Library.Files);
        Assert.Equal("dark", vm.ThemeId);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeLibrary_FailedMutationsKeepDraftAndChoice() => Run(() =>
    {
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null, applyPreview: (_, _) => { })
            { Library = new ThemeLibrary(_dir) };
        vm.SaveTheme(Ocean(), false);
        var draft = new ThemeEditorViewModel(vm.CurrentFile, false) { Name = "Tide" };
        string path = Path.Combine(_dir, Ocean().Id + ".json");
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                Assert.Throws<UnauthorizedAccessException>(vm.DeleteTheme);
                Assert.Equal(Ocean().ChoiceId, vm.ThemeId);
            }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
        }
        File.Delete(path);
        Directory.CreateDirectory(path);
        Assert.True(Record.Exception(() => vm.SaveTheme(draft.Draft, true)) is IOException or UnauthorizedAccessException);
        Assert.Equal("Tide", draft.Name);
        Assert.Equal("Ocean", vm.CurrentFile.Name);
        Assert.True(Record.Exception(vm.DeleteTheme) is IOException or UnauthorizedAccessException);
        Assert.Equal(Ocean().ChoiceId, vm.ThemeId);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeGallery_CachesUnchangedTilesThroughReloadAndReduction() => Run(() =>
    {
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null, applyPreview: (_, _) => { })
            { Library = new ThemeLibrary(_dir) };
        for (int i = 0; i < 100; i++)
            vm.Library.Save(Ocean() with { Name = new string('A', 77) + i.ToString("D3"), Id = Guid.NewGuid() }, false);
        var window = new SettingsDialog { DataContext = vm, Width = 490, Height = 420 };
        window.Show();
        window.SetRenderScaling(2);
        var before = vm.Tiles;
        Assert.Equal(127, before.Length);
        vm.ThemeId = before.Last().Theme.Id;
        Dispatcher.UIThread.RunJobs();
        var gallery = Find<ListBox>(window, l => l.Name == "Gallery");
        Assert.Equal(126, gallery.SelectedIndex);
        Assert.NotNull(gallery.ContainerFromIndex(126));
        window.SetRenderScaling(1.5);
        window.Width = 530;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("selected", vm.SelectedTile.AccessibleName);
        Assert.Contains("unavailable", new ThemeTile(vm.SelectedTile.Theme, null).AccessibleName);
        vm.ReduceDecoration = true;
        Assert.Equal(new CornerRadius(6), vm.SelectedTile.Radius);
        vm.ReduceDecoration = false;
        Assert.Same(before.Last(), vm.SelectedTile);
        vm.SaveTheme(vm.CurrentFile with { Name = "Z" }, true);
        Assert.Same(before[^2], vm.Tiles[^2]);
        Assert.NotSame(before.Last(), vm.SelectedTile);
        window.Close();
        return Task.CompletedTask;
    });
}
