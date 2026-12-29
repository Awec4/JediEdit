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
    public Task DiagnosticProfile_EnterJumpsToOtherFile_AltLeftReturns() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"),
            Write("two.mbch", "ClassInfo\n{\n\tname \"two\"\n\tmaxhealth xyz\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "one.mbch"));
        Dispatcher.UIThread.RunJobs();
        SelectEditorTab(window, "DiagnosticsTab");

        var scope = Find<RadioButton>(window, r =>
            AutomationProperties.GetName(r) == "Show diagnostics for the whole profile");
        Assert.True(scope.Focus());
        Press(window, PhysicalKey.Space);
        Assert.True(vm.IsWholeProfileDiagnostics);

        Button ProfileLocationButton(string file) => Find<Button>(window, b =>
            b.Classes.Contains("locationButton") && b.DataContext is DiagnosticIssueProxy proxy &&
            proxy.ProfileIssue?.File.FileName == file && b.IsEffectivelyVisible);
        var button = ProfileLocationButton("two.mbch");
        Assert.Contains("two.mbch", AutomationProperties.GetName(button));
        Assert.True(button.Focus());
        Press(window, PhysicalKey.Enter);
        // The jump waits for the form, which a worker builds.
        for (int i = 0; i < 200 && vm.DiagnosticReturnProfileIssue == null; i++)
        {
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("two.mbch", vm.SelectedRow!.Entry.File.FileName);
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        Assert.Same(Find<TabItem>(window, t => t.Name == "FormTab"), tabs.SelectedItem);
        Assert.NotNull(vm.DiagnosticReturnProfileIssue);
        Assert.Equal("two.mbch", vm.DiagnosticReturnProfileIssue!.File.FileName);
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        for (int i = 0; i < 20 && !ProfileLocationButton("two.mbch").IsFocused; i++)
        {
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Same(Find<TabItem>(window, t => t.Name == "DiagnosticsTab"), tabs.SelectedItem);
        Assert.True(ProfileLocationButton("two.mbch").IsFocused);
        window.Close();
    });

    [Fact]
    public Task DiagnosticProfileReturn_AfterTheFix_DoesNotFocusAnotherFile() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"),
            Write("two.mbch", "ClassInfo\n{\n\tname \"two\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "two.mbch"));
        vm.IsWholeProfileDiagnostics = true;
        Dispatcher.UIThread.RunJobs();
        SelectEditorTab(window, "DiagnosticsTab");
        await vm.NavigateToDiagnosticAsync(vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "two.mbch").Issue);
        Dispatcher.UIThread.RunJobs();

        window.KeyTextInput("100");
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();

        Assert.Equal("one.mbch", Assert.Single(vm.ProfileDiagnosticIssues).File.FileName);
        Assert.IsNotType<Button>(window.FocusManager!.GetFocusedElement());
        Assert.Equal("ClassInfo / maxhealth is no longer reported.", vm.Announcement.Trim());
        window.Close();
    });

    [Fact]
    public Task DiagnosticProfile_LongList_RealizesVisibleRowsAndReturnsToADistantOne() => Run(async () =>
    {
        var (vm, window) = Open(Enumerable.Range(0, 120).Select(i =>
            Write($"f{i:000}.mbch", $"ClassInfo\n{{\n\tname \"c{i}\"\n\tmaxhealth abc\n}}\n")).ToArray());
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "f110.mbch"));
        vm.IsWholeProfileDiagnostics = true;
        Dispatcher.UIThread.RunJobs();
        SelectEditorTab(window, "DiagnosticsTab");
        Assert.Equal(240, vm.DiagnosticRows.Count);
        int realized = window.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("locationButton"));
        Assert.InRange(realized, 1, 60);

        // The entry is already selected and every file reports the same location.
        var target = vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "f110.mbch");
        await vm.NavigateToDiagnosticAsync(target.Issue);
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();

        var focused = window.GetVisualDescendants().OfType<Button>().Single(b => b.IsFocused);
        Assert.Equal("f110.mbch", ((DiagnosticIssueProxy)focused.DataContext!).ProfileIssue!.File.FileName);

        string? FocusedFile() => (window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsFocused)
            ?.DataContext as DiagnosticIssueProxy)?.ProfileIssue?.File.FileName;
        void FocusLocation(string file)
        {
            Assert.True(Find<DiagnosticsPane>(window).FocusIssue(vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == file)));
            Dispatcher.UIThread.RunJobs();
        }

        // Tab moves in order through rows that did not exist yet.
        var reached = new List<string?>();
        for (int i = 0; i < 9; i++)
        {
            Press(window, PhysicalKey.Tab);
            reached.Add(FocusedFile());
        }
        Assert.Equal(Enumerable.Range(111, 9).Select(i => $"f{i}.mbch"), reached);

        FocusLocation("f110.mbch");
        for (int i = 0; i < 12; i++) Press(window, PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Equal("f098.mbch", FocusedFile());
        window.Close();
    });

    [Fact]
    public Task BatchFixDialog_ClosingWhileApplyingStopsTheBatchFirst() => Run(async () =>
    {
        var release = new TaskCompletionSource();
        bool cancelled = false;
        var vm = new BatchFixDialogViewModel([], async (_, _, token) =>
        {
            await release.Task;
            cancelled = token.IsCancellationRequested;
            return new BatchFixResult(0, 0, [], cancelled);
        });
        var dialog = new BatchFixDialog { DataContext = vm };
        bool closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        var applying = vm.ApplyAsync();
        Dispatcher.UIThread.RunJobs();

        dialog.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);

        release.SetResult();
        await applying;
        for (int i = 0; i < 100 && !closed; i++) await Task.Delay(10);
        Assert.True(cancelled);
        Assert.True(closed);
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
