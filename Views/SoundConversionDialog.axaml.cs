using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JediEdit.Views;

/// <summary>Reviews a converted sound. Returns true to stage it.</summary>
public sealed partial class SoundConversionDialog : Window
{
    public SoundConversionDialog()
    {
        InitializeComponent();
        Opened += (_, _) => Format.Focus();
    }

    private void OnStage(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
