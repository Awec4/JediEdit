using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Editor estimates for .mbch classes. The game computes neither number.
/// <see cref="ComputeBudget"/> compares the skill costs of a point-buy class with its points.
/// <see cref="ComputeHeuristicScore"/> rates any class by a weighted sum of its settings.
/// </summary>
public static class PowerEstimate
{
    // Limits of the parser in the R22.7 MB2 .dll files.
    private const int MaxRanks = 3;
    private const int MaxCost = 127;
    private const int MaxExclusiveGroups = 8;
    private const int MaxGroupMembers = 8;

    /// <param name="PointsTotal">Points a player can spend.</param>
    /// <param name="PointsSpent">Price of the most expensive selection the class allows.</param>
    /// <param name="SlotsUsed">Slots with a skill, including those that exclude each other.</param>
    public sealed record BudgetResult(int PointsTotal, int PointsSpent, int SlotsUsed, bool IsCustomBuild)
    {
        public int PointsRemaining => PointsTotal - PointsSpent;
    }

    /// <summary>
    /// Prices every skill at its highest rank and honors <c>c_att_exclusive</c> and
    /// <c>isOnlyOneSpec</c>. The profile sets how many slots belong to the class.
    /// </summary>
    public static BudgetResult ComputeBudget(FaDocument document, PowerProfile? profile = null)
    {
        profile ??= new PowerProfile();
        var values = new ClassInfoValues(document);
        int pages = Math.Clamp(values.Int("hasCustomSpec"), 1, Math.Max(1, profile.MaxArchetypes));
        int slotsPerPage = Math.Max(1, profile.SlotsPerArchetype);
        int[] exclusive = ReadExclusiveGroups(values["c_att_exclusive"]);

        var skills = Enumerable.Range(0, ClassInfoValues.SkillSlots)
            .Select(slot => (Slot: slot, Page: slot / slotsPerPage, Skill: values.Skill(slot)))
            .Where(s => s.Page < pages && s.Skill != null)
            .Select(s => (s.Page, Cost: TotalCost(s.Skill!.Costs), Groups: exclusive[s.Slot]))
            .ToList();
        bool onePage = pages > 1 && values.Int("isOnlyOneSpec") != 0;
        int spent = skills.GroupBy(s => onePage ? s.Page : 0)
            .Select(page => HighestPrice(page.Select(s => (s.Cost, s.Groups))))
            .DefaultIfEmpty().Max();

        return new BudgetResult(values.Int("mbPoints"), spent, skills.Count, values.Int("isCustomBuild") > 0);
    }

