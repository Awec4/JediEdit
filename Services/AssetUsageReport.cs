using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace JediEdit.Services;

internal sealed record UsageRules(string Game, bool IncludePlayers, int TextLimitBytes, int RuleVersion)
{
    public string SourceDirectories { get; init; } = "";
    public string CustomExclusions { get; init; } = "";
    public string Modules { get; init; } = "";
}
internal sealed record UsageCoverage(string Source, int? Member, string Path, string Outcome, string Reason);
internal sealed record UsageFile(string Source, int? Member, string Path, long Bytes, bool Flagged,
    string[] Evidence, string[] Exclusions)
{
    public int References => Evidence.Length;
    internal string Display => $"{Source} · {(Member is int i ? $"#{i + 1}" : "loose or added")} · {Path}";
}

internal sealed record UsageComparison(string Summary, IReadOnlyList<string> Changes);

internal sealed record AssetUsageReport(int Version, Guid? ProfileId, string Profile, UsageRules Rules,
    bool Complete, UsageFile[] Files, UsageCoverage[] Coverage)
{
    private static readonly JsonSerializerOptions Options = new() { RespectRequiredConstructorParameters = true };
    public RuntimeLoad[] Observations { get; init; } = [];
    public AssetRegistration[] Registrations { get; init; } = [];
    internal string Json() => JsonSerializer.Serialize(this, Options);

    internal static AssetUsageReport Read(Stream input)
    {
        if (input.Length > 128L * FileSizeLimits.MiB) throw new InvalidDataException("Scan baseline exceeds 128 MiB.");
        AssetUsageReport? report;
        try { report = JsonSerializer.Deserialize<AssetUsageReport>(input, Options); }
        catch (JsonException ex) { throw new InvalidDataException("Invalid or incomplete scan baseline.", ex); }
        if (report is not { Version: 1, Profile: not null, Rules.Game: not null, Files: not null, Coverage: not null }
            || report.Rules.TextLimitBytes <= 0 || report.Rules.RuleVersion < 1 || report.Rules.CustomExclusions == null || report.Registrations == null ||
            report.Observations == null || report.Observations.Any(l => l is not { Path: not null, Log: not null, Line: > 0 }) ||
            report.Files.Any(f => f is not { Path: not null, Source: not null, Evidence: not null, Exclusions: not null }
                || f.Member < 0 || f.Bytes < 0) ||
            report.Coverage.Any(c => c is not { Path: not null, Source: not null, Reason: not null,
                Outcome: "Scanned" or "Failed" or "Skipped" }))
            throw new InvalidDataException("Select a version 1 unused asset report.");
        return report.Coverage.Any(c => c.Outcome == "Failed") ? report with { Complete = false } : report;
    }

    internal string Csv()
    {
        var output = new StringBuilder("Version,ProfileId,Profile,Game,IncludePlayers,TextLimitBytes,RuleVersion,Complete," +
            "Kind,Source,Member,Path,Bytes,Flagged,References,Evidence,Exclusions,Outcome,Reason\r\n");
        void Row(string kind, string source, int? member, string path, UsageFile? file, UsageCoverage? input) =>
            AssetReportCsv.Row(output, Version, ProfileId, Profile, Rules.Game, Rules.IncludePlayers, Rules.TextLimitBytes,
                Rules.RuleVersion, Complete, kind, source, member, path, file?.Bytes, file?.Flagged, file?.References,
                file == null ? null : string.Join("\n", file.Evidence), file == null ? null : string.Join("\n", file.Exclusions),
                input?.Outcome, input?.Reason);
        foreach (var file in Files) Row("asset", file.Source, file.Member, file.Path, file, null);
        foreach (var input in Coverage) Row("coverage", input.Source, input.Member, input.Path, null, input);
        foreach (var rule in Rules.CustomExclusions.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            Row("exclusion", "", null, "", null, new("", null, "", "Active", rule));
        foreach (var load in Observations)
            Row("runtime", load.Log, null, load.Path, null, new(load.Log, null, load.Path, "Observed", load.Evidence));
        foreach (var r in Registrations)
            Row("registration", r.Source, r.Member, r.Path, null, new(r.Source, r.Member, r.Path, r.Verdict,
                r.Line == null ? r.Lookup : $"Line {r.Line} · {r.Lookup}"));
        return output.ToString();
    }

    internal UsageComparison Compare(AssetUsageReport baseline)
    {
        var changes = new List<string>();
        bool rulesChanged = baseline.Rules != Rules;
        if (!Observations.SequenceEqual(baseline.Observations))
        {
            changes.Add("Runtime observations changed. Finding changes require review.");
            rulesChanged = true;
        }
        bool incomplete = !baseline.Complete || !Complete;
        if (baseline.Rules != Rules) changes.Add($"Rules changed · {baseline.Rules} → {Rules}");
        if (incomplete) changes.Add($"Incomplete coverage · baseline complete = {baseline.Complete}, current complete = {Complete}. " +
            "Finding changes are provisional.");
        foreach (var item in baseline.Coverage.Except(Coverage))
            changes.Add($"Previous coverage · {Describe(item)}");
        foreach (var item in Coverage.Except(baseline.Coverage))
            changes.Add($"Current coverage · {Describe(item)}");

        var old = Index(baseline.Files);
        var current = Index(Files);
        int added = 0, removed = 0, flagged = 0, resolved = 0, uncertain = 0;
        foreach (var (key, file) in current)
        {
            if (!old.TryGetValue(key, out var previous))
            {
                added++;
                changes.Add("Added file · " + file.Display);
            }
            else if (file.Flagged != previous.Flagged)
            {
                if (incomplete || rulesChanged)
                {
                    uncertain++;
                    changes.Add($"Review change · {(file.Flagged ? "now flagged" : "no longer flagged")} · {file.Display}");
                }
                else if (file.Flagged) { flagged++; changes.Add("Newly flagged · " + file.Display); }
                else { resolved++; changes.Add("Resolved · " + file.Display); }
            }
        }
        foreach (var (key, file) in old)
            if (!current.ContainsKey(key)) { removed++; changes.Add("Removed file · " + file.Display); }
        string summary = $"{baseline.Profile} → {Profile} · {flagged} newly flagged · {resolved} resolved · " +
            $"{added} added · {removed} removed · {uncertain} to review";
        return new(summary, changes);

        static string Describe(UsageCoverage i) => $"{i.Source} · {i.Member} · {i.Path} · {i.Outcome} {i.Reason}";
    }

    // ZIP indices shift when other members are added. Pair equal paths by occurrence within their source.
    private static Dictionary<(string, string, int), UsageFile> Index(UsageFile[] files)
    {
        var result = new Dictionary<(string, string, int), UsageFile>();
        foreach (var group in files.GroupBy(f => (Source: OperatingSystem.IsWindows() ? f.Source.ToUpperInvariant() : f.Source,
                     Path: f.Path.ToUpperInvariant())))
        {
            int ordinal = 0;
            foreach (var file in group.OrderBy(f => f.Member))
                result.Add((group.Key.Source, group.Key.Path, ordinal++), file);
        }
        return result;
    }
}
