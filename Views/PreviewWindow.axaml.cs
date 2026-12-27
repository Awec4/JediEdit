using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia.Controls;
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
    }

    public PreviewWindow(SelectionPreviewViewModel selection) : this()
    {
        _selection = selection;
        Header.IsVisible = true;
        Pin.IsCheckedChanged += (_, _) => Follow();
        selection.PropertyChanged += OnSelectionChanged;
        Closed += (_, _) =>
        {
            selection.PropertyChanged -= OnSelectionChanged;
            selection.WindowOpen = false;
        };
        selection.WindowOpen = true;
        Follow();
    }

    public Task Loading => Pane.Loading;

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
