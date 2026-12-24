using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Expected resource regeneration for an .mbch class. <c>Regeneration</c> on the
/// resources enum and <c>DefaultResource</c> on the classes enum supply the game data.
/// The timing follows WP_ForcePowersUpdate in w_force.c.
/// </summary>
public static class ResourceRegeneration
{
    /// <summary>Frame length at the MB2 default of sv_fps 40.</summary>
    public const int DefaultServerFrameMs = 25;

    private const int MaxRank = 3;

    public sealed record StateRate(RegenState State, double PointsPerSecond);

    /// <param name="Rank">Attribute rank that scales the built-in rates.</param>
    /// <param name="Rates">Built-in rates. Negative values are drains.</param>
    /// <param name="ExtraPointsPerSecond">Separate regeneration from the resourceRegen fields.
    /// It ignores forceregen and stops at the regeneration cap.</param>
    public sealed record Result(string Resource, int Rank, IReadOnlyList<StateRate> Rates, double ExtraPointsPerSecond);

    /// <summary>Returns null when the file has no ClassInfo or its default resource is unknown.</summary>
    /// <param name="attributeRanks">Ranks that replace the authored ones, for example custom build choices.</param>
    /// <param name="pendingValues">Form values that are not in the document yet.</param>
    /// <param name="serverFrameMs">The game only checks its timers once per server frame. Use 0 to ignore that.</param>
    public static Result? Calculate(FaDocument document, EnumDataService enums,
        IReadOnlyDictionary<string, int>? attributeRanks = null, int serverFrameMs = DefaultServerFrameMs,
        IReadOnlyDictionary<string, string>? pendingValues = null)
    {
        var children = document.FindBlock("ClassInfo")?.Children;
        var resources = enums.GetEnum("resources")?.Values;
        if (children == null || resources == null)
            return null;

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in children.OfType<FaKeyValueToken>())
            values.TryAdd(kv.Key, kv.Value.Trim());
        foreach (var (key, value) in pendingValues ?? new Dictionary<string, string>())
            values[key] = value.Trim();

        var ranks = ParseRanks(values.GetValueOrDefault("attributes", ""));
        foreach (var (attribute, value) in attributeRanks ?? new Dictionary<string, int>())
            ranks[attribute] = value;

        // Later attributes replace both the type and the rank. The resource key then
        // replaces the type only, so the rank can come from another resource's attribute.
        string? resource = DefaultResource(values, enums);
        int rank = 0;
        foreach (var value in resources.Where(v => v.Regeneration?.RankAttributes is { Count: > 0 })
                     .OrderBy(v => v.Regeneration!.Priority))
        {
            int granted = value.Regeneration!.RankAttributes!
                .Select(a => ranks.GetValueOrDefault(a)).FirstOrDefault(r => r != 0);
            if (granted == 0)
                continue;
            resource = value.Value;
            rank = granted;
        }

        if (values.TryGetValue("resource", out string? authored))
        {
            resource = resources.FirstOrDefault(v => v.Value.Equals(authored, StringComparison.OrdinalIgnoreCase))
                ?.Value ?? "RESOURCE_NONE";
        }

        if (resource == null)
            return null;

        var regeneration = resources.FirstOrDefault(v => v.Value == resource)?.Regeneration;
        double baseMultiplier = Number(values, "forceregen", 1);
        double multiplier = RankValue(values, "rankForceRegen", baseMultiplier, Rank(ranks, "MB_ATT_REGEN"));
        var rates = new List<StateRate>();
        if (regeneration != null)
        {
            double interval = Interval(regeneration, baseMultiplier, multiplier, serverFrameMs);
            rates.AddRange(regeneration.Rates.Select(r => new StateRate(r.State,
                r.Amounts[Math.Min(rank, r.Amounts.Count - 1)] * 1000.0 / interval)));
        }

