using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using JediEdit.Models.Fa;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task Assets_StatisticsScanSelectionAndFilterThenNavigateToSourceByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("stats.pk3", ("models/a.glm", ModelFixtures.TwoLevels()),
            ("models/b.glm", ModelFixtures.TwoLevels()), ("other.txt", []))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Filter = "models/";
        browser.ApplyFilter();
        Dispatcher.UIThread.RunJobs();
        PressButton(dialog, "Asset statistics…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var stats = Assert.IsType<AssetStatisticsDialog>(dialog.OwnedWindows[0]);
        var model = Assert.IsType<AssetStatisticsViewModel>(stats.DataContext);
        Assert.Equal("1 selected · 2 filter matches", model.Scope);
        PressButton(stats, "Scan selected");
        await Until(() => model.CanExport);
        Assert.Single(model.Report!.Rows, row => row.Kind == "selection");
        PressButton(stats, "Scan filter matches");
        await Until(() => model.CanExport);
        Assert.Equal(2, model.Report!.Rows.Count(row => row.Kind == "selection"));
        Assert.DoesNotContain(model.Report.Rows, row => row.Path == "other.txt");
        Assert.DoesNotContain(model.Report.Rows, row => row.Level > 0);
        var list = Find<ListBox>(stats);
        await Until(() => list.ContainerFromIndex(0) != null);
        Assert.True(list.ContainerFromIndex(0)!.Focus());
        Press(stats, PhysicalKey.End);
        Assert.Equal("models/b.glm", model.Selected!.Path);
        PressButton(stats, "Go to source");
        await Until(() => dialog.OwnedWindows.Count == 0);
        Assert.Equal("models/b.glm", browser.Selected!.GamePath);
        var assets = Find<ListBox>(dialog, c => c.Name == "AssetList");
        assets.SelectAll();
        Assert.Equal(2, browser.SelectedRows.Count);
        Assert.Equal("2 selected · 2 filter matches", browser.Statistics().Scope);
        PressButton(dialog, "Asset statistics…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        stats = Assert.IsType<AssetStatisticsDialog>(dialog.OwnedWindows[0]);
        model = Assert.IsType<AssetStatisticsViewModel>(stats.DataContext);
        Assert.Equal("2 selected · 2 filter matches", model.Scope);
        model.Candidate = WriteText("broken.glm", "broken");
        await model.ScanAsync(false, TestContext.Current.CancellationToken);
        Assert.Contains(model.Rows, r => r.Row.Kind == "comparison");
        await model.ScanAsync(false, new CancellationToken(true));
        Assert.Empty(model.Rows);
        Assert.False(model.CanExport);
        stats.Close();
        browser.Filter = "no matches";
        browser.ApplyFilter();
        var empty = browser.Statistics([]);
        await empty.ScanAsync(true, TestContext.Current.CancellationToken);
        Assert.Empty(empty.Rows);
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task Assets_CompleteMiddleTargetAndKeepOtherValues() => Run(() =>
    {
        var dropdown = new FilterableDropdown
        {
            Targets = new MapTargets("test.ent", new Dictionary<string, string> { ["Door"] = "Door · 2 · gate" }),
            OpenedNames = new[] { "Door" }, Text = "first | Do | last"
        };
        var window = new Window { Content = dropdown };
        window.Show();
        dropdown.Focus();
        Find<TextBox>(dropdown).CaretIndex = 10;
        Press(window, PhysicalKey.F4);
        Assert.Equal("first | Do | last", dropdown.Text);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("first | Door | last", dropdown.Text);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Assets_StagePositionByIndexAndUndoByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("models/head.glm", ModelFixtures.TwoLevels()),
            ("models/test/rig.gla", ModelFixtures.Gla((System.Numerics.Quaternion.Identity, default),
                (System.Numerics.Quaternion.Identity, System.Numerics.Vector3.UnitX))))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        PressButton(dialog, "Move vertices…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var editor = Assert.IsType<VertexEditorWindow>(dialog.OwnedWindows[0]);
        var level = Find<ComboBox>(editor, c => AccessibleName(c) == "Detail level");
        Assert.Equal(0, level.SelectedIndex);
        var model = Assert.IsType<VertexEditorViewModel>(editor.DataContext);
        var indices = Find<TextBox>(editor, c => AccessibleName(c) == "Vertex indices");
        indices.Text = "999";
        PressButton(editor, "Show");
        Assert.Contains("indices", model.Message);
        Assert.False(model.HasChanges);
        indices.Text = "1";
        PressButton(editor, "Show");
        var frame = Find<NumericUpDown>(editor, n => AccessibleName(n) == "Preview frame");
        Assert.True(Find<TextBox>(frame).Focus());
        Press(editor, PhysicalKey.ArrowUp);
        Press(editor, PhysicalKey.ArrowUp);
        Assert.Equal(1, model.Frame);
        Assert.NotNull(model.Preview!.InitialBones);
        var x = Find<NumericUpDown>(editor, n => n.Name == "X");
        x.Value = 1;
        PressButton(editor, "Move selected");
        Assert.False(level.IsEnabled);
        Assert.Equal(0, x.Value);
        Press(editor, PhysicalKey.Escape);
        await Until(() => editor.OwnedWindows.Count == 1);
        PressButton(Assert.Single(editor.OwnedWindows), "Cancel");
        await Until(() => editor.OwnedWindows.Count == 0);
        Assert.True(model.HasChanges);
        PressButton(editor, "Stage changes");
        await Until(() => dialog.OwnedWindows.Count == 0);
        Assert.True(browser.HasChanges);
        PressButton(dialog, "Undo asset");
        Assert.False(browser.HasChanges);
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task Assets_VertexAttributesAndBoneInfluenceRefreshThePreview() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("head.pk3", ("models/head.glm", GlmReaderTests.Fixture()))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        PressButton(dialog, "Move vertices…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var editor = Assert.IsType<VertexEditorWindow>(dialog.OwnedWindows[0]);
        var model = Assert.IsType<VertexEditorViewModel>(editor.DataContext);
        var attributes = Find<Expander>(editor, c => Equals(c.Header, "Normals and UVs"));
        attributes.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Find<TextBox>(editor, c => AccessibleName(c) == "Texture coordinates U V").Text = "0.25 0.75";
        PressButton(editor, "Set UV");
        Assert.Equal(.25f, model.Preview!.GlmMesh!.Surfaces[0].TextureCoordinates[0].X);
        Find<TextBox>(editor, c => AccessibleName(c) == "Normal X Y Z").Text = "0 1 0";
        PressButton(editor, "Set normal");
        Assert.Equal(1f, model.Preview.GlmMesh!.Surfaces[0].Vertices[0].Normal.Y);
        Find<Expander>(editor, c => Equals(c.Header, "Bone weights")).IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Find<ComboBox>(editor, c => AccessibleName(c) == "Bone influence").SelectedIndex = 1;
        Find<TextBox>(editor, c => AccessibleName(c) == "Bone weights").Text = "6=1";
        PressButton(editor, "Set weights");
        Assert.Equal(6, Find<PreviewViewport>(editor).HeatBone);
        Assert.Equal(1f, Assert.Single(model.Preview.GlmMesh!.Surfaces[0].Weights[0]).Weight);
        PressButton(editor, "Stage changes");
        await Until(() => dialog.OwnedWindows.Count == 0);
        PressButton(dialog, "Undo asset");
        Assert.False(browser.HasChanges);
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task Assets_GoToSoundUseByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("sound/on.wav", []),
            ("a.sab", "one\n{\n}\ntwo\n{\n soundOn sound/on.wav\n}\n"u8.ToArray()))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "sound/on.wav");
        PressButton(dialog, "Sound references…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var sounds = Assert.IsType<SoundReferencesDialog>(dialog.OwnedWindows[0]);
        var list = Find<ListBox>(sounds, l => l.Name == "Uses");
        Assert.Single(list.Items);
        Assert.False(Find<Button>(sounds, b => Equals(b.Content, "Go to use")).IsEnabled);
        list.SelectedIndex = 0;
        PressButton(sounds, "Go to use");
        await closed;
        await Until(() => vm.SelectedRow?.Entry.BlockIndex == 1);
        await Until(() => vm.SelectedRawLength == "sound/on.wav".Length);
        Assert.False(vm.SelectedRow!.Entry.File.HasPendingEdits);
        window.Close();
    });

    [Fact]
    public Task Assets_ReviewReferencesAndUndoByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("sound/on.wav", []),
            ("a.sab", "blade\n{\n soundOn sound/on.wav\n}\n"u8.ToArray()))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "sound/on.wav");
        browser.RenameOrMove("sound/new.wav");
        PressButton(dialog, "Review references…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var review = Assert.IsType<RenameReviewDialog>(dialog.OwnedWindows[0]);
        var apply = Find<Button>(review, b => Equals(b.Content, "Apply selected"));
        Assert.False(apply.IsEnabled);
        var check = Find<CheckBox>(review);
        Assert.True(check.Focus());
        Press(review, PhysicalKey.Space);
        Assert.True(apply.IsEnabled);
        PressButton(review, "Apply selected");
        await Until(() => browser.CanUndoReferences);
        var file = vm.Rows.Single(r => r.Extension == ".sab").Entry.File;
        Assert.Contains("sound/new.wav", file.CurrentText);
        PressButton(dialog, "Undo reference edits");
        Assert.False(file.HasPendingEdits);
        browser.Revert();
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task AssetInspector_SwitchesViewsAndZoomByKeyboardAndClosesDuringRead() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("image.png", GameImageDecoder.EncodePng(2, 1, new byte[8])))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single();
        PressButton(dialog, "Inspect…");
        var inspector = Assert.IsType<AssetInspectorDialog>(Assert.Single(dialog.OwnedWindows));
        await Until(() => inspector.FindControl<Image>("Preview")!.Source != null);
        PressButton(inspector, "100%");
        Assert.Equal(Avalonia.Media.Stretch.None, Find<Image>(inspector, i => i.Name == "Preview").Stretch);
        PressButton(inspector, "Fit");
        PressButton(inspector, "Hex");
        Assert.True(Find<TextBox>(inspector, t => t.Name == "Hex").IsVisible);
        PressButton(inspector, "Image");
        Assert.Contains("Transparency", Find<TextBlock>(inspector, t => t.Name == "Status").Text);
        inspector.Close();
        await Until(() => dialog.OwnedWindows.Count == 0);
        using var asset = browser.Inspect();
        var pending = new AssetInspectorDialog { DataContext = asset };
        pending.Opened += (_, _) => pending.Close();
        await pending.ShowDialog(dialog);
        Assert.False(pending.IsVisible);
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task AssetInspector_PlaysSoundByKeyboardAndStopsWhenHiddenOrClosed() => Run(async () =>
    {
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        var browser = new AssetBrowserViewModel(null)
        {
            Sounds = new()
            {
                Output = () =>
                {
                    var output = new SoundPlayerTests.FakeOutput();
                    lock (outputs) outputs.Add(output);
                    return output;
                }
            }
        };
        string path = Path.Combine(_dir, "a.wav");
        File.WriteAllBytes(path, SoundPlayerTests.Wav(2));
        await browser.BrowseAsync(path, false, default);
        using var asset = browser.Inspect();
        var dialog = new AssetInspectorDialog { DataContext = asset };
        dialog.Show();
        var play = dialog.FindControl<Button>("PlaySound")!;
        await Until(() => dialog.FindControl<Slider>("SoundPosition")!.Maximum == 2 && play.IsEffectivelyEnabled);
        Assert.Empty(outputs);
        Assert.Contains("RIFF", Find<TextBox>(dialog, t => t.Name == "Hex").Text!.Replace(" ", ""));
        var position = dialog.FindControl<Slider>("SoundPosition")!;
        Assert.True(position.Focus());
        Press(dialog, PhysicalKey.ArrowRight);
        Assert.Equal(0.1, position.Value, 3);
        Assert.True(play.Focus());
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.Count == 1 && Equals(play.Content, "Stop"));
        Assert.True(play.IsFocused);
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.All(o => o.Disposed) && Equals(play.Content, "Play"));
        Assert.Equal(0, position.Value);
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.Count == 2);
        dialog.WindowState = WindowState.Minimized;
        await Until(() => outputs.All(o => o.Disposed) && Equals(play.Content, "Play"));
        dialog.WindowState = WindowState.Normal;
        play.Focus();
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.Count == 3);
        dialog.Close();
        await Until(() => outputs.All(o => o.Disposed));
        Assert.Equal(0.5, browser.Sounds.Volume);
    });

    [Fact]
    public Task AssetInspector_ComparesStagedSoundByKeyboardAndDiscardsItWhilePlaying() => Run(async () =>
    {
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        var browser = new AssetBrowserViewModel(null)
        {
            Sounds = new()
            {
                Volume = 1,
                Output = () =>
                {
                    var output = new SoundPlayerTests.FakeOutput();
                    lock (outputs) outputs.Add(output);
                    return output;
                }
            }
        };
        await browser.BrowseAsync(PackAssets("a.pk3", ("sound/a.wav", SoundPlayerTests.Wav(2, 8192))), true, default);
        browser.Selected = browser.Rows.Single();
        string replacement = Path.Combine(_dir, "new.wav");
        File.WriteAllBytes(replacement, SoundPlayerTests.Wav(1));
        await browser.ReplaceAsync(replacement, default);
        using var asset = browser.Inspect();
        var dialog = new AssetInspectorDialog { DataContext = asset };
        dialog.Show();
        var play = dialog.FindControl<Button>("PlaySound")!;
        var copies = dialog.FindControl<ListBox>("SoundCopies")!;
        await Until(() => play.IsEffectivelyEnabled && copies.ItemCount == 2);
        Assert.Equal(0, copies.SelectedIndex);
        play.Focus();
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.Count == 1 && ((SoundComparisonViewModel)play.DataContext!).Player.Opening.IsCompleted);
        Assert.Equal(0.5f, outputs[0].Pump(0.1)[0], 0.001f);

        copies.ContainerFromIndex(0)!.Focus();
        Press(dialog, PhysicalKey.ArrowDown);
        Assert.Equal(1, copies.SelectedIndex);
        await Until(() => dialog.FindControl<Slider>("SoundPosition")!.Maximum == 2);
        Assert.Equal(0.25f, outputs[0].Pump(0.1)[0], 0.001f);
        Press(dialog, PhysicalKey.ArrowUp);
        await Until(() => dialog.FindControl<Slider>("SoundPosition")!.Maximum == 1);

        PressButton(dialog, "Discard staged");
        await Until(() => dialog.FindControl<Slider>("SoundPosition")!.Maximum == 2 && !copies.IsEffectivelyVisible);
        Assert.Equal(0.25f, outputs[0].Pump(0.1)[0], 0.001f);
        Assert.Equal("Stop", play.Content);
        Assert.True(play.IsFocused);
        Assert.Null(browser.Selected!.Change);
        Assert.True(browser.CanUndoAsset);
        Assert.Contains(asset.Length.ToString("N0"), dialog.FindControl<TextBlock>("Heading")!.Text);
        Assert.Single(outputs);
        dialog.Close();
        await Until(() => outputs[0].Disposed);
    });

    [Fact]
    public Task AssetInspector_SelectsAndZoomsWaveformByKeyboardAndPointer() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null)
        {
            Sounds = new() { Output = () => throw new InvalidOperationException("No device is needed.") }
        };
        string path = Path.Combine(_dir, "a.wav");
        File.WriteAllBytes(path, SoundPlayerTests.Wav(2));
        await browser.BrowseAsync(path, false, default);
        using var asset = browser.Inspect();
        var dialog = new AssetInspectorDialog { DataContext = asset };
        dialog.Show();
        var view = dialog.FindControl<WaveformView>("Waveform")!;
        await Until(() => view.DataContext is SoundWaveformViewModel { HasWaveform: true } && view.IsEffectivelyVisible);
        var model = (SoundWaveformViewModel)view.DataContext!;
        Assert.Contains("48,000 Hz", dialog.FindControl<TextBlock>("SoundSummary")!.Text);
        Assert.True(view.Focus());
        Press(dialog, PhysicalKey.ArrowRight);
        Press(dialog, PhysicalKey.End, RawInputModifiers.Shift);
        Assert.Equal((960, 96_000), (model.SelectionStart, model.SelectionEnd));
        PressButton(dialog, "Zoom to selection");
        Assert.Equal(95_040, model.ViewFrames);
        PressButton(dialog, "Show all");
        view.Focus();
        Press(dialog, PhysicalKey.Escape);
        Assert.False(model.HasSelection);
        Assert.True(dialog.IsVisible);

        var left = view.TranslatePoint(new(view.Bounds.Width / 4, 20), dialog)!.Value;
        var right = view.TranslatePoint(new(view.Bounds.Width / 2, 20), dialog)!.Value;
        dialog.MouseDown(left, MouseButton.Left);
        dialog.MouseMove(right);
        dialog.MouseUp(right, MouseButton.Left);
        Assert.InRange(model.SelectionStart, 23_900, 24_100);
        Assert.InRange(model.SelectionEnd, 47_900, 48_100);
        await model.Measuring;
        Assert.Contains("Peak -6.0 dBFS", dialog.FindControl<TextBlock>("SoundSelection")!.Text);
        dialog.MouseWheel(right, new(0, 1));
        Assert.Equal(76_800, model.ViewFrames);
        dialog.Close();
    });

    [Fact]
    public Task SoundExport_ReviewsFilesAndReturnsTheChoice() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(PackAssets("a.pk3", ("s/a1.wav", SoundPlayerTests.Wav(1))), true, default);
        browser.SelectedRows.Clear();
        browser.SelectedRows.Add(browser.Rows[0]);
        var bundle = await browser.BundleSoundsAsync(default);
        var owner = new Window();
        owner.Show();
        foreach (var (key, expected) in new[] { (PhysicalKey.Enter, true), (PhysicalKey.Escape, false) })
        {
            var dialog = new SoundBundleDialog(bundle);
            var result = dialog.ShowDialog<bool>(owner);
            await Until(() => dialog.FindControl<Button>("Export")!.IsFocused);
            Assert.Equal(1, dialog.FindControl<ListBox>("Members")!.ItemCount);
            Assert.Contains("No profile", dialog.FindControl<TextBox>("Notes")!.Text);
            dialog.KeyPressQwerty(key, RawInputModifiers.None);
            Assert.Equal(expected, await result);
        }
        owner.Close();
    });

    [Fact]
    public Task SoundConversion_ReviewsAndReturnsTheChoice() => Run(async () =>
    {
        var owner = new Window();
        owner.Show();
        foreach (var (key, expected) in new[] { (PhysicalKey.Enter, true), (PhysicalKey.Escape, false) })
        {
            using var review = new SoundConversionViewModel("s/a.mp3", true, _ => SoundSamplesTests.VariableMp3, path => path);
            var dialog = new SoundConversionDialog { DataContext = review };
            var result = dialog.ShowDialog<bool>(owner);
            await Until(() => dialog.FindControl<ComboBox>("Format")!.IsFocused);
            await Until(() => review.CanStage);
            Assert.Contains("checked", dialog.FindControl<TextBlock>("StatusText")!.Text);
            dialog.FindControl<Button>("Stage")!.Focus();
            dialog.KeyPressQwerty(key, RawInputModifiers.None);
            Assert.Equal(expected, await result);
        }
        owner.Close();
    });

    [Fact]
    public Task SoundVariants_PlayAndRenumberByKeyboard() => Run(async () =>
    {
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        var browser = new AssetBrowserViewModel(null)
        {
            Sounds = new()
            {
                Output = () =>
                {
                    var output = new SoundPlayerTests.FakeOutput();
                    lock (outputs) outputs.Add(output);
                    return output;
                }
            }
        };
        await browser.BrowseAsync(PackAssets("a.pk3", ("s/a1.wav", SoundPlayerTests.Wav(1)), ("s/a3.wav", SoundPlayerTests.Wav(1))), true, default);
        browser.Selected = browser.Rows[0];
        Assert.True(browser.CanFindVariants);
        var dialog = new SoundVariantsDialog { DataContext = browser.FindVariants() };
        dialog.Show();
        var play = dialog.FindControl<Button>("PlaySet")!;
        await Until(() => play.IsFocused);
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.Count == 1 && Equals(play.Content, "Stop"));
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs[0].Disposed && Equals(play.Content, "Play set"));
        var list = dialog.FindControl<ListBox>("Variants")!;
        list.ContainerFromIndex(1)!.Focus();
        Press(dialog, PhysicalKey.Enter);
        await Until(() => outputs.Count == 2 && Equals(play.Content, "Stop"));
        var start = dialog.FindControl<TextBox>("StartNumber")!;
        start.Focus();
        start.SelectAll();
        dialog.KeyTextInput("2");
        Assert.Equal("a1.wav → a2.wav", dialog.FindControl<SelectableTextBlock>("Renames")!.Text);
        PressButton(dialog, "Stage new names");
        await Until(() => !dialog.IsVisible && outputs.All(o => o.Disposed));
        Assert.Equal(["s/a2.wav", "s/a3.wav"], browser.Rows.Select(r => r.GamePath));
    });

    [Fact]
    public Task AssetInspector_BrokenSoundKeepsHexAvailable() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        string path = Path.Combine(_dir, "bad.mp3");
        File.WriteAllBytes(path, new byte[5000]);
        await browser.BrowseAsync(path, false, default);
        using var asset = browser.Inspect();
        var dialog = new AssetInspectorDialog { DataContext = asset };
        dialog.Show();
        await Until(() => dialog.FindControl<StackPanel>("Sound")!.DataContext is SoundComparisonViewModel sounds &&
            sounds.Player.Message.Contains("Cannot play Only copy"));
        Assert.False(dialog.FindControl<ListBox>("SoundCopies")!.IsEffectivelyVisible);
        Assert.False(dialog.FindControl<Button>("PlaySound")!.IsEnabled);
        PressButton(dialog, "Next");
        await Until(() => dialog.FindControl<TextBox>("PageNumber")!.Text == "2");
        Assert.True(browser.CanExport);
        Assert.True(browser.CanReplace);
        dialog.Close();
    });

    private string PackAssets(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var output = zip.CreateEntry(entry.Path).Open();
            output.Write(entry.Data);
        }
        return path;
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done());
    }

    private static async Task<(AssetBrowserDialog Dialog, AssetBrowserViewModel Browser, Task Closed)> OpenAssets(
        MainViewModel vm, Window window)
    {
        var closed = AssetBrowserDialog.OpenAsync(vm, window);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.IsType<AssetBrowserDialog>(Assert.Single(window.OwnedWindows));
        await Until(() => Find<Button>(dialog, b => Equals(b.Content, "Close")).IsEffectivelyEnabled);
        return (dialog, (AssetBrowserViewModel)dialog.DataContext!, closed);
    }

    private static void PressButton(Window window, string content)
    {
        Assert.True(Find<Button>(window, b => Equals(b.Content, content)).Focus());
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData("notes.txt", "RawTab")]
    [InlineData("class.mbch", "FormTab")]
    [InlineData("models/a.glm", "PreviewTab")]
    public Task Assets_OpenInEditorShowsTheTabAndMovesFocusThere(string asset, string tab) => Run(async () =>
    {
        string source = PackAssets("a.pk3", ("notes.txt", "text"u8.ToArray()), ("models/a.glm", GlmReaderTests.Fixture()),
            ("class.mbch", "ClassInfo\n{\n\tname One\n}\n"u8.ToArray()));
        byte[] original = File.ReadAllBytes(source);
        var (vm, window) = Open();
        await vm.OpenPathsAsync([source], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single(r => r.GamePath == asset);
        PressButton(dialog, "Open in editor");
        await Until(() => closed.IsCompleted);
        await closed;
        Assert.Empty(window.OwnedWindows);
        var editor = Find<TabControl>(window, t => t.Name == "EditorTabs");
        await Until(() => editor.IsKeyboardFocusWithin);
        Assert.Equal(tab, (editor.SelectedItem as TabItem)?.Name);
        if (tab == "PreviewTab") Assert.Equal(asset, vm.ModelPreview.Path);
        else Assert.Equal(asset, vm.SelectedRow?.Entry.File.EntryPath);
        Assert.DoesNotContain(vm.Rows, r => r.Entry.File.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        window.Close();
    });

    [Fact]
    public Task Assets_OpenInEditorInspectsOtherFilesAndStaysOpenWithStagedChanges() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("notes.txt", "text"u8.ToArray()), ("other", [1]))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other");
        PressButton(dialog, "Open in editor");
        await Until(() => dialog.OwnedWindows.Count == 1);
        Assert.IsType<AssetInspectorDialog>(dialog.OwnedWindows[0]);
        await Until(() => Find<TextBox>(dialog.OwnedWindows[0], b => b.Name == "Hex").Text?.Length > 0);
        dialog.OwnedWindows[0].Close();

        browser.RenameOrMove("moved");
        browser.Selected = browser.Rows.Single(r => r.GamePath == "notes.txt");
        PressButton(dialog, "Open in editor");
        await Until(() => browser.Status.Contains("Save or revert staged changes first."));
        Assert.True(dialog.IsVisible);
        Assert.True(browser.HasChanges);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "moved");
        browser.Revert();
        dialog.Close();
        await closed;
        window.Close();
    });

    [Fact]
    public Task AssetReview_ReadsFullPathsComparesTextAndKeepsChangesOnCancel() => Run(async () =>
    {
        string folder = string.Join("/", Enumerable.Repeat("a_rather_long_folder_name", 6));
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", [("notes.txt", "old"u8.ToArray()),
            .. Enumerable.Range(0, 60).Select(i => ($"{folder}/{i:00}/stone", new byte[] { 1 }))])], []);
        var notes = vm.Rows.Single().Entry.File;
        notes.ReplaceDocument(FaParser.Parse("new"));
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        foreach (var row in browser.Rows.Where(r => r.GamePath != "notes.txt").ToArray())
        {
            browser.Selected = row;
            browser.Delete();
        }

        string target = Path.Combine(_dir, "a_edited.pk3");
        var saving = dialog.ReviewAndSaveAsync(target);
        Dispatcher.UIThread.RunJobs();
        var review = Assert.IsType<AssetReviewDialog>(Assert.Single(dialog.OwnedWindows));
        var list = Find<ListBox>(review);
        Assert.True(list.IsKeyboardFocusWithin);
        Assert.True(list.GetRealizedContainers().Count() < 61);
        Press(review, PhysicalKey.ArrowDown);
        var item = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(1));
        Assert.True(item.IsFocused);
        Assert.Contains($"{folder}/00/stone", AccessibleName(item));
        var compare = Find<Button>(review, b => b.Name == "CompareText");
        Assert.False(compare.IsEnabled);
        Press(review, PhysicalKey.End);
        Assert.Same(notes, Assert.IsType<AssetReviewRow>(list.SelectedItem).Text);
        PressButton(review, "Compare text…");
        var comparison = Assert.IsType<ComparisonDialog>(Assert.Single(review.OwnedWindows));
        await Until(() => comparison.DataContext is FileComparison);
        Assert.False(Find<Button>(comparison, b => b.Name == "RevertAll").IsVisible);
        comparison.Close();

        // Escape closes on the key press, so there is no window left for a release.
        review.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await saving;
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);

        saving = dialog.ReviewAndSaveAsync(target);
        Dispatcher.UIThread.RunJobs();
        PressButton(Assert.Single(dialog.OwnedWindows), "Save");
        await Until(() => saving.IsCompleted);
        await saving;
        Assert.True(File.Exists(target));
        Assert.False(browser.HasChanges);
        Assert.True(notes.HasPendingEdits);
        dialog.Close();
        await closed;
    });

    [Fact]
    public Task Assets_EditModelStagesOnTheSelectedRow() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.OpenPathsAsync([PackAssets("a.pk3", ("models/ship.glm", GlmReaderTests.Fixture(third: "*exhaust1")))], []);
        var (dialog, browser, closed) = await OpenAssets(vm, window);
        PressButton(dialog, "Edit model…");
        await Until(() => dialog.OwnedWindows.Count == 1);
        var editor = Assert.IsType<VehicleEditorWindow>(dialog.OwnedWindows[0]);
        var stage = Find<Button>(editor, b => b.Name == "SaveModel");
        Assert.Equal("Stage model", stage.Content);
        Assert.False(stage.IsEnabled);
        ((VehicleEditorViewModel)editor.DataContext!).Adjust(System.Numerics.Vector3.UnitX, default);
        Dispatcher.UIThread.RunJobs();
        PressButton(editor, "Stage model");
        await Until(() => dialog.OwnedWindows.Count == 0);
        Assert.Equal("Edit model", browser.Selected?.State);
        PressButton(dialog, "Undo asset");
        Assert.False(browser.HasChanges);
        PressButton(dialog, "Redo asset");
        Assert.Equal("Edit model", browser.Selected?.State);
        browser.Revert();
        dialog.Close();
        await closed;
        window.Close();
    });
}
