using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JediEdit.Services;

internal enum ComparisonResult { Inconclusive, WithinGuideline, AboveGuideline }

internal sealed record PeerSummary(int Count, decimal Median, decimal P90, decimal P95, decimal Maximum, decimal Threshold);
internal sealed record MetricComparison(AssetMetric Metric, PeerSummary? Summary, ComparisonResult Result);
internal sealed record PeerComparison(AssetMeasurements Candidate, IReadOnlyList<MetricComparison> Metrics,
    IReadOnlyList<string> CoverageIssues, int Percentile, int Minimum)
{
    internal ComparisonResult Result => Metrics.Count == 0 || Candidate.Issues.Count > 0 ||
        Metrics.Any(m => m.Result == ComparisonResult.Inconclusive) ? ComparisonResult.Inconclusive :
        Metrics.Any(m => m.Result == ComparisonResult.AboveGuideline) ? ComparisonResult.AboveGuideline :
        ComparisonResult.WithinGuideline;
}

internal static partial class AssetStatistics
{
    private readonly record struct Group(string Format, string Role, string Name, MeasurementUnit Unit,
        MeasurementScope Scope, int? Level);

    internal static PeerSummary Summarize(decimal[] sorted, int percentile)
    {
        int n = sorted.Length;
        decimal Rank(int p) => sorted[(int)Math.Ceiling(n * (decimal)p / 100) - 1];
        decimal median = (sorted[(n - 1) / 2] + sorted[n / 2]) / 2;
        return new(n, median, Rank(90), Rank(95), sorted[^1], Rank(percentile));
    }

    private static Group Key(AssetMeasurements row, AssetMetric metric) =>
        new(Path.GetExtension(row.File.Member.GamePath).ToUpperInvariant(), row.Role.Trim().ToUpperInvariant(),
            metric.Name, metric.Unit, metric.Scope, metric.Level);

    internal static IReadOnlyList<PeerComparison> Compare(IEnumerable<AssetMeasurements> peers,
        IReadOnlyList<AssetMeasurements> candidates, int minimum = 20, int percentile = 95,
        bool allLevels = false, IReadOnlyList<string>? coverageIssues = null)
        => Compare(peers, candidates, minimum, percentile, allLevels, coverageIssues, out _);

    private static IReadOnlyList<PeerComparison> Compare(IEnumerable<AssetMeasurements> peers,
        IReadOnlyList<AssetMeasurements> candidates, int minimum, int percentile, bool allLevels,
        IReadOnlyList<string>? coverageIssues, out Dictionary<Group, PeerSummary> population, StatisticsBaseline? baseline = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minimum, 1);
        if (percentile is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(percentile));
        var excluded = candidates.Select(c => c.File.Identity).ToHashSet(StatisticsInventory.Identities);
        IEnumerable<AssetMetric> Included(AssetMeasurements row) =>
            row.Metrics.Where(m => allLevels || m.Level is null or 0);
        var groups = peers.Where(p => !excluded.Contains(p.File.Identity))
            .DistinctBy(p => p.File.Identity, StatisticsInventory.Identities)
            .SelectMany(p => Included(p).Where(m => m.Scope != MeasurementScope.Package || p.Package?.Complete == true)
                .Select(m => (Key: Key(p, m), m.Value)))
            .GroupBy(p => p.Key).ToDictionary(g => g.Key, g => Summarize(g.Select(pair => pair.Value).Order().ToArray(), percentile));
        population = groups;

        if (baseline != null)
            groups = baseline.Rows.Where(r => r.Kind == "population").ToDictionary(r =>
                new Group(r.Name!, r.Role.ToUpperInvariant(), r.Metric!, Enum.Parse<MeasurementUnit>(r.Unit!),
                    Enum.Parse<MeasurementScope>(r.Scope!), r.Level), r => r.Summary!);

        MetricComparison Evaluate(AssetMeasurements row, AssetMetric metric)
        {
            var summary = groups.GetValueOrDefault(Key(row, metric));
            if (summary == null || summary.Count < minimum || coverageIssues?.Count > 0 || baseline?.Complete == false ||
                metric.Scope == MeasurementScope.Package && row.Package?.Complete != true)
                return new(metric, summary, ComparisonResult.Inconclusive);
            return new(metric, summary, metric.Value > summary.Threshold
                ? ComparisonResult.AboveGuideline : ComparisonResult.WithinGuideline);
        }

        return candidates.Select(c => new PeerComparison(c, Included(c).Select(m => Evaluate(c, m)).ToArray(),
            coverageIssues ?? [], percentile, minimum)).ToArray();
    }
}
