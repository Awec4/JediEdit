using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Regenerates the trailing description block of a .mbch (feature 15) using the
/// exact layout seen in ExampleFiles/ext_data/MB2/character/Arena_anakin.mbch:
///
///   name
///
///   Weapons:
///   ...
///
///   Force Attributes:
///   ...
///
///   Saber Attributes:
///   ...
///
///   Details:
///   (preserved lore)
///
/// Section semantics adapted from mbii-foundry desc_generator.go
/// (GenerateStandardDescription + extractExistingLore lore preservation).
/// </summary>
public static class DescriptionGenerator
{
    public static string Generate(FaDocument document, EnumDataService? enums = null)
    {
        var sb = new StringBuilder();

        string name = GetValue(document, "name");
        if (name.Length > 0)
        {
            sb.AppendLine(name);
            sb.AppendLine();
        }

        AppendTokenList(sb, "Weapons:", "weapons", GetValue(document, "weapons"), enums, withLevels: false);
        AppendTokenList(sb, "Force Attributes:", "force_powers", GetValue(document, "forcepowers"), enums, withLevels: true);

        // Engine attributes share the Force Attributes section (matching the
        // Arena_anakin sample, where Force Block etc. appear there).
        AppendTokenList(sb, null, "attributes", GetValue(document, "attributes"), enums, withLevels: true);

        AppendBalance(sb, document);

        AppendTokenList(sb, "Inventory:", "holdables", GetValue(document, "holdables"), enums, withLevels: false);

        AppendCustomSkills(sb, document);

        string lore = ExtractExistingLore(GetValue(document, "description"));
        if (lore.Length > 0)
        {
            sb.AppendLine("Details:");
            sb.AppendLine(lore);
        }

        // Quoted FA values cannot carry an unescaped double quote; keep the
        // generated description structurally safe while preserving readability.
        return sb.ToString().TrimEnd().Replace('"', '\'');
    }

    private static void AppendCustomSkills(StringBuilder sb, FaDocument document)
    {
        var names = new List<string>();
        for (int i = 0; i < 45; i++)
        {
            string customName = GetValue(document, $"c_att_names_{i}");
            if (!string.IsNullOrWhiteSpace(customName))
            {
                names.Add(customName);
            }
        }

        if (names.Count == 0)
        {
            return;
        }

        sb.AppendLine("Abilities:");
        foreach (string customName in names)
        {
            sb.AppendLine(customName);
        }

        sb.AppendLine();
    }

    private static void AppendTokenList(
        StringBuilder sb, string? header, string enumId, string fieldValue, EnumDataService? enums, bool withLevels)
    {
        var lines = new List<string>();

        foreach (string token in SplitPipe(fieldValue))
        {
            int comma = token.IndexOf(',');
            string id = (comma > 0 ? token[..comma] : token).Trim();
            string level = comma > 0 ? token[(comma + 1)..].Trim() : string.Empty;

            if (id.Length == 0 || (enumId == "force_powers" && id.Equals("FP_ALL", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string display = DisplayName(enumId, id, enums);
            lines.Add(withLevels && level.Length > 0 && level != "0"
                ? $"{display} ({level})"
                : display);
        }

        if (lines.Count == 0)
        {
            return;
        }

        if (header != null)
        {
            sb.AppendLine(header);
        }

        foreach (string line in lines)
        {
            sb.AppendLine(line);
        }

        sb.AppendLine();
    }

    private static void AppendBalance(StringBuilder sb, FaDocument document)
    {
        var lines = new List<string>();
        AddBalanceLine(lines, document, "forcepool", "Force Pool");
        AddBalanceLine(lines, document, "forceregen", "Force Pool Regen");
        AddBalanceLine(lines, document, "APmultiplier", "Attack Power");
        AddBalanceLine(lines, document, "BPmultiplier", "Defense Power");
        AddBalanceLine(lines, document, "CSmultiplier", "Clash Speed");
        AddBalanceLine(lines, document, "ASmultiplier", "Swing Speed");
        AddBalanceLine(lines, document, "FPmultiplier", "Force Regen");

        if (lines.Count == 0)
        {
            return;
        }

        sb.AppendLine("Balance:");
        foreach (string line in lines)
        {
            sb.AppendLine(line);
        }

        sb.AppendLine();
    }

    private static void AddBalanceLine(List<string> lines, FaDocument document, string key, string label)
    {
        string value = GetValue(document, key);
        if (value.Length > 0)
        {
            lines.Add($"{label}: ({value})");
        }
    }

    /// <summary>Preserves the lore paragraph ("Details:" section) from the
    /// existing description (extractExistingLore port).</summary>
    public static string ExtractExistingLore(string? oldDescription)
    {
        if (string.IsNullOrWhiteSpace(oldDescription))
        {
            return string.Empty;
        }

        var lines = oldDescription.Replace("\r\n", "\n").Split('\n');
        int detailsIndex = -1;
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].Trim().Equals("Details:", StringComparison.OrdinalIgnoreCase))
            {
                detailsIndex = i;
                break;
            }
        }

        if (detailsIndex < 0 || detailsIndex == lines.Length - 1)
        {
            return string.Empty;
        }

        return string.Join("\n", lines[(detailsIndex + 1)..]).Trim();
    }

    private static string GetValue(FaDocument document, string key)
    {
        // ClassInfo children first (fields), then top level (description block).
        var classInfo = document.FindBlock("ClassInfo");
        if (classInfo != null)
        {
            var child = classInfo.Children.OfType<FaKeyValueToken>()
                .FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (child != null)
            {
                return child.Value;
            }
        }

        return document.Tokens.OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?.Value ?? string.Empty;
    }

    private static IEnumerable<string> SplitPipe(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t.Length > 0 && t != "0" && !t.Equals("WP_NONE", StringComparison.OrdinalIgnoreCase));

    /// <summary>Display name via vendored enum data when available; falls back
    /// to a prettified raw token.</summary>
    private static string DisplayName(string enumId, string token, EnumDataService? enums)
    {
        var data = enums?.GetEnum(enumId);
        var match = data?.Values.FirstOrDefault(v => v.Value.Equals(token, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            return match.Label;
        }

        string body = token;
        foreach (string prefix in new[] { "WP_", "MB_ATT_", "FP_", "HI_", "PW_", "EAS_HI_", "EAS_FP_", "EAS_" })
        {
            if (body.StartsWith(prefix, StringComparison.Ordinal) && body.Length > prefix.Length)
            {
                body = body[prefix.Length..];
                break;
            }
        }

        var words = body.Split('_', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Select(w =>
            w.Length <= 1 ? w :
            char.IsDigit(w[^1]) || (w.Length <= 3 && w.All(char.IsDigit))
                ? w
                : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
    }
}
