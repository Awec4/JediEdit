using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Services;

public static partial class FileDiagnosticsService
{
    private static void ScanScope(
        List<FaToken> scope, string? blockKey, string blockLabel,
        List<FieldTemplate> fields, FormatTemplate template, EnumDataService enums,
        List<DiagnosticIssue> issues, FaBlockToken? targetBlock, bool scopeIsEntryFields = false,
        FaBlockToken? layoutBlock = null)
    {
        string candidateScope = targetBlock?.IsAnonymous == true ? blockLabel : blockKey ?? "(top level)";
        foreach (var group in fields.Where(f => f.Type == "anonymousBlocks"))
        {
            int number = 0;
            foreach (var child in scope.OfType<FaBlockToken>().Where(b => b.IsAnonymous))
            {
                ScanScope(child.Children, child.Key, $"{blockLabel} / {group.Field} {++number}",
                    group.Fields, template, enums, issues, child);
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
                    "Merge them in Raw.", null, DiagnosticFixKind.None, blockKey, null, null, targetBlock));
            }

            foreach (var child in children)
            {
                ScanScope(child.Children, name, $"{blockLabel} / {name}", named.Fields, template, enums, issues, child);
            }
        }

        FieldTemplate? ResolveField(string key) =>
            fields.FirstOrDefault(f => f.Field.Equals(key, StringComparison.OrdinalIgnoreCase) &&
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
                     .GroupBy(k => k.Key, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            var repeatedField = ResolveField(duplicate.Key);
            if (repeatedField?.Repeated == true || repeatedField?.PerOccurrence == true ||
                (repeatedField == null && template.Fields.Any(f => f.Type == "anonymousBlocks")))
            {
                continue;
            }

            issues.Add(new DiagnosticIssue(
                template.IsBlockEntries ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                $"{candidateScope} / {duplicate.Key}",
                $"Key '{duplicate.Key}' appears {duplicate.Count()} times - the game uses the {(template.LastValueWins ? "last" : "first")} occurrence.",
                null,
                DiagnosticFixKind.RemoveDuplicateKey,
                BlockKey: blockKey,
                Key: duplicate.Key,
                CanonicalValue: null,
                TargetBlock: targetBlock,
                LastValueWins: template.LastValueWins));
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
                    null, DiagnosticFixKind.None, blockKey, late.Key, null, targetBlock));
            }
        }

        var knownKeys = fields.Where(f => f.IsScalar)
            .Select(f => f.Field).ToList();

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
                        null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock));
                }

                continue;
            }

            if (field == null)
            {
                if (template.Fields.Any(f => f.Type == "anonymousBlocks"))
                {
                    issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{candidateScope} / {kv.Key}",
                        $"Unrecognized directive '{kv.Key}' is preserved. Edit it in Raw.",
                        null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock));
                    continue;
                }
                string? suggestion = FindClosest(kv.Key, knownKeys);
                if (suggestion != null)
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Error,
                        $"{candidateScope} / {kv.Key}",
                        $"Unknown key '{kv.Key}' - did you mean '{suggestion}'?",
                        suggestion,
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
                        null,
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
                    BlankMessage(kv.Key), null, DiagnosticFixKind.RemoveKey, blockKey, kv.Key, null, targetBlock,
                    Token: kv));
                continue;
            }

            // Only the paired-value parsers are known to look for comments inside quotes.
            if (!template.IsBlockEntries)
            {
                CheckQuotedComment(kv, candidateScope, blockKey, targetBlock, issues);
            }

            string? value = LineLayout.CheckValue(
                kv, field, candidateScope, blockKey, targetBlock, template, IsKey,
                text => MbchValidator.ValidateValue(kv.Key, text, field, enums, false) is not { IsError: true }, issues);
            if (value == null)
            {
                continue;
            }

            // An argument list can contain individually quoted paths, e.g. animMap frames.
            if (field.Type == "directive" && !kv.IsValueQuoted && field.Regex == null) continue;
            var valueIssue = MbchValidator.ValidateValue(kv.Key, value, field, enums, kv.IsValueQuoted);
            if (valueIssue != null)
            {
                // LoadErrorCheck reports the overflow of every occurrence of an entry
                // field as a major issue; avoid a duplicate.
                if (valueIssue.IsMajor && field.MaxLength.HasValue && scopeIsEntryFields && fields.Contains(field))
                {
                    continue;
                }

                // Key-based fixes cannot address one specific occurrence.
                string? canonical = field.PerOccurrence || value != kv.Value
                    ? null : BuildCanonicalFullValue(kv.Value, field, enums);
                issues.Add(new DiagnosticIssue(
                    valueIssue.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                    $"{candidateScope} / {kv.Key}",
                    valueIssue.Message,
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
                        nested.Fields, template, enums, issues, child);
                }
            }
        }
    }
}
