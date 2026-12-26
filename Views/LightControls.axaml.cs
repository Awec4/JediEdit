using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JediEdit.Views;

/// <summary>Turns the preview light of a <see cref="PreviewViewport"/>. The files stay untouched.</summary>
public partial class LightControls : UserControl
{
    public static readonly StyledProperty<PreviewViewport?> ViewportProperty =
        AvaloniaProperty.Register<LightControls, PreviewViewport?>(nameof(Viewport));

    public PreviewViewport? Viewport
    {
        get => GetValue(ViewportProperty);
        set => SetValue(ViewportProperty, value);
    }

    public LightControls() => InitializeComponent();

    private void Reset(object? sender, RoutedEventArgs e)
    {
        Viewport?.ClearValue(PreviewViewport.LightYawProperty);
        Viewport?.ClearValue(PreviewViewport.LightPitchProperty);
    }
}
