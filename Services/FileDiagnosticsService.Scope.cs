using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

public static partial class FileDiagnosticsService
{
    private static void ScanScope(
        List<FaToken> scope, string? blockKey, string blockLabel,
        List<FieldTemplate> fields, FormatTemplate template, EnumDataService enums,
        List<DiagnosticIssue> issues, FaBlockToken? targetBlock, bool scopeIsEntryFields = false,
        FaBlockToken? layoutBlock = null, Encoding? encoding = null)
    {
        string candidateScope = targetBlock?.IsAnonymous == true || (targetBlock != null && template.RepeatedBlocks != null)
            ? blockLabel : blockKey ?? "(top level)";
        if (template.RepeatedBlocks is { } repeated)
            ScanOrderedBlocks(scope, blockLabel, fields, repeated, template, enums, issues, targetBlock, encoding);
        foreach (var group in fields.Where(f => f.Type == "anonymousBlocks"))
        {
            int number = 0;
            foreach (var child in scope.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
            {
                ScanScope(child.Children, child.Key, $"{blockLabel} / {group.Field} {++number}",
                    group.Fields, template, enums, issues, child, encoding: encoding);
            }
        }

        foreach (var named in TemplateBlocks.NamedBlocks(fields))
        {
            string name = $"{named.BlockName ?? named.Field} {named.HeaderValue}";
            var children = scope.OfType<FaBlockToken>().Where(b => TemplateBlocks.IsBlockOf(b, named)).ToList();
            if (children.Count > 1)
            {
                issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{blockLabel} / {name}",
                    $"'{name}' appears {children.Count} times. The game applies them in order, and the form shows only the last. " +
                    "Merge them in Raw.", DiagnosticCodes.DuplicateBlock, null, DiagnosticFixKind.None, blockKey, null, null, targetBlock));
            }

            foreach (var child in children)
            {
                ScanScope(child.Children, name, $"{blockLabel} / {name}", named.Fields, template, enums, issues, child, encoding: encoding);
            }
        }

        FieldTemplate? ResolveField(string key) =>
            fields.FirstOrDefault(f => f.Matches(key) &&
                                       f.IsScalar)
            ?? (scopeIsEntryFields || fields == template.Fields ? MbchValidator.FindField(template, key) : null);

        bool IsKey(string key) => ResolveField(key) != null;
        var strayText = LineLayout.FindStrayText(scope, template, IsKey);
        var ignored = strayText.Values.SelectMany(t => t).ToHashSet();
        foreach (var token in strayText.Keys.Where(t => !ignored.Contains(t)))
        {
            issues.Add(LineLayout.StrayTextIssue(token, candidateScope, blockKey, targetBlock));
        }

        LineLayout.CheckScope(scope, candidateScope, blockKey, targetBlock ?? layoutBlock, template, IsKey, ignored, issues);

