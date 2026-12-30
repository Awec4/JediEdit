using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JediEdit.Models.Fa;

public sealed partial class FaDocument
{
    public List<FaToken> Tokens { get; } = new List<FaToken>();
    internal bool ExceededNestingLimit { get; set; }

    public string Serialize() => FaSerializer.Serialize(Tokens);

    /// <summary>Encoding of the file this text belongs to. The game's size limits count its bytes.</summary>
    internal Encoding Encoding { get; set; } = Encoding.UTF8;

    internal int BomLength { get; set; }

    internal int ByteCount(string text) => Encoding.GetByteCount(text);

    /// <summary>Size on disk of the whole file with this <paramref name="serialized"/> text.</summary>
    internal int FileSize(string serialized) => BomLength + ByteCount(serialized);

    internal System.Threading.Lock DocumentLock { get; set; } = new();
    private readonly record struct Position(int Offset, int TopLevelOffset);
    private Dictionary<FaToken, Position>? _offsets;
    private WeakReference<FaDocument>? _offsetOwner;

    internal void InvalidateOffsets()
    {
        lock (DocumentLock) _offsets = null;
    }

    /// <summary>Position of a top-level block header, or -1 for a nested or foreign block.</summary>
    public int OffsetOf(FaBlockToken block) => FindOffset(block, topLevelOnly: true);

    /// <summary>Character position after indentation, or -1 for a foreign token.</summary>
    public int OffsetOf(FaToken target) => FindOffset(target, topLevelOnly: false);

    private int FindOffset(FaToken target, bool topLevelOnly)
    {
        lock (DocumentLock)
        {
            if (_offsets == null)
            {
                var offsets = new Dictionary<FaToken, Position>(ReferenceEqualityComparer.Instance);
                _offsetOwner ??= new(this);
                IndexTokens(Tokens, offsets, 0, topLevel: true);
                _offsets = offsets;
            }
            if (!_offsets.TryGetValue(target, out var position)) return -1;
            return topLevelOnly ? position.TopLevelOffset : position.Offset;
        }
    }

    private int IndexTokens(List<FaToken> tokens, Dictionary<FaToken, Position> offsets,
        int position, bool topLevel = false)
    {
        foreach (var token in tokens)
        {
            token.OffsetOwner = _offsetOwner;
            int start = position + LeadingLength(token);
            // A shared token can occur inside a block before its first top-level occurrence.
            if (!offsets.TryAdd(token, new(start, topLevel ? start : -1)) && topLevel &&
                offsets[token] is { TopLevelOffset: -1 } first)
                offsets[token] = first with { TopLevelOffset = start };
            position += HeaderLength(token);
            if (token is FaBlockToken block)
            {
                position = IndexTokens(block.Children, offsets, position);
                if (block.IsClosed)
                    position += block.CloseLeadingWhitespace.Length + 1 + block.CloseTrailing.Length + block.CloseLineEnding.Length;
            }
            else if (token is FaListToken list)
            {
                position = IndexTokens(list.Children, offsets, position);
                position += list.CloseLeadingWhitespace.Length + 1 + list.CloseTrailing.Length + list.CloseLineEnding.Length;
            }
        }
        return position;
    }

    private static int LeadingLength(FaToken token) => token switch
    {
        FaKeyValueToken pair => pair.LeadingWhitespace.Length,
        FaBlockToken block => block.LeadingWhitespace.Length,
        FaListToken list => list.LeadingWhitespace.Length,
        FaListItemToken item => item.LeadingWhitespace.Length,
        _ => 0
    };

    /// <summary>Length of a block's or list's text before its first child,
    /// mirroring the RawText layout in FaToken.</summary>
    private static int HeaderLength(FaToken token) => token switch
    {
        FaBlockToken block => block.LeadingWhitespace.Length
            + (block.IsKeyQuoted ? block.Key.Length + 2 : block.Key.Length)
            + block.KeySeparator.Length
            + (block.IsHeaderValueQuoted ? block.HeaderValue.Length + 2 : block.HeaderValue.Length)
            + (block.BraceOnSameLine
                ? block.BraceSeparator.Length
                : block.HeaderTrailingWhitespace.Length + block.HeaderLineEnding.Length +
                  block.OpenGapRaw.Length + block.BraceLeadingWhitespace.Length)
            + 1 + block.BraceTrailing.Length + block.BraceLineEnding.Length,
        FaListToken list => list.LeadingWhitespace.Length
            + (list.IsKeyQuoted ? list.Key.Length + 2 : list.Key.Length)
            + list.OpenGapRaw.Length + 1 + list.OpenTrailing.Length + list.OpenLineEnding.Length,
        _ => token.RawText.Length
    };

