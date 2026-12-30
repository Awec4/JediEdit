using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public sealed partial class FieldNotesDialog : Window
{
    public FieldNotesDialog()
    {
        InitializeComponent();
        Opened += (_, _) => ReasonBox.Focus();
    }

    internal static Task OpenAsync(Control source, FieldViewModel? field = null) =>
        GetTopLevel(source) is Window { DataContext: MainViewModel vm } owner && vm.CreateFieldNotes(field) is { } notes
            ? new FieldNotesDialog { DataContext = notes }.ShowDialog(owner)
            : Task.CompletedTask;

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is FieldNotesViewModel notes && notes.Save()) Close();
    }

    private void OnAssign(object? sender, RoutedEventArgs e)
    {
        if (DataContext is FieldNotesViewModel notes && notes.Save(assign: true)) Close();
    }

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not FieldNotesViewModel { Selected: { } row } notes) return;
        var confirm = new ConfirmDialog { Message = $"Delete note for {row.Note.Target}?", Action = "Delete", IsDestructive = true };
        if (await confirm.ShowDialog<bool>(this) && notes.Delete()) Close();
    }

    private void OnDiscard(object? sender, RoutedEventArgs e)
    {
        if (DataContext is FieldNotesViewModel notes) notes.DiscardChanges();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
