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
    }

    /// <summary>Moves keyboard focus back to the location button of the issue
    /// the user jumped from (Alt+Left, EDIT-02). The issue object is matched
    /// first; after edits refresh the pane, location and key identify it.</summary>
    public bool FocusIssue(DiagnosticIssue issue)
    {
        // The Fix button carries the same issue; only location buttons count.
        var buttons = this.GetVisualDescendants().OfType<Button>()
            .Where(b => b.DataContext is DiagnosticIssueProxy && b.Classes.Contains("locationButton"))
            .ToList();
        var button = buttons.FirstOrDefault(b =>
                ReferenceEquals(b.CommandParameter, issue)) ??
            buttons.FirstOrDefault(b =>
                b.DataContext is DiagnosticIssueProxy proxy &&
                string.Equals(proxy.Location, issue.Location, StringComparison.Ordinal) &&
                string.Equals(proxy.Issue.Key, issue.Key, StringComparison.OrdinalIgnoreCase));
        if (button == null)
        {
            return false;
        }

        button.Focus(NavigationMethod.Tab);
        return true;
    }
}
