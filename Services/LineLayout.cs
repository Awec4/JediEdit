using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Compares how a file is spread over lines with how the game's loaders read it. A layout that the
/// game reads as intended gets a warning, and one where it loses or changes a value gets an error.
/// Rules follow OpenJK: BG_SiegeGetPairedValue (class and siege files), COM_ParseExt after
/// COM_Compress (.sab, .npc, .shader) and COM_ParseExt on the raw text (.veh, .vwp, .wpn, .itm, items.dat, weapons.dat).
/// For .dat and .wpn files and shaders the rules rest on the source; the other parser functions gave the same
/// results when called in MB2's own jampgamex86.dll.
/// </summary>
internal static partial class LineLayout
{
    private enum Loader { None, PairedValue, Tokens, TokenPerLine, Directives }

    private static Loader LoaderFor(FormatTemplate template) => template.Format.ToLowerInvariant() switch
    {
        "mbch" or "mbtc" or "scl" or "team" or "siege" => Loader.PairedValue,
        "sab" or "npc" or "items" or "itm" or "weapons" or "wpn" => Loader.Tokens,
        // Skips the rest of the line after "{" and after each value.
        "veh" or "vwp" => Loader.TokenPerLine,
        "shader" => Loader.Directives,
        _ => Loader.None
    };

    /// <summary>Text left over from quotes inside a value, by the value it belongs to. The game skips it.</summary>
    internal static Dictionary<FaKeyValueToken, List<FaKeyValueToken>> FindStrayText(
        IReadOnlyList<FaToken> scope, FormatTemplate template, Func<string, bool> isKey)
    {
        var stray = new Dictionary<FaKeyValueToken, List<FaKeyValueToken>>();
        if (LoaderFor(template) is Loader.None or Loader.Directives)
        {
            return stray;
        }

        FaKeyValueToken? owner = null;
        for (int i = 1; i < scope.Count; i++)
        {
            if (scope[i] is not FaKeyValueToken token || !SharesLineWithPrevious(scope, i))
            {
                owner = null;
                continue;
            }

            if (owner == null && !isKey(token.Key))
            {
                owner = (FaKeyValueToken)scope[i - 1];
                stray[owner] = [];
            }

            if (owner != null)
            {
                stray[owner].Add(token);
            }
        }

        // Quotes inside a value leave another quote behind. Without one, this is just an unknown key.
        foreach (var (token, text) in stray.ToList())
        {
            if (!text.Any(t => t.Key.Contains('"') || (!t.IsValueQuoted && t.Value.Contains('"'))))
            {
                stray.Remove(token);
            }
        }

        return stray;
    }

    internal static DiagnosticIssue StrayTextIssue(
        FaKeyValueToken token, string scope, string? blockKey, FaBlockToken? block) =>
        new(DiagnosticSeverity.Error, $"{scope} / {token.Key}",
            "The value ends at its second quote, so the game ignores the text after it. " +
            "Remove the quotes inside the value.",
            DiagnosticCodes.StrayTextAfterQuote, null, DiagnosticFixKind.None, blockKey, token.Key, null, block, Token: token);

    /// <summary>Checks which keys share a line, and where the closing brace is.</summary>
    internal static void CheckScope(
        IReadOnlyList<FaToken> scope, string location, string? blockKey, FaBlockToken? block,
        FormatTemplate template, Func<string, bool> isKey, ICollection<FaKeyValueToken> stray,
        List<DiagnosticIssue> issues)
    {
        var loader = LoaderFor(template);
        if (loader == Loader.None)
        {
            return;
        }

        // A closing brace that touches a word belongs to that word.
        if (block is { IsClosed: true } && TouchesBrace(scope) is { } last)
        {
            bool stops = loader == Loader.PairedValue && isKey(last.Key);
            if (stops || loader != Loader.PairedValue)
            {
                Add(DiagnosticSeverity.Error, last.Key,
                    stops ? GluedBraceMessage(last.Key) :
                        $"The game reads the closing brace as part of '{last.Key}', so the block does not end here. " +
                        "Put the brace on its own line.", [], DiagnosticCodes.GluedClosingBrace, stops);
            }
        }
        else if (loader == Loader.TokenPerLine && block is { IsClosed: true } &&
                 scope.LastOrDefault() is FaKeyValueToken { LineEnding.Length: 0 } before)
        {
            Add(DiagnosticSeverity.Error, before.Key,
                "The game skips the closing brace because it is on the same line as a value. " +
                "Put the brace on its own line.", [], DiagnosticCodes.ClosingBraceOnValueLine);
        }

        if (loader == Loader.Directives)
        {
            return;
        }

        var shared = new List<string>();
        var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < scope.Count; i++)
        {
            if (scope[i] is not FaKeyValueToken token || stray.Contains(token))
            {
                continue;
            }

            if (isKey(token.Key) && (SharesLineWithPrevious(scope, i) ||
                (loader == Loader.TokenPerLine && i == 0 && block is { BraceLineEnding.Length: 0 })))
            {
                AddShared(token.Key);
            }

            read.Add(token.Key);
            KeysInValue(token, isKey).ForEach(AddShared);
        }

