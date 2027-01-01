using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace JediEdit.Services;

internal static class AssetReportCsv
{
    // CSV quoting protects delimiters. Prefix untrusted spreadsheet formulas separately.
    internal static void Row(StringBuilder output, params object?[] fields)
    {
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0) output.Append(',');
            var value = fields[i];
            if (value == null) continue;
            string text = Convert.ToString(value, CultureInfo.InvariantCulture)!;
            output.Append('"');
            if (value is string && (text.AsSpan().TrimStart() is ['=' or '+' or '-' or '@', ..] ||
                text is ['\t' or '\r' or '\n', ..])) output.Append('\'');
            output.Append(text.Replace("\"", "\"\"")).Append('"');
        }
        output.Append("\r\n");
    }
}

internal sealed record StatisticsRow(string Kind, string Source, int? Member, string? Path, bool? Winner,
    string Role, bool Complete, string? Metric = null, string? Unit = null, string? Scope = null,
    int? Level = null, decimal? Value = null, int? Surface = null, string? Name = null,
    int? Minimum = null, int? Percentile = null, PeerSummary? Summary = null,
    string? Result = null, string? Issue = null, string? PartSource = null, int? PartMember = null)
{
    internal string SourceLabel(bool candidate) =>
        candidate ? "Candidate" : Winner switch { true => "Winner", false => "Shadowed", null => "" };
}

internal sealed record StatisticsExport(int Version, string Selection, bool Complete, IReadOnlyList<StatisticsRow> Rows)
{
    [System.Text.Json.Serialization.JsonPropertyName("exitCode")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ExitCode { get; init; }

    internal static StatisticsExport Create(string selection, StatisticsSelection inventory,
        IEnumerable<AssetMeasurements> measurements, IEnumerable<PeerComparison> comparisons)
    {
        var rows = new List<StatisticsRow>();
        var missing = inventory.Missing;
        var issues = inventory.Issues.ToHashSet(StringComparer.Ordinal);
        var compared = comparisons.ToArray();
        foreach (var comparison in compared) issues.UnionWith(comparison.CoverageIssues);
        foreach (string issue in issues.Order(StringComparer.Ordinal))
            rows.Add(new("issue", "", null, null, null, "", false, Issue: issue));
        foreach (var id in missing.OrderBy(m => m.Source, StringComparer.Ordinal).ThenBy(m => m.MemberIndex))
            rows.Add(new("issue", id.Source, id.MemberIndex, null, null, "", false, Issue: "Missing selection"));

        var files = measurements.Concat(compared.Select(c => c.Candidate))
            .DistinctBy(m => m.File.Identity, StatisticsInventory.Identities)
            .OrderBy(m => m.File.Member.Source, StringComparer.Ordinal).ThenBy(m => m.File.Member.Index).ToArray();
        foreach (var file in inventory.Files.OrderBy(f => f.Member.Source, StringComparer.Ordinal).ThenBy(f => f.Member.Index))
            rows.Add(new("selection", file.Member.Source, file.Member.Index, file.Member.GamePath, file.Winner, "", true));

        foreach (var file in files)
        {
            var member = file.File.Member;
            var row = new StatisticsRow("measurement", member.Source, member.Index, member.GamePath,
                file.File.Winner, file.Role, file.Issues.Count == 0 && file.Package?.Complete != false);
            foreach (var metric in file.Metrics)
                rows.Add(WithMetric(row, metric) with { Value = metric.Value });
            foreach (var surface in file.Surfaces)
            {
                var item = row with { Scope = "Surface", Level = surface.Level, Surface = surface.Index, Name = surface.Name };
                rows.Add(item with { Metric = "triangles", Unit = "Triangles", Value = surface.Triangles });
                rows.Add(item with { Metric = "vertices", Unit = "Vertices", Value = surface.Vertices });
            }
            foreach (var level in file.Savings)
            {
                var item = row with { Scope = "Level", Level = level.Level, Unit = "Percent" };
                rows.Add(item with { Metric = "vertexSavings", Value = level.VerticesPercent });
                rows.Add(item with { Metric = "triangleSavings", Value = level.TrianglesPercent });
            }
            if (file.Package != null)
                foreach (var part in file.Package.Files.OrderBy(m => m.Source, StringComparer.Ordinal).ThenBy(m => m.Index))
                    rows.Add(row with { Metric = "memberSize", Scope = "Package", Name = part.GamePath,
                        Unit = "Bytes", Value = part.Size, PartSource = part.Source, PartMember = part.Index });
            foreach (var issue in file.Issues.Order(StringComparer.Ordinal))
                rows.Add(row with { Kind = "issue", Issue = issue });
        }
        foreach (var comparison in compared.OrderBy(c => c.Candidate.File.Member.Source, StringComparer.Ordinal)
                     .ThenBy(c => c.Candidate.File.Member.Index))
        {
            var candidate = comparison.Candidate;
            var file = candidate.File;
            foreach (var metric in comparison.Metrics)
            {
                bool complete = missing.Count == 0 && issues.Count == 0 && candidate.Issues.Count == 0 &&
                    metric.Result != ComparisonResult.Inconclusive;
                var summary = WithMetric(new("summary", file.Member.Source, file.Member.Index, file.Member.GamePath,
                    file.Winner, candidate.Role, complete, Minimum: comparison.Minimum, Percentile: comparison.Percentile,
                    Summary: metric.Summary), metric.Metric);
                rows.Add(summary);
                rows.Add(summary with { Kind = "comparison", Value = metric.Metric.Value,
                    Result = (complete ? metric.Result : ComparisonResult.Inconclusive).ToString() });
            }
        }

        return new(1, selection, rows.All(r => r.Complete) && compared.All(c => c.Result != ComparisonResult.Inconclusive), rows);
    }

    private static StatisticsRow WithMetric(StatisticsRow row, AssetMetric metric) =>
        row with { Metric = metric.Name, Unit = metric.Unit.ToString(), Scope = metric.Scope.ToString(), Level = metric.Level };

    internal byte[] Json() => JsonSerializer.SerializeToUtf8Bytes(this);

    internal byte[] Csv()
    {
        var output = new StringBuilder("Version,Selection,ReportComplete,Kind,Source,Member,Path,Winner,Role,Complete," +
            "Metric,Unit,Scope,Level,Value,Surface,Name,PartSource,PartMember,Minimum,Percentile,Count,Median,P90,P95,Maximum,Threshold,Result,Issue\r\n");
        foreach (var r in Rows)
            AssetReportCsv.Row(output, Version, Selection, Complete, r.Kind, r.Source, r.Member, r.Path, r.Winner,
                r.Role, r.Complete, r.Metric, r.Unit, r.Scope, r.Level, r.Value, r.Surface, r.Name, r.PartSource, r.PartMember,
                r.Minimum, r.Percentile, r.Summary?.Count, r.Summary?.Median, r.Summary?.P90, r.Summary?.P95,
                r.Summary?.Maximum, r.Summary?.Threshold, r.Result, r.Issue);
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}
