using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>Resolves blockList fields to their document blocks, including
/// name-sourced lists (.siege teams) and lists nested inside another block.</summary>
public static partial class TemplateBlocks
{
    public static List<FaBlockToken> Find(FaDocument document, FieldTemplate list, FaBlockToken? parent = null)
    {
        if (parent == null && list.BlockNamesFrom != null)
        {
            var names = NamesFrom(document.Tokens, list.BlockNamesFrom)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return document.Tokens.OfType<FaBlockToken>()
                .Where(b => b.Key.Length > 0 && names.Contains(b.Key))
                .ToList();
        }

        return FindInScope(parent?.Children ?? document.Tokens, list);
    }

    public static List<FaBlockToken> FindInScope(IEnumerable<FaToken> scope, FieldTemplate list)
    {
        string prefix = list.BlockName ?? list.Field;
        return scope.OfType<FaBlockToken>()
            .Where(b => b.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>The ordered blocks of a <c>repeatedBlocks</c> field with their labels, such as "Particle 2".
    /// The number is the position among all of them.</summary>
    public static IEnumerable<(FaBlockToken Block, string Label)> Repeated(IEnumerable<FaToken> scope, FieldTemplate field) =>
        scope.OfType<FaBlockToken>().Where(b => RepeatedName(b, field) != null)
            .Select((b, i) => (b, $"{RepeatedName(b, field)} {i + 1}"));

    public static string? RepeatedName(FaBlockToken block, FieldTemplate field) =>
        field.BlockNames?.Find(name => name.Equals(block.Key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Single blocks inside another block, such as the size of an effect primitive.</summary>
    public static IEnumerable<FieldTemplate> ChildBlocks(IEnumerable<FieldTemplate> fields) =>
        fields.Where(f => f.Type == "block" && f.HeaderValue == null);

    /// <summary>Whether a block is the one a <c>block</c> field edits, by key and, if the field has one, header value.</summary>
    public static bool IsBlockOf(FaBlockToken block, FieldTemplate field) =>
        (field.BlockName == null ? field.Matches(block.Key) : block.Key.Equals(field.BlockName, StringComparison.OrdinalIgnoreCase)) &&
        (field.HeaderValue == null || HeaderName(block).Equals(field.HeaderValue, StringComparison.OrdinalIgnoreCase));

    /// <summary>The name after a block's key, without the comments that the game skips around it.</summary>
    private static string HeaderName(FaBlockToken block) => block.IsHeaderValueQuoted || !block.HeaderValue.Contains("/*")
        ? block.HeaderValue : HeaderComment().Replace(block.HeaderValue, " ").Trim();

    [GeneratedRegex(@"(?<!\S)/\*.*?\*/")]
    private static partial Regex HeaderComment();

    /// <summary>Fields for blocks inside an entry that are told apart by a name after their key (.wpn attacks).</summary>
    public static IEnumerable<FieldTemplate> NamedBlocks(IEnumerable<FieldTemplate> fields) =>
        fields.Where(f => f.Type == "block" && f.HeaderValue != null);

    /// <summary>Whether a key opens such a block, whatever name follows it.</summary>
    public static bool IsNamedBlockKey(IEnumerable<FieldTemplate> fields, string key) =>
        NamedBlocks(fields).Any(f => key.Equals(f.BlockName ?? f.Field, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the name for a named block's key without a value is on a later line, with its
    /// brace. The game accepts that, but the parser keeps the two apart as a key and a block.</summary>
    public static bool HasNameBelow(List<FaToken> scope, FaKeyValueToken key, IEnumerable<FieldTemplate> fields)
    {
        // A quoted blank is a name to the game, and not a valid one.
        if (key.Value.Length > 0 || key.IsValueQuoted) return false;
        var next = scope.Skip(scope.IndexOf(key) + 1).FirstOrDefault(t => t is not (FaBlankToken or FaCommentToken));
        // The game reads main{ as one word.
        return next is FaBlockToken { HeaderValue.Length: 0 } block &&
            (block.IsKeyQuoted || !block.BraceOnSameLine || block.KeySeparator.Length + block.BraceSeparator.Length > 0) &&
            NamedBlocks(fields).Any(f => key.Key.Equals(f.BlockName ?? f.Field, StringComparison.OrdinalIgnoreCase) &&
                block.Key.Equals(f.HeaderValue, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Number of a list block such as WeaponInfo2, or null when the key is not
    /// exactly the list name plus a plain number.</summary>
    public static int? NumberOf(FaBlockToken block, FieldTemplate list)
    {
        string prefix = list.BlockName ?? list.Field;
        if (!block.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string digits = block.Key[prefix.Length..];
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number) &&
               digits == number.ToString(CultureInfo.InvariantCulture)
            ? number
            : null;
    }

    /// <summary>First number at or after the list's start that no block uses.</summary>
    public static int FirstFreeNumber(IEnumerable<FaBlockToken> blocks, FieldTemplate list)
    {
        var used = blocks.Select(b => NumberOf(b, list)).ToHashSet();
        int number = list.StartIndex;
        while (used.Contains(number))
        {
            number++;
        }

        return number;
    }

    /// <summary>Moves later blocks down one number after <paramref name="removed"/> is gone.
    /// Shifting by one keeps blocks behind an older gap as they were.</summary>
    public static void CloseGap(IEnumerable<FaBlockToken> remaining, FieldTemplate list, int removed)
    {
        var numbered = remaining.Select(b => (Block: b, Number: NumberOf(b, list)))
            .Where(x => x.Number.HasValue).ToList();
        if (list.Numbering != null || removed < list.StartIndex || numbered.Any(x => x.Number == removed))
        {
            return;
        }

        int prefixLength = (list.BlockName ?? list.Field).Length;
        foreach (var (block, number) in numbered.Where(x => x.Number > removed))
        {
            block.InvalidateOffsets();
            block.Key = block.Key[..prefixLength] + (number!.Value - 1).ToString(CultureInfo.InvariantCulture);
        }
    }

    public static IEnumerable<string> NamesFrom(IEnumerable<FaToken> scope, string sourceBlock)
    {
        var source = scope.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals(sourceBlock, StringComparison.OrdinalIgnoreCase));
        if (source == null)
        {
            yield break;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in source.Children.OfType<FaKeyValueToken>())
        {
            string name = value.Value.Trim();
            if (name.Length > 0 && seen.Add(name))
            {
                yield return name;
            }
        }
    }

    public static bool IsListBlock(IEnumerable<FaToken> scope, FieldTemplate list, string key)
    {
        if (list.BlockNamesFrom != null)
        {
            return NamesFrom(scope, list.BlockNamesFrom)
                .Any(name => name.Equals(key, StringComparison.OrdinalIgnoreCase));
        }

        return key.StartsWith(list.BlockName ?? list.Field, StringComparison.OrdinalIgnoreCase);
    }
}
