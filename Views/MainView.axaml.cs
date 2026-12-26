using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
        ModelViewport.StatusChanged += status => ModelBackend.Text = status;
        ModelRenderer.ItemsSource = System.Enum.GetValues<GameRenderer>();
        ModelRenderer.SelectedItem = ModelViewport.Target;
        ModelRenderer.SelectionChanged += (_, _) =>
        {
            if (ModelRenderer.SelectedItem is GameRenderer target) ModelViewport.Target = target;
        };
        // Bubbling lets an open dropdown or menu consume Escape first.
        AddHandler(KeyDownEvent, OnRelatedEscape, RoutingStrategies.Bubble);
        DataContextChanged += (_, _) => HookViewModel();
        HookViewModel();
    }

    public bool IsFileListFocused => FileList.IsKeyboardFocusWithin;
    public bool IsEditorFocused => EditorTabs.IsKeyboardFocusWithin;

    public async Task FocusFilterAsync()
    {
        if (_vm is { IsShowingRelated: true }) await _vm.ClearRelatedAsync();
        FileList.UpdateLayout();
        FileList.FocusFilter();
    }

    public void FocusFileList() => FileList.FocusList();

    public void FocusEditor() => (EditorTabs.SelectedItem as TabItem)?.Focus(NavigationMethod.Tab);

    public void ShowTab(ShortcutAction action)
    {
        var tab = action switch
        {
            ShortcutAction.FormTab => FormTab,
            ShortcutAction.RawTab => RawTab,
            ShortcutAction.ModelTab => ModelTab,
            ShortcutAction.DiagnosticsTab => DiagnosticsTab,
            ShortcutAction.ReferencesTab => ReferencesTab,
            _ => DuplicatesTab
        };
        // Moving focus first commits the field being left, which can hide a tab.
        if (tab.IsVisible) tab.Focus(NavigationMethod.Tab);
        if (tab.IsVisible) EditorTabs.SelectedItem = tab;
        else _vm?.ShowTransientStatus($"The {tab.Header} tab is not available for this file.");
    }

    private async void EditVehicle(object? sender, RoutedEventArgs e)
    {
        if (_vm == null || TopLevel.GetTopLevel(this) is not Window owner || sender is not Button button) return;
        button.IsEnabled = false;
        try
        {
            var edit = await _vm.ModelPreview.OpenEditorAsync();
            await new VehicleEditorWindow { DataContext = new VehicleEditorViewModel(edit) }.ShowDialog(owner);
        }
        catch (System.Exception ex)
        {
            await new ConfirmDialog { Title = "Cannot edit vehicle", Message = ex.Message, IsNotice = true }.ShowDialog(owner);
        }
        finally { button.IsEnabled = true; }
    }

    private void ResetModelCamera(object? sender, RoutedEventArgs e) => ModelViewport.ResetCamera();

    private void OnShowDuplicates(object? sender, RoutedEventArgs e) => _vm?.ShowAllDuplicates();

    private async void OnRelatedEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _vm is { IsShowingRelated: true, IsBusy: false })
        {
            e.Handled = true;
            await _vm.ClearRelatedAsync();
        }
    }

    private async void OnAssetRequested(AssetSource source)
    {
        if (_vm != null && TopLevel.GetTopLevel(this) is Window owner)
            await new AssetBrowserDialog { DataContext = _vm.CreateAssetBrowser(source) }.ShowDialog(owner);
    }

    private void HookViewModel()
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.AssetRequested -= OnAssetRequested;
        }

        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.AssetRequested += OnAssetRequested;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ShowFormTab) ||
            e.PropertyName == nameof(MainViewModel.ShowDiagnosticsTab) ||
            e.PropertyName == nameof(MainViewModel.ShowDuplicatesTab) ||
            e.PropertyName == nameof(MainViewModel.ShowReferencesTab))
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
