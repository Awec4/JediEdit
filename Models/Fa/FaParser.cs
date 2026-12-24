using System.Collections.Generic;
using System.Text;

namespace JediEdit.Models.Fa;

/// <summary>
/// Tolerant parser for FA-style block/key-value text (Jedi Academy / MBII / SWGL formats).
/// It never rewrites text: every recognized construct keeps its exact raw segments, and
/// anything that does not fit the grammar is preserved as an <see cref="FaUnknownToken"/>.
/// Parsing and serializing are therefore always byte-stable round-trips.
/// </summary>
public sealed class FaParser
{
    private const int MaxBlockDepth = 256;

    private readonly string _s;
    private readonly bool _anonymousNestedBlocks;
    private bool InDirectiveScope => _anonymousNestedBlocks && _depth > 0;
    private int _pos;
    private int _depth;

    private FaParser(string text, bool anonymousNestedBlocks = false)
    {
        _s = text;
        _anonymousNestedBlocks = anonymousNestedBlocks;
    }

    public static FaDocument Parse(string text) => Parse(text, anonymousNestedBlocks: false);

    /// <summary>When nested blocks are anonymous, only root lines can introduce named blocks.</summary>
    public static FaDocument Parse(string text, bool anonymousNestedBlocks)
    {
        var parser = new FaParser(text, anonymousNestedBlocks);
        var document = new FaDocument();
        try
        {
            parser.ParseScope(document.Tokens, endChar: null);
        }
        catch (NestingTooDeepException)
        {
            // Pathologically nested input must never overflow the stack. Keep the
            // whole file as one opaque token so it still round-trips byte-exactly.
            document.Tokens.Clear();
            document.Tokens.Add(new FaUnknownToken { Raw = text });
        }

        return document;
    }

    /// <summary>Parses loose block content (the text between a block's braces)
    /// into tokens without a surrounding document or block wrapper.</summary>
    public static List<FaToken> ParseFragment(string text)
    {
        var parser = new FaParser(text);
        var tokens = new List<FaToken>();
        try
        {
            parser.ParseScope(tokens, endChar: null);
        }
        catch (NestingTooDeepException)
        {
            tokens.Clear();
            tokens.Add(new FaUnknownToken { Raw = text });
        }

        return tokens;
    }

    private sealed class NestingTooDeepException : System.Exception
    {
    }

    private void ParseScope(List<FaToken> tokens, char? endChar)
    {
        while (_pos < _s.Length)
        {
            if (IsAtScopeEnd(endChar))
            {
                return;
            }

            ParseNextToken(tokens, endChar);
        }
    }

    private bool IsAtScopeEnd(char? endChar)
    {
        if (!endChar.HasValue)
        {
            return false;
        }

        int scan = _pos;
        while (scan < _s.Length && (_s[scan] == ' ' || _s[scan] == '\t'))
        {
            scan++;
        }

        return scan < _s.Length && _s[scan] == endChar.Value;
    }

    private void ParseNextToken(List<FaToken> tokens, char? endChar)
    {
        string leading = ReadWhitespaceRun();

        if (_pos >= _s.Length)
        {
            if (leading.Length > 0)
            {
                tokens.Add(new FaBlankToken { Text = leading, LineEnding = string.Empty });
            }

            return;
        }

        char c = _s[_pos];

        if (c == '\r' || c == '\n')
        {
            string eol = ReadLineEnding();
            tokens.Add(new FaBlankToken { Text = leading, LineEnding = eol });
            return;
        }

        if (c == '/' && PeekChar(1) == '/')
        {
            int start = _pos - leading.Length;
            SkipUntilLineEnding();
            string eol = ReadLineEnding();
            tokens.Add(new FaCommentToken { Text = _s.Substring(start, _pos - eol.Length - start), LineEnding = eol });
            return;
        }

        if (c == '/' && PeekChar(1) == '*')
        {
            int start = _pos - leading.Length;
            _pos += 2;
            int end = _s.IndexOf("*/", _pos, System.StringComparison.Ordinal);
            _pos = end < 0 ? _s.Length : end + 2;
            int commentEnd = _pos;
            string rest = ReadUntilLineEnding();
            string eol = ReadLineEnding();
            tokens.Add(new FaCommentToken { Text = _s.Substring(start, commentEnd - start) + rest, LineEnding = eol });
            return;
        }

        if (c == '}')
        {
            if (endChar == '}')
            {
                // The owning block consumes the closing brace, including the
                // indentation in front of it.
                _pos -= leading.Length;
                return;
            }

            AddUnknownLine(tokens, leading);
            return;
        }

        if (c == '{')
        {
            tokens.Add(ParseBlock(leading, key: string.Empty, isKeyQuoted: false, braceSeparator: string.Empty,
                headerValue: string.Empty, isHeaderValueQuoted: false));
            return;
        }

        if (c == '[')
        {
            AddUnknownBracketList(tokens, leading);
            return;
        }

        ParseKeyEntry(tokens, leading);
    }

