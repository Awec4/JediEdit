using System.Text;
using System.Text.RegularExpressions;

namespace JediEdit.Tests;

/// <summary>Checks the plan documents under <c>docs</c>: task tables in <c>docs/plans</c> and <c>docs/archive</c>
/// (unreadable rows, repeated IDs, unknown statuses, unknown dependencies, cycles, Ready tasks with
/// unfinished dependencies and Blocked tasks without a dependency or reason) and relative links with
/// heading anchors. Links from <c>docs/archive</c> and <c>docs/research</c> only need their files to exist.
/// Input paths use <c>/</c> separators relative to the repository root.</summary>
internal static partial class PlanChecker
{
    private static readonly string[] Statuses =
        ["Proposed", "Ready", "In progress", "Blocked", "Done", "Deferred", "Rejected"];

    private const string ArchivePlanPath = "docs/archive/model-viewer-plan.md";

    private sealed record TaskRow(string Id, string Status, string Size, string[] Dependencies, string Reason, string Path, int Line);

    private static bool IsOpen(TaskRow task) => task.Status is not ("Done" or "Rejected");

    /// <param name="linkedMarkdown">Files outside <c>docs</c> that links may point into. Only their
    /// headings are read.</param>
    public static IReadOnlyList<string> Check(
        IReadOnlyDictionary<string, string> markdownByPath,
        IReadOnlySet<string> existingPaths,
        IReadOnlyDictionary<string, string>? linkedMarkdown = null) =>
        Check(markdownByPath, existingPaths, linkedMarkdown, out _);

    public static IReadOnlyList<string> Check(
        IReadOnlyDictionary<string, string> markdownByPath,
        IReadOnlySet<string> existingPaths,
        IReadOnlyDictionary<string, string>? linkedMarkdown,
        out string report)
    {
        var problems = new List<string>();
        var tasks = ParseTasks(markdownByPath, problems);
        var openSteps = CheckTasks(markdownByPath, tasks, problems);
        if (markdownByPath.TryGetValue("docs/verification.md", out var ledger))
            CheckEvidence(ledger, tasks, problems);
        CheckLinks(markdownByPath, existingPaths, linkedMarkdown, problems);
        report = problems.Count == 0 ? DependencyReport(tasks, openSteps, markdownByPath) : "";
        return problems;
    }

    private static List<TaskRow> ParseTasks(
        IReadOnlyDictionary<string, string> markdownByPath, List<string> problems)
    {
        var tasks = new List<TaskRow>();
        foreach (var (path, text) in markdownByPath
                     .Where(p => p.Key.StartsWith("docs/plans/", StringComparison.Ordinal) ||
                                 p.Key.StartsWith("docs/archive/", StringComparison.Ordinal))
                     .OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var lines = text.Split('\n');
            int i = 0;
            while (i < lines.Length)
            {
                if (IsFence(lines[i]))
                {
                    // Unlike the for loops, this scanner must advance past the closing fence.
                    i = SkipFence(lines, i) + 1;
                    continue;
                }
                if (!lines[i].TrimStart().StartsWith('|'))
                {
                    i++;
                    continue;
                }
                var header = SplitCells(lines[i]);
                if (header.Length == 0 || header[0] is not ("Task" or "Phase") ||
                    !header.Contains("Status") || !header.Contains("Requires"))
                {
                    i++;
                    continue;
                }
                int statusCol = Array.IndexOf(header, "Status");
                int sizeCol = Array.IndexOf(header, "Size");
                int requiresCol = Array.IndexOf(header, "Requires");
                int deliverableCol = Array.FindIndex(header, h => h.StartsWith("Deliverable", StringComparison.Ordinal));
                i++;
                while (i < lines.Length && lines[i].TrimStart().StartsWith('|'))
                {
                    var row = SplitCells(lines[i]);
                    if (!row.All(c => SeparatorCell().IsMatch(c)))
                    {
                        var id = FirstId(row[0]);
                        if (id is null || row.Length <= Math.Max(statusCol, requiresCol))
                            problems.Add($"Unreadable task row '{row[0]}' in {path}:{i + 1}");
                        else
                        {
                            string deliverable = deliverableCol >= 0 && deliverableCol < row.Length
                                ? row[deliverableCol]
                                : string.Join(" | ", row.Skip(Math.Max(statusCol, requiresCol) + 1));
                            // Phase tables have no deliverable column, so a reason can also be in Requires.
                            string size = sizeCol >= 0 && sizeCol < row.Length ? row[sizeCol] : "";
                            var dependencies = ExpandIds(row[requiresCol]).Distinct(StringComparer.Ordinal).ToArray();
                            if (path.StartsWith("docs/archive/", StringComparison.Ordinal) && row[statusCol] != "Done")
                                problems.Add($"Archived task {id} must be Done in {path}:{i + 1}");
                            tasks.Add(new TaskRow(id, row[statusCol], size, dependencies,
                                $"{row[requiresCol]} | {deliverable}", path, i + 1));
                        }
                    }
                    i++;
                }
            }
        }
        return tasks;
    }

