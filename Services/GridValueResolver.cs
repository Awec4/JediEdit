using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>
/// Computes template-driven grid column values for a parsed document
/// (plan §M2 grid: Name, MBClass, Model, Skin, MaxHealth, MaxArmor, ForcePool,
/// Weapons count, Power estimate). Formats: plain | enum | number | count | computed.
/// </summary>
public static class GridValueResolver
{
    public static IReadOnlyDictionary<string, string> Resolve(
        FaDocument document, FormatTemplate template, EnumDataService enums, PowerProfile? power = null)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<FaToken>? scope = template.IsTopLevel ? document.Tokens : null;
        if (!template.IsTopLevel)
        {
            if (template.Header?.Block == null)
            {
                return result;
            }

            scope = document.FindBlock(template.Header.Block)?.Children;
        }

        if (scope == null)
        {
            return result;
        }

        foreach (var column in template.Grid.Columns)
        {
            switch (column.Format)
            {
                case "computed":
                    if (column.Field.Equals("powerEstimate", StringComparison.OrdinalIgnoreCase))
                    {
                        result[column.Field] = FormatPowerEstimate(document, power);
                    }

                    break;

                case "count":
                {
                    string value = GetColumnValue(scope, column.Field);
                    result[column.Field] = CountLoadoutTokens(value).ToString();
                    break;
                }

                case "enum":
                {
                    string value = GetColumnValue(scope, column.Field);
                    var data = enums.GetEnum(FindEnumRef(template, column.Field));
                    var match = data?.Values.FirstOrDefault(v => v.Value.Equals(value, StringComparison.OrdinalIgnoreCase));
                    result[column.Field] = match?.Label ?? value;
                    break;
                }

                default:
                    result[column.Field] = GetColumnValue(scope, column.Field);
                    break;
            }
        }

        return result;
    }

    /// <summary>Display name for an entry: template entryNameField value, else file name.</summary>
    public static string? ResolveEntryName(FaDocument document, FormatTemplate template)
    {
        if (template.EntryNameField == null)
        {
            return null;
        }

        List<FaToken>? scope;
        if (template.IsTopLevel)
        {
            scope = document.Tokens;
        }
        else
        {
            if (template.Header?.Block == null)
            {
                return null;
            }

            scope = document.FindBlock(template.Header.Block)?.Children;
        }

        if (scope == null)
        {
            return null;
        }

        return scope
            .OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(template.EntryNameField, StringComparison.OrdinalIgnoreCase))
            ?.Value;
    }

    private static string FormatPowerEstimate(FaDocument document, PowerProfile? power)
    {
        var budget = PowerEstimate.ComputeBudget(document, power);
        if (budget.IsCustomBuild)
        {
            return budget.PointsRemaining >= 0
                ? $"{budget.PointsSpent}/{budget.PointsTotal} pts"
                : $"{budget.PointsSpent}/{budget.PointsTotal} pts OVER";
        }

        return PowerEstimate.ComputeHeuristicScore(document, power)
            .ToString(CultureInfo.CurrentCulture);
    }

    private static string GetColumnValue(IEnumerable<FaToken> scope, string field)
    {
        var kv = scope.OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(field, StringComparison.OrdinalIgnoreCase));
        return kv?.Value ?? string.Empty;
    }

    /// <summary>Counts real loadout tokens: excludes empties, "0" and WP_NONE so
    /// the grid's Weapons column matches the power estimate's token handling.</summary>
    public static int CountLoadoutTokens(string pipeSeparated) =>
        string.IsNullOrWhiteSpace(pipeSeparated)
            ? 0
            : pipeSeparated
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Count(t => t.Length > 0 && t != "0" && !t.Equals("WP_NONE", StringComparison.OrdinalIgnoreCase));

    private static string? FindEnumRef(FormatTemplate template, string field)
    {
        var fieldTemplate = template.Fields.FirstOrDefault(f =>
            f.Field.Equals(field, StringComparison.OrdinalIgnoreCase) &&
            f.Type is not ("block" or "blockList") && f.EnumRef != null);
        return fieldTemplate?.EnumRef;
    }
}