        // Duplicated keys inside the same block. Repeated-key fields are legal
        // (.npc weapon / saberStyle); block-entry files commonly override an
        // earlier line, so report those as warnings instead of hard errors.
        foreach (var duplicate in scope.OfType<FaKeyValueToken>().Where(k => !ignored.Contains(k))
                     .GroupBy(k => ResolveField(k.Key)?.Field ?? k.Key, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            var repeatedField = ResolveField(duplicate.Key);
            // The game adds the entries of all lists together.
            if (repeatedField?.Repeated == true || repeatedField?.PerOccurrence == true || repeatedField?.Type == "list" ||
                (repeatedField == null && (template.PartialFields || template.Fields.Any(f => f.Type == "anonymousBlocks"))))
            {
                continue;
            }

            bool lastWins = repeatedField == null ? template.LastValueWins : template.LastValueWinsFor(repeatedField);
            issues.Add(new DiagnosticIssue(
                template.LastValueWins ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                $"{candidateScope} / {duplicate.Key}",
                repeatedField?.SpaceSeparated == true
                    ? $"Key '{duplicate.Key}' appears {duplicate.Count()} times. The game combines the flags of all lines, and the form shows only the last. Merge them in Raw."
                    : $"Key '{duplicate.Key}' appears {duplicate.Count()} times - the game uses the {(lastWins ? "last" : "first")} occurrence.",
                DiagnosticCodes.DuplicateKey, null,
                // The fix looks for one spelling.
                repeatedField?.SpaceSeparated == true || duplicate.Select(k => k.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1
                    ? DiagnosticFixKind.None : DiagnosticFixKind.RemoveDuplicateKey,
                BlockKey: blockKey,
                Key: duplicate.Key,
                CanonicalValue: null,
                TargetBlock: targetBlock,
                LastValueWins: lastWins));
        }

        var leadingKeys = fields.Where(f => f.Leading).Select(f => f.Field).ToList();
        if (leadingKeys.Count > 0)
        {
            var pairs = scope.OfType<FaKeyValueToken>().ToList();
            bool IsLeading(FaKeyValueToken kv) => leadingKeys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase);
            if (pairs.FirstOrDefault(IsLeading) is { } late && !IsLeading(pairs[0]))
            {
                issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {late.Key}",
                    $"'{late.Key}' must be the first key in its block. Move the line up in Raw.",
                    DiagnosticCodes.LeadingKeyNotFirst, null, DiagnosticFixKind.None, blockKey, late.Key, null, targetBlock));
            }
        }

        var knownKeys = fields.Where(f => f.IsScalar)
            .SelectMany(f => (f.Aliases ?? []).Prepend(f.Field)).ToList();

        foreach (var kv in scope.OfType<FaKeyValueToken>().Where(k => !ignored.Contains(k)))
        {
            // Search the passed field list first (blockList/block scopes carry
            // their own child fields), then the template's named/dynamic fields.
            var field = ResolveField(kv.Key);
            if (field == null && TemplateBlocks.IsNamedBlockKey(fields, kv.Key))
            {
                // The load check reports a missing name or block.
                if (TemplateBlocks.HasNameBelow(scope, kv, fields))
                {
                    issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {kv.Key}",
                        $"Put the name on the same line as '{kv.Key}'. The form cannot show it otherwise.",
                        DiagnosticCodes.NamedBlockNameSeparateLine, null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock));
                }

                continue;
            }

            if (field == null)
            {
                if (template.PartialFields) continue;
                if (template.Fields.Any(f => f.Type == "anonymousBlocks"))
                {
                    issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {kv.Key}",
                        $"Unrecognized directive '{kv.Key}' is preserved. Edit it in Raw.",
                        DiagnosticCodes.UnknownDirective, null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock));
                    continue;
                }
                string? suggestion = FindClosest(kv.Key, knownKeys);
                if (suggestion != null)
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Error,
                        $"{candidateScope} / {kv.Key}",
                        $"Unknown key '{kv.Key}' - did you mean '{suggestion}'?",
                        DiagnosticCodes.UnknownKey, suggestion,
                        DiagnosticFixKind.RenameKey,
                        BlockKey: blockKey,
                        Key: kv.Key,
                        CanonicalValue: null,
                        TargetBlock: targetBlock));
                }
                else
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Warning,
                        $"{candidateScope} / {kv.Key}",
                        $"Unknown key '{kv.Key}' is not part of the template (the game ignores it).",
                        DiagnosticCodes.UnknownKey, null,
                        DiagnosticFixKind.RemoveKey,
                        BlockKey: blockKey,
                        Key: kv.Key,
                        CanonicalValue: null,
                        TargetBlock: targetBlock));
                }

                continue;
            }

            // Only the paired-value parsers are known to read on past a line break.
            if (!template.IsBlockEntries && kv.Value.Length == 0 && !kv.IsValueQuoted)
            {
                issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {kv.Key}",
                    BlankMessage(kv.Key), DiagnosticCodes.BlankValue, null, DiagnosticFixKind.RemoveKey, blockKey, kv.Key, null, targetBlock,
                    Token: kv));
                continue;
            }

            // Only the paired-value parsers are known to look for comments inside quotes.
            if (!template.IsBlockEntries && template.RepeatedBlocks == null)
            {
                CheckQuotedComment(kv, candidateScope, blockKey, targetBlock, issues);
            }

            string? value = LineLayout.CheckValue(
                kv, field, candidateScope, blockKey, targetBlock, template, IsKey,
                text => MbchValidator.ValidateValue(kv.Key, text, field, enums, false, encoding) is not { IsError: true }, issues);
            if (value == null)
            {
                continue;
            }

            // An argument list can contain individually quoted paths, e.g. animMap frames.
            if (field.Type == "directive" && !kv.IsValueQuoted && field.Regex == null) continue;
            var valueIssues = MbchValidator.ValidateValues(kv.Key, value, field, enums, kv.IsValueQuoted, encoding);
            if (valueIssues.Count == 0) continue;
            // A warning (for example a flag count limit) must not hide later errors.
            string? canonical = field.PerOccurrence || value != kv.Value
                ? null : BuildCanonicalFullValue(kv.Value, field, enums);
            foreach (var valueIssue in valueIssues.Distinct())
            {
                // LoadErrorCheck reports the overflow of every occurrence of an entry
                // field as a major issue; avoid a duplicate.
                if (valueIssue.IsMajor && field.MaxLength.HasValue && scopeIsEntryFields && fields.Contains(field))
                {
                    continue;
                }

                issues.Add(new DiagnosticIssue(
                    valueIssue.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                    $"{candidateScope} / {kv.Key}",
                    valueIssue.Message,
                    valueIssue.Code,
                    canonical,
                    canonical != null ? DiagnosticFixKind.ApplyCanonicalValue : DiagnosticFixKind.None,
                    BlockKey: blockKey,
                    Key: kv.Key,
                    CanonicalValue: canonical,
                    TargetBlock: targetBlock,
                    Token: kv));
            }
        }

        if (!ReferenceEquals(fields, template.Fields))
        {
            foreach (var nested in fields.Where(f => f.Type == "blockList"))
            {
                var children = TemplateBlocks.FindInScope(scope, nested);
                CheckNumbering(children, nested, $"{blockLabel} / {nested.BlockName ?? nested.Field}", issues);
                foreach (var child in children)
                {
                    ScanScope(child.Children, child.Key, $"{blockLabel} / {child.Key}",
                        nested.Fields, template, enums, issues, child, encoding: encoding);
                }
            }
        }
    }

    /// <summary>Checks a format of ordered blocks (.efx) that may hold single blocks and lists.</summary>
    private static void ScanOrderedBlocks(
        List<FaToken> scope, string blockLabel, List<FieldTemplate> fields, FieldTemplate repeated,
        FormatTemplate template, EnumDataService enums, List<DiagnosticIssue> issues, FaBlockToken? owner,
        Encoding? encoding = null)
    {
        bool root = owner == null;
        void Add(DiagnosticSeverity severity, string message, string code, string? key = null, string? location = null) =>
            issues.Add(new DiagnosticIssue(severity, location ?? (key == null ? blockLabel : $"{blockLabel} / {key}"), message, code, null,
                DiagnosticFixKind.None, owner?.Key, key, null, owner));

        if (root)
        {
            int count = 0;
            foreach (var (block, label) in TemplateBlocks.Repeated(scope, repeated))
            {
                count++;
                ScanScope(block.Children, block.Key, label, repeated.Fields, template, enums, issues, block, encoding: encoding);
            }

            if (repeated.MaxBlocks is int max && count > max)
                Add(DiagnosticSeverity.Warning, $"The game keeps only the first {max} of {count} blocks.", DiagnosticCodes.TooManyBlocks);
        }

        var singles = root ? [] : TemplateBlocks.ChildBlocks(fields).ToList();
        foreach (var single in singles)
        {
            var found = scope.OfType<FaBlockToken>().Where(b => TemplateBlocks.IsBlockOf(b, single)).ToList();
            if (found.Count > 1)
                Add(DiagnosticSeverity.Warning, $"'{found[^1].Key}' appears {found.Count} times. The game applies them in order, " +
                    "and the form shows only the last. Merge them in Raw.", DiagnosticCodes.DuplicateBlock, found[^1].Key);
            foreach (var child in found)
                ScanScope(child.Children, child.Key, $"{blockLabel} / {child.Key}", single.Fields, template, enums, issues, child, encoding: encoding);
        }

        foreach (var token in scope)
        {
            switch (token)
            {
                case FaBlockToken block when root ? TemplateBlocks.RepeatedName(block, repeated) == null
                    : !singles.Any(s => TemplateBlocks.IsBlockOf(block, s)):
                    // Shipped effects contain blocks that only other loaders read.
                    Add(DiagnosticSeverity.Information,
                        $"The form does not know the block '{block.Key}'. It is kept. Edit it in Raw.", DiagnosticCodes.UnknownBlock, block.Key);
                    break;
                case FaListToken list when !fields.Any(f => f.Type == "list" && f.Matches(list.Key)):
                    Add(DiagnosticSeverity.Warning, $"'{list.Key}' does not take a list.", DiagnosticCodes.ListNotExpected, list.Key);
                    break;
                case FaListToken list when !list.Items.Any():
                    Add(DiagnosticSeverity.Warning, $"The list '{list.Key}' is empty.", DiagnosticCodes.EmptyList, list.Key);
                    break;
                // The caller of the root scan reports unknown text there.
                case FaUnknownToken when !root:
                    Add(DiagnosticSeverity.Error, "The game cannot read this text, for example a list without ']'. Fix it in Raw.", DiagnosticCodes.UnknownText);
                    break;
            }
        }
    }
}
