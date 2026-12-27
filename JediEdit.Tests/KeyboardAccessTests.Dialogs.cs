using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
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
        var window = new ViewportWindow();
        window.Show();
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
        var window = new ViewportWindow();
        window.Show();
        var renderer = Find<ComboBox>(window, c => c.Name == "RendererSelector");
        var passes = Find<ComboBox>(window, c => c.Name == "PassSelector");
        var info = Find<TextBlock>(window, t => t.Name == "TargetInfo");
        Assert.Equal(GameRenderer.Classic, renderer.SelectedItem);

        await window.SetPreviewAsync(vm.Form!.CreateMaterialPreview()!.Value);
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
        var window = new ViewportWindow();
        window.Show();
        await window.SetPreviewAsync(vm.Form!.CreateMaterialPreview()!.Value);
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
        var window = new EffectPreviewWindow();
        window.Show();
        await window.SetEffectAsync(vm.Form!.CreateEffectPreview()!);
        Dispatcher.UIThread.RunJobs();
        Assert.True(CheckNames(window, "3D preview") >= 14);
        var info = Find<TextBlock>(window, t => t.Name == "Info");
        Assert.Contains("2 of 3 primitives shown", info.Text);
        Assert.Contains("1 cannot be shown", info.Text);
        Assert.True(Find<CheckBox>(window, c => c.Name == "Floor").IsChecked);

        var sound = Find<CheckBox>(window, c => AccessibleName(c) == "Sound 3");
        Assert.False(sound.IsEnabled);
        Assert.Equal("Not played in the preview.", AccessibleHelp(sound));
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
        await window.SetEffectAsync(vm.Form!.CreateEffectPreview()!);
        Assert.Contains("Only Light 2", info.Text);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<CheckBox>(window, c => AccessibleName(c) == "Particle 1").IsChecked);
        Find<NumericUpDown>(window, n => n.Name == "Seed").Value = 7;
        Find<CheckBox>(window, c => c.Name == "Repeat").IsChecked = true;
        var timeline = Find<Slider>(window, s => s.Name == "Timeline");
        Assert.Equal(30, timeline.Maximum);

        // Another effect starts afresh. Its materials are not ready yet, so the controls must wait for them.
        var preview = vm.Form!.CreateEffectPreview()!;
        var primitives = preview.Effect.Primitives;
        var loading = window.SetEffectAsync(preview with
        {
            Name = "other.efx",
            Effect = preview.Effect with { Primitives = [primitives[0] with { Life = new(5000) }, .. primitives.Skip(1)] }
        });
        Assert.False(loading.IsCompleted);
        Assert.Equal(0, Find<NumericUpDown>(window, n => n.Name == "Seed").Value);
        Assert.False(Find<CheckBox>(window, c => c.Name == "Repeat").IsChecked);
        Assert.Equal(30, timeline.Maximum);
        Find<NumericUpDown>(window, n => n.Name == "Seed").Value = 3;
        Assert.Equal(30, timeline.Maximum);
        await loading;
        Assert.InRange(timeline.Maximum, 5, 6);
        Assert.Equal(3, Find<NumericUpDown>(window, n => n.Name == "Seed").Value);
        Assert.Contains("2 of 3 primitives shown", info.Text);
        Assert.False(vm.HasUnsavedChanges);
        Assert.Equal(text, vm.SelectedRow.Entry.File.CurrentText);
        window.Close();
        main.Close();
    });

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
