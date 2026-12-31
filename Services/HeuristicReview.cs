using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record ReviewThresholds(int Samples = 20, double Coverage = .8, int Groups = 2,
    double MaxVariation = .1, double Dominance = .9)
{
    internal void Validate()
    {
        if (Samples < 1 || Groups < 2 || !double.IsFinite(Coverage) || Coverage is < 0 or > 1 ||
            !double.IsFinite(MaxVariation) || MaxVariation < 0 || !double.IsFinite(Dominance) || Dominance is < 0 or > 1)
            throw new ArgumentException("Use positive sample counts, at least two groups and valid percentages.");
    }
}

public enum ReviewFinding
{
    DefiningFilter, NearZero, UnsuitableScale, Omissions, Defaults, Outliers, RareCombinations,
    InsufficientGroups, NoSeparation, NewCategory, ReviewWeight, CurrentWeight, DoubleCounting, Correlation
}

public sealed record ReviewField(string Field, double? Separation, IReadOnlyDictionary<ReviewFinding, string> Findings,
    string Details, double? Weight)
{
    public string Finding => string.Join(" · ", Findings.Values);
    public string Rank => Separation?.ToString("P1") ?? "—";
}

public sealed record HeuristicReview(string Summary, ReviewField[] Fields)
{
    private sealed record Group(EntryTheme Theme, GameEntry[] Entries, Dictionary<string, FieldDistribution> Fields);
    internal Dictionary<(EntryTheme First, EntryTheme Second), int> Overlaps { get; init; } = [];
    private sealed record Correlation(string Peer, double Coefficient, int Count, bool DoubleCounting)
    {
        public override string ToString() => $"Correlation with {Peer} · Pearson r = {Coefficient:F3} across {Count} distinct entries" +
            (DoubleCounting ? " · possible double-counting" : "");
    }
    private sealed record Stable(double? Mean, FieldDistribution Data);

