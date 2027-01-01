using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One issue kept from the background row checks (AUD-01). The row's
/// file revision is the one the check read; a different current revision means
/// the file changed since, so it is checked again before jumping. The occurrence counts
/// the equal issues before it in the same row.</summary>
public sealed record ProfileDiagnosticIssue(
    GameFile File, EntryRowViewModel Row, DiagnosticIssue Issue, int FileRevision, int Occurrence = 0);

/// <summary>Where a diagnostic jump landed (EDIT-02).</summary>
public enum DiagnosticJumpKind
{
    None,
    FormField,
    RawText
}

/// <summary>Diagnostic navigation (EDIT-02): jump from an issue to its form
/// field when one is visible, otherwise to the exact occurrence in raw text.</summary>
public sealed partial class MainViewModel
{
    // Keep the original occurrence for navigation without exposing another
    // document's tokens or fixes to the parent.
    private readonly Dictionary<DiagnosticIssue, ProfileDiagnosticIssue> _linkedDiagnostics =
        new(ReferenceEqualityComparer.Instance);

    private IEnumerable<DiagnosticIssue> LinkedFileIssues(LinkedFileDiagnostics links)
    {
        foreach (var missing in links.Missing) yield return missing;
        foreach (var row in links.Sources)
        {
            var file = row.Entry.File;
            var issues = row.StoredIssues;
            if (row.NeedsChecks || row.Revision != file.Revision)
            {
                if (_templateService.FindForFile(file.EntryPath, _activeProfile?.Kind) is not { } template) continue;
                issues = row.ScanDiagnostics(template, ActiveEnums, null);
            }

            var equal = new Dictionary<(string, string, string, string?), int>();
            foreach (var issue in issues)
            {
                var key = (issue.Code, issue.Location, issue.Message, issue.Key);
                int occurrence = equal.GetValueOrDefault(key);
                equal[key] = occurrence + 1;
                var linked = new DiagnosticIssue(issue.Severity, $"{DiagnosticFileLabel(file)} → {issue.Location}",
                    issue.Message, issue.Code, issue.Suggestion, DiagnosticFixKind.None, null, null, null,
                    IsMajor: issue.IsMajor, Related: row.Entry);
                _linkedDiagnostics.Add(linked, new(file, row, issue, file.Revision, occurrence));
                yield return linked;
            }
        }
    }

    /// <summary>Jumps to the place a clicked diagnostic location refers to.</summary>
    public ReactiveCommand<DiagnosticIssue, RxVoid> JumpToDiagnosticCommand { get; }

    /// <summary>Raised after a jump so the view can switch editor tabs and
    /// move focus (the view models own no controls).</summary>
    public event Action<DiagnosticJumpKind, FieldViewModel?>? DiagnosticNavigationRequested;

    private DiagnosticIssue? _diagnosticReturnIssue;

    internal DiagnosticJumpKind NavigateToDiagnostic(DiagnosticIssue issue)
    {
        if (_selectedRow?.Entry.File is not { } file)
        {
            return DiagnosticJumpKind.None;
        }

        // Settle pending edits first; they may rebuild the form and replace
        // the document, so targets are resolved afterwards by search when
        // the issue's token is no longer in the document.
        CommitPendingEditorEdits();
        if (_selectedRow?.Entry.File is not { } currentFile)
        {
            return DiagnosticJumpKind.None;
        }

        file = currentFile;

        issue = CurrentIssue(file, issue);
        _diagnosticReturnIssue = issue;
        var template = _templateService.FindForFile(file.EntryPath, _activeProfile?.Kind);
        issue = WithTarget(file, template, issue);
        if (Form is { } form && issue.Key != null &&
            FindVisibleFieldTarget(form, file, template, issue) is { } target)
        {
            SetRawSelection(null);
            form.SelectedTab = target.Tab;
            Announce($"Showing {target.Field.AccessibleName} ({issue.Location})");
            DiagnosticNavigationRequested?.Invoke(DiagnosticJumpKind.FormField, target.Field);
            return DiagnosticJumpKind.FormField;
        }

        SetRawSelection(ResolveDiagnosticRawOffset(file, template, issue));
        Editor.NotifySelected();
        Announce(_rawOffset != null
            ? $"Showing raw text at {issue.Location}"
            : $"{issue.Location} has no exact position. Showing raw text.");
        DiagnosticNavigationRequested?.Invoke(DiagnosticJumpKind.RawText, null);
        return DiagnosticJumpKind.RawText;
    }