    private void ParseKeyEntry(List<FaToken> tokens, string leading)
    {
        bool isKeyQuoted = _s[_pos] == '"';
        string key;
        if (isKeyQuoted)
        {
            int closeQuote = FindQuoteOnLine(_pos + 1);
            if (closeQuote < 0)
            {
                AddUnknownLine(tokens, leading);
                return;
            }

            key = _s.Substring(_pos + 1, closeQuote - _pos - 1);
            _pos = closeQuote + 1;
        }
        else
        {
            int keyStart = _pos;
            while (_pos < _s.Length && !IsBoundary(_s[_pos]) && !(InDirectiveScope && _s[_pos] == '}'))
            {
                _pos++;
            }

            key = _s.Substring(keyStart, _pos - keyStart);
        }

        ParseAfterKey(tokens, leading, key, isKeyQuoted);
    }

    private void ParseAfterKey(List<FaToken> tokens, string leading, string key, bool isKeyQuoted)
    {
        string separator = ReadWhitespaceRun();

        if (!InDirectiveScope && _pos < _s.Length && _s[_pos] == '{')
        {
            tokens.Add(ParseBlock(leading, key, isKeyQuoted, braceSeparator: separator,
                headerValue: string.Empty, isHeaderValueQuoted: false));
            return;
        }

        if (_pos >= _s.Length || _s[_pos] is '\r' or '\n' || (InDirectiveScope && _s[_pos] is '{' or '}'))
        {
            string eol = ReadLineEnding();

            if (!InDirectiveScope && TryConsumeBlockOpen(out string gapRaw, out string braceLeading))
            {
                var block = new FaBlockToken
                {
                    LeadingWhitespace = leading,
                    IsKeyQuoted = isKeyQuoted,
                    Key = key,
                    KeySeparator = separator,
                    HeaderTrailingWhitespace = string.Empty,
                    HeaderLineEnding = eol,
                    OpenGapRaw = gapRaw,
                    BraceLeadingWhitespace = braceLeading,
                    BraceOnSameLine = false
                };
                ParseBlockChildren(block);
                tokens.Add(block);
            }
            else
            {
                tokens.Add(new FaKeyValueToken
                {
                    LeadingWhitespace = leading,
                    IsKeyQuoted = isKeyQuoted,
                    Key = key,
                    KeySeparator = string.Empty,
                    Value = string.Empty,
                    TrailingWhitespace = separator,
                    LineEnding = eol
                });
            }

            return;
        }

        bool isValueQuoted = _s[_pos] == '"';
        string value;
        if (isValueQuoted)
        {
            int closeQuote = _s.IndexOf('"', _pos + 1);
            if (closeQuote < 0)
            {
                tokens.Add(new FaKeyValueToken
                {
                    LeadingWhitespace = leading,
                    IsKeyQuoted = isKeyQuoted,
                    Key = key,
                    KeySeparator = separator,
                    IsValueQuoted = true,
                    // The value never closes: serialize without a closing quote
                    // so the round-trip stays byte-exact.
                    HasClosingQuote = false,
                    Value = _s.Substring(_pos + 1),
                    TrailingWhitespace = string.Empty,
                    TrailingComment = string.Empty,
                    LineEnding = string.Empty
                });
                _pos = _s.Length;
                return;
            }

            value = _s.Substring(_pos + 1, closeQuote - _pos - 1);
            _pos = closeQuote + 1;
        }
        else
        {
            value = ReadUnquotedValue();
        }

        ParseValueTail(tokens, leading, key, isKeyQuoted, separator, value, isValueQuoted);
    }

