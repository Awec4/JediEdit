using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Models.Fa;

public sealed partial class FaDocument
{
    /// <summary>Adds a value to the last list whose key matches. A plain value becomes a list with both
    /// values, and without either a new list is made. <paramref name="replaced"/> gets the entry that
    /// takes the place of a plain value.</summary>
    internal FaListItemToken AddListEntry(FaBlockToken block, Func<string, bool> matches, string key, string value,
        Action<FaToken, FaToken>? replaced = null)
    {
        InvalidateOffsets();
        string eol = FileLineEnding();
        var scope = block.Children;
        int index = scope.FindLastIndex(t => t is FaListToken list && matches(list.Key));
        if (index < 0)
        {
            index = scope.FindLastIndex(t => t is FaKeyValueToken pair && matches(pair.Key));
            string indent = index >= 0 ? ((FaKeyValueToken)scope[index]).LeadingWhitespace : block.ChildIndent;
            var created = new FaListToken
            {
                LeadingWhitespace = indent, Key = key, OpenGapRaw = eol + indent, OpenLineEnding = eol,
                CloseLeadingWhitespace = indent, CloseLineEnding = eol
            };
            if (index < 0)
            {
                InsertLine(scope, scope.Count, created, block, eol);
                index = scope.IndexOf(created);
            }
            else
            {
                var pair = (FaKeyValueToken)scope[index];
                created.Key = pair.Key;
                created.IsKeyQuoted = pair.IsKeyQuoted;
                created.CloseLineEnding = pair.LineEnding.Length > 0 ? pair.LineEnding : eol;
                var first = NewItem(indent + "\t", pair.Value, eol);
                first.TrailingWhitespace = pair.TrailingComment.Length > 0 ? pair.TrailingWhitespace : string.Empty;
                first.TrailingComment = pair.TrailingComment;
                created.Children.Add(first);
                scope[index] = created;
                // A pair may share its line with the text before it.
                if (index > 0) EndLine(scope[index - 1], eol);
                else if (block.BraceLineEnding.Length == 0) block.BraceLineEnding = eol;
                replaced?.Invoke(pair, first);
            }
        }

        var target = (FaListToken)scope[index];
        if (target.OpenLineEnding.Length == 0) target.OpenLineEnding = eol;
        int last = target.Children.FindLastIndex(t => t is FaListItemToken);
        string itemIndent = target.Items.LastOrDefault(i => i.LeadingWhitespace.Length > 0)?.LeadingWhitespace
                            ?? target.LeadingWhitespace + "\t";
        var item = NewItem(itemIndent, value, eol);
        if (last >= 0) EndLine(target.Children[last], eol);
        target.Children.Insert(last + 1, item);
        return item;
    }

    private static FaListItemToken NewItem(string leading, string value, string eol)
    {
        var item = FaListItemToken.Parsed(leading, value, quoted: true);
        item.LineEnding = eol;
        return item;
    }

    /// <summary>Removes one value of a list or a plain pair. Comments stay. A list without values and
    /// comments goes too, because the game would report it as empty.</summary>
    internal void RemoveListEntry(List<FaToken> scope, FaToken token, FaBlockToken? ownerBlock = null)
    {
        InvalidateOffsets();
        if (token is FaKeyValueToken)
        {
            int pairIndex = scope.IndexOf(token);
            RemoveLine(scope, pairIndex);
            if (pairIndex == 0)
            {
                ownerBlock?.FoldFirstChildLeadingWhitespace();
            }

            return;
        }

        int owner = scope.FindIndex(t => t is FaListToken l && l.Children.Contains(token));
        var list = (FaListToken)scope[owner];
        var item = (FaListItemToken)token;
        int index = list.Children.IndexOf(item);
        if (item.TrailingComment.Length > 0)
        {
            list.Children[index] = new FaCommentToken
            {
                Text = item.LeadingWhitespace + item.TrailingComment, LineEnding = item.LineEnding
            };
        }
        else
        {
            // The line break belongs to the last value on the line.
            if (item.LineEnding.Length > 0 && index > 0 && list.Children[index - 1] is FaListItemToken { LineEnding.Length: 0 } previous)
                previous.LineEnding = item.LineEnding;
            list.Children.RemoveAt(index);
        }

        if (list.Items.Any()) return;
        var comments = list.Children.OfType<FaCommentToken>().Cast<FaToken>().ToList();
        scope.RemoveAt(owner);
        if (list.OpenTrailing.Trim().Length > 0)
            comments.Insert(0, new FaCommentToken { Text = list.LeadingWhitespace + list.OpenTrailing.Trim(), LineEnding = list.OpenLineEnding });
        if (list.OpenGapRaw.Contains("//") || list.OpenGapRaw.Contains("/*"))
            comments.InsertRange(0, FaParser.ParseFragment(list.OpenGapRaw.TrimEnd(' ', '\t')).OfType<FaCommentToken>());
        if (list.CloseTrailing.Trim().Length > 0)
            comments.Add(new FaCommentToken { Text = list.LeadingWhitespace + list.CloseTrailing.Trim(), LineEnding = list.CloseLineEnding });
        scope.InsertRange(owner, comments);
        foreach (var comment in comments) EndLine(comment, FileLineEnding());
        if (owner == 0)
        {
            ownerBlock?.FoldFirstChildLeadingWhitespace();
        }
    }

    /// <summary>Inserts a finished block on lines of its own.</summary>
    internal void InsertBlock(List<FaToken> scope, int index, FaBlockToken block) =>
        InsertLine(scope, index, block, null, FileLineEnding());

    /// <summary>Swaps two blocks. A missing line break at the end of the file must not join them.</summary>
    internal void SwapBlocks(List<FaToken> scope, FaBlockToken first, FaBlockToken second)
    {
        InvalidateOffsets();
        string eol = FileLineEnding();
        EndLine(first, eol);
        EndLine(second, eol);
        int a = scope.IndexOf(first), b = scope.IndexOf(second);
        (scope[a], scope[b]) = (scope[b], scope[a]);
    }
}
