using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Services;

public enum Inclusion { Optional, Required, Excluded }

public sealed record AbilityChoice(string Token, double Weight = 1, Inclusion Mode = Inclusion.Optional,
    double Probability = 1, string? ExclusiveGroup = null);

public sealed record WeightedRange(decimal Minimum, decimal Maximum, double Weight = 1)
{
    public static WeightedRange Value(decimal value, double weight = 1) => new(value, value, weight);
}

public sealed record SamplingRule(decimal Step = 1, WeightedRange[]? Ranges = null,
    AbilityChoice[]? Choices = null, double Probability = 1, decimal? Minimum = null, decimal? Maximum = null);

public sealed record SavedGenerator(Guid? ProfileId, GenerationPreset Preset);

public sealed record GenerationPreset(string Name, Dictionary<string, SamplingRule> Rules, int Version = 1,
    string Format = "mbch", int Seed = 42, string LevelMin = "1", string LevelMax = "3",
    bool AllowAll = false, string Side = "1", string? Cap = null)
{
    internal bool HasValidStructure() =>
        !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Format) &&
        LevelMin != null && LevelMax != null && Side != null && Rules != null &&
        Rules.Values.All(r => r != null && r.Ranges?.Any(x => x == null) != true &&
            r.Choices?.Any(x => x == null || string.IsNullOrWhiteSpace(x.Token)) != true);

    public override string ToString() => Name;

    public static GenerationPreset Duelist(IEnumerable<string> attributes) => new("Duelist", new()
    {
        ["attributes"] = new(Choices: attributes.Select(t => new AbilityChoice(t,
            t.Contains("SABER", StringComparison.OrdinalIgnoreCase) ? 40 : 1)).ToArray()),
        ["saberDamage"] = new(Ranges: [new(0, 100, 1), new(101, 200, 8)]),
        ["saberSpecialDamage"] = new(0.05m, [new(0, 1, 1), new(1.05m, 2, 8)])
    });
}

internal static class GenerationSampler
{
    private static bool Invalid(double weight) => !double.IsFinite(weight) || weight < 0;

    private static T Pick<T>(Random random, IReadOnlyList<T> pool, Func<T, double> weight)
    {
        if (pool.Count == 1) return pool[0];
        double scale = pool.Max(weight);
        double point = random.NextDouble() * pool.Sum(item => weight(item) / scale);
        foreach (var item in pool)
            if ((point -= weight(item) / scale) < 0) return item;
        return pool[^1];
    }

    // Compile once, before consuming the first random number. Ranges are intersected
    // with the dialog bounds and snapped inward on the zero-based step lattice.
    public static Func<Random, decimal> Numbers(SamplingRule rule, decimal min, decimal max)
    {
        if (rule.Step <= 0 || Invalid(rule.Probability) || rule.Probability > 1)
            throw new ArgumentException("Use a positive step and probability from 0 to 1.");
        var bands = new List<(long Low, long High, double Weight)>();
        foreach (var range in rule.Ranges ?? [new(min, max)])
        {
            if (Invalid(range.Weight) || range.Minimum > range.Maximum)
                throw new ArgumentException("Check range order and nonnegative weights.");
            if (range.Weight == 0 || range.Maximum < min || range.Minimum > max) continue;
            long low = checked((long)decimal.Ceiling(Math.Max(min, range.Minimum) / rule.Step));
            long high = checked((long)decimal.Floor(Math.Min(max, range.Maximum) / rule.Step));
            if (high == long.MaxValue) throw new ArgumentException("Step is too small.");
            if (low <= high) bands.Add((low, high, range.Weight));
        }
        if (bands.Count == 0) throw new ArgumentException($"No positive-weight multiple of {rule.Step} fits {min}–{max}.");
        return random =>
        {
            var band = Pick(random, bands, b => b.Weight);
            return random.NextInt64(band.Low, band.High + 1) * rule.Step;
        };
    }

    public static Func<Random, int, string[]?> Abilities(AbilityChoice[] choices, string[] allowed, int min, int max)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var choice in choices)
        {
            if (!allowed.Contains(choice.Token, StringComparer.OrdinalIgnoreCase) || !seen.Add(choice.Token) ||
                Invalid(choice.Weight) || Invalid(choice.Probability) || choice.Probability > 1 ||
                !Enum.IsDefined(choice.Mode) || choice.Mode == Inclusion.Required && (choice.Weight == 0 || choice.Probability != 1))
                throw new ArgumentException($"Invalid or conflicting ability: {choice.Token}.");
        }
        var required = choices.Where(c => c.Mode == Inclusion.Required).ToArray();
        var groups = required.Select(c => c.ExclusiveGroup).OfType<string>().ToArray();
        var optional = choices.Where(c => c.Mode == Inclusion.Optional && c.Weight > 0 && c.Probability > 0 &&
            !groups.Contains(c.ExclusiveGroup)).ToArray();
        int capacity = required.Length + optional.Count(c => c.ExclusiveGroup == null) +
            optional.Select(c => c.ExclusiveGroup).OfType<string>().Distinct().Count();
        if (groups.Distinct().Count() != groups.Length || required.Length > max || capacity < min)
            throw new ArgumentException("Required abilities conflict or the available pool is too small.");
        return (random, count) =>
        {
            var result = required.Select(c => c.Token).ToList();
            var pool = optional.Where(c => c.Probability == 1 || random.NextDouble() < c.Probability).ToList();
            while (result.Count < count && pool.Count > 0)
            {
                var choice = Pick(random, pool, c => c.Weight);
                result.Add(choice.Token);
                pool.RemoveAll(c => c == choice || choice.ExclusiveGroup != null && c.ExclusiveGroup == choice.ExclusiveGroup);
            }
            return result.Count == count ? result.ToArray() : null;
        };
    }
}
