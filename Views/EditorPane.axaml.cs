using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class EditorPane : UserControl
{
    public EditorPane()
    {
        InitializeComponent();
        EditorBox.LostFocus += OnEditorLostFocus;
    }

    private void OnEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.ApplyEditorText(EditorBox.Text);
        }
    }
}
