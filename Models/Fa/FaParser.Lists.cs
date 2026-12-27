using System;

namespace JediEdit.Models.Fa;

public sealed partial class FaParser
{
    /// <summary>The position of a '[' that follows the key at the parser position, or null. Comments and
    /// line breaks may stand between them. The bracket must be alone on the rest of its line, because
    /// the game reads <c>key [ a ]</c> as a key with the plain value "[ a ]".</summary>
    private int? FindListOpen()
    {
        int saved = _pos;
        SkipTrivia();
        int found = _pos;
        bool opens = found > saved && IsLoneBracket('[');
        _pos = saved;
        return opens ? found : null;
    }

    private bool IsLoneBracket(char bracket)
    {
        if (PeekChar(0) != bracket)
        {
            return false;
        }

        int end = _pos + 1;
        while (end < _s.Length && _s[end] is ' ' or '\t')
        {
            end++;
        }

        return end >= _s.Length || _s[end] is '\r' or '\n' || IsCommentAt(end);
    }

    private bool IsCommentAt(int index) =>
        index + 1 < _s.Length && _s[index] == '/' && _s[index + 1] is '/' or '*';

    private void SkipTrivia()
    {
        while (_pos < _s.Length)
        {
            if (_s[_pos] is ' ' or '\t' or '\r' or '\n')
            {
                _pos++;
            }
            else if (IsCommentAt(_pos))
            {
                ReadComment();
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Reads one comment without the line ending after it.</summary>
    private string ReadComment()
    {
        int start = _pos;
        if (PeekChar(1) == '/')
        {
            SkipUntilLineEnding();
        }
        else
        {
            int end = _s.IndexOf("*/", _pos + 2, StringComparison.Ordinal);
            _pos = end < 0 ? _s.Length : end + 2;
        }

        return _s[start.._pos];
    }

    private FaToken ParseList(string leading, string key, bool isKeyQuoted, int bracket)
    {
        int start = _pos - leading.Length - key.Length - (isKeyQuoted ? 2 : 0);
        var list = new FaListToken
        {
            LeadingWhitespace = leading,
            IsKeyQuoted = isKeyQuoted,
            Key = key,
            OpenGapRaw = _s[_pos..bracket]
        };

        _pos = bracket + 1;
        list.OpenTrailing = ReadWhitespaceRun();
        if (IsCommentAt(_pos))
        {
            list.OpenTrailing += ReadComment();
        }

        list.OpenLineEnding = ReadLineEnding();
        if (ParseListChildren(list))
        {
            return list;
        }

        _pos = FindTruncatedListEnd(bracket);
        return new FaUnknownToken { Raw = _s[start.._pos] };
    }

    /// <summary>Reads up to and including the closing bracket. Returns false when the list is truncated:
    /// the text ends, or a brace or another list starts first.</summary>
    private bool ParseListChildren(FaListToken list)
    {
        while (_pos < _s.Length)
        {
            string leading = ReadWhitespaceRun();
            if (_pos >= _s.Length)
            {
                return false;
            }

            if (_s[_pos] is '\r' or '\n')
            {
                list.Children.Add(new FaBlankToken { Text = leading, LineEnding = ReadLineEnding() });
            }
            else if (IsCommentAt(_pos))
            {
                list.Children.Add(new FaCommentToken { Text = leading + ReadComment(), LineEnding = ReadLineEnding() });
            }
            else if (IsLoneBracket(']'))
            {
                _pos++;
                list.CloseLeadingWhitespace = leading;
                list.CloseTrailing = ReadWhitespaceRun();
                if (IsCommentAt(_pos))
                {
                    list.CloseTrailing += ReadComment();
                }

                list.CloseLineEnding = ReadLineEnding();
                return true;
            }
            else if (ParseListItem(leading) is { } item)
            {
                list.Children.Add(item);
            }
            else
            {
                return false;
            }
        }

        return false;
    }

    private FaListItemToken? ParseListItem(string leading)
    {
        bool quoted = _s[_pos] == '"';
        string value;
        if (quoted)
        {
            int close = FindQuoteOnLine(_pos + 1);
            if (close < 0)
            {
                return null;
            }

            value = _s[(_pos + 1)..close];
            _pos = close + 1;
        }
        else
        {
            int start = _pos;
            while (_pos < _s.Length && _s[_pos] is not ('\r' or '\n') && !IsCommentAt(_pos))
            {
                _pos++;
            }

            value = _s[start.._pos].TrimEnd(' ', '\t');
            _pos = start + value.Length;
            if (!FaListItemToken.CanBeUnquoted(value))
            {
                return null;
            }
        }

        var item = FaListItemToken.Parsed(leading, value, quoted);
        // Whitespace in front of another value on this line belongs to that value.
        int tail = _pos;
        string trailing = ReadWhitespaceRun();
        if (_pos < _s.Length && _s[_pos] is not ('\r' or '\n') && !IsCommentAt(_pos))
        {
            _pos = tail;
            return item;
        }

        item.TrailingWhitespace = trailing;
        if (IsCommentAt(_pos))
        {
            item.TrailingComment = ReadComment();
        }

        item.LineEnding = ReadLineEnding();
        return item;
    }

    /// <summary>Where the raw text of a truncated list ends: after a line that starts with ']', or in
    /// front of a brace that belongs to the surrounding blocks, so that those stay editable.</summary>
    private int FindTruncatedListEnd(int bracket)
    {
        _pos = bracket;
        SkipUntilLineEnding();
        ReadLineEnding();
        int lastTextLine = _pos;
        while (_pos < _s.Length)
        {
            int lineStart = _pos;
            ReadWhitespaceRun();
            if (IsCommentAt(_pos))
            {
                ReadComment();
                SkipUntilLineEnding();
                ReadLineEnding();
                continue;
            }

            char first = PeekChar(0);
            if (first == '}')
            {
                return lineStart;
            }

            // The name of the next block may be on the line above its brace.
            if (first == '{')
            {
                return lastTextLine;
            }

            int textStart = _pos;
            while (_pos < _s.Length && _s[_pos] is not ('\r' or '\n') && !IsCommentAt(_pos))
            {
                _pos++;
            }

            var text = _s.AsSpan(textStart, _pos - textStart).TrimEnd();
            if (text.EndsWith("{"))
            {
                return lineStart;
            }

            if (text.Length > 0)
            {
                lastTextLine = lineStart;
            }

            SkipUntilLineEnding();
            ReadLineEnding();
            if (first == ']')
            {
                break;
            }
        }

        return _pos;
    }
}
