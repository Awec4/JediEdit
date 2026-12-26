using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public enum DiagnosticSeverity
{
    Warning,
    Error,
    Information
}

public enum DiagnosticFixKind
{
    None,
    RenameKey,
    RemoveKey,
    RemoveDuplicateKey,
    RemoveDuplicateBlock,
    ApplyCanonicalValue,
    SplitLines,
    SeparateComment
}

/// <summary>One detected problem in a file (M9). Fix actions operate on the
/// FaDocument so round-trip invariants hold; nothing is fixed automatically.</summary>
public sealed record DiagnosticIssue(
    DiagnosticSeverity Severity,
    string Location,
    string Message,
    string? Suggestion,
    DiagnosticFixKind FixKind,
    string? BlockKey,
    string? Key,
    string? CanonicalValue,
    FaBlockToken? TargetBlock = null,
    bool IsMajor = false,
    FaKeyValueToken? Token = null,
    bool LastValueWins = false,
    IReadOnlyCollection<string>? SharedLineKeys = null);

/// <summary>
/// Detects broken files (M9): unknown/misspelled keys, duplicated keys, duplicate
/// block names, and value mismatches - each with a suggested, explicit fix.
/// </summary>
public static class FileDiagnosticsService
{
    public static IReadOnlyList<DiagnosticIssue> Scan(
        FaDocument document, FormatTemplate template, EnumDataService enums,
        FaBlockToken? targetBlock = null)
    {
        var issues = new List<DiagnosticIssue>();

        if (template.IsBlockEntries)
        {
            var blocks = document.Tokens.OfType<FaBlockToken>().ToList();
            if (targetBlock == null)
            {
                foreach (var duplicate in blocks.Where(b => b.Key.Length > 0)
                             .GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
                             .Where(g => g.Count() > 1))
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Warning,
                        "(file)",
                        $"Block '{duplicate.Key}' is defined {duplicate.Count()} times - remove duplicates unless intentional.",
                        null,
                        DiagnosticFixKind.RemoveDuplicateBlock,
                        BlockKey: null,
                        Key: duplicate.Key,
                        CanonicalValue: null));
                }
            }

            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                if (targetBlock != null && !ReferenceEquals(block, targetBlock))
                {
                    continue;
                }

                string label = block.Key.Length > 0 ? block.Key : $"block {i + 1}";
                ScanScope(block.Children, block.Key, label, template.Fields, template, enums,
                    issues, block, scopeIsEntryFields: true);
            }
        }
        else
        {
            var headerBlock = template.IsTopLevel ? null : document.FindBlock(template.HeaderBlock!);
            List<FaToken>? headerScope = template.IsTopLevel ? document.Tokens : headerBlock?.Children;
            if (headerScope != null)
            {
                string headerLabel = template.IsTopLevel ? "(top level)" : template.HeaderBlock!;
                ScanScope(headerScope, template.IsTopLevel ? null : template.HeaderBlock, headerLabel,
                    template.Fields, template, enums, issues, null, layoutBlock: headerBlock);
            }

            if (!template.IsTopLevel)
            {
                // The class description sits outside the header block.
                foreach (var kv in document.Tokens.OfType<FaKeyValueToken>()
                             .Where(kv => MbchValidator.FindField(template, kv.Key) != null))
                {
                    CheckQuotedComment(kv, "(top level)", null, null, issues);
                }

                CheckTopLevelLayout(document, template, enums, issues);
            }
        }

        foreach (var blockField in template.Fields.Where(f => f.Type is "block" or "classList"))
        {
            string blockName = blockField.BlockName ?? blockField.Field;
            foreach (var block in document.Tokens.OfType<FaBlockToken>()
                         .Where(b => b.Key.Equals(blockName, StringComparison.OrdinalIgnoreCase)))
            {
                ScanScope(block.Children, block.Key, block.Key, blockField.Fields, template, enums, issues, block);
            }
        }

        foreach (var blockList in template.Fields.Where(f => f.Type == "blockList"))
        {
            string listName = blockList.BlockName ?? blockList.Field;
            var blocks = TemplateBlocks.Find(document, blockList);

            foreach (var duplicate in blocks.GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() > 1))
            {
                issues.Add(new DiagnosticIssue(
                    DiagnosticSeverity.Error,
                    listName,
                    $"Block '{duplicate.Key}' is defined {duplicate.Count()} times - the game reads only the first.",
                    null,
                    DiagnosticFixKind.RemoveDuplicateBlock,
                    BlockKey: null,
                    Key: duplicate.Key,
                    CanonicalValue: null));
            }

            CheckNumbering(blocks, blockList, listName, issues);

            foreach (var block in blocks)
            {
                ScanScope(block.Children, block.Key, block.Key, blockList.Fields, template, enums, issues, block);
            }
        }

        LineLayout.CheckBlockHeaders(document, template, issues);

        foreach (var unknown in document.Tokens.OfType<FaUnknownToken>())
        {
            issues.Add(new DiagnosticIssue(
                DiagnosticSeverity.Warning,
                "(top level)",
                "Unrecognized text is preserved verbatim and is ignored by the game parser.",
                null,
                DiagnosticFixKind.None,
                BlockKey: null,
                Key: null,
                CanonicalValue: null));
        }

        // File size limits only apply to whole-file formats. Serializing here for every
        // block of a large file would make scanning it quadratic.
        string serialized = template.IsBlockEntries ? string.Empty : document.Serialize();
        foreach (var issue in MbchValidator.CheckFileLimits(
                     template, document, serialized, enums, targetBlock))
        {
            // The layout check reports a brace that touches this value, with a fix. The load check
            // has at most one issue per block and key.
            if (issue.IsMajor && issues.Any(i => i.IsMajor && i.FixKind == DiagnosticFixKind.SplitLines &&
                    issue.Field.Equals($"{i.BlockKey}:{i.Key}", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            issues.Add(new DiagnosticIssue(
                issue.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                issue.Field, issue.Message, null, DiagnosticFixKind.None, null, null, null, IsMajor: issue.IsMajor));
        }

        // The load check already explains some blank keys in more detail.
        var major = issues.Where(i => i.IsMajor).Select(i => i.Location).ToHashSet(StringComparer.OrdinalIgnoreCase);
        issues.RemoveAll(i => i.Message == BlankMessage(i.Key) &&
                              major.Contains(i.BlockKey == null ? i.Key! : $"{i.BlockKey}:{i.Key}"));

        return issues;
    }

    /// <summary>Checks the layout of fields outside the header block, such as the class description.
    /// Names of header fields mean nothing to the game there.</summary>
    private static void CheckTopLevelLayout(
        FaDocument document, FormatTemplate template, EnumDataService enums, List<DiagnosticIssue> issues)
    {
        const string location = "(top level)";
        FieldTemplate? FieldFor(string key) => template.Fields.FirstOrDefault(f =>
            f.Type == "multilineString" && f.Field.Equals(key, StringComparison.OrdinalIgnoreCase));
        bool IsKey(string key) => FieldFor(key) != null;

        var stray = LineLayout.FindStrayText(document.Tokens, template, IsKey);
        var ignored = stray.Values.SelectMany(t => t).ToHashSet();
        foreach (var token in stray.Keys.Where(t => IsKey(t.Key) && !ignored.Contains(t)))
        {
            issues.Add(LineLayout.StrayTextIssue(token, location, null, null));
        }

        foreach (var duplicate in document.Tokens.OfType<FaKeyValueToken>()
                     .Where(t => IsKey(t.Key) && !ignored.Contains(t))
                     .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{location} / {duplicate.Key}",
                $"Key '{duplicate.Key}' appears {duplicate.Count()} times - the game uses the first occurrence.",
                null, DiagnosticFixKind.RemoveDuplicateKey, null, duplicate.Key, null));
        }

        LineLayout.CheckScope(document.Tokens, location, null, null, template, IsKey, ignored, issues);
        foreach (var token in document.Tokens.OfType<FaKeyValueToken>().Where(t => !ignored.Contains(t)))
        {
            if (FieldFor(token.Key) is { } field)
            {
                LineLayout.CheckValue(token, field, location, null, null, template, IsKey,
                    text => MbchValidator.ValidateValue(token.Key, text, field, enums, false) is not { IsError: true }, issues);
            }
        }
    }

    private static void CheckQuotedComment(
        FaKeyValueToken kv, string scope, string? blockKey, FaBlockToken? targetBlock, List<DiagnosticIssue> issues)
    {
        if (kv.IsValueQuoted && kv.Value.Contains("//"))
        {
            issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{scope} / {kv.Key}",
                "The game treats '//' as a comment even inside quotes, so it cuts the value off there.",
                null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock, Token: kv));
        }
    }

    private static string BlankMessage(string? key) =>
        $"'{key}' has no value, so the game reads the next text in the file as its value. " +
        "Enter a value or remove the key.";

    /// <summary>Reports numbered blocks that the game never reaches because it counts up
    /// from the first number and stops at the first missing one.</summary>
    private static void CheckNumbering(
        List<FaBlockToken> blocks, FieldTemplate list, string location, List<DiagnosticIssue> issues)
    {
        // Subclass blocks are numbered by class slot, so gaps are normal there.
        if (list.BlockNamesFrom != null || list.HideInForm || list.Numbering == "sparse")
        {
            return;
        }

        int missing = TemplateBlocks.FirstFreeNumber(blocks, list);
        var skipped = blocks.Where(b => TemplateBlocks.NumberOf(b, list) is { } n &&
                                        (n > missing || n < list.StartIndex))
            .Select(b => $"'{b.Key}'").ToList();
        if (skipped.Count == 0)
        {
            return;
        }

        string prefix = list.BlockName ?? list.Field;
        issues.Add(new DiagnosticIssue(
            DiagnosticSeverity.Warning,
            location,
            $"The game counts up from '{prefix}{list.StartIndex}' and stops at the first missing number. " +
            $"'{prefix}{missing}' is missing, so it skips {string.Join(", ", skipped)}.",
            null, DiagnosticFixKind.None, BlockKey: null, Key: null, CanonicalValue: null));
    }

    private static void ScanScope(
        List<FaToken> scope, string? blockKey, string blockLabel,
        List<FieldTemplate> fields, FormatTemplate template, EnumDataService enums,
        List<DiagnosticIssue> issues, FaBlockToken? targetBlock, bool scopeIsEntryFields = false,
        FaBlockToken? layoutBlock = null)
    {
        string candidateScope = targetBlock?.IsAnonymous == true ? blockLabel : blockKey ?? "(top level)";
        foreach (var group in fields.Where(f => f.Type == "anonymousBlocks"))
        {
            int number = 0;
            foreach (var child in scope.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
            {
                ScanScope(child.Children, child.Key, $"{blockLabel} / {group.Field} {++number}",
                    group.Fields, template, enums, issues, child);
            }
        }

        FieldTemplate? ResolveField(string key) =>
            fields.FirstOrDefault(f => f.Field.Equals(key, StringComparison.OrdinalIgnoreCase) &&
                                       f.IsScalar)
            ?? (scopeIsEntryFields || fields == template.Fields ? MbchValidator.FindField(template, key) : null);

        bool IsKey(string key) => ResolveField(key) != null;
        var strayText = LineLayout.FindStrayText(scope, template, IsKey);
        var ignored = strayText.Values.SelectMany(t => t).ToHashSet();
        foreach (var token in strayText.Keys.Where(t => !ignored.Contains(t)))
        {
            issues.Add(LineLayout.StrayTextIssue(token, candidateScope, blockKey, targetBlock));
        }

        LineLayout.CheckScope(scope, candidateScope, blockKey, targetBlock ?? layoutBlock, template, IsKey, ignored, issues);

        // Duplicated keys inside the same block. Repeated-key fields are legal
        // (.npc weapon / saberStyle); block-entry files commonly override an
        // earlier line, so report those as warnings instead of hard errors.
        foreach (var duplicate in scope.OfType<FaKeyValueToken>().Where(k => !ignored.Contains(k))
                     .GroupBy(k => k.Key, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            var repeatedField = ResolveField(duplicate.Key);
            if (repeatedField?.Repeated == true || repeatedField?.PerOccurrence == true ||
                (repeatedField == null && template.Fields.Any(f => f.Type == "anonymousBlocks")))
            {
                continue;
            }

            issues.Add(new DiagnosticIssue(
                template.IsBlockEntries ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                $"{candidateScope} / {duplicate.Key}",
                $"Key '{duplicate.Key}' appears {duplicate.Count()} times - the game uses the {(template.LastValueWins ? "last" : "first")} occurrence.",
                null,
                DiagnosticFixKind.RemoveDuplicateKey,
                BlockKey: blockKey,
                Key: duplicate.Key,
                CanonicalValue: null,
                TargetBlock: targetBlock,
                LastValueWins: template.LastValueWins));
        }

        var leadingKeys = fields.Where(f => f.Leading).Select(f => f.Field).ToList();
        if (leadingKeys.Count > 0)
        {
            var pairs = scope.OfType<FaKeyValueToken>().ToList();
            bool IsLeading(FaKeyValueToken kv) => leadingKeys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase);
            if (pairs.FirstOrDefault(IsLeading) is { } late && !IsLeading(pairs[0]))
            {
                issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {late.Key}",
                    $"'{late.Key}' must be the first key in its block. Move the line up in Raw.",
                    null, DiagnosticFixKind.None, blockKey, late.Key, null, targetBlock));
            }
        }

        var knownKeys = fields.Where(f => f.IsScalar)
            .Select(f => f.Field).ToList();

        foreach (var kv in scope.OfType<FaKeyValueToken>().Where(k => !ignored.Contains(k)))
        {
            // Search the passed field list first (blockList/block scopes carry
            // their own child fields), then the template's named/dynamic fields.
            var field = ResolveField(kv.Key);
            if (field == null)
            {
                if (template.Fields.Any(f => f.Type == "anonymousBlocks"))
                {
                    issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {kv.Key}",
                        $"Unrecognized directive '{kv.Key}' is preserved. Edit it in Raw.",
                        null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock));
                    continue;
                }
                string? suggestion = FindClosest(kv.Key, knownKeys);
                if (suggestion != null)
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Error,
                        $"{candidateScope} / {kv.Key}",
                        $"Unknown key '{kv.Key}' - did you mean '{suggestion}'?",
                        suggestion,
                        DiagnosticFixKind.RenameKey,
                        BlockKey: blockKey,
                        Key: kv.Key,
                        CanonicalValue: null,
                        TargetBlock: targetBlock));
                }
                else
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Warning,
                        $"{candidateScope} / {kv.Key}",
                        $"Unknown key '{kv.Key}' is not part of the template (the game ignores it).",
                        null,
                        DiagnosticFixKind.RemoveKey,
                        BlockKey: blockKey,
                        Key: kv.Key,
                        CanonicalValue: null,
                        TargetBlock: targetBlock));
                }

                continue;
            }

            // Only the paired-value parsers are known to read on past a line break.
            if (!template.IsBlockEntries && kv.Value.Length == 0 && !kv.IsValueQuoted)
            {
                issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {kv.Key}",
                    BlankMessage(kv.Key), null, DiagnosticFixKind.RemoveKey, blockKey, kv.Key, null, targetBlock,
                    Token: kv));
                continue;
            }

            // Only the paired-value parsers are known to look for comments inside quotes.
            if (!template.IsBlockEntries)
            {
                CheckQuotedComment(kv, candidateScope, blockKey, targetBlock, issues);
            }

            string? value = LineLayout.CheckValue(
                kv, field, candidateScope, blockKey, targetBlock, template, IsKey,
                text => MbchValidator.ValidateValue(kv.Key, text, field, enums, false) is not { IsError: true }, issues);
            if (value == null)
            {
                continue;
            }

            // An argument list can contain individually quoted paths, e.g. animMap frames.
            if (field.Type == "directive" && !kv.IsValueQuoted) continue;
            var valueIssue = MbchValidator.ValidateValue(kv.Key, value, field, enums, kv.IsValueQuoted);
            if (valueIssue != null)
            {
                // LoadErrorCheck reports the overflow of every occurrence of an entry
                // field as a major issue; avoid a duplicate.
                if (valueIssue.IsMajor && field.MaxLength.HasValue && scopeIsEntryFields && fields.Contains(field))
                {
                    continue;
                }

                // Key-based fixes cannot address one specific occurrence.
                string? canonical = field.PerOccurrence || value != kv.Value
                    ? null : BuildCanonicalFullValue(kv.Value, field, enums);
                issues.Add(new DiagnosticIssue(
                    valueIssue.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                    $"{candidateScope} / {kv.Key}",
                    valueIssue.Message,
                    canonical,
                    canonical != null ? DiagnosticFixKind.ApplyCanonicalValue : DiagnosticFixKind.None,
                    BlockKey: blockKey,
                    Key: kv.Key,
                    CanonicalValue: canonical,
                    TargetBlock: targetBlock,
                    Token: kv));
            }
        }

        if (!ReferenceEquals(fields, template.Fields))
        {
            foreach (var nested in fields.Where(f => f.Type == "blockList"))
            {
                var children = TemplateBlocks.FindInScope(scope, nested);
                CheckNumbering(children, nested, $"{blockLabel} / {nested.BlockName ?? nested.Field}", issues);
                foreach (var child in children)
                {
                    ScanScope(child.Children, child.Key, $"{blockLabel} / {child.Key}",
                        nested.Fields, template, enums, issues, child);
                }
            }
        }
    }

    /// <summary>Applies an explicit fix. <paramref name="replacementKey"/> overrides
    /// the recorded suggestion for RenameKey (the user may pick another field).
    /// Returns true when the document changed.</summary>
    public static bool ApplyFix(FaDocument document, DiagnosticIssue issue, string? replacementKey)
    {
        switch (issue.FixKind)
        {
            case DiagnosticFixKind.RenameKey:
            {
                string? target = string.IsNullOrWhiteSpace(replacementKey) ? issue.Suggestion : replacementKey;
                if (string.IsNullOrWhiteSpace(target))
                {
                    return false;
                }

                return document.RenameKey(issue.BlockKey, issue.Key!, target!, issue.TargetBlock) > 0;
            }

            case DiagnosticFixKind.RemoveKey when issue.Token != null:
                return document.RemoveToken(issue.BlockKey, issue.Token, issue.TargetBlock);

            case DiagnosticFixKind.RemoveKey:
                return document.RemoveValueAll(issue.BlockKey, issue.Key!, issue.TargetBlock) > 0;

            case DiagnosticFixKind.RemoveDuplicateKey:
                return document.RemoveDuplicateValues(
                    issue.BlockKey, issue.Key!, issue.TargetBlock, issue.LastValueWins) > 0;

            case DiagnosticFixKind.RemoveDuplicateBlock:
            {
                if (string.IsNullOrEmpty(issue.Key))
                {
                    return false;
                }

                var blocks = document.Tokens.OfType<FaBlockToken>()
                    .Where(b => b.Key.Equals(issue.Key, StringComparison.OrdinalIgnoreCase))
                    .Skip(1)
                    .ToList();
                foreach (var block in blocks)
                {
                    document.RemoveBlock(block);
                }

                return blocks.Count > 0;
            }

            case DiagnosticFixKind.ApplyCanonicalValue:
            {
                // Other occurrences of the key may hold valid values.
                if (string.IsNullOrEmpty(issue.CanonicalValue) || issue.Token == null ||
                    !document.Descendants().Contains(issue.Token))
                {
                    return false;
                }

                issue.Token.SetValue(issue.CanonicalValue, issue.Token.IsValueQuoted);
                return true;
            }

            case DiagnosticFixKind.SplitLines:
                return SplitLines(document, issue);

            case DiagnosticFixKind.SeparateComment:
            {
                if (issue.Token is not { } token || !document.Descendants().Contains(token))
                {
                    return false;
                }

                int comment = token.Value.IndexOf("//", StringComparison.Ordinal);
                if (comment > 0)
                {
                    token.TrailingComment = token.Value[comment..] + token.TrailingWhitespace + token.TrailingComment;
                    token.Value = token.Value[..comment].TrimEnd();
                }

                token.TrailingWhitespace = " ";
                return true;
            }

            default:
                return false;
        }
    }

    private static bool SplitLines(FaDocument document, DiagnosticIssue issue)
    {
        var block = issue.TargetBlock ?? (issue.BlockKey == null ? null : document.FindBlock(issue.BlockKey));
        if (block == null ? issue.BlockKey != null : !document.Descendants().Contains(block))
        {
            return false;
        }

        var keys = issue.SharedLineKeys ?? [];
        var scope = block?.Children ?? document.Tokens;
        for (int i = scope.Count - 1; i >= 0; i--)
        {
            if (scope[i] is not FaKeyValueToken token || !LineLayout.IsPairList(token, keys))
            {
                continue;
            }

            var (first, pairs) = LineLayout.SplitValue(token.Value);
            var added = pairs.Select(p => new FaKeyValueToken
            {
                LeadingWhitespace = " ", Key = p.Key, KeySeparator = " ", Value = p.Value, IsValueQuoted = p.Quoted
            }).ToList();
            var last = added[^1];
            (last.TrailingWhitespace, last.TrailingComment, last.LineEnding) =
                (token.TrailingWhitespace, token.TrailingComment, token.LineEnding);
            token.Value = first;
            token.TrailingWhitespace = token.TrailingComment = token.LineEnding = string.Empty;
            scope.InsertRange(i + 1, added);
        }

        document.SplitLines(block, t => t is FaKeyValueToken kv && keys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) ||
                                        ReferenceEquals(t, scope[0]));
        return true;
    }

    private static string? FindClosest(string token, IReadOnlyList<string> candidates)
    {
        string? best = null;
        int bestDistance = int.MaxValue;
        foreach (string candidate in candidates)
        {
            int distance = Levenshtein(token, candidate);
            int threshold = candidate.Length >= 8 ? 3 : 2;
            if (distance <= threshold && distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Builds the corrected full pipe-list value for an enum-family
    /// field: every invalid token is replaced by its closest enum token
    /// (case-insensitive id match first). Returns null when any token has no
    /// safe fix, so ApplyCanonicalValue never mangles multi-token lists.</summary>
    private static string? BuildCanonicalFullValue(string value, FieldTemplate field, EnumDataService enums)
    {
        if (string.IsNullOrWhiteSpace(field.EnumRef))
        {
            return null;
        }

        var values = enums.GetFieldValues(field);
        if (values.Count == 0)
        {
            return null;
        }

        if (field.StoreEnumIndex)
        {
            // The file holds the position in the enum list, never the token.
            string token = value.Trim();
            string? match = values.FirstOrDefault(v => v.Value.Equals(token, StringComparison.OrdinalIgnoreCase))?.Value
                ?? FindClosest(token, values.Select(v => v.Value).ToList());
            int index = values.ToList().FindIndex(v => v.Value == match);
            return index < 0 ? null : index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        bool changed = false;
        var corrected = new List<string>();
        foreach (string rawToken in value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // enumLevels tokens carry ",level"; the id part is what gets matched.
            int comma = rawToken.IndexOf(',');
            string id = comma > 0 ? rawToken[..comma].Trim() : rawToken.Trim();
            string suffix = comma > 0 ? rawToken[comma..] : string.Empty;

            var exact = values.FirstOrDefault(v => v.Value.Equals(id, StringComparison.OrdinalIgnoreCase));
            string replacement;
            if (exact != null)
            {
                if (exact.Value.Equals(id, StringComparison.Ordinal))
                {
                    corrected.Add(rawToken); // valid as authored
                    continue;
                }

                replacement = exact.Value + suffix; // canonical casing only
            }
            else
            {
                int threshold = id.Length >= 8 ? 3 : 2;
                var nearest = values
                    .Select(v => (Value: v.Value, Distance: Levenshtein(id, v.Value)))
                    .Where(x => x.Distance > 0 && x.Distance <= threshold)
                    .OrderBy(x => x.Distance)
                    .Take(2)
                    .ToList();
                if (nearest.Count == 0 || (nearest.Count == 2 && nearest[0].Distance == nearest[1].Distance))
                {
                    return null; // no safe fix: nothing is close, or several names are equally close
                }

                replacement = nearest[0].Value + suffix;
            }

            if (!replacement.Equals(rawToken, StringComparison.Ordinal))
            {
                changed = true;
            }

            corrected.Add(replacement);
        }

        if (!changed)
            return null;

        string candidate = string.Join("|", corrected);
        return field.StandaloneValues is { Count: > 0 } &&
               MbchValidator.ValidateValue(field.Field, candidate, field, enums) != null
            ? null : candidate;
    }

    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0)
        {
            return b.Length;
        }

        if (b.Length == 0)
        {
            return a.Length;
        }

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int substitution = previous[j - 1] + (char.ToLowerInvariant(a[i - 1]) == char.ToLowerInvariant(b[j - 1]) ? 0 : 1);
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), substitution);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
