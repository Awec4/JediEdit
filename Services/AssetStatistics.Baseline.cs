using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record BaselineChange(string Kind, string Path, string Role);
internal sealed record PercentileDelta(string Format, string Role, string Metric, string Scope, int? Level,
    string Unit, decimal P90, decimal P95, decimal Threshold);
internal sealed record BaselineComparison(IReadOnlyList<BaselineChange> Changes, IReadOnlyList<PercentileDelta> Deltas);

internal sealed record StatisticsBaseline(int Version, string Name, string Game, string Release,
    string Selection, StatisticsOptions Options, bool Complete, IReadOnlyList<StatisticsRow> Rows)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { RespectRequiredConstructorParameters = true };

    internal static StatisticsBaseline Create(string name, GameKind game, string release, StatisticsRun run)
    {
        // A baseline describes the peer population. Never turn a candidate into a peer on reload.
        var ids = run.Peers.Select(p => p.File.Identity).ToHashSet(StatisticsInventory.Identities);
        var rows = run.Report.Rows.Where(r => r.Kind == "population" ||
                r.Kind is "selection" or "measurement" or "issue" &&
                (r.Source.Length == 0 || ids.Contains(new(r.Source, r.Member))))
            .Select(r => r.Kind == "selection" ? r with { Role = run.Options.Role.Trim() } : r).ToArray();
        var snapshot = new StatisticsBaseline(1, name, game.ToString(), release, run.Report.Selection, run.Options,
            rows.All(r => r.Complete), rows);
        snapshot.Validate();
        return snapshot;
    }

    internal StatisticsBaseline Portable()
    {
        static string Identity(string source)
        {
            if (source.Length == 0 || source.StartsWith("id:", StringComparison.Ordinal)) return source;
            return "id:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(source)));
        }
        return this with
        {
            Selection = "profile",
            Rows = Rows.Select(r => r with
            {
                Source = Identity(r.Source), PartSource = r.PartSource == null ? null : Identity(r.PartSource),
                Issue = r.Issue == null ? null : "Incomplete measurement"
            }).ToArray()
        };
    }

    internal StatisticsRun Annotate(StatisticsRun run, GameKind game)
    {
        var rows = new List<StatisticsRow>
        {
            new("baseline", "", null, null, null, Options.Role, Complete, Name: Name, Result: Release,
                Issue: Complete ? null : "Incomplete baseline")
        };
        if (run.Peers.Count > 0 || run.Comparisons.Count == 0)
        {
            var current = Create("Current", game, "Current", run);
            var comparison = Rows.Any(r => r.Source.StartsWith("id:", StringComparison.Ordinal))
                ? current.Portable().Compare(this) : current.Compare(this);
            foreach (var change in comparison.Changes)
                rows.Add(new("change", "", null, change.Path, null, change.Role, true, Result: change.Kind));
            foreach (var d in comparison.Deltas)
            {
                void Delta(string label, decimal value) => rows.Add(new("delta", "", null, null, null, d.Role,
                    Complete, d.Metric, d.Unit, d.Scope, d.Level, value, Name: d.Format, Result: label));
                Delta("P90 delta", d.P90);
                Delta("P95 delta", d.P95);
                Delta("Threshold delta", d.Threshold);
            }
        }
        foreach (var row in run.Report.Rows)
        {
            if (row.Kind != "comparison") { rows.Add(row); continue; }
            string? reason = !Complete
                ? "Incomplete baseline"
                : row.Summary == null || row.Summary.Count < Options.Minimum
                    ? "Insufficient peers"
                    : !row.Complete ? "Incomplete measurements" : null;
            rows.Add(reason == null ? row : row with { Complete = false, Issue = reason, Result = "Inconclusive" });
        }
        return run with { ScanComplete = Complete && run.ScanComplete,
            Report = run.Report with { Complete = Complete && run.Report.Complete, Rows = rows } };
    }

    internal static StatisticsBaseline Load(string path)
    {
        using var input = File.OpenRead(path);
        return Read(input);
    }

    internal void Save(string path)
    {
        Validate();
        SaveService.WriteNewCopy(path, JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions));
    }

    internal static StatisticsBaseline Read(Stream stream)
    {
        try
        {
            if (!stream.CanSeek || stream.Length - stream.Position > 128L * FileSizeLimits.MiB)
                throw new InvalidDataException("Statistics baseline must be a file of at most 128 MiB.");
            var snapshot = JsonSerializer.Deserialize<StatisticsBaseline>(stream, JsonOptions)
                ?? throw new InvalidDataException("Missing statistics baseline.");
            snapshot.Validate();
            snapshot.VerifySummaries();
            return snapshot;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid statistics baseline.", ex); }
    }

    private void VerifySummaries()
    {
        // A saved percentile must agree with its peer values, even for custom ranks.
        var measurements = Rows.Where(r => r.Kind == "measurement" && r.Scope != "Surface" &&
                (r.Scope != "Package" || r.Complete) &&
                r.Metric is not ("memberSize" or "vertexSavings" or "triangleSavings"))
            .ToLookup(r => (Path.GetExtension(r.Path!).ToUpperInvariant(), r.Role.ToUpperInvariant(),
                r.Metric, r.Scope, r.Level));
        foreach (var row in Rows.Where(r => r.Kind == "population"))
        {
            var peers = measurements[(row.Name!, row.Role.ToUpperInvariant(), row.Metric, row.Scope, row.Level)];
            var values = peers.Select(r => r.Value is decimal value && value >= 0 && value <= long.MaxValue &&
                    (r.Unit == "Seconds" || decimal.Truncate(value) == value) ? value : throw new InvalidDataException("Invalid peer value."))
                .Order().ToArray();
            if (values.Length == 0 || AssetStatistics.Summarize(values, Options.Percentile) != row.Summary)
                throw new InvalidDataException("Baseline percentiles do not match peer measurements.");
        }
    }

    private void Validate()
    {
        if (Version != 1) throw new InvalidDataException("Unsupported statistics baseline version.");
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Release) ||
            !Enum.GetNames<GameKind>().Contains(Game) || Selection == null || Options == null || Rows == null)
            throw new InvalidDataException("Missing baseline metadata.");
        try { Options.Level(); }
        catch (ArgumentException ex) { throw new InvalidDataException("Invalid baseline settings.", ex); }
        if (Complete && Rows.Any(r => r is not { Complete: true }) ||
            Rows.Where(r => r?.Kind == "population").GroupBy(r =>
                (r.Name, r.Role?.ToUpperInvariant(), r.Metric, r.Scope, r.Level)).Any(g => g.Count() > 1))
            throw new InvalidDataException("Inconsistent baseline population.");
        foreach (var r in Rows)
        {
            if (r == null || r.Source == null || r.Role == null ||
                r.Kind is not ("selection" or "measurement" or "population" or "issue") ||
                r.Kind is "selection" or "measurement" && string.IsNullOrEmpty(r.Path) ||
                r.Kind == "population" && (r.Summary == null || r.Name == null || r.Percentile != Options.Percentile ||
                    r.Minimum != Options.Minimum || r.Summary.Count < 1 || r.Summary.Threshold < 0 ||
                    r.Summary.Threshold > r.Summary.Maximum || r.Summary.Median < 0 || r.Summary.Median > r.Summary.P90 ||
                    r.Summary.P90 > r.Summary.P95 || r.Summary.P95 > r.Summary.Maximum))
                throw new InvalidDataException("Invalid baseline row.");
            if (r.Kind is not ("measurement" or "population")) continue;
            string expected = r.Metric switch
            {
                "size" or "compressedSize" or "memberSize" or "packageSize" => "Bytes",
                "vertices" => "Vertices", "triangles" => "Triangles", "frames" => "Frames", "bones" => "Bones",
                "duration" => "Seconds", "channels" => "Channels", "sampleRate" => "Hertz",
                "width" or "height" or "pixels" => "Pixels", "vertexSavings" or "triangleSavings" => "Percent",
                _ => throw new InvalidDataException("Unknown baseline metric.")
            };
            if (r.Unit != expected || !Enum.GetNames<MeasurementScope>().Contains(r.Scope))
                throw new InvalidDataException("Incompatible metric units or scope.");
        }
    }

    internal BaselineComparison Compare(StatisticsBaseline previous)
    {
        Validate();
        previous.Validate();
        if (Game != previous.Game || Options.Percentile != previous.Options.Percentile ||
            Options.Level() != previous.Options.Level() || Options.Skin != previous.Options.Skin)
            throw new InvalidDataException("Incompatible game, detail, skin or percentile.");

        static (string, string) Key(StatisticsRow row) => (row.Path!.ToUpperInvariant(), row.Role.ToUpperInvariant());
        static Dictionary<(string, string), StatisticsRow[]> Files(StatisticsBaseline snapshot) =>
            snapshot.Rows.Where(r => r.Path != null).GroupBy(Key).ToDictionary(g => g.Key, g => g.ToArray());
        var before = Files(previous);
        var after = Files(this);
        var changes = new List<BaselineChange>();
        foreach (var key in before.Keys.Union(after.Keys).OrderBy(k => k.Item1, StringComparer.Ordinal)
                     .ThenBy(k => k.Item2, StringComparer.Ordinal))
        {
            var old = before.GetValueOrDefault(key);
            var current = after.GetValueOrDefault(key);
            if (old != null && current != null && current.SequenceEqual(old)) continue;
            var file = (current ?? old!)[0];
            changes.Add(new(old == null ? "Added" : current == null ? "Removed" : "Changed", file.Path!, file.Role));
        }

        static (string?, string, string?, string?, int?) Group(StatisticsRow r) =>
            (r.Name, r.Role.ToUpperInvariant(), r.Metric, r.Scope, r.Level);
        var summaries = previous.Rows.Where(r => r.Kind == "population").ToDictionary(Group);
        var deltas = new List<PercentileDelta>();
        foreach (var row in Rows.Where(r => r.Kind == "population"))
        {
            if (!summaries.TryGetValue(Group(row), out var earlier)) continue;
            var first = earlier.Summary!;
            var last = row.Summary!;
            deltas.Add(new(row.Name!, row.Role, row.Metric!, row.Scope!, row.Level, row.Unit!,
                last.P90 - first.P90, last.P95 - first.P95, last.Threshold - first.Threshold));
        }
        return new(changes, deltas);
    }
}
