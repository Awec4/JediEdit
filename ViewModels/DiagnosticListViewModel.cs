using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using JediEdit.Services;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Severity filter of a diagnostics list (AUD-01).</summary>
public enum DiagnosticSeverityFilter
{
    All,
    Errors,
    Warnings,
    Information
}

/// <summary>Filters and rows of one diagnostics list: the selected file in the Diagnostics
/// tab, or every file in the profile diagnostics window (AUD-01).</summary>
public sealed class DiagnosticListViewModel : ViewModelBase
{
    private readonly MainViewModel.BulkCollection<DiagnosticIssueProxy> _rows = new();
    private DiagnosticSeverityFilter _severityFilter = DiagnosticSeverityFilter.All;
    private string _filterText = string.Empty;
    private int _shownIssues;
    private int _shownInfo;
    private bool _isOpen;

    internal DiagnosticListViewModel(MainViewModel main, bool isProfile)
    {
        Main = main;
        IsProfile = isProfile;
        _isOpen = !isProfile;
    }

    /// <summary>Owns the issues and the jump and fix commands.</summary>
    public MainViewModel Main { get; }

    public bool IsProfile { get; }

    /// <summary>Whether a view shows the list. The profile list can hold thousands of rows,
    /// so it stays empty while its window is closed.</summary>
    internal bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen == value) return;
            _isOpen = value;
            Rebuild();
        }
    }

    public ObservableCollection<DiagnosticIssueProxy> Rows => _rows;

    public IReadOnlyList<DiagnosticSeverityFilter> SeverityFilters { get; } =
        Enum.GetValues<DiagnosticSeverityFilter>();

    public DiagnosticSeverityFilter SeverityFilter
    {
        get => _severityFilter;
        set
        {
            if (_severityFilter == value) return;
            _severityFilter = value;
            this.RaisePropertyChanged();
            Rebuild();
        }
    }

    /// <summary>Text to find in locations, messages, codes and, for the profile, file names.</summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            value ??= string.Empty;
            if (_filterText == value) return;
            _filterText = value;
            this.RaisePropertyChanged();
            Rebuild();
        }
    }

    public string Count => string.Join(" / ", new[]
    {
        _shownIssues > 0 ? $"{_shownIssues} {(_shownIssues == 1 ? "issue" : "issues")}{(IsProfile ? " in whole profile" : null)}" : null,
        _shownInfo > 0 ? $"{_shownInfo} informational" : null
    }.Where(s => s != null));

    /// <summary>Why the profile list is empty or may be incomplete.</summary>
    public string Notice
    {
        get
        {
            if (!IsProfile) return string.Empty;
            var parts = new List<string>();
            if (Main.IsCheckingRows) parts.Add("Checks are still running, so this list is incomplete.");
            else if (Main.ProfileDiagnosticIssues.Count == 0) parts.Add("No problems found in this profile.");

            if (Main.ProfileDiagnosticsTruncated)
            {
                string limit = MainViewModel.MaxStoredDiagnosticIssues.ToString("N0", CultureInfo.InvariantCulture);
                parts.Add($"Showing the first {limit} problems; more were found.");
            }

            return string.Join(" ", parts);
        }
    }

    public bool ShowNotice => Notice.Length > 0;

    internal void RaiseNotice()
    {
        this.RaisePropertyChanged(nameof(Notice));
        this.RaisePropertyChanged(nameof(ShowNotice));
    }

    /// <summary>Rebuilds the rows for the current issues and filters. Profile rows are
    /// grouped by file, in profile order.</summary>
    internal void Rebuild(bool force = false)
    {
        var rows = new List<DiagnosticIssueProxy>();
        _shownIssues = 0;
        _shownInfo = 0;
        if (!IsProfile)
        {
            foreach (var issue in Main.DiagnosticIssues.Where(i => Matches(i)))
            {
                rows.Add(new DiagnosticIssueProxy(issue));
                CountShown(issue);
            }
        }
        else if (IsOpen)
        {
            foreach (var group in Main.ProfileDiagnosticIssues.GroupBy(p => p.File))
            {
                string label = MainViewModel.DiagnosticFileLabel(group.Key);
                var shown = group.Where(p => Matches(p.Issue, label)).ToList();
                if (shown.Count == 0) continue;

                rows.Add(new DiagnosticIssueProxy(shown[0].Issue, shown[0], label, isGroupHeader: true));
                foreach (var profile in shown)
                {
                    rows.Add(new DiagnosticIssueProxy(profile.Issue, profile, label));
                    CountShown(profile.Issue);
                }
            }
        }

        ShowRows(rows, force);
        this.RaisePropertyChanged(nameof(Count));
        RaiseNotice();
        return;

        void CountShown(DiagnosticIssue issue)
        {
            if (issue.Severity == DiagnosticSeverity.Information) _shownInfo++;
            else _shownIssues++;
        }
    }

    private bool Matches(DiagnosticIssue issue, string? fileLabel = null)
    {
        bool severity = _severityFilter switch
        {
            DiagnosticSeverityFilter.Errors => issue.Severity == DiagnosticSeverity.Error,
            DiagnosticSeverityFilter.Warnings => issue.Severity == DiagnosticSeverity.Warning,
            DiagnosticSeverityFilter.Information => issue.Severity == DiagnosticSeverity.Information,
            _ => true
        };
        if (!severity) return false;

        string text = _filterText.Trim();
        return text.Length == 0 ||
               issue.Location.Contains(text, StringComparison.OrdinalIgnoreCase) ||
               issue.Message.Contains(text, StringComparison.OrdinalIgnoreCase) ||
               issue.Code.Contains(text, StringComparison.OrdinalIgnoreCase) ||
               fileLabel?.Contains(text, StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>Puts new rows in the list. Edits and check batches mostly leave the list as
    /// it is or extend its end, so equal rows stay: focus and scroll position survive.</summary>
    private void ShowRows(List<DiagnosticIssueProxy> rows, bool force)
    {
        const int maxSingleChanges = 100;
        int limit = Math.Min(rows.Count, _rows.Count);
        int start = 0;
        while (!force && start < limit && rows[start].ShowsSame(_rows[start])) start++;
        int end = 0;
        while (!force && end < limit - start && rows[^(end + 1)].ShowsSame(_rows[^(end + 1)])) end++;

        int removed = _rows.Count - start - end;
        int added = rows.Count - start - end;
        if (force || removed + added > maxSingleChanges)
        {
            _rows.ReplaceAll(rows);
            return;
        }

        for (int i = 0; i < removed; i++) _rows.RemoveAt(start);
        for (int i = 0; i < added; i++) _rows.Insert(start + i, rows[start + i]);
    }
}
