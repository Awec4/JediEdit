using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class GlossaryDialog : Window
{
    public GlossaryDialog()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            if (DataContext is GlossaryViewModel { HasTarget: true, Selected: not null }) FocusSelected();
            else Search.Focus();
        };
        Search.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            FocusSelected();
        };
    }

    /// <summary>Opens the glossary over the main window that contains <paramref name="source"/>.</summary>
    public static Task OpenAsync(Control source, GlossaryTarget? target = null) =>
        GetTopLevel(source) is Window { DataContext: MainViewModel vm } owner
            ? new GlossaryDialog { DataContext = vm.CreateGlossary(target) }.ShowDialog(owner)
            : Task.CompletedTask;

    /// <summary>The value or field that a control in the form edits.</summary>
    public static GlossaryTarget? TargetOf(object? source)
    {
        object? item = null;
        for (var current = source as Avalonia.StyledElement; current != null; current = current.Parent)
        {
            if (current.DataContext is FieldViewModel field) return field.GlossaryTargetFor(item);
            item ??= current.DataContext;
        }

        return null;
    }

    private void FocusSelected()
    {
        if (Entries.SelectedItem is not { } selected) return;
        Entries.ScrollIntoView(selected);
        Entries.UpdateLayout();
        (Entries.ContainerFromItem(selected) ?? Entries).Focus(NavigationMethod.Directional);
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
