using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task FormState_DistinguishesLocalEditsFromPendingFileChanges() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        Dispatcher.UIThread.RunJobs();
        var name = Field("name");
        var original = name.Value;
        var text = vm.Editor.Text;
        var header = Find<TextBlock>(window, t => t.Text == "No unsaved changes");
        name.Value = original.ToUpperInvariant();
        Assert.True(name.IsEdited);
        Assert.Contains("Edited", name.AccessibleHelp);
        Dispatcher.UIThread.RunJobs();
        var state = Find<TextBlock>(window, t => t.DataContext == name && t.Text == "Edited");
        Assert.True(state.IsEffectivelyVisible);
        name.Value = original;
        vm.CommitPendingEditorEdits();
        Dispatcher.UIThread.RunJobs();
        Assert.False(state.IsEffectivelyVisible);
        Assert.DoesNotContain("Edited", name.AccessibleHelp);
        Assert.False(row.Entry.File.HasPendingEdits);
        Assert.Equal(text, vm.Editor.Text);

        name.Value = "another_drone";
        vm.CommitPendingEditorEdits();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Unsaved changes", header.Text);
        Assert.Contains("another_drone", vm.Editor.Text);
        name.Value = original;
        Assert.True(name.IsDirty);
        Assert.False(name.IsEdited);
        vm.CommitPendingEditorEdits();
        Assert.Equal(text, vm.Editor.Text);

        var health = Field("maxhealth");
        health.Value = "abc";
        vm.CommitPendingEditorEdits();
        Assert.Contains("not a valid integer", health.StateText);
        Assert.Equal(health.Error, health.StateText);
        health.Value = "51";
        vm.CommitPendingEditorEdits();
        Assert.Equal("Edited", health.StateText);
        await vm.TrySelectRowAsync(null);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Equal("51", Field("maxhealth").Value);
        Assert.False(Field("maxhealth").IsEdited);
        Assert.Equal("Unsaved changes", vm.Form!.FileState);
        vm.RevertAllUnsavedChanges();
        Assert.Equal("No unsaved changes", vm.Form!.FileState);
        Assert.Equal(text, vm.Editor.Text);
        window.Close();

        FieldViewModel Field(string key) => vm.Form!.Sections.SelectMany(s => s.Fields)
            .First(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
    });

    [Fact]
    public Task EveryTheme_KeepsTextReadableOnItsBackgrounds() => Run(() =>
    {
        var app = Application.Current!;
        try
        {
            foreach (var theme in ThemeManager.All)
            {
                Assert.Null(ThemeManager.Apply(app, theme.Id));
                Assert.Equal(theme.Variant, app.RequestedThemeVariant);
                string[] texts = ["FgPrimary", "FgSecondary", "Accent", "Danger", "Warning"];
                foreach (string text in texts)
                    foreach (string background in new[] { "BgWindow", "BgPanel", "BgSurface" })
                        Check(text, background);
                Check("AccentButtonForeground", "AccentButtonBackground");
                Check("AccentButtonForeground", "AccentButtonBackgroundPointerOver");
                Check("AccentButtonForeground", "AccentButtonBackgroundPressed");
                Check("ToggleButtonForegroundChecked", "ToggleButtonBackgroundCheckedPointerOver");
                Check("TextControlForeground", "TextControlBackground");
                // Placeholders keep full opacity on the field background, so they need the same floor.
                Check("TextControlPlaceholderForeground", "TextControlBackground");
                Check("FgPrimary", "EditedTint");
                Check("SelectedText", ThemeControlColors.SelectionKey);
                Check("SelectedText", "DataGridRowSelectedUnfocusedBackgroundBrush");
                Check("SelectedText", "DataGridRowSelectedHoveredUnfocusedBackgroundBrush");
                Check("ComboBoxItemForegroundSelectedPointerOver", "ComboBoxItemBackgroundSelectedPointerOver");
                Check("TextControlPlaceholderForeground", "EditedTint");
                foreach (var surface in new[] { "BgPanel", "BgField", "BgSurface", "BgWindow", "EditedTint" })
                {
                    foreach (var stroke in new[] { "TextControlBorderBrush", "FocusStroke" })
                        Assert.True(ThemeControlColors.Contrast(Brush(stroke), Brush(surface)) >= 3,
                            $"{theme.Id} {stroke} on {surface}");
                    if (theme.Id.StartsWith("high-contrast-", StringComparison.Ordinal))
                        Assert.True(ThemeControlColors.Contrast(Brush("FgPrimary"), Brush(surface)) >= 7);
                }
                Check("ButtonForeground", "ButtonBackgroundPointerOver");
                Check("ButtonForegroundPressed", "ButtonBackgroundPressed");
                Assert.True(ThemeControlColors.Contrast(Brush("TextControlBorderBrushFocused"), Brush("BgField")) >= 3);
                Check("SelectedText", "DataGridRowSelectedBackgroundBrush");
                Check("SelectedText", "DataGridRowSelectedHoveredBackgroundBrush");
                Check("SelectedText", "SystemControlHighlightListAccentLowBrush");
                Assert.Equal(Brush("Accent"), Brush("TabItemHeaderSelectedPipeFill"));
                Assert.Equal(Brush("BgField"), Brush("ComboBoxBackground"));

                void Check(string text, string background)
                {
                    double contrast = ThemeControlColors.Contrast(Brush(text), Brush(background));
                    Assert.True(contrast >= ThemeControlColors.MinimumTextContrast,
                        $"{theme.Id}: {text} on {background} is {contrast:0.00}:1");
                }

                Color Brush(string key) =>
                    Assert.IsAssignableFrom<ISolidColorBrush>(app.FindResource(theme.Variant, key)).Color;
            }
        }
        finally
        {
            ThemeManager.Apply(app, ThemeManager.DefaultThemeId);
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task MinimumWidth_KeepsDropdownArrowsInsideTheForm() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        window.Width = 840;
        window.Height = 540;
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Dispatcher.UIThread.RunJobs();

        var form = Find<EntryFormPane>(window);
        var dropdown = Find<ComboBox>(form, c => c.DataContext is EnumFieldViewModel && c.IsEffectivelyVisible);
        // The parent clips a dropdown that is too wide, which hides its arrow.
        var parent = Assert.IsAssignableFrom<Visual>(dropdown.GetVisualParent());
        Assert.True(dropdown.Bounds.Right <= parent.Bounds.Width + 0.5,
            $"The dropdown ends at {dropdown.Bounds.Right} in a {parent.Bounds.Width} wide cell");
        window.Close();
    });

    [Fact]
    public Task SectionFinder_RestoresFocusAndJumpsToAFieldWithoutEditing() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        window.Width = 840;
        window.Height = 540;
        Dispatcher.UIThread.RunJobs();
        var file = vm.Rows.Single().Entry.File;
        var button = Find<Button>(window, b => b.Name == "FindSection");
        Assert.True(button.Focus());
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<SectionFinderDialog>(Assert.Single(window.OwnedWindows));
        Assert.Equal(vm.Form!.AllTabs.Count, Find<ListBox>(dialog).ItemCount);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(button.IsFocused);

        Press(window, PhysicalKey.J, RawInputModifiers.Control);
        dialog = Assert.IsType<SectionFinderDialog>(Assert.Single(window.OwnedWindows));
        var search = Find<TextBox>(dialog, b => b.Name == "Search");
        Assert.True(search.IsFocused);
        search.Text = "saber1";
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        Assert.Equal("saber1", EntryFormPane.FieldOf(Focused(window))?.Key);
        Assert.False(file.HasPendingEdits);
        Assert.Equal(file.RawBytes, file.ToBytes());
        window.Close();
    });

    [Fact]
    public Task SectionFinder_LongTitlesWrapAndSelectionScrollsAtDoubleScale() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        window.SetRenderScaling(2);
        window.Width = 1000;
        window.Height = 900;
        var form = vm.Form!;
        var last = new FormSectionViewModel(string.Concat(Enumerable.Repeat("Long section title ", 10)));
        form.AllTabs.Add(last);
        form.VisibleTabs.Add(last);
        Dispatcher.UIThread.RunJobs();
        var strip = Find<ListBox>(window, l => l.Name == "SectionTabs");
        Assert.True(strip.IsEffectivelyVisible);
        Assert.InRange(strip.Bounds.Height, 1, 90);
        Press(window, PhysicalKey.J, RawInputModifiers.Control);
        var dialog = Assert.IsType<SectionFinderDialog>(Assert.Single(window.OwnedWindows));
        dialog.SetRenderScaling(2);
        dialog.Width = 320;
        Find<TextBox>(dialog, b => b.Name == "Search").Text = "long section";
        Dispatcher.UIThread.RunJobs();
        var label = Find<TextBlock>(dialog, t => t.Text == last.Title);
        Assert.True(label.Bounds.Height > 40);
        Assert.True(label.Bounds.Width < dialog.Bounds.Width);
        Press(dialog, PhysicalKey.ArrowDown);
        Assert.True(Find<ListBox>(dialog).IsKeyboardFocusWithin);
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(last, form.SelectedTab);
        var scroll = Find<ScrollViewer>(strip);
        Assert.True(scroll.Offset.Y > 0);
        var item = strip.ContainerFromIndex(strip.SelectedIndex)!;
        Assert.InRange(item.TranslatePoint(new Point(0, item.Bounds.Height), strip)!.Value.Y, 1, strip.Bounds.Height);
        window.Close();
    });

    [Fact]
    public Task SmallWindow_PicksSectionsFromAListByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        window.Width = 1600;
        window.Height = 900;
        Dispatcher.UIThread.RunJobs();
        var strip = Find<ListBox>(window, l => l.Name == "SectionTabs");
        var picker = Find<ComboBox>(window, c => c.Name == "SectionList");
        Assert.True(strip.IsEffectivelyVisible);
        Assert.False(picker.IsEffectivelyVisible);
        strip.ContainerFromIndex(0)!.Focus();

        window.Width = 840;
        window.Height = 540;
        Dispatcher.UIThread.RunJobs();
        Assert.False(strip.IsEffectivelyVisible);
        Assert.True(picker.IsEffectivelyVisible);
        Assert.True(picker.IsFocused);
        Assert.Equal("Form section, Identity", AccessibleName(picker));

        Press(window, PhysicalKey.ArrowDown);
        Assert.Same(vm.Form!.VisibleTabs[1], vm.Form.SelectedTab);
        Assert.Same(vm.Form.SelectedTab, strip.SelectedItem);
        CheckNames(window, "Form");

        // Rebuilding the form empties the list for a moment.
        vm.Form.RegenerateDescription();
        Dispatcher.UIThread.RunJobs();
        Assert.True(picker.IsEffectivelyVisible);
        Assert.Same(vm.Form.VisibleTabs[0], vm.Form.SelectedTab);
        Assert.Same(vm.Form.SelectedTab, picker.SelectedItem);

        window.Width = 1600;
        window.Height = 900;
        Dispatcher.UIThread.RunJobs();
        Assert.True(strip.IsEffectivelyVisible);
        Assert.False(picker.IsEffectivelyVisible);
        window.Close();
    });

    [Fact]
    public Task FormFooter_StatesAFieldErrorOnce() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var form = vm.Form!;
        Edit("maxhealth");
        Assert.Contains("'abc' is not a valid integer", form.Error);
        Assert.Contains("maxhealth", form.ValidationSummary);
        Assert.DoesNotContain("not a valid integer", form.FooterSummary);

        // The footer names only the first field, so equal messages stay listed.
        Edit("forcepool");
        Assert.Contains("maxhealth", form.FooterSummary);
        Assert.Contains("forcepool", form.FooterSummary);
        window.Close();

        void Edit(string key)
        {
            var field = form.Sections.SelectMany(s => s.Fields).OfType<NumberFieldViewModel>()
                .First(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            field.Value = "abc";
            vm.CommitPendingEditorEdits();
        }
    });

    [Fact]
    public Task EditedFile_IsMarkedInTheGridAndOnSave() => Run(async () =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        var save = Find<Button>(window, b => b.Name == "SaveButton");
        Assert.False(save.IsEffectivelyEnabled);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Dispatcher.UIThread.RunJobs();
        Assert.True(save.IsEffectivelyEnabled);
        Assert.DoesNotContain("accent", save.Classes);
        Assert.False(Marker().IsVisible);
        // The selected row's fill would swallow the Warning dot, so it follows selected text there.
        Assert.Equal(window.FindResource(window.ActualThemeVariant, "SelectedText"), Marker().Foreground);

        vm.Editor.Text = vm.Editor.Text!.Replace("cave_drone", "cave_drone2");
        vm.CommitPendingEditorEdits();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Rows.Single().IsModified);
        Assert.Contains("accent", save.Classes);
        Assert.True(Marker().IsVisible);
        window.Close();

        TextBlock Marker() => Find<TextBlock>(window, t => ToolTip.GetTip(t) as string == "Unsaved changes");
    });

    [Fact]
    public Task EmptyWindow_OffersTheFirstSteps() => Run(() =>
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), [], _ => true, settingsSaver: _ => true);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var actions = Find<StackPanel>(window, p => p.Name == "StartActions");
        Assert.True(actions.IsEffectivelyVisible);
        Assert.Equal(["New Profile…", "Open pk3(s)…"], actions.Children.OfType<Button>().Select(b => b.Content));

        vm.SetActiveProfile(new(new ProfileSettings { Name = "t" }));
        Dispatcher.UIThread.RunJobs();
        Assert.False(actions.IsEffectivelyVisible);
        window.Close();
        return Task.CompletedTask;
    });
}
