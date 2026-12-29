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
    }

    /// <summary>Moves keyboard focus back to the location button of the issue
    /// the user jumped from (Alt+Left, EDIT-02). The issue object is matched
    /// first; after edits refresh the pane, location and key identify it.
    /// Only the selected file counts, since locations repeat across files.</summary>
    public bool FocusIssue(DiagnosticIssue issue) =>
        FocusRow(row => ReferenceEquals(row.Issue, issue)) ||
        FocusRow(row => (row.ProfileIssue == null ||
                         ReferenceEquals(row.ProfileIssue.File, (DataContext as MainViewModel)?.SelectedRow?.Entry.File)) &&
                        string.Equals(row.Location, issue.Location, StringComparison.Ordinal) &&
                        string.Equals(row.Issue.Key, issue.Key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns focus to the whole-profile row a jump started from
    /// (AUD-01). The stored issue is matched by identity first, then by file, entry
    /// and occurrence, since locations repeat across files and same-named entries.</summary>
    public bool FocusIssue(ProfileDiagnosticIssue profile)
    {
        bool InFile(DiagnosticIssueProxy row) => ReferenceEquals(row.ProfileIssue?.File, profile.File);
        return FocusRow(row => InFile(row) && ReferenceEquals(row.Issue, profile.Issue)) ||
               FocusRow(row => InFile(row) &&
                               row.ProfileIssue!.Row.Entry.BlockIndex == profile.Row.Entry.BlockIndex &&
                               row.ProfileIssue.Occurrence == profile.Occurrence &&
                               string.Equals(row.Location, profile.Issue.Location, StringComparison.Ordinal) &&
                               string.Equals(row.Issue.Key, profile.Issue.Key, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(row.Issue.Code, profile.Issue.Code, StringComparison.Ordinal));
    }

    /// <summary>Scrolls to the first matching row, which creates its controls, and focuses
    /// its location button.</summary>
    private bool FocusRow(Func<DiagnosticIssueProxy, bool> matches)
    {
        if (DataContext is not MainViewModel vm) return false;
        int index = vm.DiagnosticRows.ToList().FindIndex(row => !row.IsGroupHeader && matches(row));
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
