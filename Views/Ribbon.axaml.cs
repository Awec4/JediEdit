using System.Linq;
using Avalonia.Automation;
using Avalonia.Controls;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class Ribbon : UserControl
{
    private void OnConflict(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => OpenChecks(true);
    private void OnPins(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => OpenChecks(false);

    private async void OpenChecks(bool search)
    {
        if (DataContext is not MainViewModel { GridProfile: not null } main || TopLevel.GetTopLevel(this) is not Window owner) return;
        if (search && (main.HasUnsavedChanges || main.HasPendingEditorEdits))
        {
            main.ShowTransientStatus("Save or revert unsaved edits before starting a conflict search.");
            return;
        }
        if (!search) main.CommitPendingEditorEdits();
        await new AssetChecksDialog(main, search).ShowDialog(owner);
    }

    private async void OnExportPackage(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        vm.CommitPendingEditorEdits();
        if (vm.SelectedRow?.Entry.File is not { } file) return;
        var dialog = new PackageDialog(vm, file);
        if (await dialog.ShowDialog<PackageBundle?>(owner) is { } preview)
            await vm.ExportPackageAsync(preview);
    }

    private async void OnBrowseAssets(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && TopLevel.GetTopLevel(this) is Window owner)
            await AssetBrowserDialog.OpenAsync(vm, owner);
    }

    private void OnShowProfileDiagnostics(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        (TopLevel.GetTopLevel(this) as MainWindow)?.Main.ShowProfileDiagnostics();

    private async void OnComparePk3s(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && TopLevel.GetTopLevel(this) is Window owner)
            await Pk3ComparisonDialog.OpenAsync(vm, owner);
    }

    private async void OnCompareChanges(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { SelectedRow: { } row } vm ||
            TopLevel.GetTopLevel(this) is not Window owner) return;
        vm.CommitPendingEditorEdits();
        await new ComparisonDialog(vm, row.Entry.File).ShowDialog(owner);
    }

    public Ribbon()
    {
        InitializeComponent();
        Shortcuts.Describe(OpenFilesButton, ShortcutAction.OpenFiles);
        Shortcuts.Describe(OpenFolderButton, ShortcutAction.OpenFolder);
        Shortcuts.Describe(SaveButton, ShortcutAction.Save);
        // The menu shows the keys itself, and a tooltip would cover the next item.
        Shortcuts.Describe(GlossaryItem, ShortcutAction.ShowGlossary, tooltip: false);
        Shortcuts.Describe(ShortcutsItem, ShortcutAction.ShowShortcuts, tooltip: false);
        // Undo and Redo keep their dynamic tooltips (what will be undone);
        // only the accelerator keys come from the shortcut list.
        AutomationProperties.SetAcceleratorKey(UndoButton,
            Shortcuts.All.Single(s => s.Action == ShortcutAction.Undo).DisplayKeys);
        AutomationProperties.SetAcceleratorKey(RedoButton,
            Shortcuts.All.Single(s => s.Action == ShortcutAction.Redo).DisplayKeys);
    }

    public void FocusFirst() => FirstButton.Focus(Avalonia.Input.NavigationMethod.Tab);

    private async void OnShowFieldNotes(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await FieldNotesDialog.OpenAsync(this);

    private async void OnShowGlossary(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await GlossaryDialog.OpenAsync(this);

    private async void OnShowShortcuts(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner) await new ShortcutsDialog().ShowDialog(owner);
    }
}
