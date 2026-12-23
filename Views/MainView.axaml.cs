using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HookViewModel();
        HookViewModel();
    }

    private void HookViewModel()
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ShowFormTab) ||
            e.PropertyName == nameof(MainViewModel.ShowDiagnosticsTab))
        {
            Dispatcher.UIThread.Post(EnsureVisibleTabSelected, DispatcherPriority.Background);
        }
    }

    private void EnsureVisibleTabSelected()
    {
        if (EditorTabs.SelectedItem is TabItem selected && selected.IsVisible)
        {
            return;
        }

        if (RawTab.IsVisible)
        {
            EditorTabs.SelectedItem = RawTab;
        }
        else if (FormTab.IsVisible)
        {
            EditorTabs.SelectedItem = FormTab;
        }
    }
}
