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
    public DiagnosticIssueProxy(DiagnosticIssue issue, ProfileDiagnosticIssue? profileIssue = null,
        string? fileLabel = null, bool isGroupHeader = false)
    {
        Issue = issue;
        ProfileIssue = profileIssue;
        FileLabel = fileLabel ?? profileIssue?.File.EntryPath;
        IsGroupHeader = isGroupHeader;
    }

    public DiagnosticIssue Issue { get; }

    /// <summary>The stored whole-profile entry this row came from (AUD-01), or
    /// null in the selected file's list. Its issue may carry tokens of a worker's
    /// parsed copy, so jumping and fixing re-scan the file first.</summary>
    public ProfileDiagnosticIssue? ProfileIssue { get; }

    /// <summary>Game path (with its archive) of the file the issue belongs to.</summary>
    public string? FileLabel { get; }

    /// <summary>Group header row in the profile list; carries the group's
    /// first issue but shows only the file name.</summary>
    public bool IsGroupHeader { get; }

    /// <summary>Whether another row stands for the same issue in the same role.</summary>
    internal bool ShowsSame(DiagnosticIssueProxy other) =>
        ReferenceEquals(Issue, other.Issue) && IsGroupHeader == other.IsGroupHeader &&
        ReferenceEquals(ProfileIssue?.File, other.ProfileIssue?.File);

    public bool ShowFileLabel => ProfileIssue != null && !IsGroupHeader;

    public bool IsError => Issue.Severity == DiagnosticSeverity.Error;

    public bool IsWarning => Issue.Severity == DiagnosticSeverity.Warning;

    public string SeverityLabel => Issue.IsMajor ? "MAJOR" : IsError ? "ERROR" : IsWarning ? "warning" : "Information";

    public string Code => Issue.Code;

    public string Location => Issue.Location;

    /// <summary>Screen-reader name of the location button (EDIT-02). CamelCase
    /// keys and blocks are split into words ("NewViewModel" is a game key, not
    /// a leaked type name), which reads better than the raw location. Whole-
    /// profile rows name their file too, since locations repeat across files.</summary>
    public string GoToLabel => ProfileIssue != null
        ? $"Go to {SplitCamelCase(Location)} in {FileLabel}"
        : $"Go to {SplitCamelCase(Location)}";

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

    public bool CanExample => IssueExample.Local(Issue);
    public string ExampleHint => IssueExample.UnsupportedReason(Issue) ??
        "Shift+Enter on the location opens a single-file example";
    public bool CanFix => !IsGroupHeader && Issue.FixKind != DiagnosticFixKind.None;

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
