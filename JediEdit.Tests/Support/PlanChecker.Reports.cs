using System.Text;

namespace JediEdit.Tests;

internal static partial class PlanChecker
{
    private static string DependencyReport(List<TaskRow> tasks, HashSet<string> openSteps,
        IReadOnlyDictionary<string, string> documents)
    {
        var byId = tasks.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var active = tasks.Where(t => t.Status != "Done").OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
        var remaining = active.ToDictionary(t => t.Id, t => t.Dependencies
            .Where(id => openSteps.Contains(id) || byId.TryGetValue(id, out var dep) && dep.Status != "Done")
            .Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        var unlocks = active.Where(t => t.Status == "Blocked" && remaining[t.Id].Length == 1)
            .ToLookup(t => remaining[t.Id][0], StringComparer.Ordinal);

        var headings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in active.Select(t => t.Path).Distinct(StringComparer.Ordinal))
        {
            foreach (string line in documents[path].Split('\n'))
            {
                var heading = Heading().Match(line);
                if (!heading.Success)
                    continue;
                var title = heading.Groups[1].Value;
                string id = title.Split(' ')[0];
                if (byId.TryGetValue(id, out var task) && task.Path == path)
                    headings.TryAdd(id, title);
            }
        }

        string Link(TaskRow t) => headings.TryGetValue(t.Id, out var heading)
            ? $"[{(t.Status == "Ready" ? heading : t.Id)}](../../{t.Path}#{Slugify(heading)})"
            : $"[{t.Id}](../../{t.Path})";
        string ListIds(IEnumerable<string> ids) => string.Join(", ", ids.DefaultIfEmpty("—"));

        var output = new StringBuilder();
        output.AppendLine("# Task dependencies").AppendLine();
        output.AppendLine(string.Join(" · ", Statuses.Select(s => $"{tasks.Count(t => t.Status == s)} {s}")));
        output.AppendLine().AppendLine("## What one completion unlocks").AppendLine();
        output.AppendLine("Only Blocked tasks with one outstanding prerequisite count. Review decisions and acceptance checks before promoting a task. Proposed and Deferred work keeps its status.");
        output.AppendLine().AppendLine("| Ready or in progress | Size | Count | Newly eligible for review |")
            .AppendLine("| --- | --- | ---: | --- |");
        foreach (var t in active.Where(t => t.Status is "Ready" or "In progress")
                     .OrderByDescending(t => unlocks[t.Id].Count()))
            output.AppendLine($"| {Link(t)} | {t.Size} | {unlocks[t.Id].Count()} | {ListIds(unlocks[t.Id].Select(Link))} |");

        output.AppendLine().AppendLine("## Remaining work by task").AppendLine();
        output.AppendLine("Checked steps, archived milestones and Done tasks are satisfied. A dash means no outstanding ID. External decisions remain in the owning plan.");
        output.AppendLine().AppendLine("| Task | Status | Outstanding prerequisites | Blocked tasks awaiting only this ID |")
            .AppendLine("| --- | --- | --- | --- |");
        foreach (var t in active.Where(t => t.Status is not ("Ready" or "In progress")))
        {
            var pending = remaining[t.Id].Select(id => byId.TryGetValue(id, out var dep) ? Link(dep) : id);
            string needs = t.Status == "Blocked" && remaining[t.Id].Length == 0
                ? t.Dependencies.Length == 0 ? "External decision" : "Review status"
                : ListIds(pending);
            output.AppendLine($"| {Link(t)} | {t.Status} | {needs} | {ListIds(unlocks[t.Id].Select(Link))} |");
        }
        return output.ToString().ReplaceLineEndings("\n");
    }

    private static void CheckEvidence(string text, List<TaskRow> tasks, List<string> problems)
    {
        const string header = "| Task | Build | Platform | Runtime or backend | Check | Result | Evidence | Follow-up |";
        var ids = tasks.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        int start = Array.IndexOf(lines, header);
        if (start < 0 || start + 2 >= lines.Length || !lines[start + 2].StartsWith('|') ||
            SplitCells(lines[start + 1]) is not { Length: 8 } separator ||
            !separator.All(cell => SeparatorCell().IsMatch(cell)))
        {
            problems.Add("Missing verification table or records in docs/verification.md");
            return;
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = start + 2; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;
            void Error(string message) => problems.Add($"{message} in docs/verification.md:{i + 1}");
            var cells = SplitCells(lines[i]);
            if (!lines[i].StartsWith('|') || cells.Length != 8 || cells.Any(string.IsNullOrWhiteSpace))
            {
                Error("Malformed verification record");
                continue;
            }

            string result = cells[5];
            if (!ids.Contains(cells[0]) || cells[7] != "—" && !ids.Contains(cells[7]))
                Error("Unknown verification task or follow-up");
            if (result is not ("Passed" or "Failed" or "Skipped" or "Unverified" or "Historical"))
                Error($"Unknown verification result '{result}'");
            if (result != "Passed" && cells[7] == "—")
                Error("Missing verification follow-up");
            if (result is "Passed" or "Failed" &&
                (cells[1].Length is < 7 or > 40 || !cells[1].All(char.IsAsciiHexDigit) ||
                 cells.Skip(2).Take(3).Any(c => c == "—" || c.Equals("unknown", StringComparison.OrdinalIgnoreCase))))
                Error("Measured result requires a commit, platform, runtime and check");
            if (!MarkdownLinkTarget().IsMatch(cells[6]))
                Error("Missing evidence link");
            if (!keys.Add(string.Join('|', cells.Take(5))))
                Error("Duplicate verification record");
        }
    }
}