    private static HashSet<string> CheckTasks(
        IReadOnlyDictionary<string, string> markdownByPath, List<TaskRow> tasks, List<string> problems)
    {
        var defined = new Dictionary<string, TaskRow>(StringComparer.Ordinal);
        foreach (var task in tasks)
        {
            if (!defined.TryAdd(task.Id, task))
            {
                var first = defined[task.Id];
                problems.Add($"Duplicate task ID {task.Id} in {task.Path}:{task.Line} (first in {first.Path}:{first.Line})");
            }
            if (!Statuses.Contains(task.Status))
                problems.Add($"Unknown status '{task.Status}' for {task.Id} in {task.Path}:{task.Line}");
        }

        var known = new HashSet<string>(defined.Keys, StringComparer.Ordinal);
        var openSteps = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, text) in markdownByPath.Where(p => p.Key.StartsWith("docs/plans/", StringComparison.Ordinal)))
        {
            foreach (Match match in StepId().Matches(text))
                known.Add(match.Groups[1].Value);
            foreach (Match match in OpenStep().Matches(text))
                openSteps.Add(match.Groups[1].Value);
        }
        foreach (var id in ArchiveIds(markdownByPath))
        {
            if (defined.ContainsKey(id))
                problems.Add($"Duplicate task ID {id} in {ArchivePlanPath} and {defined[id].Path}");
            known.Add(id);
        }

        foreach (var task in tasks)
        {
            foreach (var dep in task.Dependencies)
            {
                if (!known.Contains(dep) && !(IsNumeric(dep) && known.Contains(dep.PadLeft(2, '0'))))
                    problems.Add($"Unknown dependency {dep} of {task.Id} in {task.Path}:{task.Line}");
                var needed = defined.GetValueOrDefault(dep);
                if (IsOpen(task) && needed?.Status == "Rejected")
                    problems.Add($"Task {task.Id} depends on rejected task {dep} in {task.Path}:{task.Line}");
                else if (task.Status == "Ready" && needed is { Status: not "Done" })
                    problems.Add($"Ready task {task.Id} depends on {dep} which is {needed.Status} in {task.Path}:{task.Line}");
                else if (task.Status == "Ready" && needed is null && openSteps.Contains(dep))
                    problems.Add($"Ready task {task.Id} depends on {dep} which is not ticked in {task.Path}:{task.Line}");
            }
            if (task.Status == "Blocked" && task.Dependencies.Length == 0 && !HasReason(task.Reason))
                problems.Add($"Blocked task {task.Id} has no dependency or reason in {task.Path}:{task.Line}");
        }

        problems.AddRange(FindCycles(defined));
        CheckReferences(markdownByPath, defined, known, problems);
        if (markdownByPath.TryGetValue(Roadmap, out var roadmap))
            CheckRoadmap(roadmap, defined, problems);
        return openSteps;
    }

    private static bool HasReason(string text) =>
        text.Contains("wait", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("because", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("pending", StringComparison.OrdinalIgnoreCase);

    private static List<string> FindCycles(Dictionary<string, TaskRow> defined)
    {
        var problems = new List<string>();
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 1 = on stack, 2 = done
        var stack = new List<string>();
        var reported = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string id)
        {
            state[id] = 1;
            stack.Add(id);
            foreach (var dep in defined[id].Dependencies)
            {
                if (!defined.ContainsKey(dep))
                    continue;
                if (state.GetValueOrDefault(dep) == 0)
                    Visit(dep);
                else if (state[dep] == 1)
                {
                    var cycle = stack.Skip(stack.IndexOf(dep)).Append(dep).ToArray();
                    var key = string.Join("->", cycle.Take(cycle.Length - 1).OrderBy(x => x, StringComparer.Ordinal));
                    if (reported.Add(key))
                        problems.Add($"Dependency cycle: {string.Join(" -> ", cycle)}");
                }
            }
            stack.RemoveAt(stack.Count - 1);
            state[id] = 2;
        }

        foreach (var id in defined.Keys.OrderBy(x => x, StringComparer.Ordinal))
            if (state.GetValueOrDefault(id) == 0)
                Visit(id);
        return problems;
    }

    private static bool IsNumeric(string dep) => dep.All(char.IsDigit);

    private static List<string> ExpandIds(string cell)
    {
        var text = MarkdownLink().Replace(cell, "$1");
        var deps = new List<string>();
        var masked = text.ToCharArray();

        void Expand(string prefix, int first, int last, bool dashed, int width, Match match)
        {
            for (int n = first; n <= last; n++)
                deps.Add(dashed ? $"{prefix}-{n.ToString().PadLeft(width, '0')}" : $"{prefix}{n}");
            for (int k = match.Index; k < match.Index + match.Length; k++)
                masked[k] = ' ';
        }

        // Each pass reads the masked text, so the tail of an expanded range is not matched again.
        foreach (Match m in ToRange().Matches(text))
            if (m.Groups[1].Value == m.Groups[3].Value)
                Expand(m.Groups[1].Value, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[4].Value), true, m.Groups[2].Value.Length, m);
        foreach (Match m in DashedRange().Matches(new string(masked)))
            Expand(m.Groups[1].Value, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[4].Value), true, m.Groups[2].Value.Length, m);
        foreach (Match m in BareRange().Matches(new string(masked)))
            Expand(m.Groups[1].Value, int.Parse(m.Groups[2].Value), int.Parse(m.Groups[4].Value), false, 0, m);

        var rest = new string(masked);
        foreach (Match m in DashedId().Matches(rest))
            deps.Add(m.Value);
        foreach (Match m in BareId().Matches(rest))
            deps.Add(m.Value);
        return deps;
    }

    private static HashSet<string> ArchiveIds(IReadOnlyDictionary<string, string> markdownByPath)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!markdownByPath.TryGetValue(ArchivePlanPath, out var text))
            return ids;
        foreach (var line in text.Split('\n'))
        {
            if (line.TrimStart().StartsWith('|'))
            {
                var row = SplitCells(line);
                if (row.Length > 0 && ArchiveCellId().IsMatch(row[0]))
                    ids.Add(row[0]);
            }
            var heading = ArchiveHeading().Match(line);
            if (heading.Success)
                ids.Add(heading.Groups[1].Value);
        }
        return ids;
    }

    private static void CheckLinks(
        IReadOnlyDictionary<string, string> markdownByPath,
        IReadOnlySet<string> existingPaths,
        IReadOnlyDictionary<string, string>? linkedMarkdown,
        List<string> problems)
    {
        var anchors = markdownByPath.ToDictionary(p => p.Key, p => AnchorsOf(p.Value), StringComparer.Ordinal);
        foreach (var (path, text) in linkedMarkdown ?? new Dictionary<string, string>())
            anchors.TryAdd(path, AnchorsOf(text));
        foreach (var (path, text) in markdownByPath.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            bool weak = path.StartsWith("docs/archive/", StringComparison.Ordinal) ||
                        path.StartsWith("docs/research/", StringComparison.Ordinal);
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (IsFence(lines[i]))
                {
                    i = SkipFence(lines, i);
                    continue;
                }
                var line = InlineCode().Replace(lines[i], "");
                foreach (Match match in MarkdownLinkTarget().Matches(line))
                {
                    var target = CleanTarget(match.Groups[1].Value);
                    if (target.Length == 0 || Scheme().IsMatch(target))
                        continue;
                    string pathPart = target;
                    string anchor = "";
                    int hash = target.IndexOf('#');
                    if (hash >= 0)
                    {
                        pathPart = target[..hash];
                        anchor = target[(hash + 1)..];
                    }
                    string resolved = pathPart.Length == 0
                        ? path
                        : Resolve(path, Uri.UnescapeDataString(pathPart));
                    if (resolved.Length == 0 || (!existingPaths.Contains(resolved) && !IsDirectory(resolved, existingPaths)))
                    {
                        problems.Add($"Broken link '{target}' in {path}:{i + 1}");
                        continue;
                    }
                    if (anchor.Length == 0 || weak)
                        continue;
                    if (!anchors.TryGetValue(resolved, out var set))
                    {
                        if (resolved.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                            problems.Add($"Unchecked anchor '{target}' in {path}:{i + 1}: {resolved} was not loaded");
                    }
                    else if (!set.Contains(Uri.UnescapeDataString(anchor).ToLowerInvariant()))
                        problems.Add($"Broken anchor '{target}' in {path}:{i + 1}");
                }
            }
        }
    }

    private static bool IsDirectory(string resolved, IReadOnlySet<string> existingPaths)
    {
        string prefix = resolved + "/";
        return existingPaths.Any(p => p.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static string CleanTarget(string raw)
    {
        raw = raw.Trim();
        if (raw.StartsWith('<'))
        {
            int end = raw.IndexOf('>');
            raw = end >= 0 ? raw[1..end] : raw[1..];
        }
        else
        {
            var split = raw.Split([' ', '\t'], 2);
            raw = split[0];
        }
        return raw.Trim();
    }

    private static string Resolve(string sourcePath, string targetPath)
    {
        var parts = sourcePath.Split('/').SkipLast(1).ToList();
        foreach (var segment in targetPath.Split('/'))
        {
            if (segment is "" or ".")
                continue;
            if (segment == "..")
            {
                if (parts.Count == 0)
                    return "";
                parts.RemoveAt(parts.Count - 1);
            }
            else
                parts.Add(segment);
        }
        return string.Join("/", parts);
    }

    private static HashSet<string> AnchorsOf(string text)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (IsFence(lines[i]))
            {
                i = SkipFence(lines, i);
                continue;
            }
            var heading = Heading().Match(lines[i]);
            if (!heading.Success)
                continue;
            string baseSlug = Slugify(heading.Groups[1].Value);
            int n = seen.GetValueOrDefault(baseSlug);
            seen[baseSlug] = n + 1;
            anchors.Add(n == 0 ? baseSlug : $"{baseSlug}-{n}");
        }
        return anchors;
    }

    private static string Slugify(string heading)
    {
        var text = MarkdownLink().Replace(heading, "$1");
        text = HtmlTag().Replace(text, "");
        var slug = new StringBuilder();
        foreach (char ch in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch) || ch is '-' or '_')
                slug.Append(ch);
            else if (char.IsWhiteSpace(ch))
                slug.Append('-');
        }
        return slug.ToString();
    }

    private static bool IsFence(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith("```", StringComparison.Ordinal);
    }

    private static int SkipFence(string[] lines, int start)
    {
        for (int i = start + 1; i < lines.Length; i++)
            if (IsFence(lines[i]))
                return i;
        return lines.Length - 1;
    }

    private static string[] SplitCells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
            trimmed = trimmed[1..];
        if (trimmed.EndsWith('|') && !trimmed.EndsWith("\\|"))
            trimmed = trimmed[..^1];
        return UnescapedPipe().Split(trimmed).Select(c => c.Trim().Replace("\\|", "|")).ToArray();
    }

    private static string? FirstId(string cell)
    {
        var match = DashedId().Match(cell);
        if (match.Success)
            return match.Value;
        match = BareId().Match(cell);
        return match.Success ? match.Value : null;
    }

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex UnescapedPipe();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"!?\[[^\]]*\]\(([^)]+)\)")]
    private static partial Regex MarkdownLinkTarget();

    [GeneratedRegex(@"`+[^`]*`+")]
    private static partial Regex InlineCode();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9+.-]*:")]
    private static partial Regex Scheme();

    [GeneratedRegex(@"^#{1,6}\s+(.*?)\s*#*\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s*[-*] \[[ xX]\] \*\*([A-Z]+-\d+\.\d+)\*\*", RegexOptions.Multiline)]
    private static partial Regex StepId();

    [GeneratedRegex(@"^\s*[-*] \[ \] \*\*([A-Z]+-\d+(?:\.\d+)?)\*\*", RegexOptions.Multiline)]
    private static partial Regex OpenStep();

    [GeneratedRegex(@"^:?-+:?$")]
    private static partial Regex SeparatorCell();

    [GeneratedRegex(@"\b([A-Z]+)-(\d+)\s+to\s+([A-Z]+)-(\d+)\b")]
    private static partial Regex ToRange();

    [GeneratedRegex(@"\b([A-Z]+)-(\d+)\s*[–—]\s*([A-Z]+-)?(\d+)\b")]
    private static partial Regex DashedRange();

    [GeneratedRegex(@"\b([A-Z]*)(\d+)\s*[–—]\s*([A-Z]*)(\d+)\b")]
    private static partial Regex BareRange();

    [GeneratedRegex(@"\b[A-Z]+-\d+(?:\.\d+)?\b")]
    private static partial Regex DashedId();

    [GeneratedRegex(@"\b[A-Z]\d+\b")]
    private static partial Regex BareId();

    [GeneratedRegex(@"^([A-Z]\d+|\d+)$")]
    private static partial Regex ArchiveCellId();

    [GeneratedRegex(@"^#{2,4}\s+(\d+)\.")]
    private static partial Regex ArchiveHeading();
}