    private ProfileDiagnosticIssue? _diagnosticReturnProfileIssue;

    /// <summary>The whole-profile entry a jump started from, so Alt+Left can
    /// find its row again even when another file reports the same location.</summary>
    internal ProfileDiagnosticIssue? DiagnosticReturnProfileIssue => _diagnosticReturnProfileIssue;

    /// <summary>Jump command target: a selected-file issue jumps in place; a
    /// whole-profile issue opens its entry first (AUD-01).</summary>
    internal async Task<DiagnosticJumpKind> NavigateToDiagnosticAsync(DiagnosticIssue issue)
    {
        if (_linkedDiagnostics.TryGetValue(issue, out var linked))
            return await NavigateToProfileDiagnosticAsync(linked, returnToProfile: false);

        var profile = FindProfileIssue(issue);
        if (profile != null && !ReferenceEquals(profile.Row, _selectedRow))
        {
            return await NavigateToProfileDiagnosticAsync(profile);
        }

        // The scan of the selected entry has the live tokens of the same occurrence.
        var kind = NavigateToDiagnostic(profile == null ? issue : MatchFreshIssue(profile) ?? issue);
        _diagnosticReturnProfileIssue = kind == DiagnosticJumpKind.None ? null : profile;
        return kind;
    }

    /// <summary>Opens the entry a stored profile issue belongs to, checks its
    /// file again and jumps to the freshest matching issue. Tokens of stored
    /// issues come from a worker's parsed copy (or predate an edit), so they
    /// are never followed directly; when no fresh issue matches any more,
    /// nothing is jumped to.</summary>
    internal async Task<DiagnosticJumpKind> NavigateToProfileDiagnosticAsync(ProfileDiagnosticIssue profile,
        bool returnToProfile = true)
    {
        var row = _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, profile.File) &&
                        r.Entry.BlockIndex == profile.Row.Entry.BlockIndex &&
                        r.Entry.BlockPath == profile.Row.Entry.BlockPath)
            ?? _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, profile.File));
        if (row == null || !await OpenEntryAsync(row))
        {
            return DiagnosticJumpKind.None;
        }

        // Opening the entry re-scanned its file (RefreshDiagnostics), which is
        // the re-check for files edited since the stored issue.
        if (MatchFreshIssue(profile) is not { } fresh)
        {
            _diagnosticReturnProfileIssue = null;
            Announce($"{profile.Issue.Location} is no longer reported.");
            return DiagnosticJumpKind.None;
        }

        var kind = NavigateToDiagnostic(fresh);
        if (kind != DiagnosticJumpKind.None)
        {
            _diagnosticReturnProfileIssue = returnToProfile ? profile : null;
        }

        return kind;
    }

    /// <summary>The freshest selected-file issue matching a stored one: the same occurrence
    /// of an equal issue first, then the same code, location and key.</summary>
    internal DiagnosticIssue? MatchFreshIssue(ProfileDiagnosticIssue profile)
    {
        var stored = profile.Issue;
        var similar = DiagnosticIssues.Where(i => i.Code == stored.Code && i.Location == stored.Location &&
                                                  i.Key == stored.Key).ToList();
        return similar.Where(i => i.Message == stored.Message).ElementAtOrDefault(profile.Occurrence)
            ?? similar.FirstOrDefault(i => i.Message == stored.Message)
            ?? similar.FirstOrDefault();
    }

    /// <summary>The stored profile entry a displayed issue object came from.</summary>
    internal ProfileDiagnosticIssue? FindProfileIssue(DiagnosticIssue issue) =>
        _profileDiagnosticIssues.FirstOrDefault(p => ReferenceEquals(p.Issue, issue));

    /// <summary>Whether the file still has the problem a jump started from. Edits replace
    /// the stored issue objects, so it is compared by content.</summary>
    internal bool IsStillReported(ProfileDiagnosticIssue profile) =>
        _profileDiagnosticIssues.Any(p => ReferenceEquals(p.File, profile.File) &&
            p.Row.Entry.BlockIndex == profile.Row.Entry.BlockIndex && p.Occurrence == profile.Occurrence &&
            p.Issue.Code == profile.Issue.Code && p.Issue.Location == profile.Issue.Location &&
            string.Equals(p.Issue.Key, profile.Issue.Key, StringComparison.OrdinalIgnoreCase));

    /// <summary>True while a jump can still be returned from.</summary>
    internal bool HasDiagnosticReturn => _diagnosticReturnIssue != null;

    /// <summary>Applying pending raw text replaces the document, so an issue from
    /// before it is exchanged for the matching one of the new scan.</summary>
    private DiagnosticIssue CurrentIssue(GameFile file, DiagnosticIssue issue)
    {
        bool InDocument(FaToken? token) => token == null || file.Document.OffsetOf(token) >= 0;
        if (InDocument(issue.Token) && InDocument(issue.TargetBlock)) return issue;

        var same = DiagnosticIssues.Where(i => i.Location == issue.Location && i.Key == issue.Key).ToList();
        return same.FirstOrDefault(i => i.Message == issue.Message) ?? same.FirstOrDefault() ?? issue;
    }

    /// <summary>Adds the block and key that some issues only name in their
    /// location: load checks ("WeaponInfo0:Icon") and whole-block issues.</summary>
    private DiagnosticIssue WithTarget(GameFile file, FormatTemplate? template, DiagnosticIssue issue)
    {
        if (issue.TargetBlock != null || issue.BlockKey != null || issue.Token != null) return issue;

        var document = file.Document;
        var blocks = document.Tokens.OfType<FaBlockToken>().ToList();
        FaBlockToken? Block(string key) =>
            blocks.FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

        if (issue.FixKind == DiagnosticFixKind.RemoveDuplicateBlock)
        {
            // The first block is the one to keep.
            var repeated = blocks.Where(b => b.Key.Equals(issue.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            return issue with { Key = null, TargetBlock = repeated.ElementAtOrDefault(1) ?? repeated.FirstOrDefault() };
        }

        if (issue.Key != null || issue.Location.StartsWith('(')) return issue;

        var entryBlock = template?.IsBlockEntries == true ? _selectedRow?.Entry.ResolveBlock() : null;
        int colon = issue.Location.LastIndexOf(':');
        if (colon > 0 && (entryBlock ?? Block(issue.Location[..colon])) is { } owner)
        {
            return issue with { TargetBlock = owner, Key = issue.Location[(colon + 1)..] };
        }

        if ((entryBlock ?? Block(issue.Location)) is { } named) return issue with { TargetBlock = named };

        var list = template?.Fields.FirstOrDefault(f => f.Type == "blockList" &&
            (f.BlockName ?? f.Field).Equals(issue.Location, StringComparison.OrdinalIgnoreCase));
        if (list != null) return issue with { TargetBlock = TemplateBlocks.Find(document, list).FirstOrDefault() };

        var header = template is { IsTopLevel: false, HeaderBlock: { } headerKey } ? document.FindBlock(headerKey) : null;
        bool inHeader = header?.Children.OfType<FaKeyValueToken>()
            .Any(kv => kv.Key.Equals(issue.Location, StringComparison.OrdinalIgnoreCase)) == true;
        return issue with { Key = issue.Location, TargetBlock = inHeader ? header : null };
    }

    /// <summary>The issue the user last jumped from, taken once by the return
    /// shortcut (Alt+Left). Matching back to a pane row is by reference when
    /// the issue object survived, else by location and key.</summary>
    internal bool TakeDiagnosticReturn(out DiagnosticIssue? issue)
    {
        issue = _diagnosticReturnIssue;
        _diagnosticReturnIssue = null;
        _diagnosticReturnProfileIssue = null;
        return issue != null;
    }

    /// <summary>As <see cref="TakeDiagnosticReturn(out DiagnosticIssue)"/>, also
    /// handing back the whole-profile entry the jump started from (AUD-01).</summary>
    internal bool TakeDiagnosticReturn(out DiagnosticIssue? issue, out ProfileDiagnosticIssue? profileIssue)
    {
        profileIssue = _diagnosticReturnProfileIssue;
        return TakeDiagnosticReturn(out issue);
    }

    private sealed record FieldCandidate(
        IFormTab Tab, FieldViewModel Field, FaBlockToken? ScopeBlock, string? ScopeBlockKey);

    /// <summary>Finds the visible form field an issue refers to, or null when
    /// there is none, it is hidden, or it does not show the exact occurrence
    /// the issue was reported on (a shadowed duplicate).</summary>
    private FieldCandidate? FindVisibleFieldTarget(
        EntryFormViewModel form, GameFile file, FormatTemplate? template, DiagnosticIssue issue)
    {
        var candidates = FormFieldCandidates(form, file, template)
            .Where(c => issue.Key != null &&
                        (c.Field.Key.Equals(issue.Key, StringComparison.OrdinalIgnoreCase) ||
                         c.Field.FieldTemplate.Matches(issue.Key)) &&
                        BlockMatches(c, issue))
            .Where(c => c.Field.IsVisible && form.VisibleTabs.Contains(c.Tab))
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        if (issue.Token != null)
        {
            var exact = candidates.FirstOrDefault(c => ReferenceEquals(c.Field.OccurrenceToken, issue.Token));
            if (exact != null)
            {
                return exact;
            }

            // Repeated and list fields show every occurrence at once.
            var multi = candidates.FirstOrDefault(c =>
                c.Field.FieldTemplate.Repeated || c.Field.FieldTemplate.Type == "list");
            if (multi != null)
            {
                return multi;
            }

            // A scalar field shows only the occurrence the game uses. When the
            // reported occurrence is a shadowed duplicate, the raw text is the
            // exact place instead.
            var candidate = candidates[0];
            var effective = EffectiveToken(file, template, issue, candidate.Field);
            if (effective != null && !ReferenceEquals(effective, issue.Token))
            {
                return null;
            }
        }

        return candidates[0];
    }

    /// <summary>Block names can repeat, so a known block is compared by reference.</summary>
    private static bool BlockMatches(FieldCandidate candidate, DiagnosticIssue issue) =>
        issue.TargetBlock != null ? ReferenceEquals(candidate.ScopeBlock, issue.TargetBlock)
        : issue.BlockKey != null
            ? string.Equals(candidate.ScopeBlockKey, issue.BlockKey, StringComparison.OrdinalIgnoreCase)
            : candidate.ScopeBlock == null;

    private static IEnumerable<FieldCandidate> FormFieldCandidates(
        EntryFormViewModel form, GameFile file, FormatTemplate? template)
    {
        FaBlockToken? sectionBlock = null;
        string? sectionBlockKey = null;
        if (template != null)
        {
            if (template.IsBlockEntries)
            {
                sectionBlock = form.TargetBlock;
                sectionBlockKey = sectionBlock?.Key;
            }
            else if (!template.IsTopLevel)
            {
                sectionBlockKey = template.HeaderBlock;
                sectionBlock = sectionBlockKey == null ? null : file.Document.FindBlock(sectionBlockKey);
            }
        }

        foreach (var tab in form.AllTabs)
        {
            switch (tab)
            {
                case FormSectionViewModel:
                    foreach (var field in ((FormSectionViewModel)tab).Fields)
                    {
                        // Such as the class description, which sits outside the header block.
                        yield return field.IsTopLevel
                            ? new FieldCandidate(tab, field, null, null)
                            : new FieldCandidate(tab, field, sectionBlock, sectionBlockKey);
                    }

                    break;
                case FormBlockViewModel block:
                    foreach (var (scopeBlock, field) in BlockFields(block))
                    {
                        yield return new FieldCandidate(tab, field, scopeBlock, scopeBlock?.Key);
                    }

                    break;
                case FormBlockListViewModel list:
                    foreach (var (scopeBlock, field) in BlockListFields(list))
                    {
                        yield return new FieldCandidate(tab, field, scopeBlock, scopeBlock?.Key);
                    }

                    break;
            }
        }
    }

    private static IEnumerable<(FaBlockToken? Block, FieldViewModel Field)> BlockFields(FormBlockViewModel block)
    {
        foreach (var field in block.Fields)
        {
            yield return (block.Block, field);
        }

        foreach (var group in block.Groups)
        {
            foreach (var entry in BlockFields(group))
            {
                yield return entry;
            }
        }

        foreach (var list in block.BlockLists)
        {
            foreach (var entry in BlockListFields(list))
            {
                yield return entry;
            }
        }
    }

    private static IEnumerable<(FaBlockToken? Block, FieldViewModel Field)> BlockListFields(
        FormBlockListViewModel list)
    {
        foreach (var instance in list.Instances)
        {
            foreach (var field in instance.Fields)
            {
                yield return (instance.Block, field);
            }

            foreach (var child in instance.BlockLists)
            {
                foreach (var entry in BlockListFields(child))
                {
                    yield return entry;
                }
            }
        }
    }

    /// <summary>The token in the issue's scope that the form field shows:
    /// the first matching occurrence, or the last for last-value-wins fields.</summary>
    private FaKeyValueToken? EffectiveToken(
        GameFile file, FormatTemplate? template, DiagnosticIssue issue, FieldViewModel field)
    {
        var matches = MatchingTokens(file, template, issue);
        if (matches.Count == 0)
        {
            return null;
        }

        bool lastWins = template?.LastValueWinsFor(field.FieldTemplate) ?? issue.LastValueWins;
        return lastWins ? matches[^1] : matches[0];
    }

    private List<FaKeyValueToken> MatchingTokens(GameFile file, FormatTemplate? template, DiagnosticIssue issue)
    {
        if (issue.Key == null)
        {
            return [];
        }

        var fieldTemplate = template?.Fields.FirstOrDefault(f => f.Matches(issue.Key));
        return ResolveIssueScope(file, template, issue).OfType<FaKeyValueToken>()
            .Where(kv => kv.Key.Equals(issue.Key, StringComparison.OrdinalIgnoreCase) ||
                         fieldTemplate?.Matches(kv.Key) == true)
            .ToList();
    }

    private List<FaToken> ResolveIssueScope(GameFile file, FormatTemplate? template, DiagnosticIssue issue)
    {
        var document = file.Document;
        if (issue.TargetBlock != null && document.OffsetOf((FaToken)issue.TargetBlock) >= 0)
        {
            return issue.TargetBlock.Children;
        }

        if (issue.BlockKey != null && document.FindBlock(issue.BlockKey) is { } block)
        {
            return block.Children;
        }

        if (template?.IsBlockEntries == true && _selectedRow?.Entry.ResolveBlock() is { } entryBlock)
        {
            return entryBlock.Children;
        }

        return document.Tokens;
    }

    /// <summary>The exact position of an issue, or null when it has none, such
    /// as a file size limit.</summary>
    private int? ResolveDiagnosticRawOffset(GameFile file, FormatTemplate? template, DiagnosticIssue issue)
    {
        if (issue.SourceOffset is int offset) return offset;
        var document = file.Document;
        if (issue.Token != null)
        {
            int tokenOffset = document.OffsetOf((FaToken)issue.Token);
            if (tokenOffset >= 0)
            {
                return tokenOffset;
            }
        }

        if (issue.Key != null)
        {
            var matches = MatchingTokens(file, template, issue);
            if (matches.Count > 0)
            {
                var fieldTemplate = template?.Fields.FirstOrDefault(f => f.Matches(issue.Key));
                bool lastWins = fieldTemplate != null
                    ? template!.LastValueWinsFor(fieldTemplate)
                    : issue.LastValueWins;
                var token = lastWins ? matches[^1] : matches[0];
                int matchOffset = document.OffsetOf((FaToken)token);
                if (matchOffset >= 0)
                {
                    return matchOffset;
                }
            }

            // The key can also name a nested block or list the form does not know.
            var container = ResolveIssueScope(file, template, issue).FirstOrDefault(t =>
                string.Equals((t as FaBlockToken)?.Key ?? (t as FaListToken)?.Key, issue.Key, StringComparison.OrdinalIgnoreCase));
            if (container != null && document.OffsetOf(container) is >= 0 and var containerOffset)
            {
                return containerOffset;
            }
        }

        if (issue.TargetBlock != null)
        {
            int blockOffset = document.OffsetOf((FaToken)issue.TargetBlock);
            if (blockOffset >= 0)
            {
                return blockOffset;
            }
        }

        if (issue.BlockKey != null && document.FindBlock(issue.BlockKey) is { } namedBlock)
        {
            int namedOffset = document.OffsetOf((FaToken)namedBlock);
            if (namedOffset >= 0)
            {
                return namedOffset;
            }
        }

        return null;
    }
}
