using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>Resolves blockList fields to their document blocks, including
/// name-sourced lists (.siege teams) and lists nested inside another block.</summary>
public static class TemplateBlocks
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