    /// <summary>Price of all ranks. -1 marks a rank the class already owns. The game stops at a
    /// value that is not a number, while this estimate still counts the ones after it.</summary>
    internal static int TotalCost(string costs) => costs.Split(',').Take(MaxRanks)
        .Select(cost => int.TryParse(cost, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0)
        .Where(cost => cost is > 0 and <= MaxCost)
        .Sum();

    /// <summary>Per slot, one bit for every exclusive group that contains it.</summary>
    private static int[] ReadExclusiveGroups(string text)
    {
        var slots = new int[ClassInfoValues.SkillSlots];
        var groups = text.Split('|').Take(MaxExclusiveGroups).Select(group => group.Split(',')
            .Select(member => int.TryParse(member, NumberStyles.None | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture, out int slot) ? slot : -1)
            .Where(slot => slot >= 0 && slot < slots.Length)
            .Take(MaxGroupMembers).ToList());
        foreach (var (index, members) in groups.Index())
        {
            foreach (int slot in members)
            {
                slots[slot] |= 1 << index;
            }
        }

        return slots;
    }

    /// <summary>Highest total with at most one skill from each group. <c>best[used]</c> is the
    /// highest total so far that takes a skill from exactly the groups in <c>used</c>.</summary>
    private static int HighestPrice(IEnumerable<(int Cost, int Groups)> skills)
    {
        var best = Enumerable.Repeat(-1, 1 << MaxExclusiveGroups).ToArray();
        best[0] = 0;
        foreach (var (cost, groups) in skills)
        {
            // Descending order, so a skill never builds on a total that already includes it.
            for (int used = best.Length - 1; used >= 0; used--)
            {
                if (best[used] >= 0 && (used & groups) == 0)
                {
                    best[used | groups] = Math.Max(best[used | groups], best[used] + cost);
                }
            }
        }

        return best.Max();
    }

    /// <summary>
    /// Rough strength of a class for sorting and comparing. Weights, caps and default levels come
    /// from the profile, which users can edit in the settings.
    /// </summary>
    public static double? DamagePerSecond(double? damage, double? fireTime) =>
        damage is > 0 && fireTime is > 0 ? damage.Value * 1000d / fireTime.Value : null;

    public static int? Estimate(Models.Game.GameEntry entry, AppSettings settings) =>
        entry.File.IsUnavailable || entry.File.Extension is not (".mbch" or ".scl" or ".npc" or ".veh" or ".wpn") ? null :
            Estimate(entry.File.Extension, entry.File.Document, settings.ForFormat(entry.File.Extension), entry.ResolveBlock(), entry.Weapons);

    public static int? Estimate(string format, FaDocument document, PowerProfile? profile = null,
        FaBlockToken? targetBlock = null, WeaponCatalog? weapons = null)
    {
        format = format.TrimStart('.').ToLowerInvariant();
        if (format == "wpn")
        {
            if (targetBlock == null && document.Tokens.OfType<FaBlockToken>().Take(2).ToArray() is [var only])
                targetBlock = only;
            return AssetReferences.WeaponClass(targetBlock) == null ? null :
                WeaponPower.Score((weapons ?? WeaponCatalog.Empty).Resolve(targetBlock!), profile);
        }
        if (format is "npc" or "veh")
        {
            if (targetBlock == null && document.Tokens.OfType<FaBlockToken>().Take(2).ToArray() is [var single] &&
                !single.Key.Equals("ClassInfo", StringComparison.OrdinalIgnoreCase)) targetBlock = single;
            return targetBlock == null || targetBlock.IsAnonymous ? null :
                CombatPower.Score(targetBlock, profile?.Format == format ? profile : PowerProfile.ForFormat(format));
        }
        return document.FindBlock("ClassInfo") == null ? null : format switch
        {
            "mbch" => ComputeHeuristicScore(document, profile?.Format == "mbch" ? profile : null),
            "scl" => SiegePower.Score(document, profile?.Format == "scl" ? profile : PowerProfile.Siege()),
            _ => null
        };
    }

    public static int ComputeHeuristicScore(FaDocument document, PowerProfile? profile = null,
        Action<string, double, bool>? contribution = null)
    {
        profile ??= new PowerProfile();
        var values = new ClassInfoValues(document);
        double score = 0;
        foreach (var definition in PowerComponentCatalog.Definitions)
        {
            var setting = profile.EffectiveComponent(definition);
            double cap = setting.Cap ?? double.PositiveInfinity;
            string key = definition.Id;
            // The float cases round like the setting itself, which keeps scores stable.
            double amount = definition.Kind switch
            {
                PowerComponentKind.Stat => Math.Min(values.Int(key), cap) * setting.Weight,
                PowerComponentKind.StatFloat => Regen(Float(values[key]), cap, setting.Weight),
                PowerComponentKind.Count => Math.Min(values.List(key).Count(), cap) * setting.Weight,
                PowerComponentKind.Levels => values.List(key).Aggregate(0.0,
                    (sum, entry) => sum + Math.Min(Level(entry.Level, setting.DefaultLevel), cap) * setting.Weight),
                PowerComponentKind.Multiplier => (Math.Min(Float(values[key]), cap) - 1) * setting.Weight,
                _ => 0
            };
            score += amount;
            contribution?.Invoke(key, amount, values[key].Length == 0);
        }

        return RoundScore(score);
    }

    // Opposing overflows can produce NaN. A cap must still reject an indeterminate score.
    internal static int RoundScore(double score) =>
        double.IsNaN(score) ? int.MaxValue : (int)Math.Clamp(Math.Round(score), int.MinValue, int.MaxValue);

    private static double Regen(float value, double cap, double weight)
    {
        float units = Math.Min(value, (float)cap);
        return weight <= float.MaxValue ? units * (float)weight : units * weight;
    }

    private static int Level(string text, int fallback) =>
        int.TryParse(text, out int level) && level > 0 ? level : fallback;

    // A missing multiplier counts as 1 in the game.
    private static float Float(string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value) ? value : 1f;
}
