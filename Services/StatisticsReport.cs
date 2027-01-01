using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record FrequencyBar(string Value, int Count, double Percent);

public sealed record ReportCell(string Summary, string Details, FrequencyBar[] Distribution)
{
    internal static ReportCell From(FieldDistribution? data)
    {
        if (data == null) return new("No entries", "", []);
        static string N(double n) => n.ToString("0.####", CultureInfo.InvariantCulture);
        string coverage = data.Coverage is double c ? N(c * 100) + "%" : "unknown";
        string summary = $"{data.SampleSize}/{data.Occurrences} ({coverage})";
        string detail = $"{data.Entries} entries, {data.Missing} missing, {data.Invalid} invalid, " +
            $"{data.Inherited} inherited, {data.ExplicitDefaults} explicit defaults, {data.Distinct} distinct";
        if (data.Numbers is { } stats)
        {
            summary += $"  median {N(stats.Median)}";
            detail += $"\nMean {N(stats.Mean)}, modes {string.Join(", ", stats.Modes.Select(N))}" +
                $"\nMin {N(stats.Sorted[0])}, max {N(stats.Sorted[^1])}, range {N(stats.Range)}" +
                $"\nP25 {N(stats.Percentile(25))}, P75 {N(stats.Percentile(75))}, IQR {N(stats.InterquartileRange)}" +
                $"\nVariance {N(stats.Variance)}, standard deviation {N(stats.StandardDeviation)}";
        }
        if (data.TrueRate is double rate) summary += $"  true {N(rate * 100)}%";
        foreach (var pair in data.Inclusion.OrderByDescending(p => p.Value))
        {
            detail += $"\n{pair.Key} {N(pair.Value * 100)}%";
            if (data.Levels.TryGetValue(pair.Key, out var levels))
                detail += "  " + string.Join(", ", levels.OrderBy(l => l.Key).Select(l => $"L{l.Key} ({l.Value})"));
        }
        return new(summary, detail, data.Common.Select(p => new FrequencyBar(p.Key, p.Value,
            Math.Round(100d * p.Value / data.SampleSize, 2))).ToArray());
    }
}

public sealed record ReportField(string Field, ReportCell Left, ReportCell Right, ReportCell Combined);

public sealed record StatisticsReport(string Selection, string Mode, string Counting, string LeftName, string RightName,
    int LeftCount, int RightCount, int CombinedCount, ReportField[] Fields)
{
    public static StatisticsReport Create(TemplateService templates, EnumDataService enums, IEnumerable<GameEntry> source,
        string selection, EntryTheme? left, EntryTheme? right, bool effective, bool shadows)
    {
        var entries = source.Where(e => (shadows || !e.IsShadowed) && !e.File.IsUnavailable &&
            templates.FindForFile(e.File.EntryPath, enums.Game) != null).DistinctBy(e => (e.File, e.BlockIndex, e.BlockPath)).ToArray();
        var first = left == null ? entries : entries.Where(left.Matches).ToArray();
        var second = right == null ? [] : entries.Where(right.Matches).ToArray();
        var combined = first.Union(second).ToArray();
        var service = new FieldStatistics(templates);
        Dictionary<string, FieldDistribution> Analyze(GameEntry[] group) =>
            service.Analyze(group, shadows, enums: enums).ToDictionary(r => r.Format + "." + r.Path,
                r => effective ? r.Effective : r.Authored);
        var a = Analyze(first);
        var b = Analyze(second);
        var union = combined.Length == first.Length ? a : combined.Length == second.Length ? b : Analyze(combined);
        var fields = union.OrderBy(p => p.Key).Select(p => new ReportField(p.Key,
            ReportCell.From(a.GetValueOrDefault(p.Key)), ReportCell.From(b.GetValueOrDefault(p.Key)),
            ReportCell.From(p.Value))).ToArray();
        return new(selection, effective ? "Effective" : "Authored",
            (shadows ? "Includes shadows" : "Winners only") +
            ". Valid samples / occurrences. Repeated blocks count separately. Combined counts each entry once.",
            left?.ToString() ?? "All", right?.ToString() ?? "None", first.Length, second.Length, combined.Length, fields);
    }

    public string Json() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

    public string Csv()
    {
        static string Quote(string text)
        {
            var trimmed = text.AsSpan().TrimStart();
            if (trimmed is ['=' or '+' or '-' or '@', ..] &&
                !(double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && double.IsFinite(n)))
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
        var lines = new List<string> { "Selection,Mode,Counting,Group,Entries,Field,Summary,Details,Distribution" };
        void Group(string name, int count, Func<ReportField, ReportCell> cell)
        {
            foreach (var field in Fields.DefaultIfEmpty())
            {
                var data = field == null ? null : cell(field);
                lines.Add(string.Join(",", new[] { Selection, Mode, Counting, name,
                    count.ToString(CultureInfo.InvariantCulture), field?.Field ?? "", data?.Summary ?? "",
                    data?.Details ?? "", JsonSerializer.Serialize(data?.Distribution ?? []) }.Select(Quote)));
            }
        }
        Group(LeftName, LeftCount, f => f.Left);
        Group(RightName, RightCount, f => f.Right);
        Group("Combined", CombinedCount, f => f.Combined);
        return string.Join("\r\n", lines) + "\r\n";
    }
}
