using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record RuntimeLoad(string Path, string Log, int Line)
{
    internal string Evidence => $"Observed load · {Log} · line {Line} → {Path}";

    internal static Dictionary<string, RuntimeLoad> Read(Stream input, string log, CancellationToken token)
    {
        if (input.Length > 16 * FileSizeLimits.MiB) throw new InvalidDataException("Access log exceeds 16 MiB.");
        using var reader = new StreamReader(input, Encoding.UTF8, leaveOpen: true);
        var loads = new Dictionary<string, RuntimeLoad>(StringComparer.OrdinalIgnoreCase);
        int number = 0;
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            number++;
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            const string prefix = "FS_FOpenFileRead:";
            const string found = " (found in ";
            if (line.Equals("LOAD", StringComparison.OrdinalIgnoreCase)) throw Invalid();
            if (line.StartsWith("LOAD ", StringComparison.OrdinalIgnoreCase))
                line = line[5..].Trim();
            else if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                int end = line.IndexOf(found, StringComparison.OrdinalIgnoreCase);
                if (end <= prefix.Length || !line.EndsWith(')') ||
                    line.AsSpan(end + found.Length, line.Length - end - found.Length - 1).Trim().IsEmpty) throw Invalid();
                line = line[prefix.Length..end].Trim();
            }
            else continue; // Console chatter and failed opens are not evidence of a load.

            if (line.Contains('\uFFFD')) continue; // A damaged name cannot establish a load.
            if (line.Length > 1024 || line.Any(char.IsControl) || line.IndexOfAny(['*', '?', '"', '<', '>', '|']) >= 0 ||
                AssetIndex.GamePath(line) is not { } path) throw Invalid();
            loads.TryAdd(path, new(path, log, number));
        }
        if (loads.Count == 0) throw new InvalidDataException("No successful filesystem loads found.");
        return loads;

        InvalidDataException Invalid() => new($"Invalid access log record on line {number}.");
    }
}

internal static class UsageChains
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    internal static UsageComparison Review(AssetUsage usage, IEnumerable<(string Path, bool Protected)> files,
        bool complete, CancellationToken token)
    {
        // References resolve game paths. Collapse duplicates conservatively, retaining member evidence on edges.
        var roots = new HashSet<string>(Names);
        var outgoing = new Dictionary<string, List<(string Target, string Evidence)>>(Names);
        foreach (var (path, protect) in files)
        {
            outgoing.TryAdd(path, []);
            if (protect) roots.Add(path);
        }
        foreach (string target in outgoing.Keys)
        {
            token.ThrowIfCancellationRequested();
            var trace = usage.Explain(target, (source, evidence) =>
            {
                if (source.Module || source.Line != null || !outgoing.TryGetValue(source.Path, out var edges))
                    roots.Add(target);
                else edges.Add((target, evidence));
            });
            if (trace.Exclusions.Count > 0) roots.Add(target);
        }

        var queue = new Queue<string>(roots);
        while (queue.TryDequeue(out string? path))
        {
            token.ThrowIfCancellationRequested();
            foreach (var edge in outgoing[path])
                if (roots.Add(edge.Target)) queue.Enqueue(edge.Target);
        }

        // Group disconnected directed edges by weak connectivity, including cycles without a first node.
        var neighbors = new Dictionary<string, HashSet<string>>(Names);
        HashSet<string> Links(string path) =>
            neighbors.TryGetValue(path, out var links) ? links : neighbors[path] = new(Names);
        foreach (var (source, edges) in outgoing)
        {
            token.ThrowIfCancellationRequested();
            if (roots.Contains(source)) continue;
            foreach (var edge in edges)
            {
                if (roots.Contains(edge.Target)) continue;
                Links(source).Add(edge.Target);
                Links(edge.Target).Add(source);
            }
        }
        int count = 0;
        var lines = new List<string>();
        foreach (string start in neighbors.Keys.Order(Names))
        {
            if (!roots.Add(start)) continue;
            lines.Add($"Group {++count}");
            queue.Enqueue(start);
            while (queue.TryDequeue(out string? path))
            {
                token.ThrowIfCancellationRequested();
                foreach (var edge in outgoing[path].OrderBy(e => e.Target, Names))
                    if (neighbors.ContainsKey(edge.Target)) lines.Add($"{path} → {edge.Target}\n{edge.Evidence}");
                foreach (string adjacent in neighbors[path].Order(Names))
                    if (roots.Add(adjacent)) queue.Enqueue(adjacent);
            }
        }
        return new((complete ? "" : "Incomplete coverage. Findings are provisional. ") +
            $"{count} groups without a path from known entry points. Absence from a session cannot prove non-use.", lines);
    }
}