    public IEnumerable<FaToken> Descendants()
    {
        foreach (var token in Tokens)
        {
            yield return token;
            if (token is FaBlockToken block)
            {
                foreach (var child in DescendantsOf(block))
                {
                    yield return child;
                }
            }
            else if (token is FaListToken list)
            {
                foreach (var child in list.Children) yield return child;
            }
        }
    }

    internal static IEnumerable<FaToken> DescendantsOf(FaBlockToken block)
    {
        foreach (var token in block.Children)
        {
            yield return token;
            if (token is FaBlockToken nested)
            {
                foreach (var child in DescendantsOf(nested))
                {
                    yield return child;
                }
            }
            else if (token is FaListToken list)
            {
                foreach (var child in list.Children) yield return child;
            }
        }
    }

    /// <summary>Finds the first block (at any depth) with the given key.</summary>
    public FaBlockToken? FindBlock(string key)
    {
        return Descendants()
            .OfType<FaBlockToken>()
            .FirstOrDefault(b => string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Lists top-level blocks whose key starts with the prefix
    /// (blockList binding: WeaponInfo0, WeaponInfo1, ...). Pass a parent block
    /// to search its direct child blocks instead of the document root.</summary>
    public List<FaBlockToken> FindBlocksByPrefix(string prefix, FaBlockToken? parent = null)
    {
        return (parent?.Children ?? Tokens)
            .OfType<FaBlockToken>()
            .Where(b => b.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>Appends a new named block styled after the last existing
    /// sibling block (indentation + line endings). Returns the created block.</summary>
    public FaBlockToken AddBlock(string key, FaBlockToken? parent = null)
    {
        InvalidateOffsets();
        var scope = parent?.Children ?? Tokens;
        var existing = scope.OfType<FaBlockToken>().LastOrDefault(b => b.Key.Length > 0);

        string indent = existing?.LeadingWhitespace is { Length: > 0 } ws ? ws : parent?.ChildIndent ?? string.Empty;
        string eol = existing is { HeaderLineEnding.Length: > 0 } ? existing.HeaderLineEnding : FileLineEnding();

        var block = new FaBlockToken
        {
            LeadingWhitespace = indent,
            Key = key,
            HeaderLineEnding = eol,
            BraceOnSameLine = false,
            BraceLineEnding = eol,
            CloseLineEnding = eol
        };

        InsertLine(scope, scope.Count, block, parent, eol);
        return block;
    }

    /// <summary>Adds a block built outside the document as the last child of <paramref name="parent"/>,
    /// with the layout of the blocks already there.</summary>
    internal void AttachBlock(FaBlockToken block, FaBlockToken parent)
    {
        InvalidateOffsets();
        var sibling = parent.Children.OfType<FaBlockToken>().LastOrDefault(b => b.Children.Count > 0);
        string eol = FileLineEnding();
        string indent = parent.ChildIndent;
        block.LeadingWhitespace = block.BraceLeadingWhitespace = block.CloseLeadingWhitespace = indent;
        block.KeySeparator = block.HeaderValue.Length == 0 ? string.Empty : sibling is { KeySeparator.Length: > 0 } ? sibling.KeySeparator : " ";
        block.BraceOnSameLine = false;
        block.HeaderLineEnding = block.BraceLineEnding = block.CloseLineEnding = eol;
        foreach (var pair in block.Children.OfType<FaKeyValueToken>())
        {
            pair.LeadingWhitespace = sibling?.ChildIndent ?? indent + "\t";
            pair.LineEnding = eol;
        }

        InsertLine(parent.Children, parent.Children.Count, block, parent, eol);
    }

    /// <summary>Adds an existing token as the last line of a block.</summary>
    internal void AppendTo(FaBlockToken block, FaToken token) =>
        InsertLine(block.Children, block.Children.Count, token, block, FileLineEnding());

    /// <summary>Inserts a token on a line of its own. The text before it may lack a line
    /// break (end of file, inline block), which would merge the two or put the new token
    /// inside a comment.</summary>
    private void InsertLine(
        List<FaToken> scope, int index, FaToken token, FaBlockToken? owner, string lineEnding)
    {
        InvalidateOffsets();
        if (index > 0)
        {
            EndLine(scope[index - 1], lineEnding);
        }
        else if (owner is { BraceLineEnding.Length: 0 })
        {
            owner.BraceLineEnding = lineEnding;
        }

        EndLine(token, lineEnding);
        scope.Insert(index, token);
    }

    /// <summary>Puts the given keys, and a closing brace that follows a value, on lines of their own.
    /// Other text that shares a line stays where it is.</summary>
    internal void SplitLines(FaBlockToken? block, Func<FaToken, bool> startsLine)
    {
        InvalidateOffsets();
        var scope = block?.Children ?? Tokens;
        string lineEnding = FileLineEnding();
        string indent = scope.Where((t, i) => i > 0 && scope[i - 1] is not FaKeyValueToken { LineEnding.Length: 0 })
                            .OfType<FaKeyValueToken>().FirstOrDefault()?.LeadingWhitespace
                        ?? (block == null ? string.Empty : block.LeadingWhitespace + "\t");

        for (int i = 0; i < scope.Count; i++)
        {
            if (scope[i] is not FaKeyValueToken pair || !startsLine(pair))
            {
                continue;
            }

            if (i > 0 && scope[i - 1] is FaKeyValueToken { LineEnding.Length: 0 } previous)
            {
                previous.TrailingWhitespace = string.Empty;
                previous.LineEnding = lineEnding;
                pair.LeadingWhitespace = indent;
            }
            else if (i == 0 && block is { BraceLineEnding.Length: 0 })
            {
                block.BraceTrailing = block.BraceTrailing.TrimEnd();
                block.BraceLineEnding = lineEnding;
                pair.LeadingWhitespace = indent;
            }
        }

        if (block is { IsClosed: true } && scope.LastOrDefault() is FaKeyValueToken { LineEnding.Length: 0 } last)
        {
            last.TrailingWhitespace = string.Empty;
            last.LineEnding = lineEnding;
            block.CloseLeadingWhitespace = block.LeadingWhitespace;
        }
    }

    private static void EndLine(FaToken token, string lineEnding)
    {
        switch (token)
        {
            case FaKeyValueToken { LineEnding.Length: 0 } pair: pair.LineEnding = lineEnding; break;
            case FaListToken { CloseLineEnding.Length: 0 } list: list.CloseLineEnding = lineEnding; break;
            case FaListItemToken { LineEnding.Length: 0 } item: item.LineEnding = lineEnding; break;
            case FaCommentToken { LineEnding.Length: 0 } comment: comment.LineEnding = lineEnding; break;
            case FaBlankToken { LineEnding.Length: 0 } blank: blank.LineEnding = lineEnding; break;
            case FaBlockToken { IsClosed: true, CloseLineEnding.Length: 0 } block: block.CloseLineEnding = lineEnding; break;
            // Without a closing brace, the block's text ends with its last child.
            case FaBlockToken { IsClosed: false, Children: [.., var last] }: EndLine(last, lineEnding); break;
            case FaBlockToken { IsClosed: false, BraceLineEnding.Length: 0 } block: block.BraceLineEnding = lineEnding; break;
            case FaUnknownToken unknown when !unknown.Raw.EndsWith('\n') && !unknown.Raw.EndsWith('\r'):
                unknown.Raw += lineEnding;
                break;
        }
    }

    /// <summary>The first line ending in the file; CRLF when it has none.</summary>
    private string FileLineEnding()
    {
        string text = Serialize();
        int index = text.AsSpan().IndexOfAny('\r', '\n');
        return index < 0 ? "\r\n"
            : text[index] == '\n' ? "\n"
            : index + 1 < text.Length && text[index + 1] == '\n' ? "\r\n" : "\r";
    }

    public void RemoveBlock(FaBlockToken block, FaBlockToken? parent = null)
    {
        InvalidateOffsets();
        bool wasFirst = parent != null && parent.Children.Count > 0 &&
                        ReferenceEquals(parent.Children[0], block);
        (parent?.Children ?? Tokens).Remove(block);
        if (wasFirst)
        {
            parent!.FoldFirstChildLeadingWhitespace();
        }
    }

    /// <summary>Appends a key/value pair to a block scope (or top level when
    /// <paramref name="blockKey"/> is null), styled after existing siblings.
    /// Used when a repeated-key field gains another occurrence.</summary>
    public FaKeyValueToken AddValue(
        string? blockKey, string key, string value, bool quoted, FaBlockToken? targetBlock = null)
    {
        InvalidateOffsets();
        var tokens = ScopeTokens(blockKey, targetBlock);
        var token = CreateStyledKeyValue(tokens, key, value, quoted, key);
        int lastSameKey = tokens.FindLastIndex(t => t is FaKeyValueToken kv &&
                                                   kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        InsertLine(tokens, lastSameKey >= 0 ? lastSameKey + 1 : tokens.Count, token,
            ScopeOwner(blockKey, targetBlock), token.LineEnding);
        return token;
    }

    /// <summary>The occurrence of a key that the game uses. Paired-value formats
    /// (.mbch, .scl, .mbtc, .team, .siege, .jkb) search for the first match. Block-entry
    /// formats assign each line as they read it, so the last one stays.</summary>
    public static FaKeyValueToken? FindEffective(IEnumerable<FaToken> scope, string key, bool lastWins)
    {
        var matches = scope.OfType<FaKeyValueToken>()
            .Where(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return lastWins ? matches.LastOrDefault() : matches.FirstOrDefault();
    }

    /// <summary>Removes a pair without damaging what surrounds it: a trailing comment stays,
    /// and other pairs on the same line keep their indentation and line break.</summary>
    internal static void RemoveLine(List<FaToken> scope, int index)
    {
        var token = (FaKeyValueToken)scope[index];
        token.InvalidateOffsets();
        if (token.TrailingComment.Length > 0)
        {
            scope[index] = new FaCommentToken
            {
                Text = token.LeadingWhitespace + token.TrailingComment, LineEnding = token.LineEnding
            };
            return;
        }

        // Several pairs can share a line when their values are quoted.
        if (token.LineEnding.Length == 0 && index + 1 < scope.Count)
        {
            if (scope[index + 1] is FaKeyValueToken { LeadingWhitespace.Length: 0 } nextPair)
            {
                nextPair.LeadingWhitespace = token.LeadingWhitespace;
            }
            else if (scope[index + 1] is FaBlockToken { LeadingWhitespace.Length: 0 } nextBlock)
            {
                nextBlock.LeadingWhitespace = token.LeadingWhitespace;
            }
            else if (scope[index + 1] is FaListToken { LeadingWhitespace.Length: 0 } nextList)
            {
                nextList.LeadingWhitespace = token.LeadingWhitespace;
            }
        }
        else if (index > 0 && scope[index - 1] is FaKeyValueToken { LineEnding.Length: 0 } previous)
        {
            previous.LineEnding = token.LineEnding;
        }

        scope.RemoveAt(index);
    }

    /// <summary>Removes one exact key/value token from a block scope (or top
    /// level when <paramref name="blockKey"/> is null).</summary>
    public bool RemoveToken(string? blockKey, FaKeyValueToken token, FaBlockToken? targetBlock = null)
    {
        InvalidateOffsets();
        var tokens = ScopeTokens(blockKey, targetBlock);
        int index = tokens.IndexOf(token);
        if (index < 0)
        {
            return false;
        }

        RemoveLine(tokens, index);
        if (index == 0)
        {
            ScopeOwner(blockKey, targetBlock)?.FoldFirstChildLeadingWhitespace();
        }

        return true;
    }

    /// <summary>Default indent for children appended to this block (used by the form editor).</summary>
    public string DefaultChildIndent(FaBlockToken block) =>
        block.Children.OfType<FaKeyValueToken>().LastOrDefault()?.LeadingWhitespace is { Length: > 0 } ws
            ? ws
            : "\t";

    /// <summary>Sets (or appends) a key/value pair inside the named block, or at
    /// top level when <paramref name="blockKey"/> is null. A non-null
    /// <paramref name="targetBlock"/> targets that exact block instance (needed
    /// when duplicate block names exist). Returns true when an existing entry was
    /// updated in place; a missing named block is a no-op (never falls back to
    /// top level). <paramref name="leading"/> puts a new pair first in the scope, and
    /// <paramref name="lastWins"/> selects which duplicate to update.</summary>
    public bool SetValue(
        string? blockKey, string key, string value, bool quoted, FaBlockToken? targetBlock = null,
        bool leading = false, bool lastWins = false)
    {
        InvalidateOffsets();
        var owner = ScopeOwner(blockKey, targetBlock);
        if (blockKey != null && owner == null)
        {
            return false;
        }

        var tokens = owner?.Children ?? Tokens;
        if (FindEffective(tokens, key, lastWins) is { } existing)
        {
            existing.SetValue(value, quoted);
            return true;
        }

        // A leading key goes before the first existing pair or block, below any comments.
        int first = leading ? tokens.FindIndex(t => t is FaKeyValueToken) : -1;
        var token = CreateStyledKeyValue(tokens, key, value, quoted);
        if (leading && first < 0)
        {
            first = tokens.FindIndex(t => t is FaBlockToken);
            if (owner == null) token.LeadingWhitespace = string.Empty;
        }

        InsertLine(tokens, first >= 0 ? first : tokens.Count, token, owner, token.LineEnding);
        return false;
    }

    private FaKeyValueToken CreateStyledKeyValue(
        List<FaToken> tokens, string key, string value, bool quoted, string? styleKey = null)
    {
        var existing = tokens.OfType<FaKeyValueToken>().ToList();
        var styled = styleKey == null
            ? existing
            : existing.Where(t => t.Key.Equals(styleKey, StringComparison.OrdinalIgnoreCase)).ToList();
        if (styled.Count == 0)
        {
            styled = existing;
        }

        string indent = styled.LastOrDefault(t => t.LeadingWhitespace.Length > 0)?.LeadingWhitespace
                        ?? existing.LastOrDefault(t => t.LeadingWhitespace.Length > 0)?.LeadingWhitespace
                        ?? existing.FirstOrDefault()?.LeadingWhitespace
                        ?? "\t";

        string separator =
            styled.Select(t => t.KeySeparator).Where(s => s.Length > 0 && s.IndexOfAny(['\r', '\n']) < 0)
                .GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
            ?? " ";

        string lineEnding = styled.LastOrDefault(t => t.LineEnding.Length > 0)?.LineEnding
                            ?? existing.LastOrDefault(t => t.LineEnding.Length > 0)?.LineEnding
                            ?? FileLineEnding();

        return new FaKeyValueToken
        {
            LeadingWhitespace = indent,
            Key = key,
            KeySeparator = separator,
            IsValueQuoted = quoted,
            Value = value,
            LineEnding = lineEnding
        };
    }

    private List<FaToken> ScopeTokens(string? blockKey, FaBlockToken? targetBlock = null)
    {
        if (blockKey == null)
        {
            return Tokens;
        }

        return ScopeOwner(blockKey, targetBlock)?.Children ?? new List<FaToken>();
    }

    private FaBlockToken? ScopeOwner(string? blockKey, FaBlockToken? targetBlock) =>
        blockKey == null ? null : targetBlock ?? FindBlock(blockKey);

    /// <summary>Removes all but the occurrence the game uses (see <see cref="FindEffective"/>)
    /// inside a block scope, or at top level when <paramref name="blockKey"/> is null.
    /// Returns the removal count.</summary>
    public int RemoveDuplicateValues(
        string? blockKey, string key, FaBlockToken? targetBlock = null, bool lastWins = false)
    {
        InvalidateOffsets();
        var scope = ScopeTokens(blockKey, targetBlock);
        var kept = FindEffective(scope, key, lastWins);
        int removed = 0;
        bool removedFirst = false;
        for (int i = scope.Count - 1; i >= 0; i--)
        {
            if (scope[i] is FaKeyValueToken kv &&
                string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                if (ReferenceEquals(kv, kept))
                {
                    continue;
                }

                RemoveLine(scope, i);
                removed++;
                removedFirst |= i == 0;
            }
        }

        if (removedFirst)
        {
            ScopeOwner(blockKey, targetBlock)?.FoldFirstChildLeadingWhitespace();
        }

        return removed;
    }

    /// <summary>Removes every occurrence of a key inside a block scope (or top
    /// level when <paramref name="blockKey"/> is null). Returns the removal count.</summary>
    public int RemoveValueAll(string? blockKey, string key, FaBlockToken? targetBlock = null)
    {
        InvalidateOffsets();
        var scope = ScopeTokens(blockKey, targetBlock);
        int removed = 0;
        bool removedFirst = false;
        for (int i = scope.Count - 1; i >= 0; i--)
        {
            if (scope[i] is FaKeyValueToken kv &&
                string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                RemoveLine(scope, i);
                removed++;
                removedFirst |= i == 0;
            }
        }

        if (removedFirst)
        {
            ScopeOwner(blockKey, targetBlock)?.FoldFirstChildLeadingWhitespace();
        }

        return removed;
    }

    /// <summary>Renames every occurrence of a key within a block scope (or top
    /// level when <paramref name="blockKey"/> is null). Returns the rename count.</summary>
    public int RenameKey(string? blockKey, string oldKey, string newKey, FaBlockToken? targetBlock = null)
    {
        InvalidateOffsets();
        int renamed = 0;
        foreach (var kv in ScopeTokens(blockKey, targetBlock).OfType<FaKeyValueToken>())
        {
            if (string.Equals(kv.Key, oldKey, StringComparison.OrdinalIgnoreCase))
            {
                kv.Key = newKey;
                renamed++;
            }
        }

        return renamed;
    }

    /// <summary>
    /// Structural equality of two token trees, used by edit-golden tests to prove
    /// that an edit changed exactly one token.
    /// </summary>
    public static bool DeepEquals(FaToken? a, FaToken? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null || a.Kind != b.Kind)
        {
            return false;
        }

        switch (a)
        {
            case FaKeyValueToken kv1 when b is FaKeyValueToken kv2:
                return kv1.LeadingWhitespace == kv2.LeadingWhitespace
                       && kv1.IsKeyQuoted == kv2.IsKeyQuoted
                       && kv1.Key == kv2.Key
                       && kv1.KeySeparator == kv2.KeySeparator
                       && kv1.IsValueQuoted == kv2.IsValueQuoted
                       && kv1.Value == kv2.Value
                       && kv1.TrailingWhitespace == kv2.TrailingWhitespace
                       && kv1.TrailingComment == kv2.TrailingComment
                       && kv1.LineEnding == kv2.LineEnding;
            case FaListToken l1 when b is FaListToken l2:
                return l1.LeadingWhitespace == l2.LeadingWhitespace
                       && l1.IsKeyQuoted == l2.IsKeyQuoted
                       && l1.Key == l2.Key
                       && l1.OpenGapRaw == l2.OpenGapRaw
                       && l1.OpenTrailing == l2.OpenTrailing
                       && l1.OpenLineEnding == l2.OpenLineEnding
                       && l1.CloseLeadingWhitespace == l2.CloseLeadingWhitespace
                       && l1.CloseTrailing == l2.CloseTrailing
                       && l1.CloseLineEnding == l2.CloseLineEnding
                       && l1.Children.Count == l2.Children.Count
                       && l1.Children.Zip(l2.Children, (x, y) => DeepEquals(x, y)).All(equal => equal);
            case FaListItemToken i1 when b is FaListItemToken i2:
                return i1.LeadingWhitespace == i2.LeadingWhitespace
                       && i1.IsQuoted == i2.IsQuoted
                       && i1.Value == i2.Value
                       && i1.TrailingWhitespace == i2.TrailingWhitespace
                       && i1.TrailingComment == i2.TrailingComment
                       && i1.LineEnding == i2.LineEnding;
            case FaCommentToken c1 when b is FaCommentToken c2:
                return c1.Text == c2.Text && c1.LineEnding == c2.LineEnding;
            case FaBlankToken b1 when b is FaBlankToken b2:
                return b1.Text == b2.Text && b1.LineEnding == b2.LineEnding;
            case FaUnknownToken u1 when b is FaUnknownToken u2:
                return u1.Raw == u2.Raw;
            case FaBlockToken bl1 when b is FaBlockToken bl2:
                return bl1.LeadingWhitespace == bl2.LeadingWhitespace
                       && bl1.IsKeyQuoted == bl2.IsKeyQuoted
                       && bl1.Key == bl2.Key
                       && bl1.KeySeparator == bl2.KeySeparator
                       && bl1.IsHeaderValueQuoted == bl2.IsHeaderValueQuoted
                       && bl1.HeaderValue == bl2.HeaderValue
                       && bl1.HeaderTrailingWhitespace == bl2.HeaderTrailingWhitespace
                       && bl1.HeaderLineEnding == bl2.HeaderLineEnding
                       && bl1.OpenGapRaw == bl2.OpenGapRaw
                       && bl1.BraceLeadingWhitespace == bl2.BraceLeadingWhitespace
                       && bl1.BraceSeparator == bl2.BraceSeparator
                       && bl1.BraceOnSameLine == bl2.BraceOnSameLine
                       && bl1.BraceTrailing == bl2.BraceTrailing
                       && bl1.BraceLineEnding == bl2.BraceLineEnding
                       && bl1.CloseLeadingWhitespace == bl2.CloseLeadingWhitespace
                       && bl1.CloseTrailing == bl2.CloseTrailing
                       && bl1.CloseLineEnding == bl2.CloseLineEnding
                       && bl1.IsClosed == bl2.IsClosed
                       && bl1.Children.Count == bl2.Children.Count
                       && bl1.Children.Zip(bl2.Children, (x, y) => DeepEquals(x, y)).All(equal => equal);
            default:
                return false;
        }
    }
}
