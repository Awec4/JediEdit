using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Writes the menu text of a .mbch class from its settings:
/// <code>
/// Name
/// 120 health, 50 armor, 100 Force points
///
/// Weapons:
/// - Blaster
///
/// Details:
/// Text by the author of the class
/// </code>
/// The line with the health identifies a text as generated when the lines around it fit this format
/// too, see <see cref="IsGenerated"/>. Only what this format defines is replaced later. Everything
/// else is the author's and moves below <c>Details:</c>.
/// </summary>
public static partial class DescriptionGenerator
{
    private const string DetailsHeading = "Details:";
    private const string Bullet = "- ";

    // Heading, key of the class and the enum with the labels.
    private static readonly (string Heading, string Key, string EnumId)[] Lists =
    [
        ("Weapons:", "weapons", "weapons"),
        ("Items:", "holdables", "holdables"),
        ("Force Powers:", "forcepowers", "force_powers"),
        ("Attributes:", "attributes", "attributes")
    ];

    private const string SkillsHeading = "Skills:";

    private static readonly HashSet<string> Headings =
        [.. Lists.Select(l => l.Heading), SkillsHeading];

    [GeneratedRegex(@"^\d+ health, \d+ armor(, \d+ Force points)?$")]
    private static partial Regex StatsLine { get; }

    public static string Generate(FaDocument document, EnumDataService? enums = null)
    {
        var values = new ClassInfoValues(document);
        string stats = $"{Math.Max(0, values.Int("maxhealth", 100))} health, {Math.Max(0, values.Int("maxarmor"))} armor";
        if (values.List("forcepowers").Any())
        {
            stats += $", {Math.Max(0, values.Int("forcepool", 100))} Force points";
        }

        string name = values["name"];
        List<string> paragraphs = [name.Length > 0 ? name + "\n" + stats : stats];
        foreach (var (heading, key, enumId) in Lists)
        {
            AddList(heading, values.List(key).Select(entry =>
                Label(entry.Name, enums?.GetEnum(enumId)) + (entry.Level.Length > 0 ? $" ({entry.Level})" : string.Empty)));
        }

        if (values.Int("isCustomBuild") != 0)
        {
            AddList(SkillsHeading, Enumerable.Range(0, ClassInfoValues.SkillSlots).Select(values.Skill).OfType<PurchasableSkill>()
                .Select(skill => skill.Title.Length > 0 ? skill.Title : Label(skill.Attribute, enums?.GetEnum("attributes"))));
        }

        string lore = ExtractExistingLore(CurrentDescription(document), name);
        if (lore.Length > 0)
        {
            paragraphs.Add(DetailsHeading + "\n" + lore);
        }

        // A quoted value cannot contain a double quote.
        string text = string.Join("\n\n", paragraphs).Replace('"', '\'');
        return document.Serialize().Contains("\r\n", StringComparison.Ordinal) ? text.Replace("\n", "\r\n") : text;

        void AddList(string heading, IEnumerable<string> entries)
        {
            var lines = entries.Distinct().Select(entry => Bullet + entry).ToList();
            if (lines.Count > 0)
            {
                paragraphs.Add(heading + "\n" + string.Join('\n', lines));
            }
        }
    }

    private static string? CurrentDescription(FaDocument document) =>
        document.Tokens.Concat(document.FindBlock("ClassInfo")?.Children ?? [])
            .OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals("description", StringComparison.OrdinalIgnoreCase))?.Value;

    /// <summary>The author's part of a description, with line feeds between the lines. A text that
    /// was not generated, or may not have been, is returned whole, apart from a leading <c>Details:</c>.</summary>
    public static string ExtractExistingLore(string? description, string className = "")
    {
        string text = (description ?? string.Empty).ReplaceLineEndings("\n").Trim();
        string[] lines = text.Split('\n');
        if (IsDetails(lines[0]))
        {
            return Join(lines[1..]);
        }

        string name = className.Replace('"', '\'').Trim();
        int stats = Enumerable.Range(0, lines.Length).FirstOrDefault(i => IsGenerated(lines, i, name), -1);
        if (stats < 0)
        {
            return text;
        }

        // The name is the line right above the stats. Lines above it were added later.
        var kept = lines[..Math.Max(0, stats - 1)].Append(string.Empty).ToList();
        bool inList = false, inText = false;
        for (int i = stats + 1; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0)
            {
                inList = inText = false;
                if (kept[^1].Length > 0)
                {
                    kept.Add(string.Empty);
                }
            }
            else if (!inText && IsDetails(line))
            {
                kept.AddRange(lines[(i + 1)..]);
                break;
            }
            else if (!inText && IsList(lines, i))
            {
                inList = true;
            }
            else if (!inList || !line.StartsWith(Bullet, StringComparison.Ordinal))
            {
                inText = !inList;
                kept.Add(lines[i]);
            }
        }

        return Join(kept);

        static string Join(IEnumerable<string> lines) => string.Join('\n', lines).Trim();
    }

    /// <summary>True when the line is the health line of a generated text. An author can write such a
    /// line too, so the line above must be the class name. After a rename or without a name, a generated
    /// list or <c>Details:</c> must follow as its own paragraph, unless the line is the whole text.</summary>
    private static bool IsGenerated(string[] lines, int index, string className)
    {
        if (!StatsLine.IsMatch(lines[index].Trim()))
        {
            return false;
        }

        if (index > 0 && className.Length > 0 && lines[index - 1].Trim().Equals(className, StringComparison.Ordinal))
        {
            return true;
        }

        int next = Array.FindIndex(lines, index + 1, line => !string.IsNullOrWhiteSpace(line));
        return next < 0 ? index == 0 : next > index + 1 && (IsList(lines, next) || IsDetails(lines[next]));
    }

    /// <summary>True for a generated heading with at least one bullet in its paragraph. The generator
    /// never writes a heading without entries, so such a heading is the author's.</summary>
    private static bool IsList(string[] lines, int index) =>
        Headings.Contains(lines[index].Trim()) &&
        lines.Skip(index + 1).TakeWhile(line => !string.IsNullOrWhiteSpace(line))
            .Any(line => line.Trim().StartsWith(Bullet, StringComparison.Ordinal));

    private static bool IsDetails(string line) => line.Trim().Equals(DetailsHeading, StringComparison.OrdinalIgnoreCase);

    private static string Label(string token, EnumData? data)
    {
        if (data?.Values.FirstOrDefault(v => v.Value.Equals(token, StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            return known.Label;
        }

        // The class parser accepts this name in place of a list of powers.
        if (token.Equals("FP_ALL", StringComparison.OrdinalIgnoreCase))
        {
            return "All Force Powers";
        }

        // Unknown name: drop the type prefix and write words normally. Names with digits stay as they are.
        string name = Prefix.Replace(token, string.Empty);
        return string.Join(' ', name.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Any(char.IsDigit) ? word : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()));
    }

    [GeneratedRegex("^(MB_ATT|WP|HI|FP)_(?=.)", RegexOptions.IgnoreCase)]
    private static partial Regex Prefix { get; }
}