        double amount = RankValue(values, "rankResourceRegenAmount", Number(values, "resourceRegenAmount", 0),
            Rank(ranks, "MB_ATT_RESOURCE_REGEN_AMOUNT"));
        double rate = RankValue(values, "rankResourceRegenRate", Number(values, "resourceRegenRate", 0),
            Rank(ranks, "MB_ATT_RESOURCE_REGEN_RATE"));
        return new Result(resource, rank, rates, rate > 0 ? amount * 1000 / rate : 0);
    }

    /// <summary>Text for the form, or an explanation when there is no built-in rate.</summary>
    public static string Describe(Result? result, EnumDataService enums, bool isCustomBuild)
    {
        if (result == null)
            return "Regeneration is unknown because this class's default resource is unknown.";

        var resource = enums.GetEnum("resources")?.Values.FirstOrDefault(v => v.Value == result.Resource);
        string name = resource?.Label ?? result.Resource;
        if (resource?.Regeneration?.RankAttributes is { Count: > 0 })
            name += $", rank {result.Rank}";

        var lines = new List<string>();
        if (result.Rates.Count == 0)
        {
            lines.Add($"{name}: no built-in regeneration.");
        }
        else
        {
            lines.Add($"{name}: points per second");
            lines.AddRange(result.Rates.Select(r => $"{StateLabel(r.State)}: {Format(r.PointsPerSecond)}"));
        }

        if (result.ExtraPointsPerSecond != 0)
            lines.Add($"Resource Regen fields: {Format(result.ExtraPointsPerSecond)}");
        if (isCustomBuild)
            lines.Add("Custom build: the player's attribute choices can change these rates.");
        return string.Join(Environment.NewLine, lines);
    }

    private static string Format(double value) => value.ToString("+0.##;-0.##;0", CultureInfo.CurrentCulture);

    private static string StateLabel(RegenState state) => state switch
    {
        RegenState.Resting => "Resting or walking",
        RegenState.Firing => "Firing while resting",
        RegenState.RunningFiring => "Firing while running",
        RegenState.LowPower => "Low-power mode",
        RegenState.Meditating => "Meditating (after 6 s)",
        RegenState.OutOfCombat => "Out of combat",
        _ => state.ToString()
    };

    private static double Interval(ResourceRegen regeneration, double baseMultiplier, double multiplier, int frameMs)
    {
        // The game stores the timer in an int after each division.
        double interval = regeneration.IntervalMs;
        if (regeneration.AppliesForceRegenTwice && baseMultiplier != 0)
            interval = Math.Truncate(interval / baseMultiplier);
        if (multiplier != 0)
            interval = Math.Truncate(interval / multiplier);

        // The timer has to be strictly in the past, so an exact multiple waits one more frame.
        return frameMs > 0
            ? Math.Max(1, Math.Floor(interval / frameMs) + 1) * frameMs
            : Math.Max(1, interval);
    }

    private static string? DefaultResource(Dictionary<string, string> values, EnumDataService enums)
    {
        var classes = enums.GetEnum("classes")?.Values ?? [];
        string mbClass = values.GetValueOrDefault("MBClass", "");
        // The game treats a missing or unknown class as MB_CLASS_NOCLASS.
        var match = classes.FirstOrDefault(v => v.Value.Equals(mbClass, StringComparison.OrdinalIgnoreCase))
            ?? classes.FirstOrDefault(v => v.Value == "MB_CLASS_NOCLASS");
        return match?.DefaultResource;
    }

    private static Dictionary<string, int> ParseRanks(string attributes)
    {
        var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // Spaces separate entries too. A space before the comma therefore leaves the default rank of 3.
        foreach (string token in attributes.Split([' ', '|'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = token.Split(',', 2);
            if (parts[0].Length == 0)
                continue;
            int rank = MaxRank;
            if (parts.Length == 2)
                _ = int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out rank);
            ranks[parts[0]] = Math.Max(0, rank);
        }

        return ranks;
    }

    private static int Rank(Dictionary<string, int> ranks, string attribute) =>
        Math.Clamp(ranks.GetValueOrDefault(attribute), 0, MaxRank);

    private static double Number(Dictionary<string, string> values, string key, double missing) =>
        !values.TryGetValue(key, out string? text) ? missing : TryNumber(text, out double value) ? value : 0;

    /// <summary>The rank lists hold ranks 1 to 3. Rank 0 and unreadable entries use the base value.</summary>
    private static double RankValue(Dictionary<string, string> values, string key, double fallback, int rank)
    {
        if (rank == 0 || !values.TryGetValue(key, out string? list))
            return fallback;
        string[] parts = list.Split(',');
        double value = fallback;
        for (int i = 0; i < rank; i++)
        {
            if (i >= parts.Length || !TryNumber(parts[i], out value))
                return fallback;
        }

        return value;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
