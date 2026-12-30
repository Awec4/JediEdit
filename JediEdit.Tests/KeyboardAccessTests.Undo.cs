using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.Views;

namespace JediEdit.Tests;

/// <summary>AUD-18 from the keyboard: Ctrl+Z and Ctrl+Y act on the selected
/// file's history, except while a text box has focus, where the text box's
/// own undo comes first. The ribbon buttons say what will be undone.</summary>
public sealed partial class KeyboardAccessTests
{
    private const string UndoClassText = "ClassInfo\n{\n\tname \"one\"\n\tmaxhealth 100\n}\n";

    [Fact]
    public Task UndoRedo_ShortcutsActOnTheSelectedFile() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch", UndoClassText));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var file = vm.SelectedRow!.Entry.File;
        var form = vm.Form!;
        form.Field("maxhealth").Value = "120";
        form.Commit();
        Assert.True(file.HasPendingEdits);

        var undoButton = Find<Button>(window, b => b.Name == "UndoButton");
        Assert.True(undoButton.IsEnabled);
        Assert.Contains("Maximum Health", AutomationProperties.GetName(undoButton) ?? string.Empty);

        ((MainWindow)window).Main.FocusFileList();
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(UndoClassText, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.False(undoButton.IsEnabled,
            $"CanUndo={vm.CanUndo}, CanExecute={((System.Windows.Input.ICommand)vm.UndoCommand).CanExecute(null)}");

        Press(window, PhysicalKey.Y, RawInputModifiers.Control);
        Assert.Contains("120", file.CurrentText);
        Assert.True(file.HasPendingEdits);
        Assert.True(undoButton.IsEnabled);
        window.Close();
    });

    [Fact]
    public Task Undo_InATextBox_LeavesTheFileHistoryAlone() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch", UndoClassText));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var file = vm.SelectedRow!.Entry.File;
        var form = vm.Form!;
        form.Field("maxhealth").Value = "120";
        form.Commit();
        Assert.True(vm.CanUndo);
        Dispatcher.UIThread.RunJobs();

        var boxes = window.GetVisualDescendants().OfType<TextBox>().ToList();
        var box = boxes.FirstOrDefault(b => AutomationProperties.GetName(b) == "Name");
        Assert.True(box != null,
            "Text boxes: " + string.Join("; ", boxes.Select(b => $"[{AutomationProperties.GetName(b)}]={b.Text}")));
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsFocused);

        Press(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.True(file.HasPendingEdits);
        Assert.Contains("120", file.CurrentText);

        ((MainWindow)window).Main.FocusFileList();
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(UndoClassText, file.CurrentText);
        window.Close();
    });
}
