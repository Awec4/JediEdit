using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace JediEdit.Models.Fa;

public enum FaTokenKind
{
    KeyValue,
    Block,
    List,
    ListItem,
    Comment,
    Blank,
    Unknown
}

public abstract class FaToken
{
    public abstract FaTokenKind Kind { get; }

    // The document shares one weak reference across indexed tokens. Retained diagnostics
    // can outlive a raw edit without keeping the whole previous document alive.
    internal WeakReference<FaDocument>? OffsetOwner { get; set; }

    internal void InvalidateOffsets()
    {
        if (OffsetOwner != null && OffsetOwner.TryGetTarget(out var owner)) owner.InvalidateOffsets();
    }

    /// <summary>Exact original text of this token. Concatenating every token's
    /// raw text always reproduces the parsed document byte-for-byte.</summary>
    public abstract string RawText { get; }
}

public sealed class FaKeyValueToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.KeyValue;

    public string LeadingWhitespace { get; set; } = string.Empty;
    public bool IsKeyQuoted { get; set; }
    public string Key { get; set; } = string.Empty;

    /// <summary>Whitespace between key and value. Empty when the entry has no value. Contains line
    /// breaks when the value is on a line below the key.</summary>
    public string KeySeparator { get; set; } = string.Empty;
    public bool IsValueQuoted { get; set; }

    /// <summary>False only for broken files whose quoted value never closes;
    /// the serializer then omits the closing quote so round-trips stay exact.</summary>
    public bool HasClosingQuote { get; set; } = true;

    public string Value { get; set; } = string.Empty;
    public string TrailingWhitespace { get; set; } = string.Empty;
    public string TrailingComment { get; set; } = string.Empty;
    public string LineEnding { get; set; } = string.Empty;

    public bool HasValue => KeySeparator.Length > 0;

    public override string RawText =>
        LeadingWhitespace
        + (IsKeyQuoted ? "\"" + Key + "\"" : Key)
        + KeySeparator
        + (IsValueQuoted
            ? "\"" + Value + (HasClosingQuote ? "\"" : string.Empty)
            : Value)
        + TrailingWhitespace
        + TrailingComment
        + LineEnding;

    public void SetValue(string newValue, bool quoted)
    {
        InvalidateOffsets();
        if (!HasValue)
        {
            KeySeparator = " ";
        }

        Value = newValue;
        IsValueQuoted = quoted;
        HasClosingQuote = quoted;
    }
}

