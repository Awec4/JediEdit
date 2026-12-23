using Avalonia.Controls;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class Ribbon : UserControl
{
    private ViewportWindow? _preview;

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
    }
}
