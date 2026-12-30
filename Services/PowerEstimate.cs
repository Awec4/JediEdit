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
    public static int ComputeHeuristicScore(FaDocument document, PowerProfile? profile = null)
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
            score += definition.Kind switch
            {
                PowerComponentKind.Stat => Math.Min(values.Int(key), cap) * setting.Weight,
                PowerComponentKind.StatFloat => Math.Min(Float(values[key]), (float)cap) * (float)setting.Weight,
                PowerComponentKind.Count => Math.Min(values.List(key).Count(), cap) * setting.Weight,
                PowerComponentKind.Levels => values.List(key).Aggregate(0.0,
                    (sum, entry) => sum + Math.Min(Level(entry.Level, setting.DefaultLevel), cap) * setting.Weight),
                PowerComponentKind.Multiplier => (Math.Min(Float(values[key]), cap) - 1) * setting.Weight,
                _ => 0
            };
        }

        return (int)Math.Round(score);
    }

    private static int Level(string text, int fallback) =>
        int.TryParse(text, out int level) && level > 0 ? level : fallback;

    // A missing multiplier counts as 1 in the game.
    private static float Float(string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 1f;
}
