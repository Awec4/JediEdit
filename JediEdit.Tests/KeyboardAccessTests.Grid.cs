using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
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
}
