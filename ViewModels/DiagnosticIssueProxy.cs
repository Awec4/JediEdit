using System;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Presentational wrapper for one diagnostics issue (M9 pane).</summary>
public sealed class DiagnosticIssueProxy
{
    public DiagnosticIssueProxy(DiagnosticIssue issue)
    {
        Issue = issue;
    }

    public DiagnosticIssue Issue { get; }

    public bool IsError => Issue.Severity == DiagnosticSeverity.Error;

    public bool IsWarning => Issue.Severity == DiagnosticSeverity.Warning;

    public string SeverityLabel => Issue.IsMajor ? "MAJOR" : IsError ? "ERROR" : IsWarning ? "warning" : "Information";

    public string Location => Issue.Location;

    public string Message => Issue.Message;

    public bool CanFix => Issue.FixKind != DiagnosticFixKind.None;

    public bool HasRelated => Issue.Related != null;

    public string RelatedLabel => $"Go to {Issue.Related?.File.EntryPath}";

    public string FixLabel => Issue.FixKind switch
    {
        DiagnosticFixKind.RenameKey => "Rename key",
        DiagnosticFixKind.RemoveKey => "Remove key",
        DiagnosticFixKind.RemoveDuplicateKey => "Remove duplicates",
        DiagnosticFixKind.RemoveDuplicateBlock => "Remove duplicate blocks",
        DiagnosticFixKind.ApplyCanonicalValue => "Apply value",
        DiagnosticFixKind.SplitLines => "Split lines",
        DiagnosticFixKind.SeparateComment => "Add space",
        _ => string.Empty
    };

    public string? SuggestionText =>
        Issue.FixKind == DiagnosticFixKind.RenameKey && !string.IsNullOrEmpty(Issue.Suggestion)
            ? $"→ '{Issue.Suggestion}'"
            : Issue.FixKind == DiagnosticFixKind.ApplyCanonicalValue && !string.IsNullOrEmpty(Issue.CanonicalValue)
                ? $"→ '{Issue.CanonicalValue}'"
                : null;
}
