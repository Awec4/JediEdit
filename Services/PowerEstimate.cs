using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Power estimate for .mbch classes (feature 10).
///
/// Two measures live here (see .kilo/plans/M1-notes.md — mbii-foundry has no
/// power-estimate function):
/// - <see cref="ComputeBudget"/> is the AUTHORITATIVE point-buy accounting for
///   custom-build classes, ported from mbii-foundry's point-buy simulator
///   (go_module/mbch_pointbuy_sim.go): budget = mbPoints, spend = sum over the
///   c_att_skill slots of the cost for the authored rank, with costs taken from
///   the file's own c_att_ranks lists.
/// - <see cref="ComputeHeuristicScore"/> is a labeled estimate for all classes:
///   a weighted sum of stat fields, force levels, weapon/attribute counts.
///   Since M11 the weights/caps/default levels come from a <see cref="PowerProfile"/>
///   (null = defaults, which reproduce the pre-M11 hard-coded scores exactly).
/// Formulas deliberately live in this one class (plan §9).
/// </summary>
public static class PowerEstimate
{

    public sealed record BudgetResult(int PointsTotal, int PointsSpent, int SlotsUsed, bool IsCustomBuild)
    {
        public int PointsRemaining => PointsTotal - PointsSpent;
    }

    /// <summary>
    /// Point-buy budget for custom builds (isCustomBuild/mbPoints): each
    /// c_att_skill_N slot names an attribute and c_att_ranks_N lists the
    /// per-rank point costs ("0,4,10" → rank 1 costs 0, rank 2 costs 4, ...;
    /// the engine's ranks[0] is 0 — bg_saga.c:2398). The tracker sums the
    /// max-spend (all ranks) across slots vs mbPoints, matching
    /// mbii-foundry's point-buy budget bar (go_module/mbch_pointbuy.go).
    /// The slot grid size comes from the <see cref="PowerProfile"/> (M11).
    /// </summary>
    public static BudgetResult ComputeBudget(FaDocument document, PowerProfile? profile = null)
    {
        var weights = profile ?? new PowerProfile();
        bool isCustomBuild = GetInt(document, "isCustomBuild") > 0;
        int mbPoints = GetInt(document, "mbPoints");
        int hasCustomSpec = GetInt(document, "hasCustomSpec");
        int archetypes = hasCustomSpec >= 2 && hasCustomSpec <= Math.Max(1, weights.MaxArchetypes)
            ? hasCustomSpec
            : 1;
        int slotCount = archetypes * Math.Max(1, weights.SlotsPerArchetype);

        int spent = 0;
        int slotsUsed = 0;

        for (int i = 0; i < slotCount; i++)
        {
            string skill = GetValue(document, $"c_att_skill_{i}");
            if (string.IsNullOrWhiteSpace(skill) || skill == "-1")
            {
                continue;
            }

            slotsUsed++;
            string ranks = GetValue(document, $"c_att_ranks_{i}");
            spent += MaxSpend(ranks);
        }

        return new BudgetResult(mbPoints, spent, slotsUsed, isCustomBuild);
    }

    /// <summary>Total cost to buy every listed rank of a slot (sum of positive
    /// costs; "-1" marks header/empty slots which cost nothing).</summary>
    private static int MaxSpend(string ranksValue)
    {
        if (string.IsNullOrWhiteSpace(ranksValue) || ranksValue == "-1")
        {
            return 0;
        }

        int total = 0;
        foreach (string part in ranksValue.Split(','))
        {
            if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cost) && cost > 0)
            {
                total += cost;
            }
        }

        return total;
    }

    /// <summary>
    /// Heuristic power score (0-100 scale, estimate only): stat fields, force
    /// levels, loadout counts. Not from mbii-foundry — labeled as an estimate.
    /// Weights/caps come from the profile (M11); the default profile reproduces
    /// the pre-M11 hard-coded formula exactly, including its float arithmetic
    /// for forceregen and its catalog-order summation.
    /// </summary>
    public static int ComputeHeuristicScore(FaDocument document, PowerProfile? profile = null)
    {
        var weights = profile ?? new PowerProfile();
        double score = 0;

        foreach (var definition in PowerComponentCatalog.Definitions)
        {
            var setting = weights.EffectiveComponent(definition);
            switch (definition.Kind)
            {
                case PowerComponentKind.Stat:
                {
                    double cap = setting.Cap ?? double.PositiveInfinity;
                    score += Math.Min(GetInt(document, definition.Id), cap) * setting.Weight;
                    break;
                }

                case PowerComponentKind.StatFloat:
                {
                    // Float arithmetic on purpose: the pre-M11 formula multiplied
                    // a float field by int constants, and float rounding must be
                    // preserved for golden equality.
                    float cap = (float)(setting.Cap ?? double.PositiveInfinity);
                    score += Math.Min(GetFloat(document, definition.Id), cap) * (float)setting.Weight;
                    break;
                }

                case PowerComponentKind.Count:
                {
                    double cap = setting.Cap ?? double.PositiveInfinity;
                    score += Math.Min(CountTokens(GetValue(document, definition.Id)), cap) * setting.Weight;
                    break;
                }

                case PowerComponentKind.Levels:
                {
                    double cap = setting.Cap ?? double.PositiveInfinity;
                    foreach (string token in SplitPipe(GetValue(document, definition.Id)))
                    {
                        int level = ParseLevel(token, setting.DefaultLevel);
                        score += Math.Min(level, cap) * setting.Weight;
                    }

                    break;
                }

                case PowerComponentKind.Multiplier:
                {
                    double cap = setting.Cap ?? double.PositiveInfinity;
                    score += (Math.Min(GetFloat(document, definition.Id), cap) - 1.0) * setting.Weight;
                    break;
                }
            }
        }

        return (int)Math.Round(score);
    }

    private static int CountTokens(string pipeSeparated) =>
        SplitPipe(pipeSeparated).Count();

    private static IEnumerable<string> SplitPipe(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t.Length > 0 && t != "0" && !t.Equals("WP_NONE", StringComparison.OrdinalIgnoreCase));

    private static int ParseLevel(string token, int defaultValue)
    {
        int comma = token.IndexOf(',');
        if (comma < 0)
        {
            return defaultValue;
        }

        return int.TryParse(token[(comma + 1)..].Trim(), out int level) && level > 0 ? level : defaultValue;
    }

    private static string GetValue(FaDocument document, string key) =>
        document.Tokens
            .Concat(ChildTokens(document))
            .OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?.Value ?? string.Empty;

    private static IEnumerable<FaToken> ChildTokens(FaDocument document)
    {
        var classInfo = document.FindBlock("ClassInfo");
        return classInfo?.Children ?? [];
    }

    private static int GetInt(FaDocument document, string key) =>
        int.TryParse(GetValue(document, key).Trim(), out int value) ? value : 0;

    private static float GetFloat(FaDocument document, string key) =>
        float.TryParse(GetValue(document, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
            ? value
            : 1f;
}
