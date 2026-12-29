using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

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
