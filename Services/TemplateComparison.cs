using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed class FieldChange(string name, string scope, string? before, string? after, Func<string> restore)
{
    public string Name => name;
    public string Scope => scope;
    public string Before => before ?? "(absent)";
    public string After => after ?? "(absent)";
    public string Kind => before == null ? "Added" : after == null ? "Removed" : "Modified";
    internal string Restore() => restore();
}

internal sealed class TemplateComparison(TemplateService templates, FormatTemplate template,
    CancellationToken cancellation)
{
    private readonly List<FieldChange> _changes = [];
    private sealed record Item(FaToken Token, int Index, string Key, string Label, FieldTemplate? Field);

    public static IReadOnlyList<FieldChange> Compare(GameFile file, string before, string after,
        TemplateService templates, FormatTemplate template, CancellationToken token)
    {
        var original = file.ParseText(before);
        token.ThrowIfCancellationRequested();
        var edited = file.ParseText(after);
        var comparison = new TemplateComparison(templates, template, token);
        comparison.CompareScope(original.Tokens, edited.Tokens, null, "", edited.Serialize);
        return comparison._changes;
    }

    private void CompareScope(List<FaToken> before, List<FaToken> after, FieldTemplate? parent,
        string path, Func<string> render)
    {
        var left = Index(before, parent, path.Length == 0);
        var right = Index(after, parent, path.Length == 0);
        AlignRepeatedFields(left, right);
        foreach (string key in left.Keys.Union(right.Keys, StringComparer.OrdinalIgnoreCase))
        {
            cancellation.ThrowIfCancellationRequested();
            left.TryGetValue(key, out var old);
            right.TryGetValue(key, out var edited);
            var item = edited ?? old!;
            if (item.Token is FaBlockToken && item.Field?.Type != "rawBlockList")
            {
                string scope = path.Length == 0 ? item.Label : $"{path} / {item.Label}";
                var a = old?.Token as FaBlockToken;
                var b = edited?.Token as FaBlockToken;
                if (b == null)
                {
                    // Restore only the requested field in a missing block, using its original braces.
                    var shell = a!.CopyShell();
                    CompareScope(a.Children, shell.Children, item.Field, scope, () =>
                        RenderEdit(after, InsertionPoint(old!, left, right, after.Count), null, shell, render));
                }
                else if (a == null)
                {
                    CompareScope([], b.Children, item.Field, scope, () => b.Children.Count == 0
                        ? RenderEdit(after, edited!.Index, b, null, render) : render());
                }
                else
                    CompareScope(a.Children, b.Children, item.Field, scope, render);
                continue;
            }

            string? original = Value(old);
            string? value = Value(edited);
            if (original == value) continue;
            _changes.Add(new FieldChange(item.Label, path, original, value, () =>
            {
                int index = edited?.Index ?? InsertionPoint(old!, left, right, after.Count);
                FaToken? replacement = old?.Token;
                if (old?.Token is FaKeyValueToken previous && edited?.Token is FaKeyValueToken now)
                {
                    // Keep independent raw edits to indentation, comments and line endings.
                    replacement = new FaKeyValueToken
                    {
                        LeadingWhitespace = now.LeadingWhitespace, Key = now.Key, IsKeyQuoted = now.IsKeyQuoted,
                        KeySeparator = now.KeySeparator.Length == 0 ? previous.KeySeparator : now.KeySeparator,
                        Value = previous.Value, IsValueQuoted = previous.IsValueQuoted,
                        HasClosingQuote = previous.HasClosingQuote, TrailingWhitespace = now.TrailingWhitespace,
                        TrailingComment = now.TrailingComment, LineEnding = now.LineEnding
                    };
                }
                return RenderEdit(after, index, edited?.Token, replacement, render);
            }));
        }
    }

    // The lists belong to a private parse of the comparison snapshot, never the live editor.
    private static string RenderEdit(List<FaToken> scope, int index, FaToken? previous, FaToken? replacement,
        Func<string> render)
    {
        if (previous != null) scope.RemoveAt(index);
        if (replacement != null) scope.Insert(index, replacement);
        try { return render(); }
        finally
        {
            if (replacement != null) scope.RemoveAt(index);
            if (previous != null) scope.Insert(index, previous);
        }
    }

    // An insertion or deletion before an unchanged repeated value must not
    // make every later occurrence appear modified.
    private static void AlignRepeatedFields(Dictionary<string, Item> left, Dictionary<string, Item> right)
    {
        var repeated = left.Values.Concat(right.Values).Where(i => i.Token is FaKeyValueToken)
            .GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 2);
        foreach (var group in repeated.ToList())
        {
            string prefix = $"field:{group.Key}:";
            int n = 0, m = 0;
            while (left.ContainsKey(prefix + (n + 1))) n++;
            while (right.ContainsKey(prefix + (m + 1))) m++;
            if (n == m) continue;
            var shorter = n < m ? left : right;
            var longer = n < m ? right : left;
            int gap = Math.Abs(n - m);
            for (int i = Math.Min(n, m); i > 0; i--)
            {
                var item = shorter[prefix + i];
                if (Value(item) != Value(longer[prefix + (i + gap)])) break;
                shorter.Remove(prefix + i);
                shorter.Add(prefix + (i + gap), item);
            }
        }
    }

    private static int InsertionPoint(Item removed, Dictionary<string, Item> left,
        Dictionary<string, Item> right, int count)
    {
        int position = Math.Min(count, removed.Index);
        foreach (var (key, sibling) in left)
        {
            if (!right.TryGetValue(key, out var match)) continue;
            if (sibling.Index < removed.Index) position = Math.Max(position, match.Index + 1);
            if (sibling.Index > removed.Index) position = Math.Min(position, match.Index);
        }
        return position;
    }

    private static string? Value(Item? item) => item?.Token switch
    {
        FaKeyValueToken field => field.Value.Length > 0 ? field.Value :
            field.IsValueQuoted ? "\"\"" : "(present)",
        FaListToken list => string.Join(", ", list.Items.Select(i => i.Value)),
        FaBlockToken block when item.Field?.Type == "rawBlockList" => FaSerializer.Serialize(block.Children),
        FaBlockToken block => block.RawText,
        _ => null
    };

    private Dictionary<string, Item> Index(List<FaToken> tokens, FieldTemplate? parent, bool root)
    {
        var fields = parent?.Fields ?? template.Fields;
        var result = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        bool header = root ? template.IsTopLevel && !template.IsBlockEntries : parent == null;
        FieldTemplate? raw = null;
        for (int i = 0; i < tokens.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var token = tokens[i];
            string? key = token switch { FaKeyValueToken kv => kv.Key, FaBlockToken b => b.Key, FaListToken l => l.Key, _ => null };
            if (key == null) continue;
            FieldTemplate? descriptor;
            string label;
            bool block = token is FaBlockToken;
            if (root && fields.FirstOrDefault(f => f.Marker != null && Same(f.Marker, key)) is { } marker)
            {
                raw = marker;
                continue;
            }
            if (block)
            {
                bool main = root && (template.IsBlockEntries || Same(template.HeaderBlock, key));
                descriptor = main ? null : raw ?? fields.FirstOrDefault(f => f.Type switch
                {
                    "anonymousBlocks" => key.Length == 0 && !root,
                    "blockList" or "rawBlockList" => f.Marker == null &&
                        (f.BlockNamesFrom != null
                            ? TemplateBlocks.IsListBlock(tokens, f, key)
                            : key.StartsWith(f.BlockName ?? f.Field, StringComparison.OrdinalIgnoreCase)),
                    "block" => TemplateBlocks.IsBlockOf((FaBlockToken)token, f),
                    "repeatedBlocks" => root && TemplateBlocks.RepeatedName((FaBlockToken)token, f) != null,
                    "classList" => Same(f.BlockName ?? f.Field, key),
                    _ => false
                });
                if (!main && descriptor == null) continue;
                if (descriptor?.HeaderValue is { } name) key = $"{key} {name}";
                label = key.Length > 0 ? key : root ? "Block" : "Stage";
            }
            else
            {
                descriptor = fields.FirstOrDefault(f => f.IsScalar && f.Matches(key) &&
                    (parent != null || (f.Type == "multilineString" ? root : header)));
                if (descriptor == null && header) descriptor = templates.FindDynamicField(template, key);
                if (descriptor == null) continue;
                label = string.IsNullOrEmpty(descriptor.Label) ? key : descriptor.Label;
                if (!Same(label, key)) label += $" ({key})";
            }

            string id = (block ? "block:" : "field:") + key;
            int occurrence = counts[id] = counts.GetValueOrDefault(id) + 1;
            if (occurrence > 1 || key.Length == 0 || descriptor is { Repeated: true } or { PerOccurrence: true })
                label += $" [{occurrence}]";
            result.Add($"{id}:{occurrence}", new(token, i, key, label, descriptor));
        }
        return result;
    }

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
