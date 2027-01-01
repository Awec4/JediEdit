using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record NumericDistribution(double Mean, double[] Modes, double Variance, double[] Sorted)
{
    public double Median => Percentile(50);
    public double Range => Percentile(100) - Percentile(0);
    public double StandardDeviation => Math.Sqrt(Variance);
    public double InterquartileRange => Percentile(75) - Percentile(25);

    public double Percentile(double percent)
    {
        if (!double.IsFinite(percent) || percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (Sorted.Length == 0) throw new InvalidOperationException("A percentile needs at least one sample.");
        double index = (Sorted.Length - 1) * percent / 100;
        int lower = (int)index;
        return Sorted[lower] + (Sorted[(int)Math.Ceiling(index)] - Sorted[lower]) * (index - lower);
    }

    internal static NumericDistribution? From(IEnumerable<double> source)
    {
        var sorted = source.Order().ToArray();
        if (sorted.Length == 0) return null;
        double mean = sorted.Average();
        var counts = sorted.GroupBy(n => n).ToArray();
        int peak = counts.Max(g => g.Count());
        return new(mean, counts.Where(g => g.Count() == peak).Select(g => g.Key).ToArray(),
            sorted.Average(n => (n - mean) * (n - mean)), sorted);
    }
}

public sealed record FieldDistribution(int Occurrences, int Entries, int Missing, int Invalid,
    int Inherited, int ExplicitDefaults, NumericDistribution? Numbers, double? TrueRate,
    IReadOnlyDictionary<string, int> Frequencies, IReadOnlyDictionary<string, double> Inclusion,
    IReadOnlyDictionary<string, IReadOnlyDictionary<int, int>> Levels)
{
    public int SampleSize => Occurrences - Missing - Invalid;
    public double? Coverage => Occurrences == 0 ? null : (double)SampleSize / Occurrences;
    public int Distinct => Frequencies.Count;
    public IEnumerable<KeyValuePair<string, int>> Common => Frequencies.OrderByDescending(pair => pair.Value);
}

public sealed record FieldReport(string Format, string Path, FieldDistribution Authored, FieldDistribution Effective);

public sealed class FieldStatistics(TemplateService templates)
{
    private sealed record Sample(GameEntry Entry, FieldTemplate Field, string? Raw, string? Default, string? Inherited);

    public IEnumerable<GameEntry> Select(GameProfile profile, string? format = null, string? archive = null,
        string? team = null, string? map = null, Func<GameEntry, bool>? filter = null)
    {
        foreach (var entry in profile.BuildEntries(templates))
        {
            var file = entry.File;
            if (format != null && !format.TrimStart('.').Equals(templates.FindForFile(file.EntryPath, profile.Kind)?.Format, StringComparison.OrdinalIgnoreCase) ||
                archive != null && !ProfileSettings.PathComparer.Equals(file.SourcePk3Path, archive) ||
                filter != null && !filter(entry)) continue;
            if (team != null || map != null)
            {
                if (file.Extension is not (".mbch" or ".scl")) continue;
                var names = MapLink.FileAliases(file, file.Document);
                if (team != null && !names.SelectMany(profile.MapLinks.TeamsUsingClass).Contains(team, StringComparer.OrdinalIgnoreCase) ||
                    map != null && !names.SelectMany(profile.MapLinks.MapsForClass).Contains(map, StringComparer.OrdinalIgnoreCase)) continue;
            }
            yield return entry;
        }
    }

    public FieldReport[] AnalyzeProfile(GameProfile profile, string? format = null, string? archive = null,
        string? team = null, string? map = null, Func<GameEntry, bool>? filter = null, bool includeShadows = false,
        Func<GameEntry, string, string?>? inherited = null) =>
        Analyze(Select(profile, format, archive, team, map, filter), includeShadows, inherited,
            templates.Enums.ForGame(profile.Kind));

    public FieldReport[] Analyze(IEnumerable<GameEntry> selection, bool includeShadows = false,
        Func<GameEntry, string, string?>? inherited = null, EnumDataService? enums = null, string? onlyPath = null,
        Action<GameEntry, string, double>? observeNumber = null, bool observeEffective = false)
    {
        var groups = new Dictionary<(string Format, string Path), List<Sample>>();
        foreach (var entry in selection.DistinctBy(e => (e.File, e.BlockIndex, e.BlockPath)))
        {
            if (!includeShadows && entry.IsShadowed || entry.File.IsUnavailable ||
                templates.FindForFile(entry.File.EntryPath, enums?.Game) is not { } template) continue;
            using var guard = entry.File.DocumentLock.EnterScope();
            var document = entry.File.Document;
            var target = entry.ResolveBlock();
            if (template.IsBlockEntries && target == null) continue;
            var header = target?.Children ?? (template.HeaderBlock is { } name
                ? document.FindBlock(name)?.Children ?? [] : document.Tokens);
            Visit(template.Fields, header, "", target);

            void Visit(IEnumerable<FieldTemplate> fields, List<FaToken> scope, string prefix, FaBlockToken? parent)
            {
                foreach (var field in fields)
                {
                    if (enums?.Game is { } game && !field.IsForGame(game.TemplateId())) continue;
                    string path = prefix + field.Field;
                    if (onlyPath != null && !onlyPath.Equals(path, StringComparison.OrdinalIgnoreCase) &&
                        !onlyPath.StartsWith(path + ".", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!field.IsScalar)
                    {
                        var blocks = prefix.Length == 0 && target == null ? document.Tokens : scope;
                        IEnumerable<FaBlockToken> children = field.Type switch
                        {
                            "blockList" => TemplateBlocks.Find(document, field, parent),
                            "block" => blocks.OfType<FaBlockToken>().Where(b => TemplateBlocks.IsBlockOf(b, field)),
                            "anonymousBlocks" => scope.OfType<FaBlockToken>().Where(b => b.IsAnonymous),
                            "repeatedBlocks" => TemplateBlocks.Repeated(scope, field).Select(pair => pair.Block),
                            _ => []
                        };
                        foreach (var child in children) Visit(field.Fields, child.Children, path + ".", child);
                        continue;
                    }

                    var key = (template.Format, path);
                    if (!groups.TryGetValue(key, out var samples)) groups[key] = samples = [];
                    var tokens = prefix.Length == 0 && target == null && field.Type == "multilineString" ? document.Tokens : scope;
                    var values = tokens.OfType<FaKeyValueToken>().Where(t => field.Matches(t.Key)).Select(t => t.Value);
                    if (!field.Repeated && !field.PerOccurrence)
                        values = template.LastValueWinsFor(field) ? values.TakeLast(1) : values.Take(1);
                    string? fallback = field.Default ?? (template.Format, path) switch
                    {
                        ("scl", "maxhealth") => "100",
                        ("scl", "maxarmor") => FaDocument.FindEffective(scope, "startarmor", false)?.Value ?? "0",
                        ("scl", "starthealth") => FaDocument.FindEffective(scope, "maxhealth", false)?.Value ?? "100",
                        ("scl", "startarmor") => FaDocument.FindEffective(scope, "maxarmor", false)?.Value ?? "0",
                        ("scl", "speed") => "1",
                        ("jkb", "forceinfo") => ForceInfo.Default,
                        _ => null
                    };
                    foreach (string? raw in values.DefaultIfEmpty())
                        samples.Add(new(entry, field, raw, fallback, raw == null ? inherited?.Invoke(entry, path) : null));
                }
            }
        }
        return groups.Select(g =>
        {
            FieldDistribution Report(bool effective) => Summarize(g.Value, effective, enums ?? templates.Enums,
                observeNumber != null && effective == observeEffective
                    ? (entry, value) => observeNumber(entry, g.Key.Path, value) : null);
            return new FieldReport(g.Key.Format, g.Key.Path, Report(false), Report(true));
        }).ToArray();
    }

    private static FieldDistribution Summarize(List<Sample> samples, bool effective, EnumDataService enums,
        Action<GameEntry, double>? observe)
    {
        int missing = 0, invalid = 0, inherited = 0, defaults = 0, yes = 0;
        var numbers = new List<double>();
        var frequencies = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var included = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var levels = new Dictionary<string, Dictionary<int, int>>(StringComparer.OrdinalIgnoreCase);
        static bool Number(string? text, out double n) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out n) && double.IsFinite(n);
        foreach (var sample in samples)
        {
            var field = sample.Field;
            string? value = sample.Raw ?? (effective ? sample.Inherited ?? sample.Default : null);
            if (value == null) { missing++; continue; }
            if (sample.Inherited != null) inherited++;
            bool numeric = field.Type is "int" or "float";
            bool parsed = Number(value, out double number);
            if (numeric && !parsed || MbchValidator.ValidateValue(field.Field, value, field, enums) is { IsError: true })
            {
                invalid++;
                continue;
            }
            if (sample.Raw != null && (value == sample.Default || numeric && Number(sample.Default, out double d) && number == d))
                defaults++;
            if (numeric)
            {
                numbers.Add(number);
                observe?.Invoke(sample.Entry, number);
            }
            if (field.Type == "bool" && (number != 0 || value.Equals("true", StringComparison.OrdinalIgnoreCase))) yes++;
            if (field.Type is "enumFlags" or "enumLevels")
            {
                var flags = field.SplitFlags(value).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
                value = string.Join("|", flags);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var token in flags)
                {
                    var parts = token.Split(',', 2, StringSplitOptions.TrimEntries);
                    string name = parts[0];
                    if (name == "0" || !seen.Add(name)) continue;
                    included[name] = included.GetValueOrDefault(name) + 1;
                    if (field.Type != "enumLevels" || field.IsStandalone(name)) continue;
                    if (!levels.TryGetValue(name, out var counts)) levels[name] = counts = [];
                    int level = parts.Length == 2 && int.TryParse(parts[1], out int n) ? n : field.OmittedLevel ?? 1;
                    counts[level] = counts.GetValueOrDefault(level) + 1;
                }
            }
            frequencies[value] = frequencies.GetValueOrDefault(value) + 1;
        }
        int valid = samples.Count - missing - invalid;
        return new(samples.Count, samples.Select(s => s.Entry).Distinct().Count(), missing, invalid, inherited,
            defaults, NumericDistribution.From(numbers), samples[0].Field.Type == "bool" && valid > 0 ? (double)yes / valid : null,
            frequencies, included.ToDictionary(p => p.Key, p => (double)p.Value / valid, StringComparer.OrdinalIgnoreCase),
            levels.ToDictionary(p => p.Key, p => (IReadOnlyDictionary<int, int>)p.Value, StringComparer.OrdinalIgnoreCase));
    }
}
