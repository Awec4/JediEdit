using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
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
    /// <summary>These stay open beside the main window and handle Escape without a button.</summary>
    private static readonly Type[] ButtonlessWindows = [typeof(PreviewWindow), typeof(ProfileDiagnosticsWindow)];

    [Fact]
    public Task EveryDialog_ClosesWithEscapeAndHasTheAppIcon() => Run(() =>
    {
        var types = typeof(MainWindow).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Window)) && t != typeof(MainWindow)).ToList();
        Assert.True(types.Count >= 17);
        foreach (var type in types)
        {
            var dialog = (Window)Activator.CreateInstance(type)!;
            Assert.True(dialog.Icon != null, $"{type.Name} has no icon");
            if (ButtonlessWindows.Contains(type))
            {
                dialog.Show();
                dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                Assert.False(dialog.IsVisible, $"{type.Name} ignores Escape");
                continue;
            }

            var cancel = dialog.GetLogicalDescendants().OfType<Button>().Where(b => b.IsCancel).ToList();
            Assert.True(cancel.Count == 1, $"{type.Name} has {cancel.Count} buttons for Escape");
            // Avalonia routes Escape to the IsCancel button, but only while it can take it.
            // Showing every dialog here would need each one's view model, so the visible and
            // enabled defaults are checked instead; dedicated tests press Escape for real.
            Assert.True(cancel[0].IsVisible, $"{type.Name} hides its Escape button");
            Assert.True(cancel[0].IsEnabled, $"{type.Name} disables its Escape button");
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task FieldNotes_KeyboardSavesOnlyTheLocalNote() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(Write("notes.mbch", "ClassInfo\n{\nname test\nmaxhealth 100\n}\n")).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var editor = vm.CreateFieldNotes(vm.Form!.Field("maxhealth"), _dir)!;
        var dialog = new FieldNotesDialog { DataContext = editor };
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var reason = Find<TextBox>(dialog, b => b.Name == "ReasonBox");
        Assert.True(reason.IsFocused);
        var list = Find<ListBox>(dialog);
        reason.Text = "Temporary";
        Dispatcher.UIThread.RunJobs();
        Assert.False(list.IsEnabled);
        Find<Button>(dialog, b => Equals(b.Content, "Discard changes")).Focus();
        Press(dialog, PhysicalKey.Enter);
        Assert.True(list.IsEnabled);
        Assert.Equal("", reason.Text);
        reason.Text = "Balance check";
        Find<Button>(dialog, b => Equals(b.Content, "Save note")).Focus();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.IsVisible);
        Assert.Equal("Balance check", vm.CreateFieldNotes(directory: _dir)!.Reason);
        Assert.False(file.HasPendingEdits);
    });

    [Fact]
    public Task Pk3Comparison_EscapeClosesAndFieldsAlign() => Run(() =>
    {
        var window = new Pk3ComparisonDialog(TestApp.CreateViewModel());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var fields = window.GetVisualDescendants().OfType<TextBox>().ToList();
        Assert.Equal(2, fields.Count);
        Assert.Single(fields.Select(f => f.TranslatePoint(default, window)!.Value.X).Distinct());
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(window.IsVisible);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("Discard and switch", false)]
    [InlineData("Discard and reload", false)]
    [InlineData("Overwrite original", true)]
    [InlineData("Save anyway", true)]
    public Task Confirmation_NamesItsActionAndEnterNeverDiscards(string action, bool confirmed) => Run(async () =>
    {
        var owner = new Window();
        owner.Show();
        var dialog = InteractionHelper.CreateConfirmation(action, @"C:\folder\file.mbch");
        var answer = dialog.ShowDialog<bool>(owner);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([action, "Cancel"], dialog.GetVisualDescendants().OfType<Button>().Select(b => b.Content));
        Assert.Equal(@"C:\folder\file.mbch", dialog.Message);
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal(confirmed, await answer);
        owner.Close();
    });

    [Fact]
    public Task Confirmation_EscapeCancels() => Run(async () =>
    {
        var owner = new Window();
        owner.Show();
        var dialog = InteractionHelper.CreateConfirmation("Save anyway", "Save with errors?");
        var answer = dialog.ShowDialog<bool>(owner);
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(await answer);
        owner.Close();
    });

    [Fact]
    public Task Settings_BalanceColumnsFitTheWindow() => Run(() =>
    {
        var profile = new ProfileSettings { Name = "test" };
        var window = new SettingsDialog
        {
            DataContext = new SettingsDialogViewModel(new AppSettings(), [profile], profile, null)
        };
        window.Show();
        Find<TabControl>(window).SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible).ToList();
        Assert.True(boxes.Count > 6);
        foreach (var box in boxes)
        {
            var viewer = box.FindAncestorOfType<ItemsControl>()!.FindAncestorOfType<ScrollViewer>()!;
            Assert.True(box.TranslatePoint(new Point(box.Bounds.Width, 0), viewer)!.Value.X <= viewer.Bounds.Width);
        }

        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task SelectedListRow_KeepsSecondaryTextReadable() => Run(() =>
    {
        var secondary = new TextBlock { Text = "details", Classes = { "secondary" } };
        var list = new ListBox { ItemsSource = new[] { new ListBoxItem { Content = secondary } } };
        var window = new Window { Content = list };
        window.Show();
        Assert.Equal(window.FindResource(window.ActualThemeVariant, "FgSecondary"), secondary.Foreground);
        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(window.FindResource(window.ActualThemeVariant, "FgPrimary"), secondary.Foreground);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task DestructiveButton_StaysReadableWhenHovered() => Run(() =>
    {
        var window = new ConfirmDialog { Message = "Discard?", Action = "Discard", IsDestructive = true };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, b => b.Content as string == "Discard");
        Check("default");
        window.MouseMove(button.TranslatePoint(new Point(10, 10), window)!.Value);
        Dispatcher.UIThread.RunJobs();
        Assert.True(button.IsPointerOver);
        // The hover swap exchanges the same two colors, so its contrast is the resting one:
        // checking it per theme covers both states in every palette.
        var app = Application.Current!;
        try
        {
            foreach (var theme in ThemeManager.All)
            {
                ThemeManager.Apply(app, theme.Id);
                Dispatcher.UIThread.RunJobs();
                Check(theme.Id);
            }
        }
        finally
        {
            ThemeManager.Apply(app, ThemeManager.DefaultThemeId);
        }
        window.Close();
        return Task.CompletedTask;

        void Check(string theme)
        {
            var presenter = Find<ContentPresenter>(button);
            double contrast = ThemeControlColors.Contrast(
                Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Foreground).Color,
                Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background).Color);
            Assert.True(contrast >= ThemeControlColors.MinimumTextContrast, $"{theme}: {contrast:0.00}:1");
        }
    });

    /// <summary>The model controls wait behind Options at the default window height.</summary>
    private static void ShowModelOptions(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var options = Find<ToggleButton>(window, b => b.Name == "ModelOptions");
        Assert.True(options.Focus());
        Press(window, PhysicalKey.Space);
        window.UpdateLayout();
    }

    [Fact]
    public Task ModelPreview_ShortPaneGivesTheModelMostOfTheRoom() => Run(async () =>
    {
        string path = Path.Combine(_dir, "sample.md3");
        File.WriteAllBytes(path, Md3ReaderTests.Fixture());
        var (vm, main) = Open(path, Write("spark.efx", "Light\n{\n life 500\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var popOut = Find<Button>(main, b => b.Name == "OpenPreviewWindow");
        Assert.True(popOut.IsEffectivelyEnabled);

        vm.SelectionPreview.OpenModel("sample.md3");
        Dispatcher.UIThread.RunJobs();
        Assert.True(popOut.IsEffectivelyEnabled);
        var area = Find<Grid>(main, g => g.Name == "ModelArea");
        var controls = Find<ScrollViewer>(main, c => c.Name == "ModelControls");
        var options = Find<ToggleButton>(main, b => b.Name == "ModelOptions");
        await vm.ModelPreview.Loading;
        Layout();
        var viewport = Find<PreviewViewport>(main, c => c.Name == "ModelViewport");
        Assert.NotNull(viewport.Model);
        Assert.False(controls.IsVisible);
        Assert.True(viewport.Bounds.Height > area.Bounds.Height / 2, $"{viewport.Bounds.Height} of {area.Bounds.Height}");

        options.Focus();
        Press(main, PhysicalKey.Space);
        Assert.True(controls.IsVisible);
        Layout();
        Assert.True(viewport.Bounds.Height >= 100, $"{viewport.Bounds.Height}");
        Press(main, PhysicalKey.Space);
        Assert.False(controls.IsVisible);

        main.Height = 1000;
        Layout();
        Assert.True(controls.IsVisible);
        Assert.False(options.IsVisible);

        var tools = Find<ModelTools>(main, _ => true);
        Assert.Same(viewport, tools.Viewport);
        Assert.Same(vm.ModelPreview, tools.DataContext);
        var camera = Find<Expander>(tools, e => Equals(e.Header, "Rendering and camera"));
        camera.IsExpanded = true;
        Layout();
        var selector = Find<ComboBox>(tools, c => AutomationProperties.GetName(c) == "Camera projection and view");
        Assert.True(selector.Focus());
        Press(main, PhysicalKey.ArrowDown);
        Assert.Equal(1, vm.ModelPreview.Projection);
        Assert.False(vm.ModelPreview.Perspective);
        camera.IsExpanded = false;

        // Shrinking hides the focused slider; focus moves to Options instead of vanishing.
        var slider = Find<Slider>(main, c => c.Name == "Md3Slider");
        Assert.True(slider.Focus());
        main.Height = 640;
        Layout();
        Assert.False(controls.IsVisible);
        Assert.True(options.IsFocused);

        // Errors are among the controls, so they show in a short pane too.
        main.Height = 640;
        vm.ModelPreview.Path = "missing.md3";
        await vm.ModelPreview.Loading;
        Layout();
        Assert.Null(viewport.Model);
        Assert.True(controls.IsVisible);
        main.Close();

        void Layout()
        {
            Dispatcher.UIThread.RunJobs();
            main.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public Task HelpMenu_HasNoTooltipOverItsItems() => Run(() =>
    {
        var (_, main) = Open();
        var items = Assert.IsType<MenuFlyout>(Find<Button>(main, b => b.Name == "HelpButton").Flyout).Items.OfType<MenuItem>();
        foreach (var item in items)
        {
            Assert.Null(ToolTip.GetTip(item));
            Assert.False(string.IsNullOrEmpty(AutomationProperties.GetHelpText(item)));
        }

        main.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task DeleteQuestion_WrapsItsPathButCopiesItUnchanged() => Run(async () =>
    {
        const string message = @"Remove a/b.efx?\C:\folder\sample.pk3";
        var dialog = new AssetActionDialog("Delete", message);
        dialog.Show();
        var text = Find<SelectableTextBlock>(dialog, t => t.Name == "Message");
        Assert.Contains("folder\\\u200B", text.Text);
        text.SelectAll();
        text.Copy();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(message, await dialog.Clipboard!.TryGetTextAsync());
        dialog.Close();
    });
}
