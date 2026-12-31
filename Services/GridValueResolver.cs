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
        FaDocument document, FormatTemplate template, EnumDataService enums, PowerProfile? power = null,
        FaBlockToken? targetBlock = null, WeaponCatalog? weapons = null)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        List<FaToken>? scope = ResolveScope(document, template, targetBlock);
        if (scope == null)
        {
            return result;
        }

        WeaponAttack? attack = null;
        if (template.Format == "wpn")
        {
            targetBlock ??= document.Tokens.OfType<FaBlockToken>().FirstOrDefault();
            if (AssetReferences.WeaponClass(targetBlock) != null)
                attack = (weapons ?? WeaponCatalog.Empty).Resolve(targetBlock!);
        }
        foreach (var column in template.Grid.Columns)
        {
            switch (column.Format)
            {
                case "computed":
                    var kind = template.Computed.FirstOrDefault(f => f.Field == column.Field)?.Kind;
                    result[column.Field] = kind switch
                    {
                        "mainDamage" => attack?.Damage.Display ?? "–",
                        "mainFireTime" => attack?.FireTime.Display ?? "–",
                        "damagePerSecond" => attack?.RateText ?? "–",
                        "wpnPower" when attack != null => WeaponPower.Score(attack, power)?.ToString(CultureInfo.CurrentCulture) ?? "–",
                        "mbchPower" or "sclPower" or "npcPower" or "vehPower" when kind == template.Format + "Power" =>
                            FormatPowerEstimate(template.Format, document, power, targetBlock),
                        _ => "–"
                    };
                    break;

                case "count":
                {
                    if (template.Fields.Any(f => f.Type == "anonymousBlocks" && f.Field == column.Field))
                    {
                        result[column.Field] = scope.OfType<FaBlockToken>().Count(b => b.IsAnonymous)
                            .ToString(CultureInfo.InvariantCulture);
                        break;
                    }
                    if (template.RepeatedBlocks is { } repeated && repeated.Field == column.Field)
                    {
                        result[column.Field] = TemplateBlocks.Repeated(scope, repeated).Count()
                            .ToString(CultureInfo.InvariantCulture);
                        break;
                    }
                    string value = GetColumnValue(scope, column.Field, template);
                    result[column.Field] = CountLoadoutTokens(value).ToString();
                    break;
                }

                case "enum":
                {
                    string value = GetColumnValue(scope, column.Field, template);
                    var data = enums.GetEnum(FindEnumRef(template, column.Field));
                    var match = data?.Values.FirstOrDefault(v => v.Value.Equals(value, StringComparison.OrdinalIgnoreCase));
                    result[column.Field] = match?.Label ?? value;
                    break;
                }

                default:
                    result[column.Field] = GetColumnValue(scope, column.Field, template);
                    break;
            }
        }

        return result;
    }

    private static List<FaToken>? ResolveScope(
        FaDocument document, FormatTemplate template, FaBlockToken? targetBlock)
    {
        if (template.IsBlockEntries)
        {
            var block = targetBlock ?? document.Tokens
                .OfType<FaBlockToken>()
                .FirstOrDefault();
            return block?.Children;
        }

        if (template.IsTopLevel)
        {
            return document.Tokens;
        }

        if (template.Header?.Block == null)
        {
            return null;
        }

        return document.FindBlock(template.Header.Block)?.Children;
    }

    /// <summary>Display name for an entry: template entryNameField value, the
    /// block key for block-entry templates, else null (the grid uses the file name).</summary>
    public static string? ResolveEntryName(
        FaDocument document, FormatTemplate template, FaBlockToken? targetBlock = null)
    {
        if (template.IsBlockEntries)
        {
            var block = targetBlock ?? document.Tokens
                .OfType<FaBlockToken>()
                .FirstOrDefault();
            if (block == null)
            {
                return null;
            }

            var nameFields = template.EntryNameFields is { Count: > 0 }
                ? template.EntryNameFields
                : template.EntryNameField is { Length: > 0 } single ? [single] : null;
            if (nameFields == null)
            {
                return block.Key.Length > 0 ? block.Key : null;
            }

            foreach (string field in nameFields)
            {
                string? value = FaDocument.FindEffective(block.Children, field, template.LastValueWins)?.Value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            return block.Key.Length > 0 ? block.Key : null;
        }

        var fileFields = template.EntryNameFields is { Count: > 0 }
            ? template.EntryNameFields
            : template.EntryNameField is { Length: > 0 } singleField ? [singleField] : null;
        if (fileFields == null)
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

        foreach (string field in fileFields)
        {
            string? value = FaDocument.FindEffective(scope, field, template.LastValueWins)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static string FormatPowerEstimate(string format, FaDocument document, PowerProfile? power, FaBlockToken? targetBlock)
    {
        if (PowerEstimate.Estimate(format, document, power, targetBlock) is not int score) return string.Empty;
        if (format != "mbch") return score.ToString(CultureInfo.CurrentCulture);
        var budget = PowerEstimate.ComputeBudget(document, power);
        if (budget.IsCustomBuild)
        {
            return budget.PointsRemaining >= 0
                ? $"{budget.PointsSpent}/{budget.PointsTotal} pts"
                : $"{budget.PointsSpent}/{budget.PointsTotal} pts OVER";
        }

        return score
            .ToString(CultureInfo.CurrentCulture);
    }

    private static string GetColumnValue(
        List<FaToken> scope, string field, FormatTemplate template)
    {
        var fieldTemplate = template.Fields.FirstOrDefault(f =>
            f.Field.Equals(field, StringComparison.OrdinalIgnoreCase));
        if (fieldTemplate?.Repeated == true)
        {
            return string.Join("|", scope.OfType<FaKeyValueToken>()
                .Where(t => t.Key.Equals(field, StringComparison.OrdinalIgnoreCase))
                .Select(t => t.Value));
        }

        bool lastWins = fieldTemplate == null ? template.LastValueWins : template.LastValueWinsFor(fieldTemplate);
        return FaDocument.FindEffective(scope, field, lastWins)?.Value ?? string.Empty;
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
            f.Type is not ("block" or "blockList" or "rawBlockList") && f.EnumRef != null);
        return fieldTemplate?.EnumRef;
    }
}
