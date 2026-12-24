using System;
using System.Collections.Generic;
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
