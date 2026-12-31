using System.Text.RegularExpressions;

namespace JediEdit.Tests;

internal static partial class PlanChecker
{
    private const string Roadmap = "docs/ROADMAP.md";

    private static void CheckReferences(IReadOnlyDictionary<string, string> documents,
        Dictionary<string, TaskRow> tasks, HashSet<string> known, List<string> problems)
    {
        // Compare adjacent numbers without expanding a potentially huge gap.
        var numbered = tasks.Keys.Select(id => id.Split('-')).Where(parts => parts.Length == 2);
        foreach (var group in numbered.GroupBy(parts => parts[0]))
        {
            long expected = 1;
            foreach (var number in group.Select(parts => int.TryParse(parts[1], out int n) ? n : -1).Order())
            {
                if (number != expected)
                    problems.Add($"Task numbering gap or overlap: expected {group.Key}-{expected:D2}, found {group.Key}-{number:D2}");
                expected = (long)number + 1;
            }
        }

        foreach (var (path, text) in documents)
        {
            if (path != Roadmap && !path.StartsWith("docs/plans/", StringComparison.Ordinal))
                continue;

            var lines = text.Split('\n');
            string? owner = null;
            for (int i = 0; i < lines.Length; i++)
            {
                if (IsFence(lines[i]))
                {
                    i = SkipFence(lines, i);
                    continue;
                }
                string line = MarkdownLink().Replace(InlineCode().Replace(lines[i], ""), "$1");
                if (Heading().Match(line) is { Success: true } heading)
                    owner = FirstId(heading.Groups[1].Value.Split(' ')[0]);
                if (owner != null && line.StartsWith("Waits for ", StringComparison.Ordinal))
                    line = owner + " waits for " + line["Waits for ".Length..];
                // Requires cells are already parsed, including ranges and archive IDs.
                if (line.TrimStart().StartsWith('|') && path != Roadmap)
                    line = SplitCells(line).LastOrDefault() ?? "";
                foreach (Match mention in DashedId().Matches(line))
                {
                    string id = mention.Value;
                    if (!known.Contains(id) && id is not ("UTF-8" or "UTF-16" or "SHA-256"))
                        problems.Add($"Undefined task {id} in {path}:{i + 1}");
                }

                foreach (Match statement in DependencyStatement().Matches(line))
                {
                    foreach (Capture other in statement.Groups["other"].Captures)
                    {
                        string id = statement.Groups[1].Value;
                        string dependency = other.Value;
                        if (statement.Groups[2].Value == "before")
                            (id, dependency) = (dependency, id);
                        if (tasks.TryGetValue(id, out var task) && !task.Dependencies.Contains(dependency))
                            problems.Add($"{id} omits {dependency} from Requires in {task.Path}:{task.Line} (see {path}:{i + 1})");
                    }
                }
            }
        }
    }

    private static void CheckRoadmap(string text, Dictionary<string, TaskRow> tasks, List<string> problems)
    {
        var listed = new HashSet<string>(StringComparer.Ordinal);
        string section = "";
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (IsFence(line))
            {
                i = SkipFence(lines, i);
                continue;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
                section = line == "## Ready to progress" ? "Ready" : "";
            if (line is "### Blocked" or "### Proposed" or "### Deferred" or "### In progress")
                section = line[4..];

            if (section == "Ready" && line.StartsWith('|'))
            {
                var cells = SplitCells(line);
                if (cells[0] == "Task" || SeparatorCell().IsMatch(cells[0]))
                    continue;
                var link = MarkdownLink().Match(cells[0]);
                if (!link.Success || cells.Length < 2)
                {
                    problems.Add($"Unreadable Ready row in {Roadmap}:{i + 1}");
                    continue;
                }
                string id = link.Groups[1].Value;
                if (CheckEntry(id, i + 1) is not { } task)
                    continue;
                if (cells[1] != task.Size)
                    problems.Add($"Roadmap size for {id} must be {task.Size} in {Roadmap}:{i + 1}");
                var target = MarkdownLinkTarget().Match(cells[0]).Groups[1].Value.Split('#', 2);
                if (target.Length != 2 || Resolve(Roadmap, target[0]) != task.Path ||
                    !(target[1] + "-").StartsWith(id + "-", StringComparison.OrdinalIgnoreCase))
                    problems.Add($"Ready link for {id} must target its task heading in {task.Path}");
            }
            else if (section is not ("" or "Ready") && line.StartsWith("- [", StringComparison.Ordinal))
            {
                string label = MarkdownLink().Match(line).Groups[1].Value;
                foreach (var id in ExpandIds(label))
                    CheckEntry(id, i + 1);
            }
        }

        foreach (var task in tasks.Values)
            if (task.Status != "Done" && !listed.Contains(task.Id))
                problems.Add($"Missing {task.Status} task {task.Id} in {Roadmap}");

        int ready = tasks.Values.Count(t => t.Status == "Ready");
        if (ReadyCount().Match(text).Groups[1].Value != ready.ToString())
            problems.Add($"Roadmap must report all {ready} Ready tasks");
        if (text.Contains("No task is currently marked In progress", StringComparison.Ordinal) &&
            tasks.Values.Any(t => t.Status == "In progress"))
            problems.Add("Roadmap denies tasks in progress");

        TaskRow? CheckEntry(string id, int number)
        {
            if (!listed.Add(id))
                problems.Add($"Repeated roadmap entry {id} in {Roadmap}:{number}");
            if (!tasks.TryGetValue(id, out var task))
                problems.Add($"Unknown roadmap entry {id} in {Roadmap}:{number}");
            else if (task.Status != section)
                problems.Add($"Roadmap lists {id} as {section}, plan says {task.Status} in {Roadmap}:{number}");
            return task;
        }
    }

    [GeneratedRegex(@"\b([A-Z]+-\d+) (needs|requires|depends on|waits for|before|after) (?<other>[A-Z]+-\d+)\b(?:(?:, |,? and )(?<other>[A-Z]+-\d+)\b)*")]
    private static partial Regex DependencyStatement();

    [GeneratedRegex(@"\bAll (\d+) Ready tasks\b")]
    private static partial Regex ReadyCount();
}