    private void ParseValueTail(List<FaToken> tokens, string leading, string key, bool isKeyQuoted,
        string separator, string value, bool isValueQuoted)
    {
        string trailing = ReadWhitespaceRun();
        string trailingComment = string.Empty;
        if (_pos < _s.Length && _s[_pos] == '/' && PeekChar(1) == '/')
        {
            trailingComment = ReadUntilLineEnding();
        }

        string eol = ReadLineEnding();

        // "NAME // comment" above a brace is still a header; a key with a value is not.
        // In an anonymous scope a following brace belongs to a sibling, even after a bare flag.
        bool commentedHeader = value.Length == 0;
        if (!InDirectiveScope && (trailingComment.Length == 0 || commentedHeader) &&
            TryConsumeBlockOpen(out string gapRaw, out string braceLeading))
        {
            var block = new FaBlockToken
            {
                LeadingWhitespace = leading,
                IsKeyQuoted = isKeyQuoted,
                Key = key,
                KeySeparator = separator,
                IsHeaderValueQuoted = isValueQuoted,
                HeaderValue = value,
                HeaderTrailingWhitespace = trailing + trailingComment,
                HeaderLineEnding = eol,
                OpenGapRaw = gapRaw,
                BraceLeadingWhitespace = braceLeading,
                BraceOnSameLine = false
            };
            ParseBlockChildren(block);
            tokens.Add(block);
            return;
        }

        tokens.Add(new FaKeyValueToken
        {
            LeadingWhitespace = leading,
            IsKeyQuoted = isKeyQuoted,
            Key = key,
            KeySeparator = separator,
            IsValueQuoted = isValueQuoted,
            Value = value,
            TrailingWhitespace = trailing,
            TrailingComment = trailingComment,
            LineEnding = eol
        });
    }

    private FaBlockToken ParseBlock(string leading, string key, bool isKeyQuoted, string braceSeparator,
        string headerValue, bool isHeaderValueQuoted)
    {
        var block = new FaBlockToken
        {
            LeadingWhitespace = leading,
            IsKeyQuoted = isKeyQuoted,
            Key = key,
            KeySeparator = string.Empty,
            IsHeaderValueQuoted = isHeaderValueQuoted,
            HeaderValue = headerValue,
            BraceOnSameLine = true,
            BraceSeparator = braceSeparator
        };

        ParseBlockChildren(block);
        return block;
    }

    private void ParseBlockChildren(FaBlockToken block)
    {
        if (_depth >= MaxBlockDepth)
        {
            throw new NestingTooDeepException();
        }

        _depth++;
        try
        {
            ParseBlockChildrenCore(block);
        }
        finally
        {
            _depth--;
        }
    }

    private void ParseBlockChildrenCore(FaBlockToken block)
    {
        _pos++; // consume '{'
        string trailing = ReadWhitespaceRun();
        block.BraceTrailing = trailing;

        if (_pos < _s.Length && _s[_pos] == '}')
        {
            // Inline close: "{ }" on the brace line, no children.
            block.IsClosed = true;
            _pos++;
            block.CloseTrailing = ReadWhitespaceRun();
            block.CloseLineEnding = ReadLineEnding();
            return;
        }

        if (_pos < _s.Length && _s[_pos] == '/' && PeekChar(1) == '/')
        {
            block.BraceTrailing += ReadUntilLineEnding();
        }

        block.BraceLineEnding = ReadLineEnding();
        ParseScope(block.Children, endChar: '}');
        ConsumeBlockClose(block);
    }

    private void ConsumeBlockClose(FaBlockToken block)
    {
        string closeLeading = ReadWhitespaceRun();
        block.CloseLeadingWhitespace = closeLeading;

        if (_pos >= _s.Length || _s[_pos] != '}')
        {
            block.IsClosed = false;
            return;
        }

        block.IsClosed = true;
        _pos++;
        string trailing = ReadWhitespaceRun();
        string comment = string.Empty;
        if (_pos < _s.Length && _s[_pos] == '/' && PeekChar(1) == '/')
        {
            comment = ReadUntilLineEnding();
        }

        block.CloseTrailing = trailing + comment;
        block.CloseLineEnding = ReadLineEnding();
    }

