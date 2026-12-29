using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>Old and new text of a fix, for the batch-fix preview (AUD-06).
/// Texts are trimmed and capped; they describe the change, they are not the
/// bytes that will be written beyond the fix itself.</summary>
public sealed record DiagnosticFixPreview(string OldText, string NewText);

public static partial class FileDiagnosticsService
{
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

                document.InvalidateOffsets();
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

    /// <summary>The scope a fix acts in, mirroring <see cref="FaDocument"/>:
    /// the reported block when it is still in the document, else the first
    /// block of that name, else the top level.</summary>
    private static List<FaToken> BatchScope(FaDocument document, DiagnosticIssue issue)
    {
        if (issue.TargetBlock != null && document.Descendants().Contains(issue.TargetBlock))
        {
            return issue.TargetBlock.Children;
        }

        if (issue.BlockKey != null && document.FindBlock(issue.BlockKey) is { } block)
        {
            return block.Children;
        }

        return document.Tokens;
    }

    private static List<FaKeyValueToken> Occurrences(FaDocument document, DiagnosticIssue issue) =>
        issue.Key == null ? [] : BatchScope(document, issue).OfType<FaKeyValueToken>()
            .Where(kv => kv.Key.Equals(issue.Key, StringComparison.OrdinalIgnoreCase)).ToList();

    private static List<FaBlockToken> DuplicateBlocks(FaDocument document, DiagnosticIssue issue) =>
        string.IsNullOrEmpty(issue.Key) ? [] : document.Tokens.OfType<FaBlockToken>()
            .Where(b => b.Key.Equals(issue.Key, StringComparison.OrdinalIgnoreCase)).ToList();

    private static bool InDocument(FaDocument document, FaToken? token) =>
        token != null && document.Descendants().Contains(token);

    /// <summary>Whether a batch may apply this fix without asking again
    /// (AUD-06): the fix has one possible result and does not depend on a
    /// guess. Spelling suggestions (key renames, nearest-name values) and
    /// removals of differing values are left to the single-fix button, as is
    /// anything whose target no longer matches.</summary>
    public static bool IsSafeBatchFix(FaDocument document, DiagnosticIssue issue)
    {
        switch (issue.FixKind)
        {
            case DiagnosticFixKind.None:
            case DiagnosticFixKind.RenameKey:
                return false;

            case DiagnosticFixKind.RemoveKey:
                // A blank key the game reads past, or a key the template does
                // not know and the game ignores: removing it is the only result.
                if (issue.Token != null)
                {
                    return InDocument(document, issue.Token) &&
                           issue.Token.Value.Length == 0 && !issue.Token.IsValueQuoted;
                }

                return Occurrences(document, issue).Count > 0;

            case DiagnosticFixKind.RemoveDuplicateKey:
            {
                var occurrences = Occurrences(document, issue);
                return occurrences.Count > 1 &&
                       occurrences.TrueForAll(kv => string.Equals(kv.Value, occurrences[0].Value, StringComparison.Ordinal));
            }

            case DiagnosticFixKind.RemoveDuplicateBlock:
            {
                var blocks = DuplicateBlocks(document, issue);
                return blocks.Count > 1 && blocks.Skip(1).All(b => FaDocument.DeepEquals(blocks[0], b));
            }

            case DiagnosticFixKind.ApplyCanonicalValue:
                // Only casing differs: the same token the game already accepts.
                // A nearest-name replacement is a spelling guess, so it stays
                // a single fix even when only one name is close.
                return InDocument(document, issue.Token) && !string.IsNullOrEmpty(issue.CanonicalValue) &&
                       !string.Equals(issue.Token!.Value, issue.CanonicalValue, StringComparison.Ordinal) &&
                       string.Equals(issue.Token.Value, issue.CanonicalValue, StringComparison.OrdinalIgnoreCase);

            case DiagnosticFixKind.SplitLines:
                return issue.SharedLineKeys is { Count: > 0 } &&
                       BatchScope(document, issue).OfType<FaKeyValueToken>()
                           .Any(t => LineLayout.IsPairList(t, issue.SharedLineKeys));

            case DiagnosticFixKind.SeparateComment:
            {
                if (!InDocument(document, issue.Token))
                {
                    return false;
                }

                var token = issue.Token!;
                if (token.Value.IndexOf("//", StringComparison.Ordinal) > 0)
                {
                    // An error means that the game reads "//" as part of the value, for
                    // example in a path. Whether a comment was meant is a guess.
                    return issue.Severity != DiagnosticSeverity.Error;
                }

                return (!token.IsValueQuoted && token.Value.Length > 0 &&
                        token.TrailingWhitespace.Length == 0 && token.TrailingComment.Length > 0);
            }

            default:
                return false;
        }
    }

    private static string PreviewText(string text)
    {
        text = text.Trim();
        const int max = 300;
        return text.Length <= max ? text : text[..max] + "…";
    }

    private static string JoinPreview(IEnumerable<string> texts) =>
        PreviewText(string.Join("\n", texts.Select(t => t.Trim())));

