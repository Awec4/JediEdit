using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record ComparisonLine(int? Number, string Text, string Marker)
{
    internal int Offset { get; init; }
    public bool Changed => Missing || Marker.Length > 0;
    public bool Missing => Number == null;

    // Screen readers get the line from here; the marker alone is not readable.
    public override string ToString()
    {
        if (Missing) return "Not in this file";
        string state = Marker switch { "" => "", "~" => ", modified", _ => ", only in this file" };
        return $"{Number}{state}, {(string.IsNullOrWhiteSpace(Text) ? "blank" : Text.Trim())}";
    }
}

public sealed record ComparisonSide(string Metadata, IReadOnlyList<ComparisonLine> Lines);

public sealed record FileComparison(ComparisonSide Left, ComparisonSide Right,
    string Summary, IReadOnlyList<int> Changes)
{
    private readonly record struct Line(string Text, string Ending, int Offset);
    internal string Original { get; private init; } = string.Empty;
    internal string Current { get; private init; } = string.Empty;
    public IReadOnlyList<FieldChange>? Fields { get; private init; }
    internal GameFile? Target { get; private init; }
    public bool CanRevert => Target != null;
    private bool NotLoaded { get; init; }
    internal FileComparison AsReadOnly() => this with { Target = null };

    public FileComparison WithTemplate(GameFile file, TemplateService templates, CancellationToken token = default, GameKind? game = null)
    {
        var template = templates.FindForFile(file.EntryPath, game);
        if (NotLoaded || template == null || !file.IsTextContent || !KnownFormats.HasForm(file.EntryPath)) return this;
        return this with
        {
            Fields = Original == Current ? [] :
                TemplateComparison.Compare(file, Original, Current, templates, template, token)
        };
    }

    public string RevertRaw(int row, bool wholeGroup)
    {
        if (!CanRevert || row < 0 || row >= Left.Lines.Count || !Left.Lines[row].Changed)
            throw new InvalidOperationException("Select a changed line to revert.");
        int end = row + 1;
        if (wholeGroup)
        {
            while (row > 0 && Left.Lines[row - 1].Changed) row--;
            while (end < Left.Lines.Count && Left.Lines[end].Changed) end++;
        }
        int leftEnd = end == Left.Lines.Count ? Original.Length : Left.Lines[end].Offset;
        int rightEnd = end == Right.Lines.Count ? Current.Length : Right.Lines[end].Offset;
        int leftStart = Left.Lines[row].Offset;
        int rightStart = Right.Lines[row].Offset;
        string restored = Original[leftStart..leftEnd];
        // A single-line revert adjacent to EOF must not join two separate lines.
        if (restored.Length > 0 && rightStart > 0 && Current[rightStart - 1] is not ('\n' or '\r'))
            restored = EndingBefore(Original, leftStart) + restored;
        if (rightEnd < Current.Length && restored.Length > 0 && restored[^1] is not ('\n' or '\r'))
            restored += EndingBefore(Current, rightEnd);
        return Current[..rightStart] + restored + Current[rightEnd..];

        static string EndingBefore(string text, int index) =>
            index >= 2 && text[index - 2] == '\r' && text[index - 1] == '\n' ? "\r\n" :
            index > 0 && text[index - 1] == '\r' ? "\r" : "\n";
    }

    public string RevertField(FieldChange change)
    {
        if (!CanRevert || Fields == null || !Fields.Contains(change))
            throw new InvalidOperationException("This field is no longer available.");
        return change.Restore();
    }

    public static FileComparison Create(GameEntry left, GameEntry right, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var a = left.File;
        var b = right.File;
        if (a.IsUnavailable || b.IsUnavailable || a.IsUnloadedBinary || b.IsUnloadedBinary) return CannotCompare(a, b);
        if (a == b && a.IsTextContent && left.ResolveBlock() is { } first && right.ResolveBlock() is { } second)
        {
            string leftText = first.RawText;
            string rightText = second.RawText;
            return CompareText(leftText, rightText, leftText == rightText,
                $"Definition {left.BlockIndex + 1} · {a.Encoding.WebName}",
                $"Definition {right.BlockIndex + 1} · {b.Encoding.WebName}", token);
        }
        return CompareBytes(a, a.ComparisonBytes, b, b.ComparisonBytes, token);
    }

    public static FileComparison CompareOriginal(GameFile file, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (file.IsUnavailable || file.IsUnloadedBinary) return CannotCompare(file, file);
        if (!file.IsTextContent) return CompareBytes(file, file.RawBytes, file, file.ComparisonBytes, token);
        var original = file.Encoding.GetString(file.RawBytes, file.BomLength, file.RawBytes.Length - file.BomLength);
        var current = file.CurrentText;
        return CompareText(original, current, original == current, Metadata(file, file.RawBytes),
            Metadata(file, file.ComparisonBytes), token) with
        {
            Target = KnownFormats.AllowsRawEditing(file.EntryPath) &&
                (file.HasPendingEdits || original != current) ? file : null
        };
    }

    // A placeholder has no bytes; comparing them would call unknown contents identical or empty.
    private static FileComparison CannotCompare(GameFile a, GameFile b)
    {
        string reason = a.UnavailableReason ?? b.UnavailableReason ?? "binary (.bsp) contents are not loaded";
        string status = a.IsUnavailable || b.IsUnavailable
            ? $"Cannot compare · Text not loaded: {reason}"
            : $"Cannot compare · {reason}";
        return new(new(Side(a), []), new(Side(b), []), status, []) { NotLoaded = true };

        static string Side(GameFile file) => file.IsUnavailable
            ? $"Not loaded · {file.DeclaredSize:N0} bytes"
            : file.IsUnloadedBinary
                ? $"Binary, not loaded · {file.DeclaredSize:N0} bytes"
                : Metadata(file, file.ComparisonBytes);
    }

    private static FileComparison CompareBytes(GameFile a, byte[] leftBytes, GameFile b, byte[] rightBytes,
        CancellationToken token)
    {
        bool identical = leftBytes.AsSpan().SequenceEqual(rightBytes);
        string leftInfo = Metadata(a, leftBytes);
        string rightInfo = Metadata(b, rightBytes);
        if (!a.IsTextContent || !b.IsTextContent)
        {
            string status = identical ? "Identical bytes" : "Different bytes";
            return new(new(leftInfo, []), new(rightInfo, []), $"{status} · Binary content cannot be displayed as text.", []);
        }

        string leftText = a.Encoding.GetString(leftBytes, a.BomLength, leftBytes.Length - a.BomLength);
        string rightText = identical ? leftText :
            b.Encoding.GetString(rightBytes, b.BomLength, rightBytes.Length - b.BomLength);
        return CompareText(leftText, rightText, identical, leftInfo, rightInfo, token);
    }

    private static FileComparison CompareText(string leftText, string rightText, bool identical,
        string leftInfo, string rightInfo, CancellationToken token)
    {
        var x = Split(leftText, token);
        var l = new List<ComparisonLine>(x.Count);
        if (identical)
        {
            foreach (var line in x)
            {
                token.ThrowIfCancellationRequested();
                l.Add(new(l.Count + 1, line.Text, ""));
            }
            return new(new(leftInfo, l), new(rightInfo, l), "Identical contents", [])
                { Original = leftText, Current = rightText };
        }

        var y = Split(rightText, token);
        var r = new List<ComparisonLine>(y.Count);
        var changes = new List<int>();
        int i = 0, j = 0;
        foreach (var (nextLeft, nextRight) in Matches(x, y, token))
        {
            while (i < nextLeft || j < nextRight)
                Append(i < nextLeft, j < nextRight);
            if (i < x.Count && j < y.Count) Append(true, true);
        }

        string summary = changes.Count == 0
            ? "Text matches · File bytes differ (encoding or BOM)"
            : $"{changes.Count} change{(changes.Count == 1 ? "" : "s")} · − Left only   + Right only   ~ Modified";
        return new(new(leftInfo, l), new(rightInfo, r), summary, changes)
            { Original = leftText, Current = rightText };

        void Append(bool hasLeft, bool hasRight)
        {
            token.ThrowIfCancellationRequested();
            var old = hasLeft ? x[i] : default;
            var current = hasRight ? y[j] : default;
            bool changed = !hasLeft || !hasRight || old.Text != current.Text || old.Ending != current.Ending;
            if (changed && (l.Count == 0 || !l[^1].Changed)) changes.Add(l.Count);
            bool showEnding = hasLeft && hasRight && old.Ending != current.Ending;
            bool whitespace = hasLeft && hasRight && old.Text != current.Text &&
                old.Text.AsSpan().Trim().SequenceEqual(current.Text.AsSpan().Trim());
            string Render(Line line)
            {
                string text = whitespace ? line.Text.Replace(" ", "·").Replace("\t", "⇥") : line.Text;
                return showEnding ? $"{text}  ⟨{line.Ending}⟩" : text;
            }
            l.Add(new(hasLeft ? ++i : null, hasLeft ? Render(old) : "",
                !changed || !hasLeft ? "" : hasRight ? "~" : "−")
                { Offset = hasLeft ? old.Offset : i < x.Count ? x[i].Offset : leftText.Length });
            r.Add(new(hasRight ? ++j : null, hasRight ? Render(current) : "",
                !changed || !hasRight ? "" : hasLeft ? "~" : "+")
                { Offset = hasRight ? current.Offset : j < y.Count ? y[j].Offset : rightText.Length });
        }
    }

    private static string Metadata(GameFile file, byte[] bytes) =>
        $"{file.Encoding.WebName} · {(file.BomLength > 0 ? "BOM" : "no BOM")} · {bytes.Length:N0} bytes";

    private static List<Line> Split(string text, CancellationToken token)
    {
        var lines = new List<Line>();
        int start = 0;
        while (start < text.Length)
        {
            token.ThrowIfCancellationRequested();
            int offset = text.AsSpan(start).IndexOfAny('\r', '\n');
            if (offset < 0)
            {
                lines.Add(new(text[start..], "EOF", start));
                break;
            }
            int end = start + offset;
            bool crlf = text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n';
            lines.Add(new(text[start..end], crlf ? "CRLF" : text[end] == '\r' ? "CR" : "LF", start));
            start = end + (crlf ? 2 : 1);
        }
        return lines;
    }

    // Match line bodies so line-ending changes stay aligned. The final sentinel
    // flushes unmatched lines, including additions at the end of a file.
    private static IEnumerable<(int, int)> Matches(List<Line> x, List<Line> y, CancellationToken token)
    {
        int start = 0, a = x.Count, b = y.Count;
        while (start < a && start < b && x[start].Text == y[start].Text)
        {
            yield return (start, start);
            start++;
        }
        while (a > start && b > start && x[a - 1].Text == y[b - 1].Text)
        {
            a--;
            b--;
        }

        int n = a - start, m = b - start;
        if (n > 0 && m > 0 && (n + 1L) * (m + 1L) <= 2_000_000)
        {
            var lengths = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
            {
                token.ThrowIfCancellationRequested();
                for (int j = m - 1; j >= 0; j--)
                    lengths[i, j] = x[start + i].Text == y[start + j].Text
                        ? lengths[i + 1, j + 1] + 1
                        : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
            for (int i = 0, j = 0; i < n && j < m;)
            {
                if (x[start + i].Text == y[start + j].Text)
                    yield return (start + i++, start + j++);
                else if (lengths[i + 1, j] >= lengths[i, j + 1]) i++;
                else j++;
            }
        }
        else if (n > 0 && m > 0)
        {
            // Bound memory for large rewrites by matching forward in line order.
            var positions = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
            for (int j = start; j < b; j++)
            {
                token.ThrowIfCancellationRequested();
                if (!positions.TryGetValue(y[j].Text, out var queue))
                    positions.Add(y[j].Text, queue = new());
                queue.Enqueue(j);
            }
            int last = start - 1;
            for (int i = start; i < a; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!positions.TryGetValue(x[i].Text, out var queue)) continue;
                while (queue.TryPeek(out int index) && index <= last) queue.Dequeue();
                if (queue.TryDequeue(out int match)) yield return (i, last = match);
            }
        }

        while (a < x.Count) yield return (a++, b++);
        yield return (x.Count, y.Count);
    }
}
