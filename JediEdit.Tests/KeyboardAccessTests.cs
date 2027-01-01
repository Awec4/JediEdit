using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

/// <summary>The headless app owns the process-wide UI dispatcher, which other view-model
/// tests also touch. xUnit runs non-parallel collections after all parallel ones.</summary>
[CollectionDefinition("Headless UI", DisableParallelization = true)]
public sealed class HeadlessUiCollection;

/// <summary>Drives the real views with key presses only.</summary>
[Collection("Headless UI")]
public sealed partial class KeyboardAccessTests : TempFolderTests
{
    private static readonly Lazy<HeadlessUnitTestSession> Session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

    private static Task Run(Func<Task> test) => Session.Value.Dispatch(async () =>
    {
        await test();
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task AssetCategoryPreservesTypedTextAndFiltersTheOpenList() => Run(() =>
    {
        var picker = new FilterableDropdown
        {
            CategorySource = AssetCategorySource.For(new AssetIndex(), "effect"),
            ItemsSource = new[] { "bolt/shot", "bolt/wall_impact" },
            Text = "custom/path"
        };
        var window = new Window { Content = picker, Width = 450, Height = 100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(picker, b => b.Content as string == "Category");
        picker.Focus();
        Press(window, PhysicalKey.C, RawInputModifiers.Alt);
        Assert.IsType<MenuItem>(window.FocusManager!.GetFocusedElement());
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Weapon shot", button.Content);
        picker.CategorySource = null;
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(new GameFile("gun\n{\n shotFX custom/a\n}\n"u8.ToArray(), "gun.vwp", null, null, 0));
        picker.CategorySource = AssetCategorySource.For(profile.Assets, "effect");
        Assert.Equal("Weapon shot", button.Content);
        Assert.Equal("custom/path", picker.Text);
        picker.Focus();
        Press(window, PhysicalKey.F4);
        Assert.True(picker.IsDropDownOpen);
        Assert.True(picker.ItemFilter!("custom/path", "custom/a"));
        Assert.True(picker.ItemFilter!("custom/path", "bolt/shot"));
        Assert.False(picker.ItemFilter!("custom/path", "bolt/wall_impact"));
        Press(window, PhysicalKey.Escape);
        picker.CategorySource = AssetCategorySource.For(profile.Assets, "modelPath");
        Assert.Equal("Category", button.Content);
        Assert.Equal("custom/path", picker.Text);
        window.Close();
        return Task.CompletedTask;
    });

    private string Write(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static (MainViewModel Vm, Window Window) Open(params string[] paths)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, paths);
        var vm = TestApp.CreateViewModel(new AppSettings(), [], _ => true, settingsSaver: _ => true);
        vm.SetActiveProfile(profile);
        var window = new MainWindow { Width = 1000, Height = 640, DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (vm, window);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Visual root, Func<T, bool>? match = null) where T : Visual =>
        root.GetVisualDescendants().OfType<T>().First(c => match?.Invoke(c) != false);

    [Fact]
    public Task Randomizer_EscapeDiscardsPreviewWithoutEditingTheClass() => Run(async () =>
    {
        var (vm, window) = Open(Write("source.mbch", "ClassInfo\n{\n name Old\n maxhealth 100\n}\n"));
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        Dispatcher.UIThread.RunJobs();
        var file = row.Entry.File;
        int revision = file.Revision;
        string original = vm.Editor.Text;
        Find<Button>(window, b => b.Name == "Randomize").Focus();
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<RandomizerDialog>(Assert.Single(window.OwnedWindows));
        var draft = Assert.IsType<ClassRandomizer>(dialog.DataContext);
        Assert.True(Find<TextBox>(dialog, t => t.Name == "CapInput").IsFocused);
        Find<CheckBox>(dialog, b => b.Content as string == "Maximum Health").Focus();
        Press(dialog, PhysicalKey.Space);
        Find<TextBox>(dialog, t => AutomationProperties.GetName(t) == "Maximum Health maximum").Text = "75";
        Find<Button>(dialog, b => b.Name == "Generate").Focus();
        Press(dialog, PhysicalKey.Enter);
        Assert.True(Find<Button>(dialog, b => b.Name == "Apply").IsEnabled, draft.Result);
        Find<TextBox>(dialog, t => t.Name == "CapInput").Text = "0";
        Assert.False(draft.CanApply);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(revision, file.Revision);
        Assert.Equal(original, file.Document.Serialize());
        Assert.Equal(original, vm.Editor.Text);
        window.Close();
    });

    [Fact]
    public Task NewClass_FocusesNameAndEscapeKeepsSourceSelected() => Run(async () =>
    {
        var (vm, window) = Open(Write("source.mbch", "ClassInfo\n{\n name Old\n}\n"));
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, b => b.Content as string == "New class from selection…");
        button.Focus();
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<NewClassDialog>(Assert.Single(window.OwnedWindows));
        Assert.True(Find<TextBox>(dialog).IsFocused);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Empty(window.OwnedWindows);
        Assert.Same(row, vm.SelectedRow);
        window.Close();
    });

    [Fact]
    public Task PackagePreview_TogglingDependenciesByKeyboardRefreshesManifest() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("base/effects/light.efx", "Particle\n{\n shader gfx/glow\n}\n"),
            WriteText("base/gfx/glow.tga", "pixels"));
        var dialog = new PackageDialog(vm, [profile.Files.Single()]);
        dialog.Show();
        dialog.FindControl<ComboBox>("Mode")!.SelectedIndex = (int)SaveMode.Package;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var include = Find<CheckBox>(dialog, b => b.Name == "Include");
            var export = Find<Button>(dialog, b => b.Name == "Export");
            var members = Find<ListBox>(dialog, b => b.Name == "Members");
            async Task WaitForPreview()
            {
                for (int i = 0; i < 200 && !export.IsEnabled; i++) await Task.Delay(10);
                Assert.True(export.IsEnabled);
            }
            await WaitForPreview();
            Assert.False(include.IsChecked);
            Assert.Single(members.Items);
            include.Focus();
            Press(dialog, PhysicalKey.Space);
            Assert.True(include.IsFocused);
            await WaitForPreview();
            Assert.Equal(2, members.Items.Count);
            Assert.True(include.IsFocused);
            // The second request replaces the first one.
            Press(dialog, PhysicalKey.Space);
            Press(dialog, PhysicalKey.Space);
            await WaitForPreview();
            Assert.Equal(2, members.Items.Count);
            Find<TextBox>(dialog, b => b.Name == "GamePath").Text = "../light.efx";
            Assert.False(export.IsEnabled);
        }
        finally { dialog.Close(); }
    });

    [Fact]
    public Task ExportDialogsFindTheProfileThroughTheirOwner() => Run(() =>
    {
        var vm = TestApp.CreateViewModel();
        var owner = new Window { DataContext = vm };
        owner.Show();
        try
        {
            var child = new Window { DataContext = new object() };
            child.Show(owner);
            Assert.Same(vm, InteractionHelper.FindEditor(child));
        }
        finally { owner.Close(); }
        return Task.CompletedTask;
    });

    [Fact]
    public Task DestinationFollowsSourceUntilFolderIsEdited() => Run(() =>
    {
        var editor = new DestinationEditor();
        string other = Directory.CreateDirectory(Path.Combine(_dir, "other")).FullName;
        editor.Configure(_dir, "a.efx", false);
        editor.Configure(other, "b.efx", false);
        Assert.Equal(Path.Combine(other, "b.efx"), editor.Target);
        editor.FindControl<TextBox>("Folder")!.Text = _dir;
        editor.Configure(other, "c.efx", false);
        Assert.Equal(Path.Combine(_dir, "c.efx"), editor.Target);
        editor.FindControl<TextBox>("FileNameBox")!.Text = "c.txt";
        Assert.Null(editor.Target);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SaveDialog_SuggestsAvailableNamesAndPreservesManualChoices() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("light.efx", "Particle\n{\n shader gfx/glow\n}\n"));
        WriteText("light_edited.efx", "keep");
        WriteText("LIGHT_edited_2.EFX", "keep too");
        var dialog = new PackageDialog(vm, [profile.Files.Single()]);
        dialog.Show();
        try
        {
            var name = Find<TextBox>(dialog, t => t.Name == "FileNameBox");
            var folder = Find<TextBox>(dialog, t => t.Name == "Folder");
            var action = Find<Button>(dialog, b => b.Name == "Export");
            Assert.Equal("light_edited_3.efx", name.Text);
            name.Text = "LIGHT_edited.efx";
            Assert.False(action.IsEnabled);
            name.Text = "light_edited.efx";
            Assert.False(action.IsEnabled);
            var alternative = Find<Button>(dialog, b => b.Name == "Alternative");
            alternative.Focus();
            Press(dialog, PhysicalKey.Space);
            Assert.Equal("light_edited_3.efx", name.Text);
            name.Text = "../bad.efx";
            Assert.False(action.IsEnabled);
            name.Text = "mine.efx";
            folder.Text = Directory.CreateDirectory(Path.Combine(_dir, "out")).FullName;
            Assert.Equal("mine.efx", name.Text);
            Assert.True(action.IsEnabled);
            action.Focus();
            Press(dialog, PhysicalKey.Space);
            for (int i = 0; i < 200 && dialog.IsVisible; i++) await Task.Delay(10);
            Assert.False(dialog.IsVisible);
            Assert.Equal("keep", File.ReadAllText(Path.Combine(_dir, "light_edited.efx")));
            Assert.True(File.Exists(Path.Combine(_dir, "out", "mine.efx")));
        }
        finally { if (dialog.IsVisible) dialog.Close(); }
    });

    [Fact]
    public Task SaveDialog_MergeReviewsOverridesAndKeepsThePreviewAfterACollision() => Run(async () =>
    {
        var notices = new List<string>();
        var vm = TestApp.CreateViewModel(notify: (_, message) =>
        {
            notices.Add(message);
            return Task.CompletedTask;
        });
        var profile = vm.Open(WriteText("hero.mbch", "ClassInfo\n{\n name hero\n}\n"));
        string source = Path.Combine(_dir, "base.pk3");
        using (var archive = System.IO.Compression.ZipFile.Open(source, System.IO.Compression.ZipArchiveMode.Create))
            archive.CreateEntry("ext_data/mb2/character/hero.mbch");
        var dialog = new PackageDialog(vm, [profile.Files.Single()]);
        dialog.Show();
        try
        {
            Find<ComboBox>(dialog, c => c.Name == "Mode").SelectedIndex = (int)SaveMode.Merge;
            var action = Find<Button>(dialog, b => b.Name == "Export");
            Assert.False(action.IsEnabled);
            dialog.SetBaseArchive(source);
            for (int i = 0; i < 200 && !action.IsEnabled; i++) await Task.Delay(10);
            Assert.True(action.IsEnabled);
            var name = Find<TextBox>(dialog, t => t.Name == "FileNameBox");
            Assert.Equal("base_merged.pk3", name.Text);
            var summary = Find<TextBlock>(dialog, t => t.Name == "Summary");
            Assert.Contains("1 replaced", summary.Text);
            string taken = WriteText("base_merged.pk3", "keep");
            action.Focus();
            Press(dialog, PhysicalKey.Space);
            for (int i = 0; i < 200 && !action.IsEnabled; i++) await Task.Delay(10);
            Assert.Single(notices);
            Assert.True(dialog.IsVisible);
            Assert.Contains("1 replaced", summary.Text);
            Assert.Equal("base_merged_2.pk3", name.Text);
            Assert.Equal("keep", File.ReadAllText(taken));
            Assert.True(action.IsEnabled);
        }
        finally { dialog.Close(); }
    });

    [Fact]
    public Task SaveDialog_FolderExportChecksEveryOutputBeforeEnablingSave() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("effects/light.efx", "Particle\n{\n shader gfx/glow\n}\n"));
        var dialog = new PackageDialog(vm, [profile.Files.Single()]);
        dialog.Show();
        try
        {
            Find<ComboBox>(dialog, c => c.Name == "Mode").SelectedIndex = (int)SaveMode.Folder;
            var folder = Find<TextBox>(dialog, t => t.Name == "Folder");
            folder.Text = _dir;
            var action = Find<Button>(dialog, b => b.Name == "Export");
            var status = Find<TextBlock>(dialog, t => t.Name == "Status");
            for (int i = 0; i < 200 && status.Text?.Contains("blocked") != true; i++) await Task.Delay(10);
            Assert.Contains("1 of 1", status.Text);
            Assert.False(action.IsEnabled);
            folder.Text = Directory.CreateDirectory(Path.Combine(_dir, "out")).FullName;
            for (int i = 0; i < 200 && !action.IsEnabled; i++) await Task.Delay(10);
            Assert.True(action.IsEnabled);
        }
        finally { dialog.Close(); }
    });

    [Fact]
    public Task PackagePreview_FinishingAfterCloseLeavesTheDialogAlone() => Run(async () =>
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("base/effects/light.efx", "Particle\n{\n shader gfx/glow\n}\n"));
        var dialog = new PackageDialog(vm, [profile.Files.Single()]);
        dialog.Show();
        dialog.FindControl<ComboBox>("Mode")!.SelectedIndex = (int)SaveMode.Package;
        var summary = Find<TextBlock>(dialog, t => t.Name == "Summary");
        // Let the plan finish while its result still waits for the dispatcher.
        Thread.Sleep(300);
        dialog.Close();
        await Task.Delay(100);
        Assert.Equal("Checking files…", summary.Text);
        Assert.False(dialog.FindControl<Button>("Export")!.IsEnabled);
    });

    [Fact]
    public Task AssetBrowser_FailedInitialReadKeepsPageButtonsDisabled() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        string path = Write("stale", "one page");
        await browser.BrowseAsync(path, false, default);
        File.AppendAllText(path, "changed");
        using var asset = browser.Inspect();
        var dialog = new AssetInspectorDialog { DataContext = asset };
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var number = Find<TextBox>(dialog, b => b.Name == "PageNumber");
        for (int i = 0; i < 200 && number.Text != "1"; i++) await Task.Delay(10);
        Assert.Contains("File changed", Find<TextBlock>(dialog, b => b.Name == "Status").Text);
        Assert.False(Find<Button>(dialog, b => b.Name == "Previous").IsEnabled);
        Assert.False(Find<Button>(dialog, b => b.Name == "Next").IsEnabled);
        dialog.Close();
    });

    [Fact]
    public Task AssetBrowser_FindUnusedByKeyboard() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Write("unused.skin", "surface,gfx/body"), false, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, b => Equals(b.Content, "Find unused assets")).Focus());
        Press(window, PhysicalKey.Enter);
        for (int i = 0; i < 200 && !browser.HasUsage; i++) await Task.Delay(10);
        Assert.True(browser.UnusedOnly, browser.Status);
        Assert.Contains("zero references", Assert.Single(browser.Rows).AccessibleDescription);
        PressButton(window, "Scan coverage…");
        await Until(() => window.OwnedWindows.Count == 1);
        var report = Assert.IsType<AssetCoverageDialog>(Assert.Single(window.OwnedWindows));
        await Until(() => Find<ListBox>(report, l => l.Name == "Inputs").IsKeyboardFocusWithin);
        Assert.Contains("unused.skin", Assert.Single(browser.Coverage).Description);
        var status = Find<TextBlock>(report, t => t.Name == "ReportMessage");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(status));
        var changes = Find<ListBox>(report, l => l.Name == "Changes");
        string log = Write("session.log", "LOAD unused.skin");
        string baseline = Path.Combine(_dir, "report.json");
        report.PickFile = options => Task.FromResult<string?>(options.Title!.StartsWith("Import") ? log : baseline);
        report.SaveReport = (extension, text) =>
        {
            File.WriteAllText(Path.Combine(_dir, "report." + extension), text);
            return Task.FromResult(true);
        };
        foreach (string action in new[] { "Import access log…", "Observed loads", "Clear log", "Disconnected chains" })
        {
            PressButton(report, action);
            await Until(() => changes.IsVisible);
            if (action == "Disconnected chains") Assert.Contains("groups", status.Text);
            else Assert.Equal(action == "Clear log" ? 0 : 1, changes.ItemCount);
            PressButton(report, "Show coverage");
        }
        foreach (string action in new[] { "Export CSV…", "Save JSON baseline…" })
        {
            PressButton(report, action);
            await Until(() => status.Text == "Scan report saved.");
        }
        Assert.Contains("unused.skin", File.ReadAllText(Path.Combine(_dir, "report.csv")));
        PressButton(report, "Compare baseline…");
        await Until(() => changes.IsVisible);
        Assert.Equal(0, changes.ItemCount);
        PressButton(report, "Show coverage");
        Assert.True(Find<ListBox>(report, l => l.Name == "Inputs").IsVisible);
        PressButton(report, "Close");
        await Until(() => window.OwnedWindows.Count == 0);
        PressButton(window, "Explain usage…");
        await Until(() => window.OwnedWindows.Count == 1);
        var usage = Assert.IsType<UsageExplanationDialog>(Assert.Single(window.OwnedWindows));
        await Until(() => Find<Button>(usage).IsFocused);
        Press(usage, PhysicalKey.Tab);
        Assert.True(Find<TextBox>(usage).IsKeyboardFocusWithin);
        Assert.Contains("Incoming references and registrations (0)", Find<TextBox>(usage).Text);
        PressButton(usage, "Close");
        window.Close();
    });

    [Fact]
    public Task AssetBrowser_JumpToLastHexPageByKeyboard() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Write("binary", new string('\0', AssetInspector.PageSize) + "Z"), false, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Find<Button>(window, b => Equals(b.Content, "Inspect…")).Focus();
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<AssetInspectorDialog>(Assert.Single(window.OwnedWindows));
        var number = Find<TextBox>(dialog, b => b.Name == "PageNumber");
        var hex = Find<TextBox>(dialog, b => b.Name == "Hex");
        for (int i = 0; i < 200 && number.Text != "1"; i++) await Task.Delay(10);
        Assert.True(number.Focus());
        number.Text = "2";
        Press(dialog, PhysicalKey.Enter);
        for (int i = 0; i < 200 && !number.IsEffectivelyEnabled; i++) await Task.Delay(10);
        Assert.StartsWith("00001000  5A", hex.Text);
        Assert.True(hex.IsReadOnly);
        Assert.False(Find<Button>(dialog, b => b.Name == "Edit").IsEnabled);
        Assert.False(Find<Button>(dialog, b => b.Name == "Next").IsEnabled);
        dialog.Close();
        window.Close();
    });

    [Fact]
    public Task AssetBrowser_InspectAndStageUnrecognizedTextByKeyboard() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Write("test.skin", "a\r\nb\nc"), false, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Find<Button>(window, b => Equals(b.Content, "Inspect…")).Focus();
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<AssetInspectorDialog>(Assert.Single(window.OwnedWindows));
        var edit = Find<Button>(dialog, b => b.Name == "Edit");
        for (int i = 0; i < 200 && !edit.IsEnabled; i++) await Task.Delay(10);
        Assert.True(edit.Focus());
        Press(dialog, PhysicalKey.Enter);
        var editor = Find<TextBox>(dialog, b => b.Name == "Editor");
        for (int i = 0; i < 200 && !editor.IsFocused; i++) await Task.Delay(10);
        Assert.True(editor.IsFocused);
        Assert.Equal("a\r\nb\nc", editor.Text);
        Assert.False(browser.HasChanges);
        editor.Text += "!";
        Find<Button>(dialog, b => b.Name == "Stage").Focus();
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Task.Yield();
        Assert.True(browser.HasChanges);
        browser.Revert();
        window.Close();
    });

    [Fact]
    public Task AssetBrowser_CloseDuringInventoryShowsFeedbackAndAllowsLaterClose() => Run(() =>
    {
        var browser = new AssetBrowserViewModel(null);
        var window = new AssetBrowserDialog { DataContext = browser };
        string? feedback = null;
        browser.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(browser.Status) || browser.Status != "Reading asset inventory…") return;
            window.Close();
            feedback = browser.Status;
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);
        Assert.Contains("Cancel operation", feedback);
        Assert.NotEqual(feedback, browser.Status);
        window.Close();
        Assert.False(window.IsVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AssetBrowser_CorrectInvalidDestinationAndRevertMoveByKeyboard() => Run(async () =>
    {
        string path = Path.Combine(_dir, "move.pk3");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            zip.CreateEntry("original");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Find<Button>(window, b => Equals(b.Content, "Rename / move…")).Focus();
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<AssetActionDialog>(Assert.Single(window.OwnedWindows));
        var input = Find<TextBox>(dialog, box => box.Name == "Destination");
        Assert.True(input.IsFocused);
        input.Text = "../outside";
        Press(dialog, PhysicalKey.Enter);
        var error = Find<TextBlock>(dialog, t => t.Name == "Error");
        Assert.True(error.IsVisible);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(error));
        Assert.Equal(error.Text, AutomationProperties.GetHelpText(input));
        Assert.False(browser.HasChanges);
        input.Text = "models/renamed";
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        Assert.Equal("models/renamed", browser.Selected?.GamePath);
        Assert.True(Find<Button>(window, b => Equals(b.Content, "Save new PK3…")).IsEnabled);
        Find<Button>(window, b => Equals(b.Content, "Revert")).Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal("original", browser.Selected?.GamePath);
        Assert.False(browser.HasChanges);
        window.Close();
    });

    [Fact]
    public Task AssetBrowser_AcceptsUnchangedAndRestoredAmbiguousPathsInMoveDialog() => Run(async () =>
    {
        string path = Path.Combine(_dir, "duplicate.pk3");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            zip.CreateEntry("A");
            zip.CreateEntry("a");
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var original = browser.Selected!;
        foreach (string destination in new[] { original.GamePath, "unique", original.GamePath })
        {
            Find<Button>(window, b => Equals(b.Content, "Rename / move…")).Focus();
            Press(window, PhysicalKey.Enter);
            var dialog = Assert.IsType<AssetActionDialog>(Assert.Single(window.OwnedWindows));
            Find<TextBox>(dialog, box => box.Name == "Destination").Text = destination;
            dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OwnedWindows);
            Assert.Same(original, browser.Selected);
            Assert.Equal(destination, original.GamePath);
            Assert.Equal(destination == "unique", browser.HasChanges);
        }
        window.Close();
    });

    [Fact]
    public Task AssetBrowser_DisablesReplaceForAmbiguousMembersOnly() => Run(async () =>
    {
        string path = Path.Combine(_dir, "duplicate.pk3");
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            zip.CreateEntry("A");
            zip.CreateEntry("a");
            zip.CreateEntry("b");
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var replace = Find<Button>(window, button => Equals(button.Content, "Replace…"));
        Assert.False(replace.IsEnabled);
        Assert.False(Find<Button>(window, b => Equals(b.Content, "Duplicate…")).IsEnabled);
        Assert.True(Find<Button>(window, b => Equals(b.Content, "Rename / move…")).IsEnabled);
        Assert.True(Find<Button>(window, b => Equals(b.Content, "Delete…")).IsEnabled);
        Assert.True(Find<Button>(window, button => Equals(button.Content, "Export original…")).IsEnabled);
        browser.Selected = browser.Rows.Last();
        Dispatcher.UIThread.RunJobs();
        Assert.True(replace.IsEnabled);
        window.Close();
    });

    [Fact]
    public Task AssetBrowser_FilterAndKeyboardSelectionFollowVisibleMembers() => Run(async () =>
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Write("first.bin", "a"), false, default);
        await browser.BrowseAsync(Write("second.bin", "b"), false, default);
        var window = new AssetBrowserDialog { DataContext = browser };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var search = Find<TextBox>(window, t => t.Name == "Search");
        Assert.True(search.IsFocused);
        search.Text = "FIRST.BIN";
        Assert.Equal(2, browser.Rows.Count);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("first.bin", browser.Selected?.Member.Name);
        search.Text = "";
        await browser.PendingFilter;
        Dispatcher.UIThread.RunJobs();
        var list = Find<ListBox>(window);
        Find<ListBoxItem>(list, i => i.IsSelected).Focus();
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("second.bin", browser.Selected?.Member.Name);
        window.Close();
    });

    [Fact]
    public Task Splitter_TakesTabFocusAndMovesWithArrows() => Run(() =>
    {
        var (_, window) = Open(Write("a.mbtc", "name \"a\"\r\n"));
        var splitter = Find<GridSplitter>(window, s => s.Classes.Contains("mainSplit"));
        Find<Button>(window, b => b.Name == "SortButton").Focus();
        for (int i = 0; i < 10 && !splitter.IsFocused; i++) Press(window, PhysicalKey.Tab);
        Assert.True(splitter.IsFocused);

        double before = Find<EntryGrid>(window).Bounds.Width;
        Press(window, PhysicalKey.ArrowRight);
        double wider = Find<EntryGrid>(window).Bounds.Width;
        Assert.True(wider > before);
        Press(window, PhysicalKey.ArrowLeft);
        Assert.True(Find<EntryGrid>(window).Bounds.Width < wider);
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task GlmPlaybackChecksLaterFramesBeforeEnablingScrubbing(bool corrupt) => Run(async () =>
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "models", "test"));
        string path = Path.Combine(folder.FullName, "model.glm");
        File.WriteAllBytes(path, ModelFixtures.Glm("models/test/rig", ModelFixtures.Mesh("body", default)));
        var data = ModelFixtures.Gla((ModelFixtures.Turn(0), default), (ModelFixtures.Turn(90), default));
        if (corrupt) data[BitConverter.ToInt32(data, 80) + 3] = 255;
        File.WriteAllBytes(Path.Combine(folder.FullName, "rig.gla"), data);
        var (vm, window) = Open();
        await vm.OpenPathsAsync([], [path]);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(window);
        var viewport = Find<PreviewViewport>(window, c => c.Name == "ModelViewport");
        var slider = Find<Slider>(window, c => c.Name == "Md3Slider");
        Assert.Equal(!corrupt, slider.IsEffectivelyVisible);
        Assert.Empty(viewport.Model!.Clips);
        if (corrupt)
        {
            Assert.Contains("compressed bone index", viewport.Model!.Warnings);
            Assert.Contains("Bind pose", viewport.Model.Summary);
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => viewport.CaptureAsync(false));
            Assert.Contains("compressed bone index", error.Message);
        }
        else
        {
            slider.Value = .5;
            var capture = Find<Button>(window, c => c.Name == "CaptureButton");
            Assert.True(capture.IsEffectivelyEnabled);
            capture.Focus();
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.True(capture.Flyout!.IsOpen);
            capture.Flyout.Hide();
            await Assert.ThrowsAsync<InvalidOperationException>(() => viewport.CaptureAsync(false));
            Assert.Equal(.5, viewport.Timeline.Frame);
            Assert.False(viewport.Timeline.IsPlaying);
        }
        window.Close();
    });

    [Fact]
    public Task EquipmentControlsSwitchHandsAndDetachWithKeyboard() => Run(async () =>
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "models", "test"));
        string path = Path.Combine(folder.FullName, "model.glm");
        File.WriteAllBytes(Path.Combine(folder.FullName, "rig.gla"), ModelFixtures.Gla(
            (ModelFixtures.Turn(0), default), (ModelFixtures.Turn(90), default)));
        File.WriteAllBytes(path, ModelFixtures.Glm("models/test/rig", ModelFixtures.Mesh("body", default),
            ModelFixtures.Tag("*r_hand", default), ModelFixtures.Tag("*l_hand", System.Numerics.Vector3.UnitX)));
        File.WriteAllBytes(Path.Combine(folder.FullName, "hilt.glm"),
            ModelFixtures.Glm("static", ModelFixtures.Mesh("grip", default)));
        var (vm, window) = Open();
        await vm.OpenPathsAsync([], [path]);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(window);
        var picker = Find<FilterableDropdown>(window, c => c.Name == "EquipmentPath");
        Assert.True(picker.IsEffectivelyVisible);
        Find<Slider>(window, c => c.Name == "Md3Slider").Value = .5;
        picker.Text = "models/test/hilt.glm";
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        var viewport = Find<PreviewViewport>(window, c => c.Name == "ModelViewport");
        Assert.Contains("*r_hand", viewport.Model!.Summary);
        Find<CheckBox>(window, c => c.Name == "LeftHand").Focus();
        Press(window, PhysicalKey.Space);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("*l_hand", viewport.Model!.Summary);
        Assert.Equal(.5, viewport.Timeline.Frame);
        Find<Button>(window, c => c.Name == "DetachEquipment").Focus();
        Press(window, PhysicalKey.Space);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(picker.Text));
        Assert.Single(viewport.Model!.Surfaces);
        window.Close();
    });

    [Fact]
    public Task CharacterClipsUseTheSharedRigDirectoryAndCanReturnToRawFrames() => Run(async () =>
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "models", "test"));
        var rig = folder.CreateSubdirectory("shared");
        string path = Path.Combine(folder.FullName, "model.glm");
        File.WriteAllBytes(path, ModelFixtures.Glm("models/test/shared/rig", ModelFixtures.Mesh("body", default)));
        File.WriteAllBytes(Path.Combine(rig.FullName, "rig.gla"), ModelFixtures.Gla(
            (ModelFixtures.Turn(0), default), (ModelFixtures.Turn(45), default), (ModelFixtures.Turn(90), default)));
        File.WriteAllText(Path.Combine(rig.FullName, "animation.cfg"), "BAD 2 2 0 10\nBOTH_RUN 1 2 -1 -20\n");
        var (vm, window) = Open();
        await vm.OpenPathsAsync([], [path]);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(window);
        var viewport = Find<PreviewViewport>(window, c => c.Name == "ModelViewport");
        var picker = Find<FilterableDropdown>(window, c => c.Name == "ClipPicker");
        Assert.True(picker.IsEffectivelyVisible);
        Assert.True(picker.ItemFilter!("run", Assert.Single(picker.ItemsSource!.Cast<string>())));
        picker.SelectedItem = "BOTH_RUN";
        Assert.Equal(2, viewport.Timeline.Count);
        Assert.Equal(2, viewport.Timeline.Sample.First);
        Assert.False(viewport.Timeline.Loop);
        Find<Button>(window, c => c.Name == "RawFrames").Focus();
        Press(window, PhysicalKey.Space);
        Assert.Equal(3, viewport.Timeline.Count);
        Assert.True(viewport.Timeline.Loop);
        Assert.Equal(0, viewport.Timeline.Sample.First);
        window.Close();
    });

    [Fact]
    public Task Md3ControlsPauseOnScrubSuspendWhenHiddenAndResetOnModelSwitch() => Run(async () =>
    {
        var path = Path.Combine(_dir, "test.md3");
        File.WriteAllBytes(path, Md3ReaderTests.Fixture());
        var (vm, window) = Open();
        await vm.OpenPathsAsync([], [path]);
        await vm.ModelPreview.Loading;
        Dispatcher.UIThread.RunJobs();
        ShowModelOptions(window);
        var viewport = Find<PreviewViewport>(window, c => c.Name == "ModelViewport");
        var slider = Find<Slider>(window, c => c.Name == "Md3Slider");
        var play = Find<Button>(window, c => c.Name == "Md3Play");
        Assert.True(slider.IsEffectivelyVisible);
        Assert.Equal(1, slider.Maximum);
        play.Focus();
        Press(window, PhysicalKey.Space);
        Assert.True(viewport.Timeline.IsRunning);
        var parent = (Control)viewport.Parent!;
        parent.IsVisible = false;
        Assert.False(viewport.Timeline.IsRunning);
        Assert.True(viewport.Timeline.IsPlaying);
        parent.IsVisible = true;
        Assert.True(viewport.Timeline.IsRunning);
        slider.Value = .5;
        Assert.False(viewport.Timeline.IsPlaying);
        Assert.Equal(.5, viewport.Timeline.Frame);
        Find<Button>(window, c => c.Name == "Md3Next").Focus();
        Press(window, PhysicalKey.Space);
        Assert.Equal(1, viewport.Timeline.Frame);
        vm.ModelPreview.Path = "missing.md3";
        await vm.ModelPreview.Loading;
        Assert.Equal(0, viewport.Timeline.Frame);
        Assert.False(slider.IsEffectivelyVisible);
        window.Close();
    });

    [Fact]
    public Task ModelAppearanceFollowsKeyboardSelectionWithoutEditingTheClass() => Run(async () =>
    {
        var (vm, window) = Open(Write("test.mbch", "ClassInfo\n{\n name test\n model pilot\n skin red\n skin_2 blue\n}\n"));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        await WaitForForm(vm);
        Press(window, PhysicalKey.Digit3, RawInputModifiers.Control);
        var variant = Find<ComboBox>(window, c => c.Name == "ModelVariant");
        var skin = Find<ComboBox>(window, c => c.Name == "ModelSkin");
        Assert.Equal("Primary", variant.SelectedItem);
        Assert.Equal("models/players/pilot/model_red.skin", skin.SelectedItem);
        variant.Focus();
        Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Alt);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Variant 2", vm.ModelPreview.Variant);
        Assert.Equal("models/players/pilot/model_blue.skin", skin.SelectedItem);
        Press(window, PhysicalKey.Digit2, RawInputModifiers.Control);
        Assert.False(vm.ModelPreview.Active);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
    });

    [Fact]
    public Task SimilarEntries_ThresholdAndEscapeRestoreTheGrid() => Run(async () =>
    {
        const string body = "model storm\nhealth 100\narmor 50\nunknown a\nunknown b\n";
        var (vm, window) = Open(Write("one.mbtc", body), Write("two.mbtc", body.Replace("100", "80")));
        vm.SelectedRowFilter = RowFilter.Near;
        Dispatcher.UIThread.RunJobs();
        var input = Find<NumericUpDown>(Find<EntryGrid>(window));
        Assert.True(input.IsVisible);
        Assert.Equal(95m, input.Value);
        input.SetCurrentValue(NumericUpDown.ValueProperty, (decimal?)80m);
        await vm.SimilarityScan;
        Assert.Equal(2, vm.Rows.Count);
        var anchor = vm.Rows[0];
        await vm.TrySelectRowAsync(anchor);
        var pending = vm.ShowSimilarAsync(anchor);
        await vm.TrySelectRowAsync(vm.Rows[1]);
        await pending;
        Assert.False(vm.IsShowingRelated);
        await vm.TrySelectRowAsync(anchor);
        await vm.ShowSimilarAsync(anchor);
        Assert.True(vm.IsShowingRelated);
        Find<DataGrid>(window, g => g.Name == "EntriesGrid").Focus();
        Press(window, PhysicalKey.Escape);
        Assert.False(vm.IsShowingRelated);
        Assert.Same(anchor, vm.SelectedRow);
        Assert.Same(RowFilter.Near, vm.SelectedRowFilter);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
    });

    [Fact]
    public Task PaneTabAndFilterShortcuts_MoveFocus() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"x\"\r\n"), Write("b.mbtc", "name \"x\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        Dispatcher.UIThread.RunJobs();
        var toolbar = Find<Ribbon>(window);
        var list = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");

        Press(window, PhysicalKey.F6);
        Assert.True(toolbar.IsKeyboardFocusWithin);
        Press(window, PhysicalKey.F6);
        Assert.True(list.IsKeyboardFocusWithin);
        Press(window, PhysicalKey.F6);
        Assert.True(tabs.IsKeyboardFocusWithin);
        Press(window, PhysicalKey.F6);
        Assert.True(toolbar.IsKeyboardFocusWithin);
        Press(window, PhysicalKey.F6, RawInputModifiers.Shift);
        Assert.True(tabs.IsKeyboardFocusWithin);

        foreach (var (key, name) in new[]
        {
            (PhysicalKey.Digit3, "PreviewTab"), (PhysicalKey.Digit5, "DuplicatesTab"),
            (PhysicalKey.Digit1, "FormTab"), (PhysicalKey.Digit2, "RawTab")
        })
        {
            Press(window, key, RawInputModifiers.Control);
            Assert.Equal(name, ((TabItem)tabs.SelectedItem!).Name);
            Assert.Same(tabs.SelectedItem, Focused(window));
        }

        await vm.ShowRelatedAsync(vm.Rows[0]);
        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        Assert.False(vm.IsShowingRelated);
        Assert.Equal("FilterBox", Assert.IsType<TextBox>(Focused(window)).Name);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
    });

    [Fact]
    public Task UnavailableTabShortcut_ExplainsAndKeepsTab() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"x\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.ShowDuplicatesTab);
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        var before = tabs.SelectedItem;
        Press(window, PhysicalKey.Digit5, RawInputModifiers.Control);
        Assert.Same(before, tabs.SelectedItem);
        Assert.Contains("Duplicates tab is not available", vm.StatusText);
        window.Close();
    });

    [Fact]
    public Task FileListMenu_OpensByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"x\"\r\n"), Write("b.mbtc", "name \"x\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        Find<DataGrid>(window, g => g.Name == "EntriesGrid").Focus();
        Press(window, PhysicalKey.ArrowDown);
        Assert.Same(vm.Rows[1], vm.SelectedRow);
        // Headless defines only the Menu key; Windows adds Shift+F10.
        Press(window, PhysicalKey.ContextMenu);
        var menu = Assert.IsType<ContextMenu>(Focused(window));
        Assert.Equal(PlacementMode.BottomEdgeAlignedLeft, menu.Placement);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Assert.True(vm.IsShowingRelated);
        window.Close();
    });

    [Fact]
    public Task SaveOptions_StartWithGridSelectionAndCanSelectOnlyChangedFiles() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.efx", "// a"), Write("b.efx", "// b"), Write("c.efx", "// c"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        var grid = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        grid.Focus();
        Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        Assert.Equal(2, grid.SelectedItems.Count);
        var changed = vm.Rows[2].Entry.File;
        changed.ReplaceDocument(changed.ParseText("// changed"));
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        var dialog = Assert.IsType<PackageDialog>(Assert.Single(window.OwnedWindows));
        var files = dialog.FindControl<ListBox>("Files")!;
        Assert.Equal(2, files.SelectedItems!.Count);
        dialog.FindControl<Button>("Changed")!.Focus();
        Press(dialog, PhysicalKey.Space);
        Assert.Same(changed, Assert.Single(files.SelectedItems.Cast<SaveFileItem>()).File);
        dialog.FindControl<Button>("Reset")!.Focus();
        Press(dialog, PhysicalKey.Space);
        Assert.Equal(2, files.SelectedItems.Count);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Empty(window.OwnedWindows);
        changed.RevertToOriginal();
        window.Close();
    });

    [Fact]
    public Task SaveShortcut_CommitsTextStillBeingTyped() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"x\"\r\nclasses\r\n{\r\n\tclass1 \"_c\"\r\n}\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        for (int i = 0; i < 200 && vm.Form == null; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Press(window, PhysicalKey.Digit2, RawInputModifiers.Control);
        var editor = Find<TextBox>(window, t => t.Name == "EditorBox");
        editor.Focus();
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.IsType<PackageDialog>(Assert.Single(window.OwnedWindows)).Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsFocused);
        Assert.False(vm.HasUnsavedChanges);
        editor.CaretIndex = "name \"".Length;
        window.KeyTextInput("typed");
        var file = vm.SelectedRow!.Entry.File;
        Assert.DoesNotContain("typed", file.CurrentText);
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.IsType<PackageDialog>(Assert.Single(window.OwnedWindows)).Close();
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("name \"typedx\"", file.CurrentText);
        Assert.True(editor.IsFocused);
        vm.ApplyEditorText(vm.Editor.Text!.Replace("typed", ""));
        window.Close();
    });

    [Fact]
    public Task ClosingDuringASave_WaitsForTheSave() => Run(async () =>
    {
        const string text = "name \"x\"\r\nclasses\r\n{\r\n\tclass1 \"_c\"\r\n}\r\n";
        string source = Write("a.mbtc", text);
        string target = Path.Combine(_dir, "copy.mbtc");
        bool savedFirst = false;
        int questions = 0;
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [source]);
        var vm = TestApp.CreateViewModel(new AppSettings(), [], _ => true,
            confirm: (_, _) => Task.FromResult(true),
            settingsSaver: _ => true,
            notify: (_, _) => Task.CompletedTask,
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(target),
            confirmClose: (_, _) =>
            {
                questions++;
                savedFirst = File.Exists(target);
                return Task.FromResult(CloseChoice.Discard);
            });
        vm.SetActiveProfile(profile);
        var window = new MainWindow { Width = 1000, Height = 640, DataContext = vm };
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.ApplyEditorText(text.Replace("\"x\"", "\"y\""));

        bool? closedDuringSave = null;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(vm.StatusText) || !vm.StatusText.Contains("Saving") || closedDuringSave != null) return;
            closedDuringSave = false;
            window.Close();
            window.Close();
            closedDuringSave = closed;
        };
        ((System.Windows.Input.ICommand)vm.SaveEntryCommand).Execute(null);
        for (int i = 0; i < 200 && !closed; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.False(closedDuringSave);
        Assert.True(closed);
        Assert.True(savedFirst);
        Assert.Equal(1, questions);
    });

    [Fact]
    public Task F1_ListsShortcutsAndEscapeCloses() => Run(() =>
    {
        var (_, window) = Open(Write("a.mbtc", "name \"x\"\r\n"));
        Press(window, PhysicalKey.F1);
        var dialog = Assert.IsType<ShortcutsDialog>(Assert.Single(window.OwnedWindows));
        var item = Assert.IsType<ListBoxItem>(Focused(dialog));
        Assert.Equal("General. F1: Show this list", AutomationProperties.GetName(item));
        Press(dialog, PhysicalKey.ArrowDown);
        Assert.Equal(1, Find<ListBox>(dialog).SelectedIndex);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public void AccessibilityGuide_ListsExactlyTheAppsShortcuts()
    {
        string guide = File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "docs", "accessibility.md"));
        var documented = guide.Split('\n').Select(l => l.Trim())
            .Where(l => l.StartsWith("| ") && l != "| Keys | Action |");
        Assert.Equal(Shortcuts.All.Select(s => $"| {s.Keys} | {s.Description} |"), documented);
        Assert.Distinct(Shortcuts.All.Where(s => s.Action != ShortcutAction.None).Select(s => (s.Key, s.Modifiers)));
    }

    [Fact]
    public async Task Overwrite_WritesFieldThatNeverLostFocus()
    {
        string path = Write("a.mbtc", "name \"x\"\r\nclasses\r\n{\r\n\tclass1 \"_c\"\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var vm = TestApp.CreateViewModel(new AppSettings(), [], _ => true,
            confirm: (_, _) => Task.FromResult(true), settingsSaver: _ => true);
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.Editor.Text = vm.Editor.Text!.Replace("\"x\"", "\"y\"");
        await Run(async () =>
        {
            ((System.Windows.Input.ICommand)vm.OverwriteLooseCommand).Execute(null);
            for (int i = 0; i < 200 && !File.ReadAllText(path).Contains("\"y\""); i++) await Task.Delay(10);
        });
        Assert.StartsWith("name \"y\"\r\n", File.ReadAllText(path));
    }

    private static string? AccessibleName(Control control) =>
        ControlAutomationPeer.CreatePeerForElement(control).GetName();

    private static string? AccessibleHelp(Control control) =>
        ControlAutomationPeer.CreatePeerForElement(control).GetHelpText();

    private static async Task WaitForForm(MainViewModel vm)
    {
        for (int i = 0; i < 200 && vm.Form == null; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.NotNull(vm.Form);
    }

    private static int CheckNames(Window window, string where)
    {
        Dispatcher.UIThread.RunJobs();
        int count = 0;
        foreach (var control in window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible &&
            c is TextBox or ComboBox or CheckBox or Button or ListBoxItem or ListBox or TabControl or TabItem or Slider or
                NumericUpDown or PreviewViewport or DataGrid or DataGridRow or DataGridCell))
        {
            // Avalonia's own spare cell at the end of each row, and parts of a control that has a name.
            if (control is DataGridCell { Content: null } || control is Button { TemplatedParent: not null }) continue;
            string? name = AccessibleName(control);
            Assert.True(ControlAutomationPeer.CreatePeerForElement(control).IsControlElement(), $"{where}: {name} is hidden");
            Assert.False(string.IsNullOrWhiteSpace(name), $"{where}: {control.GetType().Name} has no name");
            Assert.False(name!.Contains("ViewModel") || name.Contains("Avalonia.") || name.Contains("{ "), $"{where}: {name}");
            count++;
        }

        return count;
    }

    private static int CheckTabs(Window window)
    {
        var tabs = Find<TabControl>(window);
        int count = 0;
        foreach (var tab in tabs.Items.OfType<TabItem>().ToList())
        {
            tabs.SelectedItem = tab;
            count += CheckNames(window, $"{window.Title}, {tab.Header}");
        }

        return count;
    }

    [Fact]
    public Task StatusMessages_AreAnnouncedWithoutTheSummary() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name   \"a\"\r\n"));
        var announcer = Find<TextBlock>(window, t => t.Name == "StatusAnnouncer");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(announcer));
        var announced = new List<string?>();
        announcer.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) announced.Add(announcer.Text); };

        await vm.TrySelectRowAsync(vm.Rows[0]);
        await WaitForForm(vm);
        vm.ApplyEditorText("name   \"b\"\r\n");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Modified: 1", vm.StatusText);
        Assert.Empty(announced);

        vm.ShowTransientStatus("Saved copy: x");
        vm.ShowTransientStatus("Saved copy: x");
        vm.ApplyEditorText("name   \"a\"\r\n");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Saved copy: x", "Saved copy: x"], announced.Select(a => a?.Trim()));
        window.Close();
    });
}