    public static HeuristicReview Create(TemplateService templates, EnumDataService enums, GameEntry[] source,
        IEnumerable<EntryTheme> themes, ReviewThresholds limits, bool effective = false, bool shadows = false,
        IReadOnlyDictionary<string, PowerProfile>? profiles = null)
    {
        limits.Validate();
        var entries = source.Where(e => (shadows || !e.IsShadowed) && !e.File.IsUnavailable)
            .DistinctBy(e => (e.File, e.BlockIndex, e.BlockPath)).ToArray();
        var summary = new List<string>();
        var overlaps = new Dictionary<(EntryTheme, EntryTheme), int>();
        var fields = new List<ReviewField>();
        var statistics = new FieldStatistics(templates);
        foreach (var set in themes.Distinct().GroupBy(t => t.Format, StringComparer.OrdinalIgnoreCase))
        {
            var numbers = new Dictionary<string, Dictionary<GameEntry, double>>();
            var groups = new List<Group>();
            var filters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var theme in set)
            {
                var members = entries.Where(theme.Matches).ToArray();
                var seen = new HashSet<(GameEntry, string)>();
                void Observe(GameEntry entry, string path, double value)
                {
                    if (!numbers.TryGetValue(path, out var column)) numbers[path] = column = [];
                    // Repeated values cannot be paired unambiguously. Overlapping themes count once.
                    if (seen.Add((entry, path))) column[entry] = value;
                    else column.Remove(entry);
                }
                var reports = statistics.Analyze(members, shadows, enums: enums,
                    observeNumber: Observe, observeEffective: effective);
                groups.Add(new(theme, members, reports.ToDictionary(r => r.Path, r => effective ? r.Effective : r.Authored)));
                filters.UnionWith(EntryTheme.Lines(theme.Conditions).Select(s => s.Split(' ')[0]));
                summary.Add($"{theme} · {members.Length} entries · {string.Join(", ", EntryTheme.Lines(theme.Conditions))} " +
                    $"(+{theme.Include.Length}, −{theme.Exclude.Length} manual)");
            }
            for (int i = 0; i < groups.Count; i++)
                foreach (var other in groups.Skip(i + 1))
                {
                    int overlap = groups[i].Entries.Intersect(other.Entries).Count();
                    overlaps[(groups[i].Theme, other.Theme)] = overlap;
                    summary.Add($"Overlap {groups[i].Theme.Name} / {other.Theme.Name} · {overlap} entries");
                }
            if (groups.Count(g => g.Entries.Length > 0) < limits.Groups)
                summary.Add($"Need {limits.Groups} populated {set.Key} themes for ranking.");

            var profile = profiles?.GetValueOrDefault(set.Key);
            if (profile?.Format != set.Key || set.Key is not ("mbch" or "scl" or "npc" or "veh" or "wpn")) profile = null;
            var weights = profile?.Definitions.ToDictionary(d => d.Id, d => profile.EffectiveComponent(d).Weight,
                StringComparer.OrdinalIgnoreCase) ?? new Dictionary<string, double>();
            var correlations = Correlations(numbers, weights, limits.Samples);
            foreach (var path in groups.SelectMany(g => g.Fields.Keys).Distinct())
            {
                var stable = new List<Stable>();
                var details = new List<string>();
                var notes = new Dictionary<ReviewFinding, string>();
                bool defining = filters.Contains(path);
                if (defining) notes[ReviewFinding.DefiningFilter] = "Defining filter — check circularity";
                foreach (var group in groups)
                {
                    if (!group.Fields.TryGetValue(path, out var data))
                    {
                        details.Add($"{group.Theme.Name} · no observations");
                        continue;
                    }
                    string status = Assess(path, data, limits, stable, notes);
                    var cell = ReportCell.From(data);
                    string common = string.Join(", ", cell.Distribution.Take(12).Select(v => $"{v.Value} ({v.Count})"));
                    if (data.Distinct > 12) common += $" and {data.Distinct - 12} more";
                    details.Add($"{group.Theme.Name} · {cell.Summary} · {status}\n{cell.Details}\n{common}");
                    if (data.Missing * 2 >= data.Occurrences) notes[ReviewFinding.Omissions] = "Frequent omissions";
                    if (data.SampleSize > 0 && data.ExplicitDefaults * 2 >= data.SampleSize) notes[ReviewFinding.Defaults] = "Frequent explicit defaults";
                    if (data.Numbers is { } n && data.SampleSize >= 4)
                    {
                        double margin = 1.5 * n.InterquartileRange;
                        double low = n.Percentile(25) - margin, high = n.Percentile(75) + margin;
                        var unusual = group.Entries.Where(e => numbers[path].TryGetValue(e, out double x) && (x < low || x > high))
                            .Select(e => $"{EntryTheme.Reference(e)} ({numbers[path][e]:G5})").ToArray();
                        if (unusual.Length > 0)
                        {
                            notes[ReviewFinding.Outliers] = "Outliers";
                            details.Add($"{unusual.Length} outside the IQR fences · {string.Join(", ", unusual.Take(10))}");
                        }
                    }
                    var rare = data.Common.Where(p => p.Key.Contains('|') && p.Value <= data.SampleSize * .05).ToArray();
                    if (rare.Length > 0)
                    {
                        notes[ReviewFinding.RareCombinations] = "Unusual combinations";
                        details.Add("Rare combinations · " + string.Join(", ", rare.Take(10).Select(p => $"{p.Key} ({p.Value})")));
                    }
                }
                double? gap = stable.Count < limits.Groups ? null : Separation(stable);
                if (gap == null) notes[ReviewFinding.InsufficientGroups] = $"Only {stable.Count} stable groups";
                else if (gap == 0) notes[ReviewFinding.NoSeparation] = "No separation";
                else if (!defining && !weights.ContainsKey(path)) notes[ReviewFinding.NewCategory] = "Possible new category";
                double? weight = weights.TryGetValue(path, out double w) ? w : null;
                if (weight != null)
                {
                    if (gap is > 0) notes[ReviewFinding.ReviewWeight] = $"Review weight {weight:G4}";
                    else notes[ReviewFinding.CurrentWeight] = $"Current weight {weight:G4}";
                }
                if (correlations.TryGetValue(path, out var related))
                {
                    if (related.Any(c => c.DoubleCounting)) notes[ReviewFinding.DoubleCounting] = "Possible double-counting";
                    else notes[ReviewFinding.Correlation] = "Correlation";
                    details.AddRange(related.Select(c => c.ToString()));
                }
                fields.Add(new($"{set.Key}.{path}", gap, notes, string.Join("\n\n", details), weight));
            }
        }
        return new(string.Join("\n", summary), fields.OrderByDescending(f => f.Separation).ThenBy(f => f.Field).ToArray())
            { Overlaps = overlaps };
    }

    private static string Assess(string path, FieldDistribution data, ReviewThresholds limits, List<Stable> stable,
        Dictionary<ReviewFinding, string> notes)
    {
        if (data.SampleSize < limits.Samples || data.Coverage < limits.Coverage) return "Too few samples or low coverage";
        if (data.Numbers is { } n)
        {
            double mean = Math.Abs(n.Mean);
            if (mean <= Math.Max(1e-8, .01 * n.StandardDeviation)) return notes[ReviewFinding.NearZero] = "Near-zero mean — review separately";
            if (n.Sorted[0] < 0 || path.Contains("angle", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith("index", StringComparison.OrdinalIgnoreCase) || path.EndsWith("Id", StringComparison.Ordinal))
                return notes[ReviewFinding.UnsuitableScale] = "Unsuitable scale for CV — review separately";
            double cv = n.StandardDeviation / mean;
            if (cv <= limits.MaxVariation) stable.Add(new(n.Mean, data));
            return $"CV {cv:P2} · {(cv <= limits.MaxVariation ? "stable" : "variable")}";
        }
        double dominance = (double)data.Common.First().Value / data.SampleSize;
        if (dominance >= limits.Dominance) stable.Add(new(null, data));
        return $"Dominance {dominance:P2} · {(dominance >= limits.Dominance ? "stable" : "mixed")}";
    }

    // Largest pairwise relative mean gap or total variation distance between distributions.
    private static double Separation(List<Stable> groups)
    {
        if (groups[0].Mean != null)
        {
            double max = groups.Max(g => g.Mean!.Value);
            return (max - groups.Min(g => g.Mean!.Value)) / max;
        }
        double largest = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            var a = groups[i].Data;
            foreach (var other in groups.Skip(i + 1))
            {
                var b = other.Data;
                double overlap = a.Frequencies.Sum(p => Math.Min((double)p.Value / a.SampleSize,
                    (double)b.Frequencies.GetValueOrDefault(p.Key) / b.SampleSize));
                if (overlap < 1 - 1e-12) largest = Math.Max(largest, 1 - overlap);
            }
        }
        return largest;
    }

    private static Dictionary<string, List<Correlation>> Correlations(Dictionary<string, Dictionary<GameEntry, double>> numbers,
        Dictionary<string, double> weights, int minimum)
    {
        var result = new Dictionary<string, List<Correlation>>();
        var columns = numbers.Where(p => p.Value.Count >= minimum && p.Value.Values.Distinct().Skip(1).Any()).ToArray();
        for (int i = 0; i < columns.Length; i++)
        foreach (var (right, y) in columns.Skip(i + 1))
        {
            var (left, x) = columns[i];
            int count = 0;
            double mx = 0, my = 0, xx = 0, yy = 0, xy = 0;
            foreach (var (entry, a) in x)
            {
                if (!y.TryGetValue(entry, out double b)) continue;
                count++;
                double dx = a - mx, dy = b - my;
                mx += dx / count;
                my += dy / count;
                xx += dx * (a - mx);
                yy += dy * (b - my);
                xy += dx * (b - my);
            }
            double r = xy / Math.Sqrt(xx * yy);
            if (count < Math.Max(3, minimum) || !double.IsFinite(r) || Math.Abs(r) < .9) continue;
            bool doubleCounting = r > 0 && weights.GetValueOrDefault(left) > 0 && weights.GetValueOrDefault(right) > 0;
            foreach (var (key, peer) in new[] { (left, right), (right, left) })
            {
                if (!result.TryGetValue(key, out var lines)) result[key] = lines = [];
                lines.Add(new(peer, r, count, doubleCounting));
            }
        }
        return result;
    }
}
