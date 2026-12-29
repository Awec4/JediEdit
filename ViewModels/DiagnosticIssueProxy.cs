using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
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

    public string Code => Issue.Code;

    public string Location => Issue.Location;

    /// <summary>Screen-reader name of the location button (EDIT-02). CamelCase
    /// keys and blocks are split into words ("NewViewModel" is a game key, not
    /// a leaked type name), which reads better than the raw location.</summary>
    public string GoToLabel => $"Go to {SplitCamelCase(Location)}";

    private static string SplitCamelCase(string text)
    {
        var result = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (i > 0 && char.IsUpper(c) && !char.IsWhiteSpace(text[i - 1]))
            {
                char previous = text[i - 1];
                bool afterLowerOrDigit = char.IsLower(previous) || char.IsDigit(previous);
                bool acronymEnd = char.IsUpper(previous) && i + 1 < text.Length && char.IsLower(text[i + 1]);
                if (afterLowerOrDigit || acronymEnd)
                {
                    result.Append(' ');
                }
            }

            result.Append(c);
        }

        return result.ToString();
    }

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