    /// <summary>The old and new text of a fix for the batch preview (AUD-06).</summary>
    public static DiagnosticFixPreview DescribeBatchFix(FaDocument document, DiagnosticIssue issue)
    {
        switch (issue.FixKind)
        {
            case DiagnosticFixKind.RemoveKey when issue.Token != null:
                return new DiagnosticFixPreview(PreviewText(issue.Token.RawText), "(line removed)");

            case DiagnosticFixKind.RemoveKey:
            {
                var occurrences = Occurrences(document, issue);
                return occurrences.Count == 0
                    ? new DiagnosticFixPreview(issue.Key ?? string.Empty, "(removed)")
                    : new DiagnosticFixPreview(JoinPreview(occurrences.Select(kv => kv.RawText)), "(removed)");
            }

            case DiagnosticFixKind.RemoveDuplicateKey:
            {
                var occurrences = Occurrences(document, issue);
                if (occurrences.Count == 0)
                {
                    return new DiagnosticFixPreview(issue.Key ?? string.Empty, "(duplicates removed)");
                }

                var kept = issue.LastValueWins ? occurrences[^1] : occurrences[0];
                var removed = occurrences.Where(kv => !ReferenceEquals(kv, kept)).Select(kv => kv.RawText);
                return new DiagnosticFixPreview(JoinPreview(removed), PreviewText(kept.RawText));
            }

            case DiagnosticFixKind.RemoveDuplicateBlock:
            {
                var blocks = DuplicateBlocks(document, issue);
                return blocks.Count == 0
                    ? new DiagnosticFixPreview(issue.Key ?? string.Empty, "(duplicates removed)")
                    : new DiagnosticFixPreview(JoinPreview(blocks.Skip(1).Select(b => b.RawText)),
                        PreviewText(blocks[0].RawText));
            }

            case DiagnosticFixKind.ApplyCanonicalValue when issue.Token != null:
            {
                var token = issue.Token;
                string oldText = PreviewText(token.RawText);
                string value = token.IsValueQuoted ? $"\"{issue.CanonicalValue}\"" : issue.CanonicalValue ?? string.Empty;
                string newText = PreviewText($"{token.Key}{token.KeySeparator}{value}");
                return new DiagnosticFixPreview(oldText, newText);
            }

            case DiagnosticFixKind.RenameKey:
                return new DiagnosticFixPreview(issue.Key ?? string.Empty,
                    string.IsNullOrWhiteSpace(issue.Suggestion) ? "(renamed)" : issue.Suggestion);

            case DiagnosticFixKind.SplitLines:
            {
                var keys = issue.SharedLineKeys ?? [];
                var oldLines = new List<string>();
                var newLines = new List<string>();
                foreach (var token in BatchScope(document, issue).OfType<FaKeyValueToken>()
                             .Where(t => LineLayout.IsPairList(t, keys)))
                {
                    oldLines.Add(token.RawText);
                    var (first, pairs) = LineLayout.SplitValue(token.Value);
                    newLines.Add($"{token.Key}{token.KeySeparator}{first}");
                    newLines.AddRange(pairs.Select(p => $"{p.Key} {p.Value}"));
                }

                return oldLines.Count == 0
                    ? new DiagnosticFixPreview(issue.Key ?? string.Empty, "(split lines)")
                    : new DiagnosticFixPreview(JoinPreview(oldLines), JoinPreview(newLines));
            }

            case DiagnosticFixKind.SeparateComment when issue.Token != null:
            {
                var token = issue.Token;
                string after = token.Value;
                string comment = token.TrailingComment;
                int at = token.Value.IndexOf("//", StringComparison.Ordinal);
                if (at > 0)
                {
                    comment = token.Value[at..] + token.TrailingWhitespace + token.TrailingComment;
                    after = token.Value[..at].TrimEnd();
                }

                string New() => PreviewText(comment.Length > 0 ? $"{token.Key} {after} {comment}" : $"{token.Key} {after}");
                return new DiagnosticFixPreview(PreviewText(token.RawText), New());
            }

            default:
                return new DiagnosticFixPreview(issue.Key ?? string.Empty, issue.Message);
        }
    }

    private static bool SplitLines(FaDocument document, DiagnosticIssue issue)
    {
        var block = issue.TargetBlock ?? (issue.BlockKey == null ? null : document.FindBlock(issue.BlockKey));
        if (block == null ? issue.BlockKey != null : !document.Descendants().Contains(block))
        {
            return false;
        }

        document.InvalidateOffsets();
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
        // Numeric-enum numbers are stored as written (AUD-21): an unknown number is a
        // warning to keep, never a guess at the nearest known number.
        if (field.NumericEnum)
        {
            return null;
        }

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
        foreach (string rawToken in field.SplitFlags(value))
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
            else if (WeaponNames.Accepts(field, id, enums.Game))
            {
                corrected.Add(rawToken);
                continue;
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

        string candidate = string.Join(field.FlagSeparator, corrected);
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
