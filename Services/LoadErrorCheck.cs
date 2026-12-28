using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

/// <summary>
/// Finds values that make the game stop loading or crash: blank or missing
/// <c>Required</c> fields, blank class slots, incomplete custom skills, a key
/// left without a value at the end of its block, a missing closing brace, a
/// closing brace that touches a value, a missing closing quote, and illegal
/// blade counts, and unknown or incomplete .wpn attacks.
/// Files with any of these cannot be saved. Rules follow bg_saga.c and
/// bg_saberLoad.c, and SWGL's g_weaponLoad.cpp.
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
            var allBlocks = document.Tokens.OfType<FaBlockToken>().ToList();
            var selectedBlocks = targetBlock != null ? [targetBlock] : allBlocks;
            if (template.Format.Equals("sab", StringComparison.OrdinalIgnoreCase))
                CheckBladeCounts(selectedBlocks, issues);
            if (template.Format.Equals("wpn", StringComparison.OrdinalIgnoreCase))
                CheckAttacks(template, allBlocks, selectedBlocks, issues);
            CheckBlockEntries(template, allBlocks, selectedBlocks, targetBlock, issues, document.Encoding);
            return issues;
        }

        var known = ScalarNames(template.Fields).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (block, key, message) in LineLayout.FindFatalValues(document, template,
                     k => known.Contains(k) || MbchValidator.FindField(template, k) != null))
            Add(issues, block, key, message);

        var requiredLists = template.Fields
            .Where(f => f.Type == "blockList" && RequiredFields(f.Fields).Any()).ToList();
        if (requiredLists.Count == 0 && !RequiredFields(template.Fields).Any())
            return issues;

        var header = template.IsTopLevel
            ? document.Tokens
            : TopLevelBlock(document, template.HeaderBlock!)?.Children ?? [];
        CheckRequired(header, template.Fields, template.IsTopLevel ? null : template.HeaderBlock, issues);

        foreach (var list in requiredLists)
        {
            // The parser counts up from the first number and stops at the first missing block.
            string prefix = list.BlockName ?? list.Field;
            for (int i = list.StartIndex; TopLevelBlock(document, $"{prefix}{i}") is { } block; i++)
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

    /// <summary>Blocks that are never closed. <see cref="Find"/> reports them only in formats
    /// where they are known to stop the game; elsewhere they are ordinary errors.</summary>
    internal static IEnumerable<ValidationIssue> FindUnclosedBlocks(FaDocument document, FaBlockToken? targetBlock = null)
    {
        var blocks = document.Tokens.OfType<FaBlockToken>().ToList();
        return blocks.Where(b => !b.IsClosed && (targetBlock == null || ReferenceEquals(b, targetBlock)))
            .Select(b => new ValidationIssue(BlockLabel(blocks, b),
                $"'{BlockLabel(blocks, b)}' has no closing brace, so the rest of the file is read as part of it.", true));
    }

    private static IEnumerable<string> ScalarNames(IEnumerable<FieldTemplate> fields) =>
        fields.SelectMany(f => f.IsScalar ? [f.Field] : ScalarNames(f.Fields));

    private static IEnumerable<FieldTemplate> RequiredFields(IEnumerable<FieldTemplate> fields) =>
        fields.Where(f => f.Required && f.IsScalar);

    private static FaBlockToken? TopLevelBlock(FaDocument document, string key) =>
        document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    // The game reads the first occurrence of a key.
    private static FaKeyValueToken? FirstValue(IEnumerable<FaToken> scope, string key) =>
        scope.OfType<FaKeyValueToken>().FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    // Block-entry loaders assign each line as they read it, so the last one stays.
    private static FaKeyValueToken? LastValue(IEnumerable<FaToken> scope, string key) =>
        scope.OfType<FaKeyValueToken>().LastOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static bool IsBlank(FaKeyValueToken? token) => string.IsNullOrWhiteSpace(token?.Value);

    private static void Add(List<ValidationIssue> issues, string? block, string key, string problem)
    {
        string location = block == null ? key : $"{block}:{key}";
        if (issues.All(i => !i.Field.Equals(location, StringComparison.OrdinalIgnoreCase)))
            issues.Add(new ValidationIssue(location, $"{problem} The game would crash or stop with an error, so this file cannot be saved.", true, IsMajor: true));
    }

    private static void AddBlocking(List<ValidationIssue> issues, string? block, string key, string problem)
    {
        string location = block == null ? key : $"{block}:{key}";
        string message = $"{problem} This file cannot be saved until it is fixed.";
        if (issues.All(i => !(i.Field.Equals(location, StringComparison.OrdinalIgnoreCase) && i.Message == message)))
            issues.Add(new ValidationIssue(location, message, true, IsMajor: true));
    }

    /// <summary>Validates per-block rules for block-entry templates: required
    /// names, unique names within one file, and fixed-allocation string limits.
    /// Type-scoped rules such as RequiredWhen are evaluated per block.</summary>
    private static void CheckBlockEntries(
        FormatTemplate template, List<FaBlockToken> allBlocks, List<FaBlockToken> selectedBlocks,
        FaBlockToken? targetBlock, List<ValidationIssue> issues, System.Text.Encoding encoding)
    {
        var scalarFields = template.Fields.Where(f => f.IsScalar).ToList();
        foreach (var block in selectedBlocks)
        {
            string label = BlockLabel(allBlocks, block);
            foreach (var field in scalarFields)
            {
                var token = LastValue(block.Children, field.Field);
                if (field.MaxLength.HasValue)
                {
                    // Every occurrence is copied into the fixed buffer, not only the last.
                    foreach (var occurrence in block.Children.OfType<FaKeyValueToken>()
                                 .Where(kv => kv.Key.Equals(field.Field, StringComparison.OrdinalIgnoreCase)))
                    {
                        if (MbchValidator.LengthIssue($"{label}:{field.Field}", occurrence.Value, field,
                                encoding, occurrence.IsValueQuoted)
                                is { IsError: true } lengthIssue && !issues.Contains(lengthIssue))
                        {
                            issues.Add(lengthIssue);
                        }
                    }
                }

                bool required = (field.Required ||
                    (field.RequiredWhen != null && ConditionMet(block.Children, field.RequiredWhen))) &&
                    (field.OptionalWhen == null || !ConditionMet(block.Children, field.OptionalWhen));
                if (required && IsBlank(token))
                {
                    AddBlocking(issues, label, field.Field, $"'{field.Field}' is required but is blank or missing.");
                }
            }
        }

        foreach (var field in scalarFields.Where(f => f.Unique))
        {
            var values = allBlocks.Where(block =>
                    field.UniqueIgnoreWhen == null || !ConditionMet(block.Children, field.UniqueIgnoreWhen))
                .Select(block => (
                    Block: block,
                    Index: allBlocks.IndexOf(block),
                    Value: LastValue(block.Children, field.Field)?.Value.Trim()))
                .Where(item => !string.IsNullOrWhiteSpace(item.Value))
                .ToList();

            foreach (var duplicate in values
                         .GroupBy(item => item.Value!, StringComparer.OrdinalIgnoreCase)
                         .Where(group => group.Count() > 1))
            {
                foreach (var item in duplicate)
                {
                    if (targetBlock != null && !ReferenceEquals(item.Block, targetBlock))
                    {
                        continue;
                    }

                    string label = item.Block.Key.Length > 0 ? item.Block.Key : $"block {item.Index + 1}";
                    AddBlocking(issues, label, field.Field,
                        $"'{field.Field}' value '{item.Value}' is duplicated within this file; names must be unique.");
                }
            }
        }
    }

    private static string BlockLabel(List<FaBlockToken> allBlocks, FaBlockToken block)
    {
        if (block.Key.Length > 0)
        {
            return block.Key;
        }

        int index = allBlocks.IndexOf(block);
        return index >= 0 ? $"block {index + 1}" : "block";
    }

    private static bool ConditionMet(IReadOnlyList<FaToken> scope, FieldVisibilityCondition condition)
    {
        string current = LastValue(scope, condition.Field)?.Value ?? string.Empty;
        if (condition.NotEmpty && current.Trim().Length == 0)
        {
            return false;
        }

        if (condition.Empty && current.Trim().Length > 0)
        {
            return false;
        }

        if (condition.Equal != null &&
            !current.Equals(condition.Equal, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (condition.OneOf is { Count: > 0 } &&
            condition.OneOf.All(v => !v.Equals(current, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return true;
    }

    private static void CheckRequired(
        IReadOnlyList<FaToken> scope, List<FieldTemplate> fields, string? block, List<ValidationIssue> issues)
    {
        foreach (var field in RequiredFields(fields))
        {
            if (field.AllowBlank)
                CheckPresent(scope, field.Field, block, "It can be blank (\"\"), but it must be there.", issues);
            else if (IsBlank(FirstValue(scope, field.Field)))
                Add(issues, block, field.Field, $"'{field.Field}' is required but is blank or missing.");
        }
    }

    /// <summary>For keys the game only requires to exist. Its value reader finds a quoted
    /// blank, but reads past an unquoted one into the next line.</summary>
    private static void CheckPresent(
        IReadOnlyList<FaToken> scope, string key, string? block, string help, List<ValidationIssue> issues)
    {
        var token = FirstValue(scope, key);
        if (token == null)
            Add(issues, block, key, $"The '{key}' line is missing. {help}");
        else if (IsBlank(token) && !token.IsValueQuoted)
            AddBlocking(issues, block, key,
                $"'{key}' has no value, so the game would read the next line instead. Use \"\" to leave it blank.");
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
                CheckPresent(classInfo, key, "ClassInfo",
                    $"'{skill}' needs it. Add it, or delete the '{skill}' line in the raw text.", issues);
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

    /// <summary>The weapon loader raises a fatal error for an attack without a known name or brace,
    /// and never returns when it reaches the end of the file inside a block.</summary>
    private static void CheckAttacks(FormatTemplate template, List<FaBlockToken> allBlocks,
        IEnumerable<FaBlockToken> weapons, List<ValidationIssue> issues)
    {
        var attacks = TemplateBlocks.NamedBlocks(template.Fields).ToList();
        string names = string.Join(", ", attacks.Select(a => $"'{a.HeaderValue}'"));
        foreach (var weapon in weapons)
        {
            string label = BlockLabel(allBlocks, weapon);
            if (!weapon.IsClosed)
                Add(issues, null, label, $"'{label}' has no closing brace.");

            foreach (var token in weapon.Children)
            {
                if (token is FaBlockToken block && TemplateBlocks.IsNamedBlockKey(attacks, block.Key) &&
                    !attacks.Any(a => TemplateBlocks.IsBlockOf(block, a)))
                {
                    Add(issues, label, $"{block.Key} {block.HeaderValue}".TrimEnd(), block.HeaderValue.Length == 0
                        ? $"'{block.Key}' has no attack name. Use one of {names}."
                        : $"'{block.HeaderValue}' is not an attack. Use one of {names}.");
                }
                else if (token is FaKeyValueToken { Value.Length: > 0 } pair && TemplateBlocks.IsNamedBlockKey(attacks, pair.Key))
                {
                    Add(issues, label, $"{pair.Key} {pair.Value}",
                        $"'{pair.Key} {pair.Value}' must be followed by '{{', with a space or line break before it.");
                }
                else if (token is FaKeyValueToken { Value.Length: 0 } bare && TemplateBlocks.IsNamedBlockKey(attacks, bare.Key) &&
                         !TemplateBlocks.HasNameBelow(weapon.Children, bare, attacks))
                {
                    Add(issues, label, bare.Key,
                        $"'{bare.Key}' must be followed by {names} and then '{{', with a space or line break before it.");
                }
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
