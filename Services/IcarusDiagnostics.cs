using System.Collections.Generic;

namespace JediEdit.Services;

internal static class IcarusDiagnostics
{
    private readonly record struct Position(char Symbol, int Offset, int Line, int Column);

    public static IReadOnlyList<DiagnosticIssue> Scan(string source)
    {
        var issues = new List<DiagnosticIssue>();
        var stack = new Stack<Position>();
        int line = 1, start = 0;
        bool comment = false, escaped = false;
        Position? quote = null, block = null;
        void Report(Position p, string message) => issues.Add(new(DiagnosticSeverity.Error,
            $"Line {p.Line}, column {p.Column}", message, "icarus-delimiter", null,
            DiagnosticFixKind.None, null, null, null, SourceOffset: p.Offset));

        for (int i = 0; i < source.Length && issues.Count < 100; i++)
        {
            char c = source[i];
            char next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c is '\r' or '\n')
            {
                if (quote is { } opening && !escaped)
                {
                    Report(opening, "Unclosed string.");
                    quote = null;
                }
                if (c == '\r' && next == '\n') i++;
                start = i + 1;
                line++;
                comment = escaped = false;
                continue;
            }
            if (comment) continue;
            if (block != null)
            {
                if (c == '*' && next == '/') { block = null; i++; }
                continue;
            }
            if (quote != null)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') quote = null;
                continue;
            }
            var here = new Position(c, i, line, i - start + 1);
            if (c == '/' && next == '/') comment = true;
            else if (c == '/' && next == '*') { block = here; i++; }
            else if (c == '"') quote = here;
            else if (c is '(' or '{' or '[') stack.Push(here);
            else if (c is ')' or '}' or ']')
            {
                char expected = c switch { ')' => '(', '}' => '{', _ => '[' };
                if (stack.TryPeek(out var open) && open.Symbol == expected) stack.Pop();
                else Report(here, $"Unexpected '{c}'.");
            }
        }
        if (quote is { } q) Report(q, "Unclosed string.");
        if (block is { } b) Report(b, "Unclosed comment.");
        while (issues.Count < 100 && stack.TryPop(out var open))
            Report(open, $"Unclosed '{open.Symbol}'.");
        return issues;
    }
}