public sealed class FaBlockToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.Block;

    public string LeadingWhitespace { get; set; } = string.Empty;
    public bool IsKeyQuoted { get; set; }

    /// <summary>Header key; empty for anonymous blocks (".wpn"/".itm"/".ent" style).</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Whitespace between key and header value ("attackDefinition main").</summary>
    public string KeySeparator { get; set; } = string.Empty;
    public bool IsHeaderValueQuoted { get; set; }
    public string HeaderValue { get; set; } = string.Empty;

    /// <summary>Trailing whitespace on the header line when the brace is on a later line.</summary>
    public string HeaderTrailingWhitespace { get; set; } = string.Empty;
    public string HeaderLineEnding { get; set; } = string.Empty;

    /// <summary>Blank/comment lines between the header line and the '{' line.</summary>
    public string OpenGapRaw { get; set; } = string.Empty;
    public string BraceLeadingWhitespace { get; set; } = string.Empty;

    /// <summary>Whitespace between the header value and '{' when the brace is inline.</summary>
    public string BraceSeparator { get; set; } = string.Empty;
    public bool BraceOnSameLine { get; set; }
    public string BraceTrailing { get; set; } = string.Empty;
    public string BraceLineEnding { get; set; } = string.Empty;

    public List<FaToken> Children { get; private set; } = new List<FaToken>();

    /// <summary>Replaces the text after '{'. Folding moves the start of that text into the
    /// brace line, so the caller passes the brace line it had before its first replacement;
    /// otherwise a second replacement would repeat the moved text.</summary>
    internal void ReplaceChildren(List<FaToken> tokens, string braceTrailing, string braceLineEnding)
    {
        InvalidateOffsets();
        BraceTrailing = braceTrailing;
        BraceLineEnding = braceLineEnding;
        _addedBraceTrailingLength = 0;
        Children.Clear();
        Children.AddRange(tokens);
        FoldFirstChildLeadingWhitespace();
    }

    internal void RemoveChild(FaToken token)
    {
        InvalidateOffsets();
        bool wasFirst = Children.Count > 0 && ReferenceEquals(Children[0], token);
        Children.Remove(token);
        if (wasFirst)
        {
            FoldFirstChildLeadingWhitespace();
        }
    }

    /// <summary>Length of the whitespace the folds appended to
    /// <see cref="BraceTrailing"/> after '{', so emptying the block by
    /// removals can give exactly that whitespace back.</summary>
    private int _addedBraceTrailingLength;

    internal void InsertChild(int index, FaToken token)
    {
        InvalidateOffsets();
        Children.Insert(index, token);
        if (index == 0)
        {
            FoldFirstChildLeadingWhitespace();
        }
    }

    /// <summary>True when a // comment follows '{' on the brace line.</summary>
    internal bool HasBraceComment => BraceTrailing.Contains("//", StringComparison.Ordinal);

    /// <summary>After the first child of a same-line-brace block changed, moves
    /// what the parser reads as the rest of the brace line into
    /// <see cref="BraceTrailing"/> and <see cref="BraceLineEnding"/>: the child's
    /// indent, or a whole // comment or blank line. Text-preserving; keeps the
    /// in-memory segmentation canonical so it reparses DeepEquals. An emptied
    /// block gives back the folded whitespace. A line break that an insert put
    /// after '{' stays, because only undo restores the exact earlier text.</summary>
    internal void FoldFirstChildLeadingWhitespace()
    {
        if (BraceLineEnding.Length > 0)
        {
            return;
        }

        if (Children.Count == 0)
        {
            if (_addedBraceTrailingLength > 0 && BraceTrailing.Length >= _addedBraceTrailingLength)
            {
                BraceTrailing = BraceTrailing[..^_addedBraceTrailingLength];
                _addedBraceTrailingLength = 0;
            }

            // The parser reads all space inside empty braces as brace-trailing.
            BraceTrailing += CloseLeadingWhitespace;
            CloseLeadingWhitespace = string.Empty;
            return;
        }

        if (HasBraceComment)
        {
            // Without a line break the child would become part of the comment.
            BraceLineEnding = PreferredLineEnding;
            _addedBraceTrailingLength = 0;
            return;
        }

        switch (Children[0])
        {
            case FaCommentToken comment when comment.Text.TrimStart().StartsWith("//", StringComparison.Ordinal):
                AbsorbFirstChild(comment.Text, comment.LineEnding);
                break;
            case FaBlankToken blank:
                AbsorbFirstChild(blank.Text, blank.LineEnding);
                break;
            case FaCommentToken comment:
                comment.Text = FoldIndent(comment.Text);
                break;
            case FaUnknownToken unknown:
                unknown.Raw = FoldIndent(unknown.Raw);
                break;
            case FaBlockToken block:
                block.LeadingWhitespace = FoldIndent(block.LeadingWhitespace);
                break;
            case FaKeyValueToken pair:
                pair.LeadingWhitespace = FoldIndent(pair.LeadingWhitespace);
                break;
            case FaListToken list:
                list.LeadingWhitespace = FoldIndent(list.LeadingWhitespace);
                break;
        }
    }

    private void AbsorbFirstChild(string text, string lineEnding)
    {
        BraceTrailing += text;
        BraceLineEnding = lineEnding;
        Children.RemoveAt(0);
        _addedBraceTrailingLength = 0;
    }

    /// <summary>Moves the leading spaces and tabs of <paramref name="text"/> into
    /// <see cref="BraceTrailing"/> and returns the rest.</summary>
    private string FoldIndent(string text)
    {
        string rest = text.TrimStart(' ', '\t');
        int length = text.Length - rest.Length;
        BraceTrailing += text[..length];
        _addedBraceTrailingLength += length;
        return rest;
    }

    internal FaBlockToken CopyShell()
    {
        var copy = (FaBlockToken)MemberwiseClone();
        copy.OffsetOwner = null;
        copy.Children = [];
        copy._addedBraceTrailingLength = 0;
        return copy;
    }

    public bool IsAnonymous => Key.Length == 0 && !IsKeyQuoted;

    internal string PreferredLineEnding => BraceLineEnding.Length > 0 ? BraceLineEnding :
        HeaderLineEnding.Length > 0 ? HeaderLineEnding :
        CloseLineEnding.Length > 0 ? CloseLineEnding : "\n";

    internal string ChildIndent => Children.OfType<FaKeyValueToken>().FirstOrDefault()?.LeadingWhitespace
        ?? Children.OfType<FaBlockToken>().FirstOrDefault()?.LeadingWhitespace
        ?? LeadingWhitespace + "\t";

    internal FaKeyValueToken InsertDirective(string key, string value)
    {
        int index = Children.FindIndex(t => t is FaBlockToken { IsAnonymous: true });
        if (index < 0) index = Children.Count;
        var token = new FaKeyValueToken
        {
            Key = key,
            Value = value,
            KeySeparator = value.Length == 0 ? "" : " ",
            LeadingWhitespace = ChildIndent,
            LineEnding = PreferredLineEnding
        };
        // An inline block can end directly after an existing argument. The line break
        // belongs to that argument, as in a parsed document.
        if (index > 0 && Children[index - 1] is FaKeyValueToken { LineEnding.Length: 0 } previous)
            previous.LineEnding = PreferredLineEnding;
        InsertChild(index, token);
        return token;
    }

    public string CloseLeadingWhitespace { get; set; } = string.Empty;
    public string CloseTrailing { get; set; } = string.Empty;
    public string CloseLineEnding { get; set; } = string.Empty;
    public bool IsClosed { get; set; } = true;

    public override string RawText
    {
        get
        {
            var sb = new StringBuilder();
            sb.Append(LeadingWhitespace);
            if (IsKeyQuoted)
            {
                sb.Append('"').Append(Key).Append('"');
            }
            else
            {
                sb.Append(Key);
            }

            sb.Append(KeySeparator);
            if (IsHeaderValueQuoted)
            {
                sb.Append('"').Append(HeaderValue).Append('"');
            }
            else
            {
                sb.Append(HeaderValue);
            }

            if (BraceOnSameLine)
            {
                sb.Append(BraceSeparator);
            }
            else
            {
                sb.Append(HeaderTrailingWhitespace).Append(HeaderLineEnding).Append(OpenGapRaw);
                sb.Append(BraceLeadingWhitespace);
            }

            sb.Append('{').Append(BraceTrailing).Append(BraceLineEnding);

            foreach (var child in Children)
            {
                sb.Append(child.RawText);
            }

            if (IsClosed)
            {
                sb.Append(CloseLeadingWhitespace).Append('}').Append(CloseTrailing).Append(CloseLineEnding);
            }

            return sb.ToString();
        }
    }
}

