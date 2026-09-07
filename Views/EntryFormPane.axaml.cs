using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>
/// Template-driven form pane (plan §M2). The whole panel commits pending field
/// edits on focus loss so users can tab between fields and the grid.
/// </summary>
public partial class EntryFormPane : UserControl
{
    public EntryFormPane()
    {
        InitializeComponent();
        AddHandler(LostFocusEvent, OnFormLostFocus, RoutingStrategies.Bubble);
        RegenerateButton.Click += OnRegenerateDescription;
    }

    private void OnFormLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EntryFormViewModel vm)
        {
            vm.Commit();
        }
    }

    private void OnRegenerateDescription(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EntryFormViewModel vm)
        {
            vm.Commit();
            vm.RegenerateDescription();
        }
    }
}
