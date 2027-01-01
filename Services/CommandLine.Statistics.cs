using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal static partial class CommandLine
{
    private const string StatisticsHelp = """
        --stats <profile name or ID> [--file <game path> ... | --glob <pattern> ...]
          Defaults to all winning files. * matches within a directory and ** spans directories.
          --extension <ext>   --source <profile source path>   --all-copies
          --candidate <loose file> (repeatable, excluded from peers)
          --role <label>   --percentile <1-100, default 95>   --minimum <peer count, default 20>
          --detail <highest (default)|all|level number>   --skin <game path to .skin>
          --save-baseline <new.json> --name <name> --release <release>
          --baseline <saved.json> uses saved settings and compares the current selection.
          --fail-on-exceed requires --baseline and --candidate. Exit 0 pass, 1 exceeded, 2 inconclusive/error.
          --json or --csv (default text). Thresholds are advisory by default.
        """;

    private static int RunStatistics(string[] args, bool json, TextWriter output, string? store, FileSizeLimits? limits)
    {
        if (args.Length < 2 || args[1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException(StatisticsHelp);
        List<string> paths = [], globs = [], candidates = [];
        string? source = null, extension = null;
        string? load = null, save = null, name = null, release = null;
        var options = new StatisticsOptions();
        var seen = new HashSet<string>();
        for (int i = 2; i < args.Length; i++)
        {
            string key = args[i];
            if (!seen.Add(key) && key is not ("--file" or "--glob" or "--candidate"))
                throw new ArgumentException(StatisticsHelp);
            if (key is "--all-copies" or "--csv" or "--fail-on-exceed") continue;
            if (++i == args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException(StatisticsHelp);
            string value = args[i];
            switch (key)
            {
                case "--file" when !value.Contains('*') && AssetIndex.GamePath(value) is { } path: paths.Add(path); break;
                case "--glob" when AssetIndex.GamePath(value) is { } glob: globs.Add(glob); break;
                case "--baseline": load = value; break;
                case "--save-baseline": save = value; break;
                case "--name": name = value; break;
                case "--release": release = value; break;
                case "--candidate": candidates.Add(value); break;
                case "--source": source = Path.GetFullPath(value); break;
                case "--extension" when value.IndexOfAny(['/', '\\', ':', '*']) < 0: extension = value; break;
                case "--role": options = options with { Role = value }; break;
                case "--detail": options = options with { Detail = value }; break;
                case "--skin": options = options with { Skin = value }; break;
                case "--percentile" when int.TryParse(value, out int p): options = options with { Percentile = p }; break;
                case "--minimum" when int.TryParse(value, out int count): options = options with { Minimum = count }; break;
                default: throw new ArgumentException(StatisticsHelp);
            }
        }
        if (paths.Count > 0 && globs.Count > 0 || json && seen.Contains("--csv"))
            throw new ArgumentException(StatisticsHelp);
        bool enforce = seen.Contains("--fail-on-exceed");
        if (enforce && (load == null || candidates.Count == 0) ||
            (save == null ? name != null || release != null : name == null || release == null) ||
            load != null && seen.Overlaps(["--role", "--minimum", "--percentile", "--detail", "--skin"]))
            throw new ArgumentException(StatisticsHelp);
        var baseline = load == null ? null : StatisticsBaseline.Load(load);
        options.Level();
        var profile = new GameProfile(Parse(["--list", args[1]], store));
        bool candidatesOnly = baseline != null && candidates.Count > 0 && save == null &&
            !seen.Overlaps(["--file", "--glob", "--source", "--extension", "--all-copies"]);
        // Package measurements still need the current profile's dependency resolver.
        var failures = candidatesOnly && baseline!.Options.Skin == null ? [] : new ProfileLoader(limits).LoadSavedPaths(profile);
        var inventory = new StatisticsInventory(profile, default);
        bool copies = seen.Contains("--all-copies");
        var selected = inventory.Select("**", extension, source, copies);
        if (paths.Count > 0)
        {
            var wanted = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var matches = selected.Files.Where(f => wanted.Contains(f.Member.GamePath)).ToArray();
            wanted.ExceptWith(matches.Select(f => f.Member.GamePath));
            if (wanted.Count > 0) throw new ArgumentException($"No matching profile file for {paths.First(wanted.Contains)}.");
            selected = selected with { Files = matches };
        }
        else if (globs.Count > 0)
            selected = inventory.Select(globs.SelectMany(g => inventory.Select(g, extension, source, copies).Files)
                .Select(f => f.Identity));

        if (candidatesOnly)
            selected = selected with { Files = [] };
        string description = string.Join(' ', args.Skip(1).Where(a => a != "--csv"));
        var run = AssetStatistics.Run(profile, selected with { Issues = [.. selected.Issues, .. failures] },
            description, candidates.Select(StatisticsInventory.LocalCandidate), options, default, baseline: baseline);
        if (save != null) StatisticsBaseline.Create(name!, profile.Kind, release!, run).Portable().Save(save);
        int exit = !enforce ? 0 : !run.ScanComplete || !run.Report.Complete ? 2 :
            run.Comparisons.Any(c => c.Result == ComparisonResult.AboveGuideline) ? 1 : 0;
        if (enforce) run = run with { Report = run.Report with { ExitCode = exit } };
        if (json) output.WriteLine(Encoding.UTF8.GetString(run.Report.Json()));
        else if (seen.Contains("--csv")) output.Write(Encoding.UTF8.GetString(run.Report.Csv()));
        else
        {
            var compared = run.Comparisons.Select(c => c.Candidate.File.Identity).ToHashSet(StatisticsInventory.Identities);
            output.WriteLine($"{run.Peers.Count} peers, {run.Comparisons.Count} candidates · {description}");
            foreach (var r in run.Report.Rows.Where(r => r.Kind is not ("selection" or "summary")))
            {
                string label = r.SourceLabel(compared.Contains(new(r.Source, r.Member)));
                string member = r.Member is int index ? $" #{index}" : "";
                string identity = r.Path == null ? r.Name ?? "" : $"{label} {r.Path} ({r.Source}{member}) {r.Name}";
                string summary = r.Summary is not { } s ? "" :
                    $"n={s.Count} median={s.Median} P90={s.P90} P95={s.P95} max={s.Maximum} P{r.Percentile}={s.Threshold} minimum={r.Minimum}";
                output.WriteLine($"{identity}\t{r.Scope} {r.Level} {r.Metric}\t{r.Value} {r.Unit}\t{summary} {r.Result}\t{r.Issue}");
            }
            if (!run.ScanComplete) output.WriteLine("Incomplete scan.");
        }
        return exit;
    }
}
