using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task WeightLegendAndAnimationEffectsCanBeToggledFromTheKeyboard() => Run(async () =>
    {
        string folder = Directory.CreateDirectory(Path.Combine(_dir, "models", "test")).FullName;
        string path = Path.Combine(folder, "model.glm");
        File.WriteAllBytes(path, ModelFixtures.TwoLevels());
        File.WriteAllBytes(Path.Combine(folder, "rig.gla"), ModelFixtures.Gla(
            (ModelFixtures.Turn(0), default), (ModelFixtures.Turn(90), default)));
        var (vm, main) = Open(Write("spark.efx", "Light\n{\n life 500\n}\n"));
        await vm.OpenPathsAsync([], [path]);
        vm.SelectionPreview.OpenModel("models/test/model.glm");
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(main);
        var viewport = Find<PreviewViewport>(main, c => c.Name == "ModelViewport");
        var normal = viewport.Posed.ToArray();
        vm.ModelPreview.SelectedNode = viewport.Model!.Inspect().Single(n => n.Kind == ModelPart.Bone);
        void Toggle(string label)
        {
            main.UpdateLayout();
            var check = Find<CheckBox>(main, c => c.Content as string == label);
            Assert.True(check.Focus());
            Press(main, PhysicalKey.Space);
        }
        Find<Expander>(main, e => e.Header as string == "Mesh checks and UV atlas").IsExpanded = true;
        Toggle("Bone weights");
        Toggle("Heat map");
        Assert.True(vm.ModelPreview.HeatMap);
        Assert.Equal(ModelPreviewScene.WeightColour(1), viewport.Posed.Span[0].Color);
        Toggle("Heat map");
        Assert.Equal(normal, viewport.Posed.ToArray());
        Find<Expander>(main, e => e.Header as string == "Appearance and animation").IsExpanded = true;
        main.UpdateLayout();
        foreach (string sequence in new[] { "Primary sequence", "Secondary sequence" })
        {
            var expander = Find<Expander>(main, e => e.Header as string == sequence);
            expander.IsExpanded = true;
            main.UpdateLayout();
            foreach (string label in new[] { "Add", "Remove", "Clear", "By name", "By frame", "Lock to queue", "Repeat" })
            {
                var control = Find<Button>(expander, b => b.Content as string == label);
                Assert.Equal($"{sequence} {label.ToLowerInvariant()}", AccessibleName(control));
            }
        }
        Toggle("Play animation effects");
        await vm.ModelPreview.Loading;
        Assert.False(vm.ModelPreview.AnimationEffects);
        main.Close();
    });

    [Fact]
    public Task ModelTreeLevelAndDetachedWindowShareTheSamePausedPose() => Run(async () =>
    {
        string folder = Directory.CreateDirectory(Path.Combine(_dir, "models", "test")).FullName;
        string path = Path.Combine(folder, "model.glm");
        File.WriteAllBytes(path, ModelFixtures.TwoLevels());
        File.WriteAllBytes(Path.Combine(folder, "rig.gla"), ModelFixtures.Gla(
            (ModelFixtures.Turn(0), default), (ModelFixtures.Turn(90), default)));
        File.WriteAllBytes(Path.Combine(folder, "hilt.glm"), ModelFixtures.Glm("static", ModelFixtures.Mesh("grip", default)));
        var (vm, main) = Open(Write("spark.efx", "Light\n{\n life 500\n}\n"), Write("b.mbtc", "name x\n"));
        await vm.OpenPathsAsync([], [path]);
        vm.SelectionPreview.OpenModel("models/test/model.glm");
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(main);
        var viewport = Find<PreviewViewport>(main, c => c.Name == "ModelViewport");
        Find<Expander>(main, e => e.Header as string == "Inspect model").IsExpanded = true;
        main.UpdateLayout();
        var picker = Find<ComboBox>(main, c => c.Name == "LodPicker");
        Assert.Equal("LOD 0", picker.SelectedItem);
        var tree = Find<TreeView>(main, c => c.Name == "ModelTree");
        var search = Find<TextBox>(main, c => c.Name == "NodeSearch");
        Assert.True(viewport.Focus());
        Press(main, PhysicalKey.W);
        Assert.True(vm.ModelPreview.Wireframe);
        Press(main, PhysicalKey.S);
        Assert.True(vm.ModelPreview.Bypass);
        Assert.True(search.Focus());
        Press(main, PhysicalKey.W);
        Press(main, PhysicalKey.S);
        Assert.True(vm.ModelPreview.Wireframe);
        Assert.True(vm.ModelPreview.Bypass);
        search.Text = "r_hand";
        main.UpdateLayout();
        var item = Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>());
        Assert.True(item.Focus());
        Press(main, PhysicalKey.Space);
        Assert.Equal(ModelPart.Bolt, vm.ModelPreview.SelectedNode!.Kind);
        var before = viewport.Highlight;
        Assert.NotNull(before);
        viewport.Timeline.Seek(.5);
        viewport.RefreshTimeline();
        Assert.NotEqual(before, viewport.Highlight);
        vm.ModelPreview.Skin = SkinResolver.Embedded;
        await vm.ModelPreview.Loading;
        vm.ModelPreview.EquipmentPath = "models/test/hilt.glm";
        await vm.ModelPreview.Loading;
        Assert.True(picker.IsEnabled);
        Assert.Equal("LOD 0", picker.SelectedItem);
        picker.SelectedIndex = 1;
        await vm.ModelPreview.Loading;
        Assert.Equal(1, viewport.Model!.GlmMesh!.Level);
        Assert.Equal("LOD 1", picker.SelectedItem);
        Assert.Equal(.5, viewport.Timeline.Frame);
        Assert.Contains("*r_hand", viewport.Model.Summary);
        var scene = viewport.Model;

        Find<Button>(main, b => b.Name == "OpenPreviewWindow").Focus();
        Press(main, PhysicalKey.Enter);
        var window = Assert.IsType<PreviewWindow>(Assert.Single(main.OwnedWindows));
        Assert.Same(viewport, Find<PreviewViewport>(window, c => c.Name == "ModelViewport"));
        Assert.Same(scene, viewport.Model);
        Assert.Equal(.5, viewport.Timeline.Frame);
        Assert.Equal(SkinResolver.Embedded, vm.ModelPreview.Skin);
        var top = Find<CheckBox>(window, c => c.Name == "OnTop");
        top.IsChecked = true;
        Assert.True(top.IsEnabled);
        Assert.True(window.Topmost);
        top.IsChecked = false;
        Assert.False(window.Topmost);
        var pin = Find<CheckBox>(window, c => c.Name == "Pin");
        pin.IsChecked = true;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".efx"));
        Assert.Same(scene, viewport.Model);
        Assert.Equal(.5, viewport.Timeline.Frame);
        vm.SetActiveProfile(new(new ProfileSettings()));
        Assert.False(pin.IsChecked);
        Assert.Null(vm.ModelPreview.SelectedNode);
        window.Close();
        Assert.Same(viewport, Find<PreviewViewport>(main, c => c.Name == "ModelViewport"));
        main.Close();
    });

    [Fact]
    public Task EmptyRendererClearsThePictureAndAllowsRecovery() => Run(async () =>
    {
        var (vm, main) = Open(Write("test.shader", "gfx/test\n{\n { map $whiteimage }\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var pane = Find<PreviewPane>(main);
        await Settle(pane);
        var player = Find<MaterialPlayer>(pane);
        var renderer = Find<ComboBox>(player, c => c.Name == "RendererSelector");
        var preview = vm.OpenPreview()!.Material!.Value;
        var empty = preview with { Rend2 = preview.Rend2 with { Material = preview.Material with { Passes = [] } } };
        renderer.SelectedItem = GameRenderer.Classic;
        await player.SetPreviewAsync(empty);
        renderer.SelectedItem = GameRenderer.Rend2;
        Assert.False(Find<PreviewViewport>(player).IsVisible);
        Assert.Contains("No supported", Find<TextBlock>(player, t => t.Name == "TargetInfo").Text);
        await player.SetPreviewAsync(empty);
        renderer.SelectedItem = GameRenderer.Classic;
        await player.SetPreviewAsync(preview);
        Assert.True(Find<PreviewViewport>(player).IsVisible);
        main.Close();
    });

    [Fact]
    public Task ShaderMuteRestoreAndWarningNavigationLeaveEditorBytesAlone() => Run(async () =>
    {
        const string source = "gfx/a\n{\n { map $whiteimage }\n { videoMap test.roq }\n { map $whiteimage }\n}\n";
        var (vm, main) = Open(Write("test.shader", source));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var pane = Find<PreviewPane>(main);
        await Settle(pane);
        var player = Find<MaterialPlayer>(pane);
        Find<Expander>(player, e => e.Header as string == "Stage inputs and coordinates").IsExpanded = true;
        main.UpdateLayout();
        var input = Find<ComboBox>(player, c => c.Name == "InputChannel");
        input.SelectedItem = StageInput.Alpha;
        Find<CheckBox>(player, b => b.Name == "GridOverlay").IsChecked = true;
        var viewport = Find<PreviewViewport>(player);
        Assert.True(viewport.Bounds.Height > 0, $"Viewport bounds {viewport.Bounds} in {player.Bounds}");
        viewport.Pick(new Avalonia.Rect(viewport.Bounds.Size).Center);
        Assert.Contains("Base", Find<TextBlock>(player, t => t.Name == "Coordinates").Text);
        input.SelectedItem = StageInput.Composite;
        var through = Find<CheckBox>(player, b => b.Name == "Through");
        through.Focus();
        Press(main, PhysicalKey.Space);
        Assert.True(through.IsChecked);
        Find<Expander>(player, e => e.Header as string == "Pass order and depth").IsExpanded = true;
        main.UpdateLayout();
        var mute = Find<CheckBox>(player, c => AccessibleName(c) == "Mute stage 1");
        mute.Focus();
        Press(main, PhysicalKey.Space);
        Assert.True(mute.IsChecked);
        Assert.Contains("1 muted", Find<TextBlock>(player, c => c.Name == "TargetInfo").Text);
        Find<Button>(player, b => b.Content as string == "Restore composite").Focus();
        Press(main, PhysicalKey.Enter);
        Assert.False(through.IsChecked);
        Assert.False(mute.IsChecked);
        Assert.StartsWith("Stage 2: skipped", Find<ComboBox>(pane, c => c.Name == "WarningSource").SelectedItem!.ToString());
        var raw = Find<Button>(pane, b => b.Name == "ShowRaw");
        Assert.True(raw.Focus());
        Press(main, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(" { videoMap test.roq }\n", source.Substring(vm.SelectedRawOffset, vm.SelectedRawLength));
        Assert.False(vm.HasUnsavedChanges);
        main.Close();
    });

    [Fact]
    public Task SpawnStepsSelectRepeatedPrimitivesAndWarningOpensTheForm() => Run(async () =>
    {
        const string source = "Particle\n{\n delay 35\n life 100\n}\nParticle\n{\n delay 40\n life 50\n}\n";
        var (vm, main) = Open(Write("test.efx", source));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Press(main, PhysicalKey.Digit3, RawInputModifiers.Control);
        var pane = Find<PreviewPane>(main);
        await Settle(pane);
        var player = Find<EffectPlayer>(pane);
        Find<ToggleButton>(player, b => b.Name == "ListToggle").IsChecked = true;
        main.UpdateLayout();
        var viewport = Find<PreviewViewport>(player);
        viewport.Playback.Seek(TimeSpan.Zero);
        var next = Find<Button>(player, b => b.Name == "NextEvent");
        Assert.True(next.Focus());
        Press(main, PhysicalKey.Enter);
        Assert.Equal(TimeSpan.FromMilliseconds(40), viewport.Playback.Position);
        Press(main, PhysicalKey.Enter);
        Assert.Contains("Particle 2", Find<TextBlock>(player, t => t.Name == "EventDetails").Text);
        Find<Expander>(player, e => e.Name == "SpawnInspector").IsExpanded = true;
        main.UpdateLayout();
        Assert.Contains("Particle 2", Find<SelectableTextBlock>(player, t => t.Name == "SampleValues").Text);
        Assert.False(viewport.Playback.IsPlaying);
        Find<CheckBox>(player, b => b.Name == "Guides").IsChecked = true;
        Assert.True(viewport.ShowGuides);
        Find<ComboBox>(pane, c => c.Name == "WarningSource").SelectedIndex = 1;
        Find<Button>(pane, b => b.Name == "ShowForm").Focus();
        Press(main, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, vm.Form!.SelectedStageNumber);
        Assert.False(vm.HasUnsavedChanges);
        main.Close();
    });

    [Fact]
    public Task PreviewClosesDuringModelLoadWithoutPublishingLateResults() => Run(async () =>
    {
        var load = new TaskCompletionSource<ModelPreviewScene>();
        CancellationToken loading = default;
        var model = new ViewModels.ModelPreviewViewModel((_, _, token) => { loading = token; return load.Task; });
        var selection = new ViewModels.SelectionPreviewViewModel(model);
        selection.SetContext(new(new ProfileSettings()), null);
        model.Path = "a.glm";
        var window = new PreviewWindow(selection);
        window.Show();
        var pending = model.Loading;
        Assert.True(loading.CanBeCanceled);
        window.Close();
        Assert.True(loading.IsCancellationRequested);
        load.SetResult(new(ReadOnlyMemory<PreviewVertex>.Empty, "late", ""));
        await pending;
        Assert.Null(model.Preview);
    });
}
