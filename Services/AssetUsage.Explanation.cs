using System;
using System.Collections.Generic;
using System.IO;

namespace JediEdit.Services;

internal sealed record UsageSource(string Source, string Path, int? Index, bool Module = false, int? Line = null)
{
    public override string ToString() => (Module ? "Module " : "") + Source +
        (Index is int i ? $" · #{i + 1} → {Path}" : Source == Path ? "" : $" → {Path}") +
        (Line is int line ? $" · line {line}" : "");
}

internal sealed class AssetExplanation(Action<UsageSource, string>? observe = null)
{
    internal SortedSet<string> Uses { get; } = new(StringComparer.Ordinal);
    internal List<string> Exclusions { get; } = [];

    internal void Add(UsageSource source, params string[] steps)
    {
        var route = new List<string>();
        foreach (string step in steps)
            if (route.Count == 0 || !step.Equals(route[^1], StringComparison.OrdinalIgnoreCase)) route.Add(step);
        string evidence = $"{source}{Environment.NewLine}    {string.Join(" → ", route)}";
        if (Uses.Add(evidence)) observe?.Invoke(source, evidence);
    }

    public override string ToString() =>
        $"Incoming references and registrations ({Uses.Count})\n" + string.Join("\n\n", Uses) +
        $"\n\nExclusions ({Exclusions.Count})\n" + string.Join("\n", Exclusions);
}

internal sealed partial class AssetUsage
{
    private sealed record Incoming(UsageSource Source, string Literal, Incoming? Next);

    internal AssetExplanation Explain(string path, Action<UsageSource, string>? observe = null)
    {
        var trace = new AssetExplanation(observe);
        Evaluate(path, trace);
        return trace;
    }

    private void DescribeLookup(AssetExplanation trace, string key, string path)
    {
        key = key.Replace('\\', '/');
        FromInput(key);
        foreach (var (rule, library) in _game.MatchesFor(key))
        {
            if (library != null) Record(new UsageSource("Built-in " + library, "registration", null), rule, rule);
            if (!Names.Equals(key, rule)) FromInput(rule);
        }

        void FromInput(string rule)
        {
            for (var hit = _incoming.GetValueOrDefault(rule); hit != null; hit = hit.Next)
                if (!Names.Equals(hit.Source.Path, path)) Record(hit.Source, hit.Literal, rule);
        }

        void Record(UsageSource source, string literal, string rule)
        {
            string resolved = key.StartsWith("chars/", StringComparison.OrdinalIgnoreCase) ? "sound/" + key : key;
            string bare = path[..^Path.GetExtension(path).Length];
            if (bare.StartsWith("sound/chr_", StringComparison.OrdinalIgnoreCase) && bare.Length > 12 &&
                !key.StartsWith("sound/chr_", StringComparison.OrdinalIgnoreCase))
                trace.Add(source, literal, rule, key, resolved, "sound/chars/" + bare[12..], bare, path);
            else
                trace.Add(source, literal, rule, key, resolved, path);
        }
    }
}
