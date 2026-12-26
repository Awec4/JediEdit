using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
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
    public Task DuplicatesHeader_SortsWhenClicked() => Run(() =>
    {
        var (vm, window) = Open(
            Write("a.mbtc", "name \"same\"\r\n"), Write("b.mbtc", "name \"b\"\r\n"), Write("c.mbtc", "name \"same\"\r\n"));
        window.Width = 1800;
        Dispatcher.UIThread.RunJobs();
        var header = Find<DataGridColumnHeader>(window, h => h.Content as string == "Duplicates");
        Click();
        Assert.Equal([false, true, true], vm.Rows.Select(r => r.HasDuplicates));
        Click();
        Assert.Equal([true, true, false], vm.Rows.Select(r => r.HasDuplicates));
        window.Close();
        return Task.CompletedTask;

        void Click()
        {
            var point = header.TranslatePoint(new Point(20, header.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
    });

    [Fact]
    public Task SelectingAnotherFile_KeepsTheOldFormUntilTheNextIsReady() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"a\"\r\n"), Write("b.mbtc", "name \"b\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        var first = vm.Form;
        Assert.Same(first, vm.DisplayedForm);

        var loading = vm.TrySelectRowAsync(vm.Rows[1]);
        Assert.True(vm.IsFormLoading);
        Assert.Null(vm.Form);
        Assert.Same(first, vm.DisplayedForm);
        Assert.False(vm.ShowFormLoading);
        await loading;
        Assert.NotSame(first, vm.DisplayedForm);
        Assert.Same(vm.Form, vm.DisplayedForm);

        await vm.TrySelectRowAsync(null);
        Assert.Null(vm.DisplayedForm);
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
    public Task ClosingDuringASave_WaitsForTheSave() => Run(async () =>
    {
        const string text = "name \"x\"\r\nclasses\r\n{\r\n\tclass1 \"_c\"\r\n}\r\n";
        string source = Write("a.mbtc", text);
        string target = Path.Combine(_dir, "copy.mbtc");
        bool savedFirst = false;
        int questions = 0;
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [source]);
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings(), [], _ => true,
            confirm: (title, _) =>
            {
                if (title != "Unsaved changes") return Task.FromResult(true);
                questions++;
                savedFirst = File.Exists(target);
                return Task.FromResult(true);
            },
            settingsSaver: _ => true,
            notify: (_, _) => Task.CompletedTask,
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(target));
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
    public Task EveryControl_HasAReadableName() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("a.mbch", "ClassInfo\r\n{\r\n\tname \"alpha\"\r\n\tmbclass mb_class_soldier\r\n\tweapons wp_blaster | wp_melee\r\n" +
                "\tattributes mb_att_blaster\r\n}\r\nWeaponInfo0\r\n{\r\n\tweapontoreplace wp_blaster\r\n}\r\n"),
            Write("t.mbtc", "name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"alpha\"\r\n}\r\n" +
                "SubclassesForClass1\r\n{\r\n\tsubclass1 \"_s\"\r\n}\r\n"),
            Write("s.sab", "saber\r\n{\r\n\tnumblades 2\r\n}\r\n"));
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        int checkedControls = 0;

        foreach (var row in vm.Rows.ToList())
        {
            await vm.TrySelectRowAsync(row);
            await WaitForForm(vm);
            foreach (var tab in tabs.Items.OfType<TabItem>().Where(t => t.IsVisible))
            {
                tabs.SelectedItem = tab;
                if (tab.Name != "FormTab")
                {
                    Check($"{row.DisplayName}, {tab.Name}");
                    continue;
                }

                foreach (object section in vm.Form!.AllTabs)
                {
                    vm.Form.SelectedTab = section;
                    Check($"{row.DisplayName}, {section.GetType().GetProperty("Title")?.GetValue(section)}");
                }
            }
        }

        Assert.True(checkedControls > 200);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();

        void Check(string where) => checkedControls += CheckNames(window, where);
    });

    [Fact]
    public Task FormField_ReportsEditsAndErrors() => Run(async () =>
    {
        var (vm, window) = Open(Write("t.mbtc", "name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n}\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);
        Dispatcher.UIThread.RunJobs();
        var box = Find<EntryFormPane>(window).GetVisualDescendants().OfType<TextBox>().First(t => t.Text == "team");
        Assert.Equal("Name", AccessibleName(box));
        Assert.DoesNotContain("Edited", AccessibleHelp(box) ?? "");

        box.Text = "te\"am";
        Assert.StartsWith("Edited", AccessibleHelp(box));
        vm.CommitPendingEditorEdits();
        Assert.Contains("cannot contain a double quote", AccessibleHelp(box));

        box.Text = "team2";
        vm.CommitPendingEditorEdits();
        Assert.DoesNotContain("double quote", AccessibleHelp(box));

        // Focus lands on the text box inside a dropdown, so that is what needs the name.
        vm.Form!.SelectedTab = vm.Form.ClassList;
        Dispatcher.UIThread.RunJobs();
        var dropdown = Find<FilterableDropdown>(Find<EntryFormPane>(window));
        var inner = Find<TextBox>(dropdown);
        Assert.Equal("Class 1", AccessibleName(inner));
        dropdown.Text = "b";
        Assert.StartsWith("Edited", AccessibleHelp(inner));
        vm.ApplyEditorText("name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n}\r\n");
        window.Hide();
    });

    [Fact]
    public Task FileList_AnnouncesSelectedRowAndItsState() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("a.mbtc", "name \"a\"\r\nclasses\r\n{\r\n\tclass1 \"x\"\r\n}\r\n"), Write("b.mbtc", "name \"b\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        Dispatcher.UIThread.RunJobs();
        var grid = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        var announcer = Find<TextBlock>(window, t => t.Name == "RowAnnouncer");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(announcer));
        Assert.Equal("a, .mbtc", AccessibleName(announcer));

        grid.Focus();
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("b, .mbtc, major issue, 1 error", AccessibleName(announcer));
        Assert.Equal("b, .mbtc, major issue, 1 error", AccessibleHelp(grid));

        Press(window, PhysicalKey.ArrowUp);
        vm.ApplyEditorText(vm.Editor.Text!.Replace("\"x\"", "\"y\""));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("a, .mbtc, edited", AccessibleName(announcer));
        Assert.Contains("a, .mbtc, edited", window.GetVisualDescendants().OfType<DataGridRow>().Select(AccessibleName));
        window.Hide();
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
}
