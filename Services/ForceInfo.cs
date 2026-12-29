using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace JediEdit.Services;

public enum ForceAlignment
{
    Neutral,
    Light,
    Dark,
}

public sealed record ForceRankDefinition(int Value, string Label, int Points);

public sealed record ForceSideDefinition(int Value, string Label);

public sealed record ForcePowerDefinition(
    string Token, string Label, ForceAlignment Alignment, int[] Costs);

public sealed record ForceInfoIssue(string Message, string Code, bool IsError);

/// <summary>
/// OpenJK's packed .jkb forceinfo format: "rank-side-" followed by one 0-3
/// level digit per FP_* enum entry in q_shared.h order (18 powers). Parsing and
/// legalization live in bg_misc.c BG_LegalizedForcePowers and w_force.c; the
/// stored rank is replaced by g_maxForceRank on spawn, opposite-side powers are
/// zeroed, and powers are trimmed to forceMasteryPoints[rank].
/// </summary>
public static class ForceInfo
{
    public const int PowerCount = 18;
    public const int LightSide = 1;
    public const int DarkSide = 2;
    public const string Default = "5-1-000000000000000000";

    public static IReadOnlyList<ForceRankDefinition> Ranks { get; } =
    [
        new(0, "Uninitiated", 0),
        new(1, "Initiate", 5),
        new(2, "Padawan", 10),
        new(3, "Jedi", 20),
        new(4, "Jedi Guardian", 30),
        new(5, "Jedi Adept", 50),
        new(6, "Jedi Knight", 75),
        new(7, "Jedi Master", 100),
    ];

    public static IReadOnlyList<ForceSideDefinition> Sides { get; } =
    [
        new(LightSide, "Light Side"),
        new(DarkSide, "Dark Side"),
    ];

    public static IReadOnlyList<ForcePowerDefinition> Powers { get; } =
    [
        new("FP_HEAL", "Heal", ForceAlignment.Light, [0, 2, 4, 6]),
        new("FP_LEVITATION", "Jump / Levitation", ForceAlignment.Neutral, [0, 0, 2, 6]),
        new("FP_SPEED", "Speed", ForceAlignment.Neutral, [0, 2, 4, 6]),
        new("FP_PUSH", "Push", ForceAlignment.Neutral, [0, 1, 3, 6]),
        new("FP_PULL", "Pull", ForceAlignment.Neutral, [0, 1, 3, 6]),
        new("FP_TELEPATHY", "Mind Trick", ForceAlignment.Light, [0, 4, 6, 8]),
        new("FP_GRIP", "Grip", ForceAlignment.Dark, [0, 1, 3, 6]),
        new("FP_LIGHTNING", "Lightning", ForceAlignment.Dark, [0, 2, 5, 8]),
        new("FP_RAGE", "Dark Rage", ForceAlignment.Dark, [0, 4, 6, 8]),
        new("FP_PROTECT", "Protect", ForceAlignment.Light, [0, 2, 5, 8]),
        new("FP_ABSORB", "Absorb", ForceAlignment.Light, [0, 1, 3, 6]),
        new("FP_TEAM_HEAL", "Team Heal", ForceAlignment.Light, [0, 1, 3, 6]),
        new("FP_TEAM_FORCE", "Team Force", ForceAlignment.Dark, [0, 1, 3, 6]),
        new("FP_DRAIN", "Drain", ForceAlignment.Dark, [0, 2, 4, 6]),
        new("FP_SEE", "See", ForceAlignment.Neutral, [0, 2, 5, 8]),
        new("FP_SABER_OFFENSE", "Saber Offense", ForceAlignment.Neutral, [0, 1, 5, 8]),
        new("FP_SABER_DEFENSE", "Saber Defense", ForceAlignment.Neutral, [0, 1, 5, 8]),
        new("FP_SABERTHROW", "Saber Throw", ForceAlignment.Neutral, [0, 4, 6, 8]),
    ];

    public sealed record ParsedForceInfo(int Rank, int Side, int[] Levels);

