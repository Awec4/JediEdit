using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Finds values that make the game stop loading or crash: blank or missing
/// <c>Required</c> fields, blank class slots, incomplete custom skills, a key
/// left without a value at the end of its block, a missing closing brace, and
/// illegal blade counts.
/// Files with any of these cannot be saved. Rules follow bg_saga.c and
/// bg_saberLoad.c.
/// </summary>
public static class LoadErrorCheck
{
    private const int MaxCustomSkills = 45;
    private const int MaxBlades = 8;

    public static IReadOnlyList<ValidationIssue> Find(
        FaDocument document, FormatTemplate template, FaBlockToken? targetBlock = null)
    {
        var issues = new List<ValidationIssue>();
        if (template.IsBlockEntries)
        {
            if (template.Format.Equals("sab", StringComparison.OrdinalIgnoreCase))
                CheckBladeCounts(targetBlock != null ? [targetBlock] : document.Tokens.OfType<FaBlockToken>(), issues);
            return issues;
        }

        if (!RequiredFields(template.Fields).Any())
            return issues;

        var header = template.IsTopLevel
            ? document.Tokens
            : TopLevelBlock(document, template.HeaderBlock!)?.Children ?? [];
        CheckRequired(header, template.Fields, template.IsTopLevel ? null : template.HeaderBlock, issues);

        foreach (var list in template.Fields.Where(f => f.Type == "blockList" && RequiredFields(f.Fields).Any()))
        {
            // The parser counts up from 0 and stops at the first missing block.
            for (int i = 0; TopLevelBlock(document, $"{list.BlockName}{i}") is { } block; i++)
                CheckRequired(block.Children, list.Fields, block.Key, issues);
        }

        foreach (var classes in template.Fields.Where(f => f.Type == "classList"))
            CheckClassSlots(document, template, classes, issues);

        if (template.Format.Equals("mbch", StringComparison.OrdinalIgnoreCase))
            CheckCustomSkills(header, issues);

        foreach (var block in document.Tokens.OfType<FaBlockToken>().Where(b => !b.IsClosed && b.Key.Length > 0))
            Add(issues, null, block.Key, $"'{block.Key}' has no closing brace.");

        CheckDanglingKeys(document, template, issues);
        return issues;
    }

    private static IEnumerable<FieldTemplate> RequiredFields(IEnumerable<FieldTemplate> fields) =>
        fields.Where(f => f.Required && f.IsScalar);

    private static FaBlockToken? TopLevelBlock(FaDocument document, string key) =>
        document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    // The game reads the first occurrence of a key.
    private static FaKeyValueToken? FirstValue(IEnumerable<FaToken> scope, string key) =>
        scope.OfType<FaKeyValueToken>().FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static bool IsBlank(FaKeyValueToken? token) => string.IsNullOrWhiteSpace(token?.Value);

    private static void Add(List<ValidationIssue> issues, string? block, string key, string problem)
    {
        string location = block == null ? key : $"{block}:{key}";
        if (issues.All(i => !i.Field.Equals(location, StringComparison.OrdinalIgnoreCase)))
            issues.Add(new ValidationIssue(location, $"{problem} The game would crash, so this file cannot be saved.", true, IsMajor: true));
    }

    private static void CheckRequired(
        IReadOnlyList<FaToken> scope, List<FieldTemplate> fields, string? block, List<ValidationIssue> issues)
    {
        foreach (var field in RequiredFields(fields))
        {
            if (IsBlank(FirstValue(scope, field.Field)))
                Add(issues, block, field.Field, $"'{field.Field}' is required but is blank or missing.");
        }
    }

