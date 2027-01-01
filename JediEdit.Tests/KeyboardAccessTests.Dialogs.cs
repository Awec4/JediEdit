using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task ThemePicker_KeyboardCrossesCategoriesAndReopensSavedChoices() => Run(() =>
    {
        foreach (string id in ThemeManager.All.Select(t => t.Id))
        {
            var saved = new AppSettings { Theme = id.ToUpperInvariant() };
            var vm = new SettingsDialogViewModel(saved, [], null, applyPreview: (_, _) => { });
            var window = new SettingsDialog { DataContext = vm };
            window.Show();
            var picker = Find<ListBox>(window, c => AccessibleName(c) == "Theme");
            Assert.Equal(id, Assert.IsType<ThemeTile>(picker.SelectedItem).Theme.Id);
            Assert.Equal(id, vm.BuildSettings().Theme);
            Assert.Equal(id.ToUpperInvariant(), saved.Theme);
            vm.ThemeId = "midnight";
            Dispatcher.UIThread.RunJobs();
            Assert.True(picker.Focus());
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal("midnight", vm.ThemeId);
            Assert.Equal("starwars", Assert.IsType<ThemeTile>(picker.SelectedItem).Theme.Id);
            Press(window, PhysicalKey.Space);
            Assert.Equal("starwars", vm.ThemeId);
            vm.RevertPreview();
            Assert.Equal(id, Assert.IsType<ThemeTile>(picker.SelectedItem).Theme.Id);
            window.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task SettingsWindow_NamesControlsAndDescribesProfiles() => Run(() =>
    {
        var active = new ProfileSettings { Name = "main", Kind = GameKind.MB2, GameDirectory = "C:/games" };
        var vm = new SettingsDialogViewModel(new AppSettings(), [active, new ProfileSettings { Name = "other" }], active,
            applyPreview: (_, _) => { });
        var window = new SettingsDialog { DataContext = vm };
        window.Show();
        Assert.True(CheckTabs(window) > 40);

        var items = Find<ListBox>(window, l => l.Name == "ProfilesList").GetVisualDescendants().OfType<ListBoxItem>().ToList();
        Assert.Equal(["main, MB2, active, C:/games", "other, JA, No game folder"], items.Select(AccessibleName));
        vm.Profiles[1].Name = "renamed";
        vm.Profiles[1].IsActive = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("renamed, JA, active, No game folder", AccessibleName(items[1]));
        Assert.Equal("Dark", vm.Themes.Single(t => t.Id == "dark").ToString());
        Find<TabControl>(window).SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var mapLimit = Find<NumericUpDown>(window, n => AccessibleName(n) == "Inspector map source limit in MiB");
        Assert.Equal(64m, mapLimit.Value);
        mapLimit.SetCurrentValue(NumericUpDown.ValueProperty, (decimal?)96m);
        Assert.Equal(96, vm.BuildSettings().FileLimits.MapMiB);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ProfileWindow_NamesControlsAndReportsMissingName() => Run(() =>
    {
        var window = new ProfileDialog { DataContext = new ProfileDialogViewModel(null) };
        window.Show();
        Assert.True(CheckNames(window, "Profile") >= 6);
        var name = Find<TextBox>(window, t => t.Classes.Contains("nameField"));
        Assert.Equal("Name", AccessibleName(name));
        Assert.DoesNotContain("required", AccessibleHelp(name) ?? "");

        Find<Button>(window, b => b.Name == "OkButton").Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal("A profile name is required.", AccessibleHelp(name));
        var error = Find<TextBlock>(window, t => t.Text == "A profile name is required.");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(error));
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task VehicleWindow_NamesControlsAndAnnouncesErrors() => Run(() =>
    {
        const string model = "models/players/ship/model.glm";
        string path = Path.Combine(_dir, model);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, GlmReaderTests.Fixture(third: "*muzzle1"));
        var vm = new VehicleEditorViewModel(new(new GameProfile(new ProfileSettings { GameDirectory = _dir }), model, 2));
        var window = new VehicleEditorWindow { DataContext = vm };
        window.Show();
        Assert.True(CheckTabs(window) > 20);
        Assert.Contains(vm.SurfaceDetails, window.GetVisualDescendants().OfType<ComboBox>().Select(AccessibleHelp));

        vm.Tab = 0;
        Dispatcher.UIThread.RunJobs();
        var offset = Find<NumericUpDown>(window, n => n.Name == "XOffset");
        Assert.Equal("Move X forward", AccessibleName(Find<TextBox>(offset)));
        offset.Value = null;
        Find<Button>(window, b => b.Content as string == "Apply transform").Focus();
        Press(window, PhysicalKey.Enter);
        var message = Find<TextBlock>(window, t => t.Text == "Enter a number in each field.");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(message));
        Assert.False(vm.Modified);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task PreviewWindow_NamesControls() => Run(() =>
    {
        var window = new PreviewWindow();
        window.Show();
        Find<MaterialPlayer>(window).IsVisible = true;
        Dispatcher.UIThread.RunJobs();
        Find<StackPanel>(window, p => p.Name == "MaterialPanel").IsVisible = true;
        Assert.True(CheckNames(window, "3D preview") >= 12);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task PreviewWindow_SwitchesDefinitionsWithTheRenderer() => Run(async () =>
    {
        var (vm, main) = Open(Write("t.shader", "gfx/a { { map $whiteimage } }\n"),
            Write("t.mtr", "gfx/a { { map $whiteimage } { map $whiteimage } }\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mtr"));
        await WaitForForm(vm);
        var window = new PreviewWindow();
        window.Show();
        Find<MaterialPlayer>(window).IsVisible = true;
        Dispatcher.UIThread.RunJobs();
        var renderer = Find<ComboBox>(window, c => c.Name == "RendererSelector");
        var passes = Find<ComboBox>(window, c => c.Name == "PassSelector");
        var info = Find<TextBlock>(window, t => t.Name == "TargetInfo");
        Assert.Equal(GameRenderer.Classic, renderer.SelectedItem);

        await Find<MaterialPlayer>(window).SetPreviewAsync(vm.OpenPreview()!.Material!.Value);
        Assert.Equal(GameRenderer.Rend2, renderer.SelectedItem);
        Assert.Equal(2, passes.ItemCount);
        Assert.Contains("t.mtr", info.Text);
        renderer.SelectedItem = GameRenderer.Vulkan;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, passes.ItemCount);
        Assert.Contains("t.shader", info.Text);
        window.Close();

        main.UpdateLayout();
        ShowDiagnostics();
        var link = Find<Button>(main, b => AccessibleName(b) == "Go to t.shader");
        link.Focus();
        Press(main, PhysicalKey.Enter);
        Assert.Equal(".shader", vm.SelectedRow!.Extension);
        main.Close();

        void ShowDiagnostics()
        {
            main.GetVisualDescendants().OfType<MainView>().Single().ShowTab(ShortcutAction.DiagnosticsTab);
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public Task PreviewWindow_TurnsTheLightByKeyboard() => Run(async () =>
    {
        var (vm, main) = Open(Write("t.shader", "gfx/a { { map $whiteimage\nrgbGen lightingDiffuse\n} }\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);
        var window = new PreviewWindow();
        window.Show();
        Find<MaterialPlayer>(window).IsVisible = true;
        Dispatcher.UIThread.RunJobs();
        await Find<MaterialPlayer>(window).SetPreviewAsync(vm.OpenPreview()!.Material!.Value);
        var panel = Find<LightControls>(window, _ => true);
        var info = Find<TextBlock>(window, t => t.Name == "TargetInfo");
        Assert.False(panel.IsVisible);
        Assert.DoesNotContain("Experimental", info.Text);

        Find<ComboBox>(window, c => c.Name == "RendererSelector").SelectedItem = GameRenderer.Rend2;
        Dispatcher.UIThread.RunJobs();
        Assert.True(panel.IsVisible);
        Assert.Contains("Experimental lighting", info.Text);
        CheckNames(window, "Light direction in degrees");
        var viewport = Find<PreviewViewport>(window, _ => true);
        var slider = Find<Slider>(window, s => AccessibleName(s) == "Light direction in degrees");
        Assert.Equal(viewport.LightYaw, slider.Value);
        double start = viewport.LightYaw;
        slider.Focus();
        Press(window, PhysicalKey.ArrowRight);
        Assert.Equal(start + 5, viewport.LightYaw);
        var reset = Find<Button>(window, b => AccessibleName(b) == "Reset light");
        reset.Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal(start, viewport.LightYaw);
        Assert.Equal(start, slider.Value);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
        main.Close();
    });

    [Fact]
    public Task EffectWindow_HidesPrimitivesWithoutChangingTheFile() => Run(async () =>
    {
        var (vm, main) = Open(Write("t.efx", "Particle\n{\n\tlife 500\n}\n\nLight\n{\n\tlife 500\n}\n\nSound\n{\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);
        string text = vm.SelectedRow!.Entry.File.CurrentText;
        var window = new PreviewWindow();
        window.Show();
        var player = Find<EffectPlayer>(window);
        player.IsVisible = true;
        Dispatcher.UIThread.RunJobs();
        // The options are only in the tree while their menu is open.
        var options = Find<Button>(window, b => b.Name == "OptionsButton");
        var seed = (NumericUpDown)Option("Seed");
        var floor = (CheckBox)Option("Floor");
        var repeat = (CheckBox)Option("Repeat");
        Control Option(string name) => ((StackPanel)((Flyout)options.Flyout!).Content!).GetLogicalDescendants()
            .OfType<Control>().Single(c => c.Name == name);
        await player.SetEffectAsync(vm.OpenPreview()!.Effect!);
        Dispatcher.UIThread.RunJobs();
        Assert.True(CheckNames(window, "3D preview") >= 14);
        var info = Find<TextBlock>(window, t => t.Name == "Info");
        Assert.Contains("2 of 3 primitives shown", info.Text);
        Assert.Contains("1 cannot be shown", info.Text);
        Assert.True(floor.IsChecked);

        var sound = Find<CheckBox>(window, c => AccessibleName(c) == "Sound 3");
        Assert.False(sound.IsEnabled);
        Assert.Equal("Play effect sounds to hear it.", AccessibleHelp(sound));
        Find<CheckBox>(window, c => AccessibleName(c) == "Particle 1").Focus();
        Press(window, PhysicalKey.Space);
        Assert.Contains("1 of 3 primitives shown", info.Text);
        var solo = Find<ToggleButton>(window, b => AccessibleName(b) == "Solo Particle 1");
        solo.Focus();
        Press(window, PhysicalKey.Space);
        Assert.Contains("Only Particle 1", info.Text);
        var other = Find<ToggleButton>(window, b => AccessibleName(b) == "Solo Light 2");
        other.Focus();
        Press(window, PhysicalKey.Space);
        Assert.Contains("Only Light 2", info.Text);
        Assert.False(solo.IsChecked);

        // Refreshing keeps what the user chose.
        await player.SetEffectAsync(vm.OpenPreview()!.Effect!);
        Assert.Contains("Only Light 2", info.Text);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<CheckBox>(window, c => AccessibleName(c) == "Particle 1").IsChecked);
        var timeline = Find<Slider>(window, s => s.Name == "Timeline");
        double previousDuration = timeline.Maximum;
        seed.Value = 7;
        repeat.IsChecked = true;
        Assert.False(player.Indexing.IsCompleted);
        Assert.Equal(previousDuration, timeline.Maximum);
        await player.Indexing;
        Assert.Equal(30, timeline.Maximum);

        // Another effect starts afresh. Its materials are not ready yet, so the controls must wait for them.
        var preview = vm.OpenPreview()!.Effect!;
        var primitives = preview.Effect.Primitives;
        var loading = player.SetEffectAsync(preview with
        {
            Name = "other.efx",
            Effect = preview.Effect with { Primitives = [primitives[0] with { Life = new(5000) }, .. primitives.Skip(1)] }
        });
        Assert.False(loading.IsCompleted);
        Assert.Equal(0, seed.Value);
        Assert.False(repeat.IsChecked);
        Assert.Equal(30, timeline.Maximum);
        seed.Value = 3;
        Assert.Equal(30, timeline.Maximum);
        await loading;
        Assert.InRange(timeline.Maximum, 5, 6);
        Assert.Equal(3, seed.Value);

        // Impacts need the floor, and the other two options need impacts.
        var impacts = (CheckBox)Option("Impacts");
        var height = (NumericUpDown)Option("GroundDistance");
        var row = (StackPanel)height.Parent!;
        var down = (CheckBox)Option("PointDown");
        Assert.Equal("Height above the floor", AutomationProperties.GetName(height));
        Assert.Equal((false, false, false), (impacts.IsChecked, row.IsEnabled, down.IsEnabled));
        floor.IsChecked = false;
        impacts.IsChecked = true;
        height.Value = 50;
        down.IsChecked = true;
        Assert.Equal((true, true, true), (floor.IsChecked, row.IsEnabled, down.IsEnabled));
        await player.SetEffectAsync(preview);
        Assert.Equal((false, 1m, false), (impacts.IsChecked, height.Value, down.IsChecked));
        Assert.Contains("2 of 3 primitives shown", info.Text);
        Assert.False(vm.HasUnsavedChanges);
        Assert.Equal(text, vm.SelectedRow.Entry.File.CurrentText);
        window.Close();
        main.Close();
    });

    [Fact]
    public Task PreviewTab_FollowsTheSelectionAndEdits() => Run(async () =>
    {
        var (vm, main) = Open(Write("a.efx", "Particle\n{\n\tlife 500\n}\n\nLight\n{\n\tlife 500\n}\n"),
            Write("b.efx", "Light\n{\n\tlife 500\n}\n"), Write("empty.efx", "repeatDelay 300\n"),
            Write("m.shader", "gfx/a { { map $whiteimage } }\n"), Write("c.mbtc", "name \"x\"\n"));
        await Select("a.efx");
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        Assert.True(vm.SelectionPreview.TabActive);
        Assert.False(vm.ModelPreview.Active);
        var pane = Find<PreviewPane>(main);
        var effects = Find<EffectPlayer>(pane);
        var info = Find<TextBlock>(effects, t => t.Name == "Info");
        await Settle(pane);
        Assert.True(effects.IsEffectivelyVisible);
        Assert.Contains("2 of 2 primitives", info.Text);
        // The hidden scroll viewer creates the skin picker's visual tree only when first shown.
        Assert.False(Find<ScrollViewer>(main, c => c.Name == "ModelControls").IsEffectivelyVisible);
        Assert.False(Find<Grid>(main, c => c.Name == "ModelArea").IsEffectivelyVisible);
        Assert.True(CheckNames(main, "Preview tab") > 20);

        // Hidden primitives survive an edit of the same effect.
        Find<ToggleButton>(effects, b => b.Name == "ListToggle").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Find<CheckBox>(effects, c => AccessibleName(c) == "Particle 1").IsChecked = false;
        vm.ApplyEditorText(vm.Editor.Text + "\nLight\n{\n\tlife 500\n}\n");
        await Settle(pane);
        Assert.Contains("2 of 3 primitives", info.Text);

        await Select("b.efx");
        await Settle(pane);
        Assert.Contains("1 of 1 primitives", info.Text);

        await Select("empty.efx");
        Assert.False(effects.IsVisible);
        Assert.True(Find<TextBlock>(pane, t => t.Text == "This effect has no primitives to preview.").IsEffectivelyVisible);

        await Select("gfx/a");
        await Settle(pane);
        Assert.True(Find<MaterialPlayer>(pane).IsEffectivelyVisible);

        await Select("c.mbtc");
        Assert.False(pane.IsVisible);
        Assert.True(vm.ModelPreview.Active);
        Assert.True(Find<ComboBox>(main, c => c.Name == "ModelSkin").IsEffectivelyVisible);
        Assert.True(Find<Button>(main, b => b.Name == "OpenPreviewWindow").IsEffectivelyVisible);

        // The model viewer stays reachable from an effect, until another row is selected.
        await Select("b.efx");
        Assert.False(vm.ModelPreview.Active);
        Find<ToggleButton>(main, b => b.Name == "BrowseModels").Focus();
        Press(main, PhysicalKey.Space);
        Assert.True(vm.ModelPreview.Active);
        Assert.False(pane.IsVisible);
        await Select("a.efx");
        Assert.True(pane.IsVisible);
        main.Close();

        async Task Select(string name)
        {
            await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.DisplayName == name));
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public Task EffectPlayer_AcceptsChangesWhileANewVersionReplacesTheOldOne() => Run(async () =>
    {
        const string light = "Light\n{\n\tlife 500\n}\n";
        var (vm, main) = Open(Write("a.efx", light));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.SelectionPreview.TabActive = true;
        var pane = Find<PreviewPane>(main);
        await Settle(pane);
        var player = Find<EffectPlayer>(pane);
        var list = player.GetLogicalDescendants().OfType<ItemsControl>().Single(c => c.Name == "Components");
        int swaps = 0;
        list.PropertyChanged += (_, e) =>
        {
            if (e.Property != ItemsControl.ItemsSourceProperty) return;
            swaps++;
            // The previous scene has no third primitive.
            ((EffectComponent[])list.ItemsSource!)[2].IsShown = false;
        };
        vm.ApplyEditorText(light + light + light);
        await Settle(pane);
        Assert.Equal(1, swaps);
        Assert.Contains("2 of 3 primitives", Find<TextBlock>(player, t => t.Name == "Info").Text);
        Assert.DoesNotContain("Unable", Find<TextBlock>(player, t => t.Name == "Warnings").Text ?? "");
        main.Close();
    });

    [Fact]
    public Task PreviewTab_ReplayClashUsesPreviewControlsOnly() => Run(async () =>
    {
        string path = Path.Combine(_dir, "sample.md3");
        File.WriteAllBytes(path, Md3ReaderTests.Fixture());
        var (vm, main) = Open(path, Write("spark.efx", "Particle\n{\n life 500\n}\n"),
            Write("s.sab", "hilt\n{\n saberModel sample.md3\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".sab"));
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(main);
        var enable = Find<CheckBox>(main, c => c.Content as string == "Test effects");
        enable.Focus();
        Press(main, PhysicalKey.Space);
        Assert.True(vm.ModelPreview.TestEffects);
        Find<ComboBox>(main, c => AccessibleName(c) == "Effect test").SelectedIndex = 1;
        Find<FilterableDropdown>(main, c => AccessibleName(c) == "Clash effect").Text = "spark.efx";
        Dispatcher.UIThread.RunJobs();
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        main.UpdateLayout();
        var replay = Find<Button>(main, c => c.Name == "ReplayEffects");
        Assert.True(replay.IsEffectivelyVisible, vm.ModelPreview.Preview?.Warnings ?? vm.ModelPreview.Status);
        replay.Focus();
        Press(main, PhysicalKey.Enter);
        Assert.False(vm.HasUnsavedChanges);
        var viewport = Find<PreviewViewport>(main, c => c.Name == "ModelViewport");
        Assert.True(viewport.Bounds.Height >= 100, viewport.Bounds.ToString());
        main.Close();
    });

    [Fact]
    public Task PreviewTab_ShaderModelKeepsGeometryAcrossEditsAndDropsItOnProfileChange() => Run(async () =>
    {
        string path = Path.Combine(_dir, "sample.md3");
        File.WriteAllBytes(path, Md3ReaderTests.Fixture());
        var (vm, main) = Open(path, Write("model.shader", "gfx/a { { map $whiteimage } }\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".shader"));
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var pane = Find<PreviewPane>(main);
        await Settle(pane);
        var player = Find<MaterialPlayer>(pane);
        Find<ComboBox>(player, c => c.Name == "ShapeSelector").SelectedItem = "Model";
        var picker = Find<FilterableDropdown>(player, c => c.Name == "GeometryPath");
        picker.Text = Assert.Single(picker.ItemsSource!.Cast<string>());
        await player.GeometryLoading;
        var status = Find<TextBlock>(player, t => t.Name == "GeometryStatus");
        Assert.Contains("First pose", status.Text);
        Assert.False(vm.HasUnsavedChanges);
        vm.ApplyEditorText("gfx/a { { map $whiteimage } { map $whiteimage } }\n");
        await Settle(pane);
        Assert.Contains("First pose", status.Text);
        Assert.Equal(2, Find<ComboBox>(player, c => c.Name == "PassSelector").ItemCount);
        var profile = TestApp.LoadLoose(Write("other.shader", "gfx/b { { map $whiteimage } }\n"));
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await Settle(pane);
        Assert.True(string.IsNullOrEmpty(picker.Text));
        Assert.DoesNotContain("First pose", status.Text ?? "");
        main.Close();
    });

    [Fact]
    public Task PreviewWindow_PinnedEffectRefreshesSharedShaderAndClearsOnProfileSwitch() => Run(async () =>
    {
        var (vm, main) = Open(Write("spark.efx", "Particle\n{\n life 500\n shaders\n [\n gfx/a\n ]\n}\n"),
            Write("test.shader", "gfx/a { { map $whiteimage } }\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".efx"));
        var window = new PreviewWindow(vm.SelectionPreview);
        window.Show();
        await window.Loading;
        Find<CheckBox>(window, c => c.Name == "Pin").IsChecked = true;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".shader"));
        var warnings = Find<TextBlock>(Find<EffectPlayer>(window), t => t.Name == "Warnings");
        Assert.DoesNotContain("missing_image", warnings.Text ?? "");
        vm.ApplyEditorText("gfx/a { { map gfx/missing_image } }\n");
        await window.Loading;
        Assert.Contains("missing_image", warnings.Text);
        vm.RevertAllUnsavedChanges();
        await window.Loading;
        Assert.DoesNotContain("missing_image", warnings.Text ?? "");
        vm.SetActiveProfile(new(new ProfileSettings()));
        Assert.False(Find<EffectPlayer>(window).IsVisible);
        window.Close();
        main.Close();
    });

    [Fact]
    public Task PreviewWindow_FollowsTheSelectionUntilPinned() => Run(async () =>
    {
        var (vm, main) = Open(Write("a.efx", "Light\n{\n\tlife 500\n}\n"),
            Write("b.efx", "Light\n{\n\tlife 500\n}\n"), Write("c.mbtc", "name \"x\"\n"));
        await Select("a.efx");
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        Find<Button>(main, b => b.Name == "OpenPreviewWindow").Focus();
        Press(main, PhysicalKey.Enter);
        var window = Assert.IsType<PreviewWindow>(Assert.Single(main.OwnedWindows));
        Assert.Contains("a.efx", window.Title);
        main.Activate();
        Find<DataGrid>(main, g => g.Name == "EntriesGrid").Focus();
        Press(main, PhysicalKey.Digit1, RawInputModifiers.Control);
        Assert.False(vm.SelectionPreview.TabActive);

        await Select("b.efx");
        Assert.Contains("b.efx", window.Title);
        await Select("c.mbtc");
        Assert.Contains("b.efx", window.Title);
        await window.Loading;
        Assert.True(CheckNames(window, "Preview window") >= 10);

        var pin = Find<CheckBox>(window, c => c.Name == "Pin");
        pin.Focus();
        Press(window, PhysicalKey.Space);
        await Select("a.efx");
        Assert.Contains("b.efx", window.Title);
        Press(window, PhysicalKey.Space);
        Assert.Contains("a.efx", window.Title);
        window.Close();
        Assert.False(vm.SelectionPreview.WindowOpen);
        Assert.Null(vm.SelectionPreview.Content);
        main.Close();

        async Task Select(string name)
        {
            await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.DisplayName == name));
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public Task MaterialPlayer_KeepsTheChosenRendererAcrossRows() => Run(async () =>
    {
        var (vm, main) = Open(Write("t.shader", "gfx/a { { map $whiteimage } }\n"), Write("u.shader", "gfx/b { { map $whiteimage } }\n"),
            Write("t.mtr", "gfx/a { { map $whiteimage } { map $whiteimage } }\n"));
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var pane = Find<PreviewPane>(main);
        await Select(r => r.Extension == ".mtr");
        var renderer = Find<ComboBox>(Find<MaterialPlayer>(pane), c => c.Name == "RendererSelector");
        Assert.Equal(GameRenderer.Rend2, renderer.SelectedItem);
        // An edit must not take the user back from the definition they compare with.
        renderer.SelectedItem = GameRenderer.Vulkan;
        vm.ApplyEditorText(vm.Editor.Text + "\n");
        await Settle(pane);
        Assert.Equal(GameRenderer.Vulkan, renderer.SelectedItem);
        renderer.SelectedItem = GameRenderer.Classic;
        await Select(r => r.DisplayName == "gfx/b");
        await Select(r => r.Extension == ".mtr");
        Assert.Equal(GameRenderer.Rend2, renderer.SelectedItem);
        await Select(r => r.DisplayName == "gfx/b");
        Assert.Equal(GameRenderer.Classic, renderer.SelectedItem);
        main.Close();

        async Task Select(Func<EntryRowViewModel, bool> match)
        {
            await vm.TrySelectRowAsync(vm.Rows.Single(match));
            await Settle(pane);
        }
    });

    private static async Task Settle(PreviewPane pane)
    {
        Dispatcher.UIThread.RunJobs();
        await pane.Loading;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ComparisonWindow_NamesLinesAndFields() => Run(async () =>
    {
        var (vm, main) = Open(Write("t.mbtc",
            "name   \"team\"\r\n\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n\tclass2 \"b\"\r\n}\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);
        vm.ApplyEditorText("name   \"other\"\r\n\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n}\r\n// note\r\n");
        var window = new ComparisonDialog(vm, vm.SelectedRow!.Entry.File);
        window.Show();
        for (int i = 0; i < 200 && window.DataContext is not FileComparison; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.IsType<FileComparison>(window.DataContext);
        Assert.True(CheckTabs(window) > 20);

        IEnumerable<string?> Lines(string list) => Find<ListBox>(window, l => l.Name == list)
            .GetVisualDescendants().OfType<ListBoxItem>().Select(AccessibleName);
        Assert.Equal(["1, modified, name   \"team\"", "2, blank", "3, classes", "4, {", "5, class1 \"a\"",
            "6, only in this file, class2 \"b\"", "7, }", "Not in this file"], Lines("LeftLines"));
        Assert.Equal(["1, modified, name   \"other\"", "2, blank", "3, classes", "4, {", "5, class1 \"a\"",
            "Not in this file", "6, }", "7, only in this file, // note"], Lines("RightLines"));

        var announcer = Find<TextBlock>(window, t => t.Name == "ChangeAnnouncer");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(announcer));
        Find<ListBox>(window, l => l.Name == "LeftLines").SelectedIndex = 1;
        Assert.True(string.IsNullOrEmpty(announcer.Text));
        var next = Find<Button>(window, b => b.Name == "Next");
        next.Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Change 2 of 3. Original as loaded: 6, only in this file, class2 \"b\". Current edits: Not in this file",
            AccessibleName(announcer));
        Assert.True(next.IsFocused);
        Find<Button>(window, b => b.Name == "Previous").Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Change 1 of 3. Original as loaded: 1, modified, name   \"team\". Current edits: 1, modified, name   \"other\"",
            AccessibleName(announcer));

        Find<TabControl>(window).SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        var revert = window.GetVisualDescendants().OfType<Button>().Where(b => b.Content as string == "Revert").ToList();
        var fields = ((FileComparison)window.DataContext!).Fields!;
        Assert.Equal(fields.Select(f => $"Revert {f.Name}"), revert.Select(AccessibleName));
        Assert.Equal(2, fields.Count);
        window.Close();
        vm.ApplyEditorText("name   \"team\"\r\n\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n\tclass2 \"b\"\r\n}\r\n");
        main.Hide();
    });

    [Fact]
    public Task ComparisonWindow_AnnouncesASingleChangeEveryTime() => Run(async () =>
    {
        var (vm, main) = Open(Write("t.mbtc", "name   \"team\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);
        vm.ApplyEditorText("name   \"other\"\r\n");
        var window = new ComparisonDialog(vm, vm.SelectedRow!.Entry.File);
        window.Show();
        for (int i = 0; i < 200 && window.DataContext is not FileComparison; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Find<TabControl>(window).SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var announcer = Find<TextBlock>(window, t => t.Name == "ChangeAnnouncer");
        int announced = 0;
        announcer.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) announced++; };
        Find<Button>(window, b => b.Name == "Next").Focus();
        for (int i = 0; i < 3; i++) Press(window, PhysicalKey.Enter);
        Assert.Equal(3, announced);
        Assert.StartsWith("Change 1 of 1. ", announcer.Text);
        window.Close();
        vm.ApplyEditorText("name   \"team\"\r\n");
        main.Hide();
    });

    [Fact]
    public Task Notice_FocusesItsButtonWithTheMessage() => Run(() =>
    {
        var notice = new ConfirmDialog { Title = "Save failed", Message = "The file exists.", IsNotice = true };
        notice.Show();
        var ok = Assert.IsType<Button>(Focused(notice));
        Assert.Equal("OK", AccessibleName(ok));
        Assert.Equal("The file exists.", AccessibleHelp(ok));
        notice.Close();

        var question = new ConfirmDialog { Title = "Overwrite", Message = "Overwrite?" };
        question.Show();
        Assert.IsNotType<Button>(Focused(question));
        question.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task UnsavedChangesDialog_OffersSaveDiscardAndCancel() => Run(async () =>
    {
        foreach (var (key, name, expected) in new[]
                 {
                     (PhysicalKey.Enter, "SaveButton", CloseChoice.Save),
                     (PhysicalKey.Enter, "DiscardButton", CloseChoice.Discard),
                     (PhysicalKey.Escape, "SaveButton", CloseChoice.Cancel)
                 })
        {
            var owner = new Window();
            owner.Show();
            var dialog = new UnsavedChangesDialog { Message = "You have 1 unsaved file." };
            var result = dialog.ShowDialog<CloseChoice>(owner);
            var save = Assert.IsType<Button>(Focused(dialog));
            Assert.Equal("SaveButton", save.Name);
            Assert.Equal("You have 1 unsaved file.", AccessibleHelp(save));
            Find<Button>(dialog, b => b.Name == name).Focus();
            // The key press closes the dialog, so there is no release to send.
            dialog.KeyPressQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(expected, await result);
            owner.Close();
        }
    });
}