    public static bool TryParse(
        string? text, out ParsedForceInfo parsed, out string? formatError)
    {
        string value = (text ?? string.Empty).Trim();
        parsed = ParseLenient(value);

        if (value.Length != 22)
        {
            formatError = $"Force info must be 22 characters (rank-side-18 power digits), but is {value.Length}.";
            return false;
        }

        string[] parts = value.Split('-');
        if (parts.Length != 3 || parts[0].Length != 1 || parts[1].Length != 1)
        {
            formatError = "Force info must look like rank-side-18 power digits (for example 7-1-332212000220001333).";
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int rank) ||
            rank < 0 || rank >= Ranks.Count)
        {
            formatError = $"Force rank '{parts[0]}' must be 0 through {Ranks.Count - 1}.";
            return false;
        }

        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int side) ||
            side != LightSide && side != DarkSide)
        {
            formatError = $"Force side '{parts[1]}' must be 1 (Light Side) or 2 (Dark Side).";
            return false;
        }

        if (parts[2].Length != PowerCount || parts[2].Any(c => c < '0' || c > '3'))
        {
            formatError = $"Force powers must be exactly {PowerCount} digits from 0 to 3.";
            return false;
        }

        formatError = null;
        return true;
    }

    /// <summary>Mirrors the tolerant reads in BG_LegalizedForcePowers so the
    /// form can still show meaningful controls for a malformed token.</summary>
    public static ParsedForceInfo ParseLenient(string? text)
    {
        string value = (text ?? string.Empty).Trim();
        int firstDash = value.IndexOf('-');
        int secondDash = firstDash >= 0 ? value.IndexOf('-', firstDash + 1) : -1;

        int rank = 7;
        int side = DarkSide;
        if (firstDash > 0 &&
            int.TryParse(value[..firstDash], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedRank) &&
            parsedRank >= 0 && parsedRank < Ranks.Count)
        {
            rank = parsedRank;
        }

        if (secondDash > firstDash + 1 &&
            int.TryParse(value[(firstDash + 1)..secondDash], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSide) &&
            (parsedSide == LightSide || parsedSide == DarkSide))
        {
            side = parsedSide;
        }

        int[] levels = new int[PowerCount];
        if (secondDash >= 0)
        {
            int index = 0;
            for (int i = secondDash + 1; i < value.Length && index < PowerCount; i++)
            {
                char c = value[i];
                if (c < '0' || c > '3')
                {
                    break;
                }

                levels[index++] = c - '0';
            }
        }

        return new ParsedForceInfo(rank, side, levels);
    }

    public static string Format(int rank, int side, IEnumerable<int> levels)
    {
        var digits = levels.Select(level => Math.Clamp(level, 0, 3).ToString(CultureInfo.InvariantCulture));
        return $"{rank}-{side}-{string.Concat(digits)}";
    }

    public static int AllowedPoints(int rank) =>
        rank >= 0 && rank < Ranks.Count ? Ranks[rank].Points : 0;

    public static int ComputeUsedPoints(IEnumerable<int> levels)
    {
        int used = 0;
        int index = 0;
        foreach (int level in levels)
        {
            if (index >= Powers.Count)
            {
                break;
            }

            int clamped = Math.Clamp(level, 0, 3);
            for (int step = 1; step <= clamped; step++)
            {
                used += Powers[index].Costs[step];
            }

            index++;
        }

        return used;
    }

    public static IReadOnlyList<string> MismatchedPowers(int side, IEnumerable<int> levels)
    {
        var mismatched = new List<string>();
        int index = 0;
        foreach (int level in levels)
        {
            if (index >= Powers.Count)
            {
                break;
            }

            if (level > 0 &&
                Powers[index].Alignment != ForceAlignment.Neutral &&
                !MatchesSide(Powers[index].Alignment, side))
            {
                mismatched.Add(Powers[index].Label);
            }

            index++;
        }

        return mismatched;
    }

    public static bool MatchesSide(ForceAlignment alignment, int side) =>
        alignment switch
        {
            ForceAlignment.Light => side == LightSide,
            ForceAlignment.Dark => side == DarkSide,
            _ => true,
        };

    public static IReadOnlyList<ForceInfoIssue> Validate(string? text)
    {
        if (!TryParse(text, out var parsed, out string? formatError))
        {
            return [new ForceInfoIssue(formatError!, DiagnosticCodes.ForceInfoFormat, IsError: true)];
        }

        var issues = new List<ForceInfoIssue>();
        int used = ComputeUsedPoints(parsed.Levels);
        int allowed = AllowedPoints(parsed.Rank);
        if (used > allowed)
        {
            string rankLabel = Ranks[parsed.Rank].Label;
            issues.Add(new ForceInfoIssue(
                $"Powers cost {used} points but rank {parsed.Rank} ({rankLabel}) allows {allowed}; OpenJK trims excess powers when the bot spawns.",
                DiagnosticCodes.ForceInfoOverBudget, IsError: false));
        }

        var mismatched = MismatchedPowers(parsed.Side, parsed.Levels);
        if (mismatched.Count > 0)
        {
            string sideLabel = parsed.Side == LightSide ? "Light-side" : "Dark-side";
            string opposite = parsed.Side == LightSide ? "Dark-side" : "Light-side";
            issues.Add(new ForceInfoIssue(
                $"{sideLabel} bot ignores {opposite} powers: {string.Join(", ", mismatched)}.",
                DiagnosticCodes.ForceInfoSideMismatch, IsError: false));
        }

        return issues;
    }
}
