using Avalonia.Controls;
using Avalonia.Interactivity;

namespace JediEdit.Views;

public partial class ShortcutsDialog : Window
{
    public ShortcutsDialog()
    {
        InitializeComponent();
        List.SelectedIndex = 0;
        Opened += (_, _) => (List.ContainerFromIndex(0) ?? List).Focus();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
