using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    private static Button LocationButton(Window window, string location) =>
        Find<Button>(window, b => b.Classes.Contains("locationButton") &&
                                  Equals(b.Content?.ToString(), location) && b.IsEffectivelyVisible);

    private static void SelectEditorTab(Window window, string name)
    {
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        tabs.SelectedItem = Find<TabItem>(window, t => t.Name == name);
        Dispatcher.UIThread.RunJobs();
    }

    private static bool FocusBelongsTo(Control control, FieldViewModel field) =>
        ReferenceEquals(control.DataContext, field) ||
        control.GetVisualAncestors().Any(a => ReferenceEquals(a.DataContext, field));

    [Fact]
    public Task DiagnosticLocation_EnterJumpsToField_AltLeftReturns() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch",
            "ClassInfo\n{\n\tname \"x\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Dispatcher.UIThread.RunJobs();
        string before = vm.SelectedRow!.Entry.File.CurrentText;

        SelectEditorTab(window, "DiagnosticsTab");
        var button = LocationButton(window, "ClassInfo / maxhealth");
        Assert.Equal("Go to Class Info / maxhealth", AutomationProperties.GetName(button));
        Assert.True(button.Focus());
        Assert.True(button.IsFocused);

        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        Assert.Same(Find<TabItem>(window, t => t.Name == "FormTab"), tabs.SelectedItem);
        var field = vm.Form!.Field("maxhealth");
        Assert.Same(vm.Form!.Sections.Single(s => s.Fields.Contains(field)), vm.Form.SelectedTab);
        var focused = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsFocused);
        Assert.NotNull(focused);
        Assert.True(FocusBelongsTo(focused!, field), $"Focus is on {focused!.GetType().Name}, not the maxhealth editor");
        Assert.Equal(before, vm.SelectedRow!.Entry.File.CurrentText);

        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(Find<TabItem>(window, t => t.Name == "DiagnosticsTab"), tabs.SelectedItem);
        Assert.True(LocationButton(window, "ClassInfo / maxhealth").IsFocused);
        window.Close();
    });

    [Fact]
    public Task DiagnosticLocation_HiddenField_EnterJumpsToRawOccurrence() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch",
            "ClassInfo\n{\n\tname \"x\"\n\tisCustomBuild 0\n\tmbPoints xyz\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Dispatcher.UIThread.RunJobs();
        string before = vm.SelectedRow!.Entry.File.CurrentText;
        Assert.False(vm.Form!.Field("mbPoints").IsVisible);

        SelectEditorTab(window, "DiagnosticsTab");
        var button = LocationButton(window, "ClassInfo / mbPoints");
        Assert.True(button.Focus());

        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        Assert.Same(Find<TabItem>(window, t => t.Name == "RawTab"), tabs.SelectedItem);
        var editor = Find<TextBox>(window, t => t.Name == "EditorBox");
        Assert.Equal(before.IndexOf("mbPoints", StringComparison.Ordinal), editor.CaretIndex);
        Assert.Equal(before, vm.SelectedRow!.Entry.File.CurrentText);

        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(Find<TabItem>(window, t => t.Name == "DiagnosticsTab"), tabs.SelectedItem);
        Assert.True(LocationButton(window, "ClassInfo / mbPoints").IsFocused);
        window.Close();
    });

    [Fact]
    public Task DiagnosticReturn_AfterTheFix_KeepsFocusAndSaysSo() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch",
            "ClassInfo\n{\n\tname \"x\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Dispatcher.UIThread.RunJobs();
        SelectEditorTab(window, "DiagnosticsTab");
        LocationButton(window, "ClassInfo / maxhealth").Focus();
        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();

        window.KeyTextInput("100");
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(vm.DiagnosticIssues);
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        Assert.Same(Find<TabItem>(window, t => t.Name == "FormTab"), tabs.SelectedItem);
        Assert.Same(tabs.SelectedItem, window.FocusManager!.GetFocusedElement());
        Assert.Equal("ClassInfo / maxhealth is no longer reported.", vm.Announcement.Trim());
        window.Close();
    });

    [Fact]
    public Task SectionStrip_KeepsItsSelectionAfterRegeneratingTheDescription() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch",
            "ClassInfo\n{\n\tname \"x\"\n\tmaxhealth 100\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Dispatcher.UIThread.RunJobs();
        var strip = Find<ListBox>(window, l => l.Name == "SectionTabs");
        Assert.NotNull(strip.SelectedItem);

        vm.Form!.RegenerateDescription();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(vm.Form.VisibleTabs[0], vm.Form.SelectedTab);
        Assert.Same(vm.Form.SelectedTab, strip.SelectedItem);
        window.Close();
    });

    [Fact]
    public void ReturnShortcut_LeavesWordNavigationAloneOnMacOS()
    {
        var shortcut = Shortcuts.All.Single(s => s.Action == ShortcutAction.ReturnToDiagnostics);

        Assert.True(shortcut.Matches(Key.Left, KeyModifiers.Alt, mac: false));
        Assert.False(shortcut.Matches(Key.Left, KeyModifiers.Alt, mac: true));
        Assert.True(shortcut.Matches(Key.OemOpenBrackets, KeyModifiers.Meta, mac: true));
        Assert.Equal("Cmd+[", shortcut.KeysFor(mac: true));
    }

    [Fact]
    public Task ReturnShortcut_WithoutAJump_ReachesTheFocusedTextBox() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch", "ClassInfo\n{\n\tname \"x\"\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        SelectEditorTab(window, "RawTab");
        var editor = Find<TextBox>(window, t => t.Name == "EditorBox");
        editor.Focus();
        bool reached = false;
        editor.AddHandler(InputElement.KeyDownEvent, (_, e) => reached |= e.Key == Key.Left && !e.Handled,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);

        Assert.True(reached);
        window.Close();
    });
}