/// <summary>A key with a bracketed list of values, such as the <c>shaders</c> of an effect.</summary>
public sealed class FaListToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.List;

    public string LeadingWhitespace { get; set; } = string.Empty;
    public bool IsKeyQuoted { get; set; }
    public string Key { get; set; } = string.Empty;

    /// <summary>Everything between the key and '[', including line breaks and comments.</summary>
    public string OpenGapRaw { get; set; } = string.Empty;

    /// <summary>Whitespace and comment after '[' on the same line.</summary>
    public string OpenTrailing { get; set; } = string.Empty;
    public string OpenLineEnding { get; set; } = string.Empty;

    /// <summary>List items with the comments and blank lines between them, in file order.</summary>
    public List<FaToken> Children { get; } = [];

    public IEnumerable<FaListItemToken> Items => Children.OfType<FaListItemToken>();

    public string CloseLeadingWhitespace { get; set; } = string.Empty;
    public string CloseTrailing { get; set; } = string.Empty;
    public string CloseLineEnding { get; set; } = string.Empty;

    public override string RawText =>
        LeadingWhitespace
        + (IsKeyQuoted ? "\"" + Key + "\"" : Key)
        + OpenGapRaw + "[" + OpenTrailing + OpenLineEnding
        + string.Concat(Children.Select(c => c.RawText))
        + CloseLeadingWhitespace + "]" + CloseTrailing + CloseLineEnding;
}

/// <summary>One value of a <see cref="FaListToken"/>. Unquoted values extend to the end of the line,
/// so only quoted ones can share a line.</summary>
public sealed class FaListItemToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.ListItem;

    public string LeadingWhitespace { get; set; } = string.Empty;
    public bool IsQuoted { get; set; }
    public string Value { get; private set; } = string.Empty;
    public string TrailingWhitespace { get; set; } = string.Empty;
    public string TrailingComment { get; set; } = string.Empty;
    public string LineEnding { get; set; } = string.Empty;

    public override string RawText =>
        LeadingWhitespace
        + (IsQuoted ? "\"" + Value + "\"" : Value)
        + TrailingWhitespace + TrailingComment + LineEnding;

    internal static FaListItemToken Parsed(string leading, string value, bool quoted) =>
        new() { LeadingWhitespace = leading, Value = value, IsQuoted = quoted };

    /// <summary>Changes the value and keeps its quoting. Quotes are added only when the unquoted
    /// text would not read back as this one item.</summary>
    /// <exception cref="ArgumentException">The value contains a quote or a line break.</exception>
    public void SetValue(string value)
    {
        if (value.AsSpan().IndexOfAny('"', '\r', '\n') >= 0)
        {
            throw new ArgumentException("A list item cannot contain quotes or line breaks.", nameof(value));
        }

        if (value == Value) return;
        InvalidateOffsets();
        IsQuoted |= !CanBeUnquoted(value);
        Value = value;
    }

    /// <summary>Braces and lone brackets mark the end of a truncated list, see <see cref="FaParser"/>.</summary>
    internal static bool CanBeUnquoted(string value) =>
        value.Length > 0 && value.Trim(' ', '\t').Length == value.Length
        && value is not ("[" or "]") && value[0] is not ('{' or '}' or '"') && value[^1] != '{'
        && !value.Contains("//", StringComparison.Ordinal)
        && !value.Contains("/*", StringComparison.Ordinal);
}

public sealed class FaCommentToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.Comment;

    /// <summary>Full comment text including the leading // or /* markers.</summary>
    public string Text { get; set; } = string.Empty;
    public string LineEnding { get; set; } = string.Empty;

    public override string RawText => Text + LineEnding;
}

public sealed class FaBlankToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.Blank;

    public string Text { get; set; } = string.Empty;
    public string LineEnding { get; set; } = string.Empty;

    public override string RawText => Text + LineEnding;
}

public sealed class FaUnknownToken : FaToken
{
    public override FaTokenKind Kind => FaTokenKind.Unknown;

    public string Raw { get; set; } = string.Empty;

    public override string RawText => Raw;
}
