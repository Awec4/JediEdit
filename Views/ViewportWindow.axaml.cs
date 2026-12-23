using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using JediEdit.Rendering;

namespace JediEdit.Views;

public partial class ViewportWindow : Window
{
    public ViewportWindow()
    {
        InitializeComponent();
        RendererSelector.ItemsSource = Enum.GetValues<GameRenderer>();
        RendererSelector.SelectionChanged += (_, _) =>
        {
            if (RendererSelector.SelectedItem is not GameRenderer target) return;
            Viewport.Target = target;
            TargetInfo.Text = $"{target} shading   ·   {Viewport.GameShading} on the vertex-colour test scene";
        };
        RendererSelector.SelectedItem = Viewport.Target;
        // An unavailable graphics backend can prevent all GL callbacks.
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timeout.Tick += (_, _) =>
        {
            timeout.Stop();
            Status.Text = "No OpenGL frame yet. Check graphics support or reopen the preview.";
        };
        Viewport.StatusChanged += message =>
        {
            timeout.Stop();
            Status.Text = message;
        };
        Opened += (_, _) =>
        {
            if (Status.Text == "Starting OpenGL…") timeout.Start();
            Viewport.Focus();
        };
        Closed += (_, _) => timeout.Stop();
    }

    private void Reset(object? sender, RoutedEventArgs e) => Viewport.ResetCamera();
}
