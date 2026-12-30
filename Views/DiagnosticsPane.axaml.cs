using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Views;

public partial class DiagnosticsPane : UserControl
{
    public DiagnosticsPane()
    {
        InitializeComponent();
        VirtualTabOrder.Follow(IssueList);
        // Keep Tab moving between locations even when each row can offer an example.
        IssueList.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.Shift ||
                e.Source is not Button { DataContext: DiagnosticIssueProxy row } button ||
                !button.Classes.Contains("locationButton")) return;
            e.Handled = true;
            if (row.CanExample) OnExample(button, e);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private async void OnExample(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: DiagnosticIssueProxy row } ||
            DataContext is not DiagnosticListViewModel list || TopLevel.GetTopLevel(this) is not Window owner) return;
        var main = list.Main;
        var file = row.ProfileIssue?.File ?? main.SelectedRow?.Entry.File;
        if (file == null || main.GridProfile == null) return;
        await new ExampleDialog(file, row.Issue, main.Templates, main.GridProfile.Kind).ShowDialog(owner);
    }

    public void FocusFilter() => FilterBox.Focus();

    /// <summary>Moves keyboard focus back to the location button of the issue
    /// the user jumped from (Alt+Left, EDIT-02). The issue object is matched
    /// first; after edits refresh the pane, location and key identify it.</summary>
    public bool FocusIssue(DiagnosticIssue issue) =>
        FocusRow(row => ReferenceEquals(row.Issue, issue)) ||
        FocusRow(row => string.Equals(row.Location, issue.Location, StringComparison.Ordinal) &&
                        string.Equals(row.Issue.Key, issue.Key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns focus to the whole-profile row a jump started from
    /// (AUD-01). The stored issue is matched by identity first, then by file, entry
    /// and occurrence, since locations repeat across files and same-named entries.</summary>
    public bool FocusIssue(ProfileDiagnosticIssue profile)
    {
        return FocusRow(row => ReferenceEquals(row.ProfileIssue?.File, profile.File) &&
                               ReferenceEquals(row.Issue, profile.Issue)) ||
               FocusRow(row => IsSame(row, profile));
    }

    /// <summary>Whether the filters show the issue, also when its row cannot take focus.</summary>
    internal bool Lists(ProfileDiagnosticIssue profile) =>
        (DataContext as DiagnosticListViewModel)?.Rows.Any(row => !row.IsGroupHeader && IsSame(row, profile)) == true;

    private static bool IsSame(DiagnosticIssueProxy row, ProfileDiagnosticIssue profile) =>
        row.ProfileIssue is { } shown && ReferenceEquals(shown.File, profile.File) &&
        shown.Row.Entry.BlockIndex == profile.Row.Entry.BlockIndex &&
        shown.Occurrence == profile.Occurrence &&
        string.Equals(row.Location, profile.Issue.Location, StringComparison.Ordinal) &&
        string.Equals(row.Issue.Key, profile.Issue.Key, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(row.Issue.Code, profile.Issue.Code, StringComparison.Ordinal);

    /// <summary>Scrolls to the first matching row, which creates its controls, and focuses
    /// its location button.</summary>
    private bool FocusRow(Func<DiagnosticIssueProxy, bool> matches)
    {
        if (DataContext is not DiagnosticListViewModel vm) return false;
        int index = vm.Rows.ToList().FindIndex(row => !row.IsGroupHeader && matches(row));
        if (index < 0) return false;

        // Returning from a jump first commits the field being left, which
        // rebuilds the rows; lay out the new list before looking.
        var root = TopLevel.GetTopLevel(this) as Control;
        root?.UpdateLayout();
        IssueList.ScrollIntoView(index);
        root?.UpdateLayout();
        // The Fix button carries the same issue; only the location button counts.
        var button = IssueList.ContainerFromIndex(index)?.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Classes.Contains("locationButton"));
        return button != null && button.Focus(NavigationMethod.Tab) && button.IsFocused;
    }
}
