using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Views;
using JediEdit.Services;
using JediEdit.ViewModels;
using ReactiveUI.Primitives;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task ThemeStyles_LivePreviewRestoresPlainControlsAndPreservesEdits() => Run(async () =>
    {
        var app = Application.Current!;
        Assert.Null(ThemeManager.Apply(app, "dark"));
        var (editor, main) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        await editor.TrySelectRowAsync(editor.Rows.Single());
        SelectEditorTab(main, "FormTab");
        Dispatcher.UIThread.RunJobs();
        var form = editor.Form!;
        var field = form.Sections.SelectMany(s => s.Fields).First(f => f.Key == "maxhealth");
        field.Value = "51";
        editor.CommitPendingEditorEdits();
        var text = editor.Editor.Text;
        var vm = new SettingsDialogViewModel(new AppSettings(), [], null);
        var dialog = new SettingsDialog { DataContext = vm };
        dialog.Show();
        try
        {
            var button = Find<Button>(main, b => b.Name == "FirstButton");
            var heading = Find<TextBlock>(dialog, b => b.Classes.Contains("sectionTitle"));
            var originalFont = heading.FontFamily;
            Assert.Equal(FontManager.Current.DefaultFontFamily, ThemeStyling.HeadingFont("Missing JediEdit test font", FontWeight.Bold));
            var ok = Find<Button>(dialog, b => b.Name == "OkButton");
            var motifs = main.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                .Where(p => p.Classes.Contains("themeMotif")).ToList();
            Assert.Equal(2, motifs.Count);
            var motif = motifs[0];
            var rawFont = app.Resources["EditorFontFamily"];
            var radius = button.CornerRadius;
            var picker = Find<ComboBox>(dialog, c => AccessibleName(c) == "Theme");
            picker.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();
            foreach (var theme in ThemeManager.All.Where(t => t.Category == ThemeCategory.Fun))
            {
                vm.ThemeId = theme.Id;
                Dispatcher.UIThread.RunJobs();
                Assert.Null(vm.ThemeError);
                var expected = Assert.IsType<CornerRadius>(ActivePalette(app)["ThemeTabRadius"]);
                if (theme.Id is "dwarf" or "elf" or "datapad")
                {
                    string family = theme.Id == "datapad" ? "IBM Plex Mono SemiBold" : "Cormorant Garamond Light";
                    Assert.Equal(family, heading.FontFamily.Name);
                    Assert.Equal(theme.Id == "dwarf" ? FontWeight.Bold : FontWeight.SemiBold, heading.FontWeight);
                    var face = new Typeface(heading.FontFamily, weight: heading.FontWeight);
                    Assert.True(FontManager.Current.TryGetGlyphTypeface(face, out var glyphs));
                    Assert.Equal(family, glyphs.FamilyName);
                }
                if (theme.Id == "dwarf") Assert.Equal(new CornerRadius(0), expected);
                if (theme.Id == "elf") Assert.Equal(new CornerRadius(8), expected);
                Assert.Equal(expected, button.CornerRadius);
                Assert.Same(rawFont, app.Resources["EditorFontFamily"]);
                Assert.All(motifs, path =>
                {
                    Assert.True(path.IsVisible);
                    Assert.Same(motif.Data, path.Data);
                    Assert.Equal(theme.Id == "synthwave", path.Stroke is LinearGradientBrush);
                });
                Assert.Equal(button.CornerRadius, ok.CornerRadius);
                Assert.True(motif.IsVisible);
                Assert.False(motif.IsHitTestVisible);
                Assert.NotNull(motif.Data);
                Assert.True(motif.StrokeThickness > 0);
                Assert.True(picker.IsDropDownOpen);
                // The popup recycles off-screen items as the selection moves.
                var option = Assert.IsType<ComboBoxItem>(picker.ContainerFromIndex(picker.SelectedIndex));
                Assert.Equal(expected, option.FindResource(option.ActualThemeVariant, "ThemeTabRadius"));
                var accent = ((ISolidColorBrush)ActivePalette(app)["Accent"]!).Color;
                vm.ReduceDecoration = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.BuildSettings().ReduceDecoration);
                Assert.All(motifs, path => Assert.False(path.IsVisible));
                Assert.False(ActivePalette(app).ContainsKey("ThemeMotif"));
                Assert.Equal(originalFont, heading.FontFamily);
                Assert.Equal(radius, button.CornerRadius);
                Assert.Equal(accent, ((ISolidColorBrush)ActivePalette(app)["Accent"]!).Color);
                vm.ReduceDecoration = false;
            }
            picker.IsDropDownOpen = false;
            var help = Find<Button>(main, b => b.Name == "HelpButton");
            var menu = Assert.IsType<MenuFlyout>(help.Flyout);
            menu.ShowAt(help);
            vm.ThemeId = "elf";
            Dispatcher.UIThread.RunJobs();
            var item = menu.Items.OfType<MenuItem>().First();
            Assert.True(menu.IsOpen);
            Assert.Equal(new CornerRadius(8), item.FindResource(item.ActualThemeVariant, "ThemeTabRadius"));
            menu.Hide();
            vm.EditorFontSize = 17;
            vm.ReduceDecoration = true;
            vm.RevertPreview();
            Assert.False(vm.ReduceDecoration);
            Assert.Equal("dark", vm.ThemeId);
            Assert.Equal(13d, app.Resources["EditorFontSize"]);
            Assert.Equal(radius, button.CornerRadius);
            Assert.False(motif.IsVisible);
            Assert.Same(form, editor.Form);
            Assert.True(field.IsEdited);
            Assert.Equal(text, editor.Editor.Text);
            Assert.True(editor.CanUndo);
            var selected = editor.SelectedRow;
            editor.Editor.Text = text + "// pending raw edit\n";
            vm.ThemeId = "dwarf";
            vm.RevertPreview();
            Assert.Same(selected, editor.SelectedRow);
            Assert.Equal(text + "// pending raw edit\n", editor.Editor.Text);
            Assert.True(editor.CanUndo);
        }
        finally
        {
            vm.RevertPreview();
            dialog.Close();
            editor.RevertAllUnsavedChanges();
            main.Close();
        }
    });

    [Fact]
    public Task HighContrastThemes_SelectWithInvertedTextAndSeparateFocus() => Run(async () =>
    {
        var app = Application.Current!;
        var (editor, main) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        try
        {
            await editor.TrySelectRowAsync(editor.Rows.Single());
            foreach (var id in new[] { "high-contrast-dark", "high-contrast-light" })
            {
                Assert.Null(ThemeManager.Apply(app, id));
                Dispatcher.UIThread.RunJobs();
                var palette = ActivePalette(app);
                Color Brush(string key) => ((ISolidColorBrush)palette[key]!).Color;
                Assert.Equal(id.EndsWith("dark", StringComparison.Ordinal) ? Colors.Cyan : Color.Parse("#002060"),
                    Brush("SelectionFill"));
                Assert.NotEqual(Brush("SelectionFill"), Brush("FocusStroke"));
                Assert.True(ThemeControlColors.Contrast(Brush("SelectedText"), Brush("SelectionFill")) >= 7);
                Assert.Equal(Brush("FgPrimary"), Brush("DataGridGridLinesBrush"));
                Assert.Equal(Brush("FgPrimary"), Brush("TextControlBorderBrush"));
                var marker = Find<TextBlock>(main, b => b.Classes.Contains("modified"));
                Assert.Equal(Brush("SelectedText"), ((ISolidColorBrush)marker.Foreground!).Color);
                var cell = marker.GetVisualAncestors().OfType<DataGridCell>().First();
                Assert.Equal(Brush("SelectedText"), ((ISolidColorBrush)cell.Foreground!).Color);
                var filter = Find<TextBox>(main, t => t.Name == "FilterBox");
                filter.Focus();
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(Brush("FocusStroke"), ((ISolidColorBrush)filter.BorderBrush!).Color);
            }
        }
        finally
        {
            main.Close();
            ThemeManager.Apply(app, "dark");
        }
    });

    [Fact]
    public Task ThemePreview_InvalidFieldKeepsItsErrorLabelWhileFocused() => Run(async () =>
    {
        var app = Application.Current!;
        var (editor, main) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        try
        {
            main.Width = 840;
            await editor.TrySelectRowAsync(editor.Rows.Single());
            SelectEditorTab(main, "FormTab");
            var form = editor.Form!;
            var section = form.Sections.First(s => s.Fields.Any(f => f.Key == "maxhealth"));
            form.SelectedTab = section;
            var field = section.Fields.First(f => f.Key == "maxhealth");
            field.Value = "51";
            editor.CommitPendingEditorEdits();
            field.Value = "abc";
            editor.CommitPendingEditorEdits();
            Dispatcher.UIThread.RunJobs();
            var input = Find<TextBox>(main, t => t.DataContext == field);
            Assert.True(input.Focus());
            foreach (string id in new[] { "sith", "high-contrast-light", "high-contrast-dark" })
            {
                Assert.Null(ThemeManager.Apply(app, id));
                Dispatcher.UIThread.RunJobs();
                var palette = ActivePalette(app);
                Assert.True(input.IsFocused);
                Assert.Equal(palette["FocusStroke"], input.BorderBrush);
                Assert.True(editor.Rows.Single().IsModified);
                Assert.Contains("accent", Find<Button>(main, b => b.Name == "SaveButton").Classes);
                var error = Find<TextBlock>(main, t => t.DataContext == field && t.Classes.Contains("fieldState"));
                Assert.True(error.IsEffectivelyVisible);
                Assert.False(string.IsNullOrEmpty(error.Text));
                Assert.Equal(palette["Danger"], error.Foreground);
                Assert.NotEqual(palette["Accent"], error.Foreground);
            }
        }
        finally
        {
            editor.RevertAllUnsavedChanges();
            main.Close();
            ThemeManager.Apply(app, "dark");
        }
    });

    private sealed class Appearance : ISystemAppearance
    {
        public PlatformThemeVariant? Variant { get; set; }
        public event EventHandler<PlatformColorValues>? Changed;
        public int Listeners => Changed?.GetInvocationList().Length ?? 0;
        public void Notify() => Changed?.Invoke(this, new PlatformColorValues());
    }

    private static Task RunThemeSession(Action<Application> test) => Run(() =>
    {
        var app = Application.Current!;
        var original = ActivePalette(app);
        var variant = app.RequestedThemeVariant;
        var dictionaries = app.Resources.MergedDictionaries;
        int index = dictionaries.IndexOf(original);
        try
        {
            test(app);
        }
        finally
        {
            if (index == dictionaries.Count) dictionaries.Add(original);
            else dictionaries[index] = original;
            app.RequestedThemeVariant = variant;
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemeSession_FailedChoicesStillControlSystemReplay() => RunThemeSession(app =>
    {
        var signal = new Appearance { Variant = PlatformThemeVariant.Light };
        var session = new ThemeSession(app, signal, id => id == "dark"
            ? ThemeManager.LoadPalette(id) : throw new FileNotFoundException());
        Assert.NotNull(session.Apply("system", reduceDecoration: true));
        Assert.Equal(1, signal.Listeners);
        var previous = ActivePalette(app);
        signal.Variant = PlatformThemeVariant.Dark;
        signal.Notify();
        Assert.NotSame(previous, ActivePalette(app));
        Assert.True(session.Selection.ReduceDecoration);
        Assert.NotNull(session.Apply("elf"));
        Assert.Equal(0, signal.Listeners);
        Assert.False(session.Selection.ReduceDecoration);
    });

    [Fact]
    public Task ThemeSession_FollowsOnlyWhileSelectedAndCancelReadsCurrentSystem() => RunThemeSession(app =>
    {
        var signal = new Appearance();
        var session = new ThemeSession(app, signal, ThemeManager.LoadPalette);
        Assert.Null(session.Apply("system"));
        Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
        Assert.Null(session.Apply("system"));
        Assert.Equal(1, signal.Listeners);
        signal.Variant = PlatformThemeVariant.Light;
        signal.Notify();
        Assert.Equal(ThemeVariant.Light, app.RequestedThemeVariant);

        var vm = new SettingsDialogViewModel(new AppSettings { Theme = "system" }, [], null,
            applyPreview: (id, _) => Assert.Null(session.Apply(id)));
        Assert.Equal("system", vm.BuildSettings().Theme);
        vm.ThemeId = "elf";
        Assert.Equal(0, signal.Listeners);
        signal.Variant = PlatformThemeVariant.Dark;
        signal.Notify();
        Assert.Equal(ThemeVariant.Light, app.RequestedThemeVariant);
        vm.RevertPreview();
        Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
        Assert.Equal(1, signal.Listeners);
        vm.ResetToDefaultCommand.Execute().Subscribe(_ => { });
        Assert.Equal("dark", vm.BuildSettings().Theme);
        Assert.Equal(0, signal.Listeners);
    });

    [Fact]
    public Task ThemeSession_InvalidCandidatesKeepPreviewAndVariant() => RunThemeSession(app =>
    {
        Assert.Null(ThemeManager.Apply(app, "elf"));
        var previous = ActivePalette(app);
        foreach (var problem in new[] { "missing resource", "missing token", "invalid brush", "contrast" })
        {
            var session = new ThemeSession(app, new Appearance(), id =>
            {
                var resources = ThemeManager.LoadPalette(id);
                switch (problem)
                {
                    case "missing resource": throw new FileNotFoundException(problem);
                    case "missing token": resources.Remove("Danger"); break;
                    case "invalid brush": resources["Danger"] = "orange"; break;
                    case "contrast": resources["Selection"] = resources["FgPrimary"]; break;
                }
                return resources;
            });
            Assert.Contains("Sith", session.Apply("sith"));
            Assert.Same(previous, ActivePalette(app));
            Assert.Equal(ThemeVariant.Light, app.RequestedThemeVariant);
        }
        app.Resources.MergedDictionaries.Remove(previous);
        var broken = new ThemeSession(app, new Appearance(), _ => throw new FileNotFoundException());
        Assert.Contains("Elf", broken.Apply("elf"));
        Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
        Assert.Equal(Color.Parse("#202020"), ((ISolidColorBrush)ActivePalette(app)["BgWindow"]!).Color);
    });

    [Fact]
    public Task ThemePalette_RejectsUnreadableFieldTextAndButtonFocus() => Run(() =>
    {
        foreach (string key in new[] { "Danger", "Warning", "Accent", "Focus" })
        {
            var palette = ThemeManager.LoadPalette("dark");
            palette[key] = new SolidColorBrush(Color.Parse(key == "Focus" ? "#A6A6A6" : "#999999"));
            var error = Assert.Throws<InvalidOperationException>(() => ThemePalette.Prepare(palette));
            Assert.Contains(key == "Focus" ? "FocusStroke on ButtonBackground" : $"{key} on BgField", error.Message);
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThemePalette_OptionalRolesOverrideDerivedDefaults() => Run(() =>
    {
        var palette = ThemeManager.LoadPalette("dark");
        palette["Focus"] = Brushes.White;
        palette["Selection"] = Brushes.Black;
        palette["SelectionForeground"] = Brushes.White;
        palette["Danger"] = Brushes.Pink;
        ThemePalette.Prepare(palette);
        Assert.Equal(Colors.White, ((ISolidColorBrush)palette["TextControlBorderBrushFocused"]!).Color);
        Assert.Equal(Colors.Black, ((ISolidColorBrush)palette["SelectionFill"]!).Color);
        Assert.Equal(Colors.Pink, palette["SystemErrorTextColor"]);
        Color Brush(string key) => ((ISolidColorBrush)palette[key]!).Color;
        Assert.Equal(Colors.White, Brush("SelectedText"));
        Assert.Equal(Brush("BorderSubtle"), Brush("ButtonBorderBrush"));
        Assert.NotEqual(Brush("FgPrimary"), Brush("TextControlBorderBrush"));
        return Task.CompletedTask;
    });

    private static ResourceDictionary ActivePalette(Application app) =>
        Assert.Single(app.Resources.MergedDictionaries.OfType<ResourceDictionary>(),
            d => d.ContainsKey(ThemeManager.PaletteMarkerKey));
}