    private static void CheckClassSlots(
        FaDocument document, FormatTemplate template, FieldTemplate classes, List<ValidationIssue> issues)
    {
        string blockName = classes.BlockName ?? classes.Field;
        var scope = TopLevelBlock(document, blockName)?.Children ?? [];
        int count = CheckSlots(scope, classes.Fields, blockName, issues);
        if (count == 0)
        {
            string first = classes.Fields[0].Field;
            Add(issues, blockName, first, $"'{first}' is missing, so the team has no classes.");
        }

        var subclasses = template.Fields.FirstOrDefault(f =>
            f.Field.Equals(classes.SubclassesField, StringComparison.OrdinalIgnoreCase));
        if (subclasses == null)
            return;

        for (int i = 1; i <= count; i++)
        {
            if (TopLevelBlock(document, $"{subclasses.BlockName}{i}") is { } block)
                CheckSlots(block.Children, subclasses.Fields, block.Key, issues);
        }
    }

    /// <summary>Slots are read in order until one is absent. A blank slot still
    /// counts, and the game later dereferences the class it failed to load.</summary>
    private static int CheckSlots(
        IReadOnlyList<FaToken> scope, List<FieldTemplate> slots, string block, List<ValidationIssue> issues)
    {
        int count = 0;
        foreach (var slot in slots)
        {
            var token = FirstValue(scope, slot.Field);
            if (token == null)
                break;

            count++;
            if (IsBlank(token))
                Add(issues, block, slot.Field, $"'{slot.Field}' is blank. Enter a class name or remove the slot.");
        }

        return count;
    }

    private static void CheckCustomSkills(IReadOnlyList<FaToken> classInfo, List<ValidationIssue> issues)
    {
        if (ParseLeadingInt(FirstValue(classInfo, "isCustomBuild")?.Value) == 0)
            return;

        for (int i = 0; i < MaxCustomSkills; i++)
        {
            string skill = $"c_att_skill_{i}";
            if (FirstValue(classInfo, skill) == null)
                continue;

            foreach (string key in new[] { $"c_att_names_{i}", $"c_att_ranks_{i}" })
            {
                if (IsBlank(FirstValue(classInfo, key)))
                    Add(issues, "ClassInfo", key,
                        $"'{key}' is blank or missing but '{skill}' is present. Fill it in, or delete the '{skill}' line in the raw text.");
            }
        }
    }

    /// <summary>The value reader runs off the end of its buffer when the last key
    /// has nothing after it. Quoted blanks and a following comment are safe.</summary>
    private static void CheckDanglingKeys(
        FaDocument document, FormatTemplate template, List<ValidationIssue> issues)
    {
        var known = template.Fields.Concat(template.Fields.SelectMany(f => f.Fields))
            .Where(f => f.IsScalar)
            .Select(f => f.Field)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Check(document.Tokens, null);
        foreach (var block in document.Tokens.OfType<FaBlockToken>())
            Check(block.Children, block.Key);

        void Check(IReadOnlyList<FaToken> scope, string? block)
        {
            if (scope.LastOrDefault(t => t is not FaBlankToken) is FaKeyValueToken
                {
                    Value.Length: 0, IsValueQuoted: false, TrailingComment.Length: 0
                } last && (known.Contains(last.Key) || MbchValidator.FindField(template, last.Key) != null))
            {
                Add(issues, block, last.Key, $"'{last.Key}' has no value at the end of its block.");
            }
        }
    }

    private static void CheckBladeCounts(IEnumerable<FaBlockToken> sabers, List<ValidationIssue> issues)
    {
        foreach (var saber in sabers)
        {
            foreach (var token in saber.Children.OfType<FaKeyValueToken>()
                         .Where(kv => kv.Key.Equals("numBlades", StringComparison.OrdinalIgnoreCase) && !IsBlank(kv)))
            {
                if (ParseLeadingInt(token.Value) is < 1 or > MaxBlades)
                    Add(issues, saber.Key, token.Key, $"'{token.Key}' must be from 1 to {MaxBlades}.");
            }
        }
    }

    /// <summary>C <c>atoi</c>: optional sign and leading digits, otherwise 0.</summary>
    private static long ParseLeadingInt(string? value)
    {
        string text = value?.Trim() ?? string.Empty;
        int end = text.StartsWith('+') || text.StartsWith('-') ? 1 : 0;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
            end++;
        return long.TryParse(text[..end], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)
            ? number
            : 0;
    }
}
