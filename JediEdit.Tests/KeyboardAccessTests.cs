using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using JediEdit.Views;
using Xunit;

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
public sealed class KeyboardAccessTests : IDisposable
{
    private static readonly Lazy<HeadlessUnitTestSession> Session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

    private readonly string _dir = Directory.CreateTempSubdirectory("jediedit-keys").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Task Run(Func<Task> test) => Session.Value.Dispatch(async () =>
    {
        await test();
        return true;
    }, CancellationToken.None);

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
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings(), [], _ => true, settingsSaver: _ => true);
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
    public Task SortMenu_SortsAndReversesByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("b.mbtc", "name \"b\"\r\n"), Write("a.mbtc", "name \"a\"\r\n"), Write("c.mbtc", "name \"c\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName.StartsWith('b')));
        var selected = vm.SelectedRow;
        var button = Find<Button>(window, b => b.Name == "SortButton");
        Assert.Equal("Sort by, not sorted", AutomationProperties.GetName(button));

        button.Focus();
        // The menu opens with its first item, Name, focused.
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["a", "b", "c"], vm.Rows.Select(r => r.DisplayName[..1]));
        Assert.Equal("Sort by, Name, ascending", AutomationProperties.GetName(button));

        button.Focus();
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.ArrowUp);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["c", "b", "a"], vm.Rows.Select(r => r.DisplayName[..1]));
        Assert.Equal("Sort by, Name, descending", AutomationProperties.GetName(button));
        Assert.Same(selected, vm.SelectedRow);
        Assert.False(vm.HasUnsavedChanges);

        vm.FilterText = "a";
        Assert.Equal("Sort by, not sorted", AutomationProperties.GetName(button));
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
    [InlineData(PhysicalKey.ArrowDown, RawInputModifiers.Alt)]
    [InlineData(PhysicalKey.F4, RawInputModifiers.None)]
    public Task Dropdown_ShortcutShowsEveryOption(PhysicalKey key, RawInputModifiers modifiers) => Run(() =>
    {
        var dropdown = new FilterableDropdown { ItemsSource = new[] { "alpha", "beta", "gamma" }, Text = "beta" };
        var window = new Window { Content = dropdown };
        window.Show();
        dropdown.Focus();
        Press(window, key, modifiers);
        Assert.True(dropdown.IsDropDownOpen);
        var list = Find<ListBox>(Find<Popup>(dropdown).Child!);
        Assert.Equal(3, list.ItemCount);
        Assert.Equal("beta", dropdown.Text);
        Press(window, key, modifiers);
        Assert.False(dropdown.IsDropDownOpen);
        Assert.Equal("beta", dropdown.Text);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Escape_ClosesDropdownBeforeClearingRelatedFiles() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"x\"\r\n"), Write("b.mbtc", "name \"x\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        await vm.ShowRelatedAsync(vm.Rows[0]);
        Find<TabControl>(window, t => t.Name == "EditorTabs").SelectedItem =
            window.GetVisualDescendants().OfType<TabItem>().Single(t => t.Name == "ModelTab");
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsShowingRelated);

        var combo = Find<ComboBox>(window, c => c.Name == "ModelRenderer");
        combo.Focus();
        Press(window, PhysicalKey.F4);
        Assert.True(combo.IsDropDownOpen);
        Press(window, PhysicalKey.Escape);
        Assert.False(combo.IsDropDownOpen);
        Assert.True(vm.IsShowingRelated);

        Find<DataGrid>(window, g => g.Name == "EntriesGrid").Focus();
        Press(window, PhysicalKey.Escape);
        Assert.False(vm.IsShowingRelated);
        window.Close();
    });

    [Fact]
    public Task DragHandle_MovesSubclassAndKeepsFocus() => Run(async () =>
    {
        var (vm, window) = Open(Write("team.mbtc",
            "name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"_c1\"\r\n\tclass2 \"_c2\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tsubclass1 \"_sub\"\r\n}\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        for (int i = 0; i < 200 && vm.Form == null; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Form!.SelectedTab = vm.Form.ClassList;
        Find<TabControl>(window, t => t.Name == "EditorTabs").SelectedItem =
            window.GetVisualDescendants().OfType<TabItem>().Single(t => t.Name == "FormTab");
        Dispatcher.UIThread.RunJobs();
        var classes = vm.Form.ClassList!.Classes;
        var subclass = classes[0].Subclasses.Single();

        // The mouse still starts a drag, even from the handle's edge, rather than a click.
        var handle = Find<Button>(window, b => b.Classes.Contains("dragHandle"));
        var edge = handle.TranslatePoint(new Point(1, 1), window)!.Value;
        window.MouseDown(edge, MouseButton.Left);
        Assert.False(handle.IsPressed);
        window.MouseUp(edge, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        handle.Focus();
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Escape);
        Assert.False(vm.HasUnsavedChanges);

        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Same(classes[1], subclass.ParentClass);
        Assert.Contains("SubclassesForClass2", vm.Editor.Text);
        var focused = Assert.IsType<Button>(window.FocusManager!.GetFocusedElement());
        Assert.Same(subclass, focused.DataContext);
        window.Close();
    });

    private static object? Focused(Window window) => window.FocusManager!.GetFocusedElement();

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
            (PhysicalKey.Digit3, "ModelTab"), (PhysicalKey.Digit5, "DuplicatesTab"),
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
        Assert.False(vm.HasUnsavedChanges);
        editor.CaretIndex = "name \"".Length;
        window.KeyTextInput("typed");
        var file = vm.SelectedRow!.Entry.File;
        Assert.DoesNotContain("typed", file.CurrentText);
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.StartsWith("name \"typedx\"", file.CurrentText);
        Assert.True(editor.IsFocused);
        vm.ApplyEditorText(vm.Editor.Text!.Replace("typed", ""));
        window.Close();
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
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings(), [], _ => true,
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
}
