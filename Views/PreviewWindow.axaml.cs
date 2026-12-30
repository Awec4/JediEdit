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

    public PreviewWindow(SelectionPreviewViewModel selection) : this()
    {
        _selection = selection;
        Header.IsVisible = true;
        Pin.IsCheckedChanged += (_, _) => Follow();
        selection.PropertyChanged += OnSelectionChanged;
        selection.ProfileChanged += ClearProfile;
        selection.MaterialsChanged += RefreshMaterials;
        Closed += (_, _) =>
        {
            selection.PropertyChanged -= OnSelectionChanged;
            selection.ProfileChanged -= ClearProfile;
            selection.MaterialsChanged -= RefreshMaterials;
            selection.WindowOpen = false;
        };
        selection.WindowOpen = true;
        Follow();
    }

    public Task Loading => Pane.Loading;

    private void ClearProfile()
    {
        Pin.IsChecked = false;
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
        if (e.PropertyName == nameof(SelectionPreviewViewModel.Content)) Follow();
    }

    private void Follow()
    {
        // Rows without a player leave the last effect or material playing.
        if (Pin.IsChecked == true || _selection?.Content is not { } content) return;
        Pane.Preview = content;
        PreviewName.Text = content.Effect?.Name ?? content.Material?.Material.Name ?? "Nothing to preview";
        Title = $"JediEdit · {PreviewName.Text}";
    }
}
