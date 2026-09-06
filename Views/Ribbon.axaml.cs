using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class Ribbon : UserControl
{
    public Ribbon()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        InteractionHelper.GetTopLevelProvider = () => TopLevel.GetTopLevel(this);
    }
}