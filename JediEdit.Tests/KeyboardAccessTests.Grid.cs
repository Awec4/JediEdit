using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task EntryThemeAndUnscoredGeneratorAreKeyboardReachable() => Run(async () =>
    {
        var (vm, window) = Open(Write("bot.jkb", "GeneralBotInfo\n{\n reflex 90\n}\n"));
        var button = Find<Button>(window, b => Equals(b.Content, "Entry themes"));
        button.Focus();
        Press(window, PhysicalKey.Enter);
        var content = Assert.IsType<ScrollViewer>(Assert.IsType<Flyout>(button.Flyout).Content);
        var choices = Find<ComboBox>(content);
        choices.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Duelist", vm.ThemeName);
        Press(window, PhysicalKey.Escape);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var dialog = new RandomizerDialog(vm, vm.Form!);
        dialog.Show(window);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find<TextBox>(dialog, box => box.Name == "CapInput").IsVisible);
        Assert.True(Find<TextBox>(dialog, box => box.Name == "SeedInput").IsFocused);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(dialog.IsVisible);
        window.Close();
    });

    [Fact]
    public Task CombinedFilters_SearchSelectAndRemoveWithKeyboard() => Run(() =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone),
            Write(SampleClasses.KnightFile, SampleClasses.Knight));
        var button = Find<Button>(window, b => Equals(b.Content, "More filters"));
        button.Focus();
        Press(window, PhysicalKey.Enter);
        var tabs = Assert.IsType<TabControl>(Assert.IsType<Flyout>(button.Flyout).Content);
        Assert.Equal(4, tabs.ItemCount);
        tabs.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var search = Find<TextBox>(tabs);
        search.SetCurrentValue(TextBox.TextProperty, "RON");
        Dispatcher.UIThread.RunJobs();
        var list = Find<ListBox>(tabs);
        Assert.Equal(1, list.ItemCount);
        Find<ListBoxItem>(list).Focus();
        Press(window, PhysicalKey.Space);
        Assert.Equal("drone", Assert.Single(vm.Rows).Model);
        Press(window, PhysicalKey.Escape);
        Find<Button>(window, b => AutomationProperties.GetName(b) == "Remove Model: drone").Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal(2, vm.Rows.Count);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task GridColumns_ProfileSwitchRestoresTemplateVisibilityAndOrder() => Run(() =>
    {
        var path = Write(SampleClasses.DroneFile, SampleClasses.Drone);
        var (vm, window) = Open(path);
        var profile = vm.GridProfile!;
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        var grid = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        string[] Ids() => grid.Columns.Select(c => ((EntryColumnHeader)c.Header!).Id).ToArray();
        var defaults = Ids();
        Assert.Contains("field:model", defaults);
        vm.SetColumnLayout(".mbch", new() { Order = defaults.Reverse().ToList(), Hidden = ["field:model", "name"] });
        vm.SetActiveProfile(TestApp.LoadLoose(path));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(defaults, Ids());
        vm.SetActiveProfile(profile);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(defaults.Reverse().Where(id => id != "field:model"), Ids());
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task GridColumns_KeyboardMovesHidesSortedColumnAndResets() => Run(() =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name a\n"), Write("b.mbch", SampleClasses.Drone));
        var grid = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        var sort = Find<Button>(window, b => b.Name == "SortButton");
        var columns = Find<Button>(window, b => b.Name == "ColumnsButton");
        sort.Focus();
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Sort by, Type, ascending", AutomationProperties.GetName(sort));
        columns.Focus();
        Press(window, PhysicalKey.Enter);
        void Focus(string name)
        {
            for (int i = 0; i < 20; i++)
            {
                if (window.FocusManager!.GetFocusedElement() is Control control &&
                    (AutomationProperties.GetName(control) == name || control is Button { Content: string s } && s == name))
                    return;
                Press(window, PhysicalKey.Tab);
            }
            Assert.Fail($"Could not tab to {name}");
        }
        Focus("Move right, Name");
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Type", grid.Columns[0].Header!.ToString());
        Focus("Move left, Name");
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Name", grid.Columns[0].Header!.ToString());
        Focus("Type");
        Press(window, PhysicalKey.Space);
        Assert.DoesNotContain(grid.Columns, c => c.Header!.ToString() == "Type");
        Assert.Equal("Sort by, Type, ascending, hidden", AutomationProperties.GetName(sort));
        Focus("Reset");
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Type", grid.Columns[1].Header!.ToString());
        Assert.Equal("Sort by, Type, ascending", AutomationProperties.GetName(sort));
        Assert.Empty(vm.ActiveProfileSettings!.ColumnLayouts);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task GridColumns_HeaderDragPersistsAcrossTabSwitch() => Run(() =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name a\n"));
        window.Width = 1900;
        Dispatcher.UIThread.RunJobs();
        var type = Find<DataGridColumnHeader>(window, h => h.Content?.ToString() == "Type");
        var origin = Find<DataGridColumnHeader>(window, h => h.Content?.ToString() == "Origin");
        var start = type.TranslatePoint(new Point(20, 12), window)!.Value;
        var end = origin.TranslatePoint(new Point(origin.Bounds.Width - 12, 12), window)!.Value;
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(10, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("origin", vm.ActiveProfileSettings!.ColumnLayouts["all"].Order[1]);
        Assert.Empty(vm.Settings.GridColumnWidths);
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Last();
        vm.SelectedFileTypeTab = vm.FileTypeTabs.First();
        Dispatcher.UIThread.RunJobs();
        var grid = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        Assert.Equal("Origin", grid.Columns[1].Header!.ToString());
        DragHeaderEdge(window, "Origin", 30);
        Assert.Contains("origin", vm.Settings.GridColumnWidths["all"].Keys);
        window.Close();
        return Task.CompletedTask;
    });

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
        void CheckName(string arrow)
        {
            var header = Find<DataGridColumnHeader>(window, h => h.Content?.ToString() == "Name");
            Assert.Contains(header.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == arrow);
        }
        CheckName("↑");
        Assert.Equal("Sort by, Name, ascending", AutomationProperties.GetName(button));

        button.Focus();
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.ArrowUp);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["c", "b", "a"], vm.Rows.Select(r => r.DisplayName[..1]));
        CheckName("↓");
        Assert.Equal("Sort by, Name, descending", AutomationProperties.GetName(button));
        Assert.Same(selected, vm.SelectedRow);
        Assert.False(vm.HasUnsavedChanges);

        vm.FilterText = "a";
        Dispatcher.UIThread.RunJobs();
        CheckName("");
        Assert.Equal("Sort by, not sorted", AutomationProperties.GetName(button));
        window.Close();
    });

    [Fact]
    public Task SortMenu_DistinguishesMatchingTemplateAndBuiltInTitles() => Run(() =>
    {
        var (vm, window) = Open(Write(SampleClasses.DroneFile, SampleClasses.Drone),
            Write(SampleClasses.KnightFile, SampleClasses.Knight));
        var classes = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        vm.SelectedFileTypeTab = classes;
        vm.ActiveGridColumns.Single(c => c.Field == "model").Header = "Origin";
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "all");
        vm.SelectedFileTypeTab = classes;
        Dispatcher.UIThread.RunJobs();

        var grid = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        var headers = grid.Columns.Select(c => (EntryColumnHeader)c.Header!).ToList();
        Assert.Equal(2, headers.Count(h => h.Title == "Origin"));
        Find<Button>(window, b => b.Name == "SortButton").Focus();
        Press(window, PhysicalKey.Enter);
        foreach (var _ in headers.TakeWhile(h => h.Id != "origin")) Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("origin", Assert.Single(headers.Where(h => h.Ascending == true)).Id);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task DuplicatesHeader_SortsWhenClicked() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("a.mbtc", "name \"same\"\r\n"), Write("b.mbtc", "name \"b\"\r\n"), Write("c.mbtc", "name \"same\"\r\n"));
        window.Width = 1800;
        Dispatcher.UIThread.RunJobs();
        var header = Find<DataGridColumnHeader>(window, h => h.Content?.ToString() == "Duplicates");
        Click();
        Assert.Equal("Duplicates, ascending", AutomationProperties.GetName(header));
        Assert.Equal([false, true, true], vm.Rows.Select(r => r.HasDuplicates));
        Click();
        Assert.Equal("Duplicates, descending", AutomationProperties.GetName(header));
        Assert.Equal([true, true, false], vm.Rows.Select(r => r.HasDuplicates));

        var button = Find<Button>(window, b => b.Name == "SortButton");
        await vm.ShowRelatedAsync(vm.Rows[0]);
        Assert.Equal("Sort by, not sorted", AutomationProperties.GetName(button));
        Dispatcher.UIThread.RunJobs();
        header = Find<DataGridColumnHeader>(window, h => h.Content?.ToString() == "Name");
        Click();
        Assert.Equal("Sort by, Name, ascending", AutomationProperties.GetName(button));
        await vm.ClearRelatedAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Sort by, Duplicates, descending", AutomationProperties.GetName(button));
        Assert.False(vm.HasUnsavedChanges);

        vm.ApplyEditorText(vm.Editor.Text + "// edit\r\n");
        Assert.True(vm.HasUnsavedChanges);
        Assert.Equal("Sort by, not sorted", AutomationProperties.GetName(button));
        vm.RevertAllUnsavedChanges();
        window.Close();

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
        Assert.Equal("a, .mbtc, warnings", AccessibleName(announcer));

        grid.Focus();
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("b, .mbtc, major issue, 1 error", AccessibleName(announcer));
        Assert.Equal("b, .mbtc, major issue, 1 error", AccessibleHelp(grid));

        Press(window, PhysicalKey.ArrowUp);
        vm.ApplyEditorText(vm.Editor.Text!.Replace("\"x\"", "\"y\""));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("a, .mbtc, edited, warnings", AccessibleName(announcer));
        Assert.Contains("a, .mbtc, edited, warnings", window.GetVisualDescendants().OfType<DataGridRow>().Select(AccessibleName));
        window.Hide();
    });

    private static DataGridColumn GridColumnOf(DataGrid grid, string header) =>
        grid.Columns.Single(c => c.Header?.ToString() == header);

    [Fact]
    public Task GridColumnWidths_ApplyPerFileType_AndResizingPersists() => Run(async () =>
    {
        var (vm, window) = Open(
            Write(SampleClasses.DroneFile, SampleClasses.Drone),
            Write("grid_team.mbtc", "name \"grid_team\"\nClasses\n{\n\tclass1 \"Drone\"\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbch"));
        Dispatcher.UIThread.RunJobs();

        vm.Settings.GridColumnWidths[".mbch"] = new() { ["origin"] = 260, ["field:model"] = 240 };
        vm.Settings.GridColumnWidths[".mbtc"] = new() { ["origin"] = 150 };
        vm.Settings.GridColumnWidths["all"] = new() { ["origin"] = 190 };

        var entries = Find<DataGrid>(window, g => g.Name == "EntriesGrid");
        void SelectFileType(string id)
        {
            vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == id);
            Dispatcher.UIThread.RunJobs();
        }

        SelectFileType(".mbch");
        Assert.Equal(260.0, GridColumnOf(entries, "Origin").ActualWidth);
        Assert.Equal(240.0, GridColumnOf(entries, "Model").ActualWidth);
        var issues = GridColumnOf(entries, "Issues"); // never resized: measured width
        Assert.Equal(issues.Width.Value, issues.ActualWidth);
        Assert.True(issues.ActualWidth > 0);

        var sort = Find<Button>(window, b => b.Name == "SortButton");
        sort.Focus();
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Sort by, Name, ascending", AutomationProperties.GetName(sort));
        SelectFileType(".mbtc");
        Assert.Equal("Sort by, not sorted", AutomationProperties.GetName(sort));
        Assert.Equal(150.0, GridColumnOf(entries, "Origin").ActualWidth);

        // "all" uses its own bucket.
        SelectFileType("all");
        Assert.Equal(190.0, GridColumnOf(entries, "Origin").ActualWidth);

        // Resizing under .mbch persists and is reapplied when the type is reopened.
        SelectFileType(".mbch");
        entries.ScrollIntoView(null, GridColumnOf(entries, "Origin"));
        Dispatcher.UIThread.RunJobs();
        DragHeaderEdge(window, "Origin", 50);
        Assert.Equal(310.0, GridColumnOf(entries, "Origin").ActualWidth);

        SelectFileType(".mbtc");
        Assert.Equal(310.0, vm.Settings.GridColumnWidths[".mbch"]["origin"]);

        SelectFileType(".mbch");
        Assert.Equal(310.0, GridColumnOf(entries, "Origin").ActualWidth);
        window.Close();
    });

    /// <summary>Drags the right edge of a column header in two steps, or the left
    /// edge of the header after it.</summary>
    private static void DragHeaderEdge(Window window, string header, double by, bool fromNext = false)
    {
        var headers = window.GetVisualDescendants().OfType<DataGridColumnHeader>()
            .Where(h => h.IsVisible && h.Content != null).OrderBy(h => h.Bounds.X).ToList();
        int index = headers.FindIndex(h => h.Content!.ToString() == header);
        var target = headers[fromNext ? index + 1 : index];
        var start = target.TranslatePoint(new Point(fromNext ? 2 : target.Bounds.Width - 2, 10), window)!.Value;
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(by / 2, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(start + new Point(by, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(start + new Point(by, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task GridColumns_HeaderEdgeDrag_ResizesAndStoresOncePerDrag() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch", "ClassInfo\n{\n\tname \"x\"\n}\n"), Write("b.mbtc", "name \"g\"\n"));
        window.Width = 1900;
        await vm.TrySelectRowAsync(vm.Rows.First());
        Dispatcher.UIThread.RunJobs();
        var entries = Find<DataGrid>(window, d => d.Name == "EntriesGrid");
        double Width(string header) => GridColumnOf(entries, header).ActualWidth;
        var order = vm.Rows.ToList();

        double type = Width("Type"), origin = Width("Origin"), name = Width("Name");
        DragHeaderEdge(window, "Name", 0);
        Assert.Empty(vm.Settings.GridColumnWidths); // a click on the edge resizes nothing

        DragHeaderEdge(window, "Type", 40);
        Assert.Equal(type + 40, Width("Type"));
        Assert.Equal(origin, Width("Origin"));
        DragHeaderEdge(window, "Type", -30);
        Assert.Equal(type + 10, Width("Type"));
        DragHeaderEdge(window, "Type", 20, fromNext: true);
        Assert.Equal(type + 30, Width("Type"));

        name = Width("Name");
        DragHeaderEdge(window, "Name", -60);
        Assert.Equal(Math.Round(name - 60), Width("Name"));

        var stored = vm.Settings.GridColumnWidths["all"];
        Assert.Equal(type + 30, stored["type"]);
        Assert.Equal(Math.Round(name - 60), stored["name"]);
        Assert.Equal(2, stored.Count);
        Assert.Equal(order, vm.Rows); // resizing does not sort
        window.Close();
    });

    [Fact]
    public Task GridMeasuresOnlyUnsavedWidthsUntilSaturatedAndClearsOnProfileChange() => Run(() =>
    {
        var vm = TestApp.CreateViewModel();
        var grid = new Views.EntryGrid { DataContext = vm };
        string longText = new('W', 500);
        var first = Write("a.mbch", $"ClassInfo\n{{\n name A\n model {longText}\n}}\n");
        var last = Write("b.mbch", "ClassInfo\n{\n name B\n model neverMeasured\n}\n");
        vm.Settings.GridColumnWidths[".mbch"] = new() { ["origin"] = 260, ["field:model"] = 240 };
        vm.Open(first, last);
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        int ModelMeasurements() => grid.MeasuredWidths.Keys.Count(t => t == "Model" || t == longText || t == "neverMeasured");
        Assert.Equal(0, ModelMeasurements());
        vm.Settings.GridColumnWidths.Clear();
        var settings = new Models.Game.ProfileSettings();
        Models.Game.GameProfile Reload(params string[] paths)
        {
            var profile = new Models.Game.GameProfile(settings);
            new Services.FileService().LoadLooseFiles(profile, paths);
            return profile;
        }
        for (int i = 0; i < 10; i++)
        {
            vm.SetActiveProfile(Reload(first, last));
            Assert.Equal(longText, vm.Rows[0].Model);
            Assert.Contains("Model", grid.MeasuredWidths.Keys);
            Assert.Equal(1, ModelMeasurements());
            var entries = grid.FindControl<DataGrid>("EntriesGrid")!;
            Assert.Equal(300, GridColumnOf(entries, "Model").Width.Value);
            vm.SetActiveProfile(Reload(last));
            Assert.Equal(2, ModelMeasurements());
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task FailedRowInstallationDoesNotSuppressLaterColumnChanges() => Run(() =>
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(Write(SampleClasses.DroneFile, SampleClasses.Drone));
        vm.FilterText = "no matching rows";
        var grid = new Views.EntryGrid { DataContext = vm };
        static void Fail() => throw new InvalidOperationException("Interrupted replacement");
        int completed = 0;
        vm.RowsReplaced += () => completed++;
        vm.RowsReplacing += Fail;
        Assert.Throws<InvalidOperationException>(vm.RebuildRows);
        vm.RowsReplacing -= Fail;
        Assert.Equal(1, completed);

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");
        Assert.Contains("Model", grid.MeasuredWidths.Keys);
        return Task.CompletedTask;
    });
}