        shared = shared.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (shared.Count == 0)
        {
            return;
        }

        string names = string.Join(", ", shared.Select(k => $"'{k}'"));
        if (loader == Loader.Tokens)
        {
            Add(DiagnosticSeverity.Warning, shared[0],
                $"Several keys share a line. The game reads them, but the form may not show {names} correctly. " +
                "Put each key on its own line.", shared, DiagnosticCodes.SharedLine);
        }
        else
        {
            Add(DiagnosticSeverity.Error, shared[0],
                (loader == Loader.TokenPerLine
                    ? "The game skips the rest of a line after '{' and after a value"
                    : "The game reads only the first key on a line") +
                $", so it ignores {names}. Put each key on its own line.", shared, DiagnosticCodes.SharedLine);
        }

        // The paired-value reader uses the first match, so skipping a repeated key loses nothing.
        void AddShared(string key)
        {
            if (loader != Loader.PairedValue || !read.Contains(key))
            {
                shared.Add(key);
            }
        }

        void Add(DiagnosticSeverity severity, string key, string message, IReadOnlyCollection<string> keys, string code, bool major = false) =>
            issues.Add(new DiagnosticIssue(severity, $"{location} / {key}", message, code, null, DiagnosticFixKind.SplitLines,
                blockKey, key, null, block, IsMajor: major, SharedLineKeys: keys));
    }

    /// <summary>Checks what the game reads of one unquoted value, and returns that part. Returns null
    /// when an issue already explains why the value is wrong.</summary>
    internal static string? CheckValue(
        FaKeyValueToken token, FieldTemplate field, string location, string? blockKey, FaBlockToken? block,
        FormatTemplate template, Func<string, bool> isKey, Func<string, bool> isValid, List<DiagnosticIssue> issues)
    {
        var loader = LoaderFor(template);
        if (loader == Loader.None || token.IsValueQuoted)
        {
            return token.Value;
        }

        bool isNumber = field.Type is "int" or "float" or "bool" or "bitmask";
        if (HasGluedComment(token))
        {
            Add(DiagnosticSeverity.Warning,
                $"The comment touches the value. The game reads '{token.Value}', but put a space before '//'.",
                DiagnosticFixKind.SeparateComment, DiagnosticCodes.CommentTouchesValue);
        }

        string value = token.Value;
        int comment = value.IndexOf("//", StringComparison.Ordinal);
        if (comment > 0 && loader is Loader.Tokens or Loader.TokenPerLine)
        {
            value = value[..comment].TrimEnd();
            bool readable = isNumber && isValid(value);
            Add(readable ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                readable
                    ? $"The comment touches the value. The game reads {value}, but put a space before '//'."
                    : "The game reads '//' as part of this value. Put a space before it to start a comment.",
                DiagnosticFixKind.SeparateComment, DiagnosticCodes.CommentTouchesValue);
            if (!readable)
            {
                return null;
            }
        }

        // Vectors and directives take several words.
        if (loader == Loader.Directives || field.Type is "vector3" or "directive" ||
            value.IndexOfAny([' ', '\t']) is not (> 0 and var end))
        {
            return value;
        }

        string first = value[..end];
        if (KeysInValue(token, isKey).Count > 0)
        {
            return first;
        }

        bool sameMeaning = (isNumber || field.Type == "enum") && isValid(first);
        Add(sameMeaning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
            sameMeaning
                ? $"The game reads only '{first}' and ignores the rest of the line. Put '//' before a comment."
                : $"The game reads only '{first}', because an unquoted value ends at the first space. " +
                  "Put the value in quotes, or remove the spaces.",
            DiagnosticFixKind.None, DiagnosticCodes.ValueTruncatedAtSpace);
        return sameMeaning ? first : null;

        void Add(DiagnosticSeverity severity, string message, DiagnosticFixKind fix, string code) =>
            issues.Add(new DiagnosticIssue(severity, $"{location} / {token.Key}", message, code, null, fix,
                blockKey, token.Key, null, block, Token: token));
    }

    /// <summary>Blocks of a class or siege file that the game does not find, because it expects "{" right
    /// after the name. It skips one comment there only when that comment touches the name.</summary>
    internal static void CheckBlockHeaders(
        FaDocument document, FormatTemplate template, List<DiagnosticIssue> issues)
    {
        if (LoaderFor(template) != Loader.PairedValue)
        {
            return;
        }

        foreach (var block in document.Descendants().OfType<FaBlockToken>().Where(b => b.Key.Length > 0))
        {
            if (block.HeaderTrailingWhitespace.Contains("//") || !string.IsNullOrWhiteSpace(block.OpenGapRaw))
            {
                issues.Add(new DiagnosticIssue(DiagnosticSeverity.Error, block.Key,
                    $"The game ignores this block because of the comment between '{block.Key}' and '{{'. " +
                    "Move the comment above the name or below the brace.",
                    DiagnosticCodes.BlockHeaderComment, null, DiagnosticFixKind.None, block.Key, null, null, block));
            }
        }
    }

    /// <summary>Values that run into the end of the text in a class or siege file, which stops the game:
    /// one without a closing quote, or one that touches its block's closing brace, because the game
    /// copies a block without that brace.</summary>
    internal static IEnumerable<(string? Block, string Key, string Message, string Code)> FindFatalValues(
        FaDocument document, FormatTemplate template, Func<string, bool> isKey)
    {
        if (LoaderFor(template) != Loader.PairedValue)
        {
            yield break;
        }

        if (Unquoted(document.Tokens) is { } topLevel)
        {
            yield return (null, topLevel.Key, MissingQuoteMessage(topLevel.Key), DiagnosticCodes.MissingClosingQuote);
        }

        foreach (var block in document.Descendants().OfType<FaBlockToken>())
        {
            if (Unquoted(block.Children) is { } open)
            {
                yield return (block.Key, open.Key, MissingQuoteMessage(open.Key), DiagnosticCodes.MissingClosingQuote);
            }

            if (block.IsClosed && TouchesBrace(block.Children) is { } last && isKey(last.Key))
            {
                yield return (block.Key, last.Key, GluedBraceMessage(last.Key), DiagnosticCodes.GluedClosingBrace);
            }
        }

        // The game also ends a quoted value at a comment, so that one does not run on.
        FaKeyValueToken? Unquoted(IReadOnlyList<FaToken> scope) =>
            scope.LastOrDefault() is FaKeyValueToken { IsValueQuoted: true, HasClosingQuote: false } last &&
            isKey(last.Key) && !last.Value.Contains("//") ? last : null;
    }

    private static string MissingQuoteMessage(string key) =>
        $"The value of '{key}' has no closing quote, so it runs to the end of the file.";

    internal static string GluedBraceMessage(string key) =>
        $"The closing brace touches the value of '{key}'. Put the brace on its own line.";

    private static bool HasGluedComment(FaKeyValueToken token) =>
        !token.IsValueQuoted && token.Value.Length > 0 &&
        token.TrailingWhitespace.Length == 0 && token.TrailingComment.Length > 0;

    private static FaKeyValueToken? TouchesBrace(IReadOnlyList<FaToken> scope) =>
        scope.LastOrDefault() is FaKeyValueToken
        {
            IsValueQuoted: false, LineEnding.Length: 0, TrailingWhitespace.Length: 0, TrailingComment.Length: 0
        } last ? last : null;

    private static bool SharesLineWithPrevious(IReadOnlyList<FaToken> scope, int index) =>
        index > 0 && scope[index - 1] is FaKeyValueToken { LineEnding.Length: 0 };

    /// <summary>The keys in an unquoted value like <c>100 maxarmor 50</c>. Empty unless the whole
    /// value continues as pairs of known keys, so ordinary text is never taken for keys.</summary>
    private static List<string> KeysInValue(FaKeyValueToken token, Func<string, bool> isKey)
    {
        if (token.IsValueQuoted || token.Value.IndexOfAny([' ', '\t']) < 0)
        {
            return [];
        }

        var words = WordPattern().Matches(token.Value);
        var keys = words.Where((_, i) => i % 2 == 1).Select(w => w.Value).ToList();
        return words.Count % 2 == 1 && keys.All(isKey) ? keys : [];
    }

    /// <summary>Splits <c>100 maxarmor 50</c> into its first value and the pairs after it.</summary>
    internal static (string First, List<(string Key, string Value, bool Quoted)> Pairs) SplitValue(string value)
    {
        var words = WordPattern().Matches(value).Select(m => m.Value).ToList();
        var pairs = new List<(string, string, bool)>();
        for (int i = 1; i + 1 < words.Count; i += 2)
        {
            bool quoted = words[i + 1].StartsWith('"');
            pairs.Add((words[i], quoted ? words[i + 1][1..^1] : words[i + 1], quoted));
        }

        return (words[0], pairs);
    }

    internal static bool IsPairList(FaKeyValueToken token, IReadOnlyCollection<string> keys) =>
        KeysInValue(token, key => keys.Contains(key, StringComparer.OrdinalIgnoreCase)).Count > 0;

    [GeneratedRegex("\"[^\"]*\"|[^\\s\"]\\S*")]
    private static partial Regex WordPattern();
}