    /// <summary>
    /// After a candidate header line, skip blank and comment lines; when the next
    /// significant line opens with '{' the candidate is a block header. On success
    /// the parser position sits on the '{' and <paramref name="gapRaw"/> holds the
    /// preserved text between header and brace. On failure position is restored.
    /// </summary>
    private bool TryConsumeBlockOpen(out string gapRaw, out string braceLeading)
    {
        int saved = _pos;
        var gap = new StringBuilder();

        while (_pos < _s.Length)
        {
            int lineStart = _pos;
            string leading = ReadWhitespaceRun();

            if (_pos >= _s.Length)
            {
                gap.Append(_s.Substring(lineStart, _pos - lineStart));
                break;
            }

            char c = _s[_pos];

            if (c == '\r' || c == '\n')
            {
                gap.Append(_s.Substring(lineStart, _pos - lineStart));
                gap.Append(ReadLineEnding());
                continue;
            }

            if (c == '/' && PeekChar(1) == '/')
            {
                SkipUntilLineEnding();
                ReadLineEnding();
                gap.Append(_s.Substring(lineStart, _pos - lineStart));
                continue;
            }

            if (c == '/' && PeekChar(1) == '*')
            {
                _pos += 2;
                int end = _s.IndexOf("*/", _pos, System.StringComparison.Ordinal);
                _pos = end < 0 ? _s.Length : end + 2;
                int commentEnd = _pos;
                string rest = ReadUntilLineEnding();
                string eol = ReadLineEnding();
                gap.Append(_s.Substring(lineStart, commentEnd - lineStart) + rest + eol);
                continue;
            }

            if (c == '{')
            {
                gapRaw = gap.ToString();
                braceLeading = _s.Substring(lineStart, _pos - lineStart);
                return true;
            }

            break;
        }

        _pos = saved;
        gapRaw = string.Empty;
        braceLeading = string.Empty;
        return false;
    }

    private string ReadUnquotedValue()
    {
        int start = _pos;
        while (_pos < _s.Length)
        {
            char c = _s[_pos];
            if (c == '\r' || c == '\n' || (InDirectiveScope && c is '{' or '}'))
            {
                break;
            }

            if (c == '/' && PeekChar(1) == '/' &&
                (_pos == start || _s[_pos - 1] == ' ' || _s[_pos - 1] == '\t'))
            {
                break;
            }

            _pos++;
        }

        // Trailing whitespace before the EOL or comment belongs to the tail,
        // not the value.
        int valueEnd = _pos;
        while (valueEnd > start && (_s[valueEnd - 1] == ' ' || _s[valueEnd - 1] == '\t'))
        {
            valueEnd--;
        }

        _pos = valueEnd;
        return _s.Substring(start, valueEnd - start);
    }

    private void AddUnknownLine(List<FaToken> tokens, string leading)
    {
        int start = _pos - leading.Length;
        SkipUntilLineEnding();
        int lineEnd = _pos;
        string eol = ReadLineEnding();
        tokens.Add(new FaUnknownToken { Raw = _s.Substring(start, lineEnd - start) + eol });
    }

    private void AddUnknownBracketList(List<FaToken> tokens, string leading)
    {
        int start = _pos - leading.Length;
        int depth = 0;
        while (_pos < _s.Length)
        {
            char c = _s[_pos];
            if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                depth--;
                if (depth == 0)
                {
                    _pos++;
                    break;
                }
            }

            _pos++;
        }

        int scanEnd = _pos;
        string rest = ReadUntilLineEnding();
        string eol = ReadLineEnding();
        tokens.Add(new FaUnknownToken { Raw = _s.Substring(start, scanEnd - start) + rest + eol });
    }

    private static bool IsBoundary(char c) =>
        c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '{' || c == '[';

    private string ReadWhitespaceRun()
    {
        int start = _pos;
        while (_pos < _s.Length && (_s[_pos] == ' ' || _s[_pos] == '\t'))
        {
            _pos++;
        }

        return _s.Substring(start, _pos - start);
    }

    private string ReadUntilLineEnding()
    {
        int start = _pos;
        SkipUntilLineEnding();
        return _s.Substring(start, _pos - start);
    }

    private void SkipUntilLineEnding()
    {
        while (_pos < _s.Length && _s[_pos] != '\r' && _s[_pos] != '\n')
        {
            _pos++;
        }
    }

    private string ReadLineEnding()
    {
        if (_pos >= _s.Length)
        {
            return string.Empty;
        }

        if (_s[_pos] == '\r')
        {
            _pos++;
            if (_pos < _s.Length && _s[_pos] == '\n')
            {
                _pos++;
                return "\r\n";
            }

            return "\r";
        }

        if (_s[_pos] == '\n')
        {
            _pos++;
            return "\n";
        }

        return string.Empty;
    }

    private char PeekChar(int offset)
    {
        int index = _pos + offset;
        return index < _s.Length ? _s[index] : '\0';
    }

    private int FindQuoteOnLine(int from)
    {
        int i = from;
        while (i < _s.Length && _s[i] != '\r' && _s[i] != '\n')
        {
            if (_s[i] == '"')
            {
                return i;
            }

            i++;
        }

        return -1;
    }
}
