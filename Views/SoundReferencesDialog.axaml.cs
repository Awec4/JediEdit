using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>Lists sound references. Returns the use to open, or null.</summary>
public sealed partial class SoundReferencesDialog : Window
{
    public SoundReferencesDialog()
    {
        InitializeComponent();
        Opened += (_, _) => Shown.Focus();
    }

    private void Go()
    {
        if (DataContext is SoundReferencesViewModel { CanGo: true } sounds) Close(sounds.Current);
    }

    private void OnGo(object? sender, RoutedEventArgs e) => Go();

    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Go();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
