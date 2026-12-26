using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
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
}
