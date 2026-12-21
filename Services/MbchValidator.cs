using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

public sealed record ValidationIssue(string Field, string Message, bool IsError);

/// <summary>
/// Field validation for template-driven editing (plan §M2): allowed enum values,
/// int/float ranges, per-token max levels, the FP_ALL force-power special case,
/// and the 8192-character .mbch limit (mbii-foundry CLAUDE.md).
/// </summary>
public static class MbchValidator
{
    public const int MbchCharacterLimit = 8192;

    public static IReadOnlyList<ValidationIssue> Validate(
        FaDocument document, FormatTemplate template, EnumDataService enums, string serialized)
    {
        var issues = new List<ValidationIssue>();

        var classInfo = document.FindBlock(template.Header?.Block ?? "ClassInfo");
        var fields = template.Fields.Where(f => f.Type != "blockList").ToList();

        if (classInfo != null)
        {
            foreach (var kv in classInfo.Children.OfType<FaKeyValueToken>())
            {
                var field = fields.FirstOrDefault(f => f.Field.Equals(kv.Key, StringComparison.OrdinalIgnoreCase))
                            ?? FindDynamic(template, kv.Key);
                if (field == null)
                {
                    continue;
                }

                ValidateValue(kv.Key, kv.Value, field, enums, issues);
            }
        }

        // blockList blocks (WeaponInfoN, ForceInfoN).
        foreach (var blockList in template.Fields.Where(f => f.Type == "blockList"))
        {
            foreach (var block in document.FindBlocksByPrefix(blockList.BlockName!))
            {
                foreach (var kv in block.Children.OfType<FaKeyValueToken>())
                {
                    var field = blockList.Fields.FirstOrDefault(f => f.Field.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
                    if (field == null)
                    {
                        continue;
                    }

                    ValidateValue($"{blockList.BlockName}:{kv.Key}", kv.Value, field, enums, issues);
                }
            }
        }

        // Character limit.
        if (serialized.Length > MbchCharacterLimit)
        {
            issues.Add(new ValidationIssue("(file)",
                $"File is {serialized.Length} characters - over the {MbchCharacterLimit} byte MBCH limit and will be rejected by the game.",
                IsError: true));
        }
        else if (serialized.Length > MbchCharacterLimit - 512)
        {
            issues.Add(new ValidationIssue("(file)",
                $"File is {serialized.Length}/{MbchCharacterLimit} characters - approaching the game's MBCH limit.",
                IsError: false));
        }

        return issues;
    }

    /// <summary>Validates a single value against its template field.</summary>
    public static ValidationIssue? ValidateValue(
        string fieldKey, string value, FieldTemplate field, EnumDataService enums)
    {
        var issues = new List<ValidationIssue>();
        ValidateValue(fieldKey, value, field, enums, issues);
        return issues.FirstOrDefault();
    }

    private static void ValidateValue(
        string fieldKey, string value, FieldTemplate field, EnumDataService enums, List<ValidationIssue> issues)
    {
        if (value.Contains('"'))
        {
            issues.Add(new ValidationIssue(fieldKey, "Value cannot contain a double quote (\").", true));
            return;
        }

        string trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        switch (field.Type)
        {
            case "int":
                if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    issues.Add(new ValidationIssue(fieldKey, $"'{trimmed}' is not a valid integer.", true));
                    break;
                }

                issues.AddRange(RangeCheck(fieldKey, trimmed, field));
                break;

            case "float":
                if (!float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    issues.Add(new ValidationIssue(fieldKey, $"'{trimmed}' is not a valid number.", true));
                    break;
                }

                issues.AddRange(RangeCheck(fieldKey, trimmed, field));
                break;

            case "enum":
            {
                var data = enums.GetEnum(field.EnumRef);
                if (data != null && data.Values.All(v => !v.Value.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
                {
                    issues.Add(new ValidationIssue(fieldKey,
                        $"'{trimmed}' is not an allowed {field.EnumRef} value.", true));
                }

                break;
            }

            case "enumFlags":
            {
                var data = enums.GetEnum(field.EnumRef);
                if (data == null)
                {
                    break;
                }

                foreach (string token in trimmed.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (data.Values.All(v => !v.Value.Equals(token, StringComparison.OrdinalIgnoreCase)))
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{token}' is not an allowed {field.EnumRef} value.", true));
                    }
                }

                break;
            }

            case "enumLevels":
            {
                var data = enums.GetEnum(field.EnumRef);
                if (data == null)
                {
                    break;
                }

                foreach (string token in trimmed.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    int comma = token.IndexOf(',');
                    string id = (comma > 0 ? token[..comma] : token).Trim();
                    string levelPart = comma > 0 ? token[(comma + 1)..].Trim() : string.Empty;

                    if (id.Equals("FP_ALL", StringComparison.OrdinalIgnoreCase))
                    {
                        // Special case: FP_ALL grants all powers; no level required.
                        continue;
                    }

                    var enumValue = data.Values.FirstOrDefault(v => v.Value.Equals(id, StringComparison.OrdinalIgnoreCase));
                    if (enumValue == null)
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{id}' is not an allowed {field.EnumRef} value.", true));
                        continue;
                    }

                    int maxLevel = field.MaxLevel ?? enumValue.MaxRank ?? int.MaxValue;
                    if (levelPart.Length > 0 &&
                        int.TryParse(levelPart, out int level) &&
                        level > maxLevel)
                    {
                        issues.Add(new ValidationIssue(fieldKey,
                            $"'{id}' level {level} exceeds maximum {maxLevel}.", true));
                    }
                }

                break;
            }

            case "bool":
                if (!trimmed.Equals("0", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("1", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("true", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("false", StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ValidationIssue(fieldKey,
                        $"'{trimmed}' is not a valid boolean (0/1).", true));
                }

                break;
        }
    }

    private static IEnumerable<ValidationIssue> RangeCheck(string fieldKey, string value, FieldTemplate field)
    {
        if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            yield break;
        }

        if (field.Min.HasValue && number < field.Min.Value)
        {
            yield return new ValidationIssue(fieldKey, $"Value {number} is below minimum {field.Min.Value}.", true);
        }

        if (field.Max.HasValue && number > field.Max.Value)
        {
            yield return new ValidationIssue(fieldKey, $"Value {number} is above maximum {field.Max.Value}.", true);
        }
    }

    /// <summary>Finds the template field for a document key (named fields first,
    /// then dynamic patterns). Null when the key is not part of the template.</summary>
    public static FieldTemplate? FindField(FormatTemplate template, string key)
    {
        return template.Fields.FirstOrDefault(f => f.Type != "blockList" &&
                        f.Field.Equals(key, StringComparison.OrdinalIgnoreCase))
               ?? FindDynamic(template, key);
    }

    private static FieldTemplate? FindDynamic(FormatTemplate template, string key)
    {
        foreach (var dynamic in template.DynamicFields)
        {
            if (Regex.IsMatch(key, dynamic.Pattern, RegexOptions.IgnoreCase))
            {
                return dynamic.Field;
            }
        }

        return null;
    }
}
