using Avalonia;
using Avalonia.Controls;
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
    public Task EveryTheme_KeepsTextReadableOnItsBackgrounds() => Run(() =>
    {
        var app = Application.Current!;
        try
        {
            foreach (var theme in ThemeManager.All)
            {
                ThemeManager.Apply(app, theme.Id);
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
                Check("FgPrimary", ThemeControlColors.SelectionKey);
                Check("ButtonForeground", "ButtonBackgroundPointerOver");
                Check("FgPrimary", "DataGridRowSelectedBackgroundBrush");
                Check("FgPrimary", "DataGridRowSelectedHoveredBackgroundBrush");
                Check("FgPrimary", "SystemControlHighlightListAccentLowBrush");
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
        // The selected row's fill would swallow the Warning dot, so it turns primary there.
        Assert.Equal(window.FindResource(window.ActualThemeVariant, "FgPrimary"), Marker().Foreground);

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
