using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class Ribbon : UserControl
{
    private ViewportWindow? _preview;

    private async void OnBrowseAssets(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && TopLevel.GetTopLevel(this) is Window owner)
            await new AssetBrowserDialog { DataContext = vm.CreateAssetBrowser() }.ShowDialog(owner);
    }

    private async void OnCompareChanges(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { SelectedRow: { } row } vm ||
            TopLevel.GetTopLevel(this) is not Window owner) return;
        vm.CommitPendingEditorEdits();
        await new ComparisonDialog(vm, row.Entry.File).ShowDialog(owner);
    }

    private void OpenViewport(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        if (_preview != null)
        {
            _preview.Activate();
            return;
        }

        _preview = new ViewportWindow();
        _preview.Closed += (_, _) => _preview = null;
        _preview.Show(owner);
    }

    public Ribbon()
    {
        InitializeComponent();
        Shortcuts.Describe(OpenFilesButton, ShortcutAction.OpenFiles);
        Shortcuts.Describe(OpenFolderButton, ShortcutAction.OpenFolder);
        Shortcuts.Describe(SaveButton, ShortcutAction.Save);
        Shortcuts.Describe(GlossaryButton, ShortcutAction.ShowGlossary);
        Shortcuts.Describe(ShortcutsButton, ShortcutAction.ShowShortcuts);
    }

    public void FocusFirst() => FirstButton.Focus(Avalonia.Input.NavigationMethod.Tab);

    private async void OnShowGlossary(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await GlossaryDialog.OpenAsync(this);

    private async void OnShowShortcuts(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window owner) await new ShortcutsDialog().ShowDialog(owner);
    }
}
