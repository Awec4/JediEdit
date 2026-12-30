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

    /// <summary>Opens the profile diagnostics with the toolbar button.</summary>
    private static ProfileDiagnosticsWindow OpenProfileDiagnostics(Window window)
    {
        Assert.True(Find<Button>(window, b => b.Name == "ProfileDiagnosticsButton").Focus());
        Press(window, PhysicalKey.Enter);
        return ProfileWindow(window)!;
    }

    private static ProfileDiagnosticsWindow? ProfileWindow(Window window) =>
        window.OwnedWindows.OfType<ProfileDiagnosticsWindow>().SingleOrDefault();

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
        var list = OpenProfileDiagnostics(window);
        Assert.Same(list, OpenProfileDiagnostics(window));

        Button ProfileLocationButton(string file) => Find<Button>(list, b =>
            b.Classes.Contains("locationButton") && b.DataContext is DiagnosticIssueProxy proxy &&
            proxy.ProfileIssue?.File.FileName == file && b.IsEffectivelyVisible);
        var button = ProfileLocationButton("two.mbch");
        Assert.Contains("two.mbch", AutomationProperties.GetName(button));
        Assert.True(button.Focus());
        Press(list, PhysicalKey.Enter);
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

        Assert.True(ProfileLocationButton("two.mbch").IsFocused);

        // Returning opens the window again when it was closed after the jump.
        await vm.NavigateToDiagnosticAsync(vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "two.mbch").Issue);
        Dispatcher.UIThread.RunJobs();
        list.Activate();
        list.FocusIssue(vm.ProfileDiagnosticIssues[0]);
        list.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(ProfileWindow(window));
        Assert.Empty(vm.ProfileDiagnostics.Rows);
        // A real platform activates the owner; the headless one leaves focus in the closed window.
        window.Activate();
        Find<TabItem>(window, i => i.Name == "FormTab").Focus();
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        for (int i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
        list = ProfileWindow(window)!;
        Assert.True(ProfileLocationButton("two.mbch").IsFocused);
        window.Close();
    });

    [Fact]
    public Task DiagnosticsTab_ListsOnlyTheSelectedFile() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"),
            Write("two.mbch", "ClassInfo\n{\n\tname \"two\"\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "one.mbch"));
        Dispatcher.UIThread.RunJobs();
        SelectEditorTab(window, "DiagnosticsTab");
        Assert.DoesNotContain(Find<DiagnosticsPane>(window).GetVisualDescendants().OfType<Button>(), b =>
            b.IsEffectivelyVisible && b.Content?.ToString() is ("Fix safe issues…" or "Undo batch fixes"));
        Assert.Single(vm.FileDiagnostics.Rows);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "two.mbch"));
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<TabItem>(window, t => t.Name == "DiagnosticsTab").IsVisible);
        window.Close();
    });

    [Fact]
    public Task ProfileDiagnostics_ReturnToAFilteredRow_BlamesTheFilterOnlyThen() => Run(async () =>
    {
        var (vm, window) = Open(Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var list = OpenProfileDiagnostics(window);
        async Task Return()
        {
            await vm.NavigateToDiagnosticAsync(vm.ProfileDiagnosticIssues.Single().Issue);
            Dispatcher.UIThread.RunJobs();
            Find<MainView>(window).ReturnToDiagnostics();
        }

        vm.ProfileDiagnostics.FilterText = "nothing";
        await Return();
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
        Assert.Contains("hidden by the filters", vm.StatusText);

        // The row is listed, but a disabled list cannot take focus.
        vm.ProfileDiagnostics.FilterText = "";
        vm.ShowTransientStatus("ready");
        await Return();
        Find<DiagnosticsPane>(list).IsEnabled = false;
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("hidden by the filters", vm.StatusText);
        window.Close();
    });

    [Fact]
    public Task ProfileDiagnostics_EscapeClosesAnOpenDropdownFirst() => Run(async () =>
    {
        var (vm, window) = Open(Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var list = OpenProfileDiagnostics(window);
        var severity = Find<ComboBox>(list);
        severity.Focus();
        Press(list, PhysicalKey.F4);
        Assert.True(severity.IsDropDownOpen);

        Press(list, PhysicalKey.Escape);
        Assert.False(severity.IsDropDownOpen);
        Assert.Same(list, ProfileWindow(window));

        list.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(ProfileWindow(window));
        window.Close();
    });

    [Fact]
    public Task ProfileDiagnostics_UndoButton_AppearsAfterABatchAndUndoesIt() => Run(async () =>
    {
        string text = "guard\n{\n\thealth 10\n\tzzzunknown 1\n}\n";
        var (vm, window) = Open(Write("a.npc", text));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await vm.RowChecks;
        var file = vm.Rows.Single().Entry.File;
        var list = OpenProfileDiagnostics(window);
        var undo = Find<Button>(list, b => b.Content?.ToString() == "Undo batch fixes");
        Assert.False(undo.IsVisible);

        await vm.ApplyBatchFixesAsync(await vm.CreateBatchFixPreviewAsync(), null, CancellationToken.None);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(text, file.CurrentText);
        Assert.True(undo.IsEffectivelyVisible);
        Assert.DoesNotContain(Find<TabControl>(window, t => t.Name == "EditorTabs").GetVisualDescendants().OfType<Button>(),
            b => b.IsEffectivelyVisible && b.Content?.ToString() == "Undo batch fixes");

        list.Activate();
        Assert.True(undo.Focus());
        Press(list, PhysicalKey.Enter);
        Assert.Equal(text, file.CurrentText);
        Assert.False(undo.IsVisible);
        window.Close();
    });

    [Fact]
    public Task ProfileDiagnostics_AreDisabledWhileTheMainWindowShowsADialog() => Run(async () =>
    {
        var (vm, window) = Open(Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var pane = Find<DiagnosticsPane>(OpenProfileDiagnostics(window));
        Assert.True(pane.IsEnabled);

        var dialog = new ShortcutsDialog();
        var shown = dialog.ShowDialog(window);
        Dispatcher.UIThread.RunJobs();
        Assert.False(pane.IsEnabled);

        dialog.Close();
        await shown;
        Dispatcher.UIThread.RunJobs();
        Assert.True(pane.IsEnabled);
        window.Close();
    });

    [Fact]
    public Task DiagnosticProfileReturn_AfterTheFix_DoesNotFocusAnotherFile() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("one.mbch", "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth abc\n}\n"),
            Write("two.mbch", "ClassInfo\n{\n\tname \"two\"\n\tmaxhealth abc\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "two.mbch"));
        OpenProfileDiagnostics(window);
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
        var list = OpenProfileDiagnostics(window);
        Assert.Equal(240, vm.ProfileDiagnostics.Rows.Count);
        int realized = list.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("locationButton"));
        Assert.InRange(realized, 1, 60);

        // The entry is already selected and every file reports the same location.
        var target = vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "f110.mbch");
        await vm.NavigateToDiagnosticAsync(target.Issue);
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();

        var focused = list.GetVisualDescendants().OfType<Button>().Single(b => b.IsFocused);
        Assert.Equal("f110.mbch", ((DiagnosticIssueProxy)focused.DataContext!).ProfileIssue!.File.FileName);

        string? FocusedFile() => (list.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsFocused)
            ?.DataContext as DiagnosticIssueProxy)?.ProfileIssue?.File.FileName;
        void FocusLocation(string file)
        {
            Assert.True(list.FocusIssue(vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == file)));
            Dispatcher.UIThread.RunJobs();
        }

        // Tab moves in order through rows that did not exist yet.
        var reached = new List<string?>();
        for (int i = 0; i < 9; i++)
        {
            Press(list, PhysicalKey.Tab);
            reached.Add(FocusedFile());
        }
        Assert.Equal(Enumerable.Range(111, 9).Select(i => $"f{i}.mbch"), reached);

        FocusLocation("f110.mbch");
        for (int i = 0; i < 12; i++) Press(list, PhysicalKey.Tab, RawInputModifiers.Shift);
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
