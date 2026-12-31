using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>The preview in its own window. It follows the selection until it is pinned.</summary>
public partial class PreviewWindow : Window
{
    private readonly SelectionPreviewViewModel? _selection;

    /// <summary>Needed by the XAML loader. Shows nothing until its pane gets content.</summary>
    public PreviewWindow()
    {
        InitializeComponent();
        OnTop.IsCheckedChanged += (_, _) =>
        {
            try { Topmost = OnTop.IsChecked == true; }
            catch (System.NotSupportedException)
            {
                OnTop.IsEnabled = false;
                ToolTip.SetTip(OnTop, "This window manager does not support always on top.");
            }
        };
        Opened += (_, _) => Pane.FocusView();
        Closed += (_, _) => Pane.CancelLoading();
        KeyDown += (_, e) =>
        {
            // An open dropdown consumes Escape first.
            if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            Close();
        };
    }

    private readonly Grid? _area;
    private readonly Panel? _host;
    private readonly PreviewViewport? _viewport;
    private bool Detached => Pane.ModelSlot.IsVisible;

    public PreviewWindow(SelectionPreviewViewModel selection, Grid? area = null, Panel? host = null,
        PreviewViewport? viewport = null) : this()
    {
        _selection = selection;
        Pane.Navigation = selection;
        (_area, _host, _viewport) = (area, host, viewport);
        Opened += (_, _) => { if (Detached) _viewport?.Focus(); };
        Header.IsVisible = true;
        Pin.IsCheckedChanged += (_, _) =>
        {
            selection.ModelPinned = Detached && Pin.IsChecked == true;
            Follow();
        };
        selection.Models.PropertyChanged += OnSelectionChanged;
        selection.PropertyChanged += OnSelectionChanged;
        selection.ProfileChanged += ClearProfile;
        selection.MaterialsChanged += RefreshMaterials;
        Closed += (_, _) =>
        {
            selection.Models.PropertyChanged -= OnSelectionChanged;
            selection.PropertyChanged -= OnSelectionChanged;
            selection.ProfileChanged -= ClearProfile;
            selection.MaterialsChanged -= RefreshMaterials;
            selection.WindowOpen = false;
            selection.ModelPinned = false;
            MoveModel(false);
        };
        selection.WindowOpen = true;
        Follow();
    }

    public Task Loading => Detached ? _selection!.Models.Loading : Pane.Loading;

    private void MoveModel(bool detach)
    {
        if (_area == null || _host == null || Detached == detach) return;
        // Move the live control so the same camera, playback clock and pose have one owner.
        if (detach)
        {
            _area.DataContext = _host.DataContext;
            _host.Children.Remove(_area);
            Pane.ModelSlot.Children.Add(_area);
            Pane.Preview = new(Message: "");
            Pane.Message.IsVisible = false;
        }
        else
        {
            Pane.ModelSlot.Children.Remove(_area);
            _host.Children.Add(_area);
            _area.ClearValue(DataContextProperty);
        }
        Pane.ModelSlot.IsVisible = detach;
        _selection!.ModelDetached = detach;
    }

    private void ClearProfile()
    {
        Pin.IsChecked = false;
        MoveModel(false);
        Pane.CancelLoading();
        Pane.Preview = new(Message: "Select a material or effect to preview it.");
        PreviewName.Text = "";
        Title = "JediEdit · Preview";
    }

    private void RefreshMaterials()
    {
        // Pin freezes the effect definition. Its shader dependencies still come from the live profile.
        if (Pane.Preview?.Effect is { } effect)
            Pane.RefreshEffect(effect);
    }

    private void OnSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SelectionPreviewViewModel.Content) or nameof(SelectionPreviewViewModel.ShowModels)
            or nameof(ModelPreviewViewModel.Path)) Follow();
    }

    private void Follow()
    {
        if (Pin.IsChecked == true || _selection == null) return;
        if (_area != null && _selection.ShowModels && (_selection.Models.Path.Length > 0 ||
            _selection.BrowseModels || Pane.Preview == null || Detached))
        {
            MoveModel(true);
            PreviewName.Text = _selection.Models.Path.Length == 0 ? "Browse models" : _selection.Models.Path;
            Title = $"JediEdit · {PreviewName.Text}";
            return;
        }
        if (_selection.Content is not { } content || _selection.ShowModels) return;
        MoveModel(false);
        Pane.Preview = content;
        PreviewName.Text = content.Effect?.Name ?? content.Material?.Material.Name ?? "Nothing to preview";
        Title = $"JediEdit · {PreviewName.Text}";
    }
}
