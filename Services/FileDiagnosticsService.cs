using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public enum DiagnosticSeverity
{
    Warning,
    Error,
    Information
}

public enum DiagnosticFixKind
{
    None,
    RenameKey,
    RemoveKey,
    RemoveDuplicateKey,
    RemoveDuplicateBlock,
    ApplyCanonicalValue,
    SplitLines,
    SeparateComment
}

/// <summary>One detected problem in a file (M9). Fix actions operate on the
/// FaDocument so round-trip invariants hold; nothing is fixed automatically.</summary>
public sealed record DiagnosticIssue(
    DiagnosticSeverity Severity,
    string Location,
    string Message,
    string Code,
    string? Suggestion,
    DiagnosticFixKind FixKind,
    string? BlockKey,
    string? Key,
    string? CanonicalValue,
    FaBlockToken? TargetBlock = null,
    bool IsMajor = false,
    FaKeyValueToken? Token = null,
    bool LastValueWins = false,
    IReadOnlyCollection<string>? SharedLineKeys = null,
    GameEntry? Related = null,
    int? SourceOffset = null);

/// <summary>
/// Detects broken files (M9): unknown/misspelled keys, duplicated keys, duplicate
/// block names, and value mismatches - each with a suggested, explicit fix.
/// </summary>
public static partial class FileDiagnosticsService
{
    public static IReadOnlyList<DiagnosticIssue> Scan(
        FaDocument document, FormatTemplate template, EnumDataService enums,
        FaBlockToken? targetBlock = null) => Scan(document, template, enums, targetBlock, null);

    internal static IReadOnlyList<DiagnosticIssue> Scan(FaDocument document, FormatTemplate template,
        EnumDataService enums, FaBlockToken? targetBlock, LoadErrorCheck.BlockIndex? index)
    {
        var issues = new List<DiagnosticIssue>();

        if (document.Encoding is UnicodeEncoding)
        {
            issues.Add(new DiagnosticIssue(
                DiagnosticSeverity.Warning,
                "(file)",
                "This file is UTF-16, which the game probably cannot read. Convert it to Windows-1252 or UTF-8 in another editor.",
                DiagnosticCodes.Utf16File,
                null,
                DiagnosticFixKind.None,
                BlockKey: null,
                Key: null,
                CanonicalValue: null));
        }

        if (template.IsBlockEntries)
        {
            index ??= new(document, template);
            var blocks = index.Blocks;
            if (targetBlock == null)
            {
                foreach (var duplicate in blocks.Where(b => b.Key.Length > 0)
                             .GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
                             .Where(g => g.Count() > 1))
                {
                    issues.Add(new DiagnosticIssue(
                        DiagnosticSeverity.Warning,
                        "(file)",
                        $"Block '{duplicate.Key}' is defined {duplicate.Count()} times - remove duplicates unless intentional.",
                        DiagnosticCodes.DuplicateBlock,
                        null,
                        DiagnosticFixKind.RemoveDuplicateBlock,
                        BlockKey: null,
                        Key: duplicate.Key,
                        CanonicalValue: null));
                }
            }

            foreach (var block in index.SelectBlocks(targetBlock))
            {
                string label = index.Label(block);
                ScanScope(block.Children, block.Key, label, template.Fields, template, enums,
                    issues, block, scopeIsEntryFields: true, encoding: document.Encoding);
                if (template.Format.Equals("itm", StringComparison.OrdinalIgnoreCase))
                    issues.AddRange(WeaponItems.ScanItem(block, label, enums));
            }
        }
        else
        {
            var headerBlock = template.IsTopLevel ? null : document.FindBlock(template.HeaderBlock!);
            List<FaToken>? headerScope = template.IsTopLevel ? document.Tokens : headerBlock?.Children;
            if (headerScope != null)
            {
                string headerLabel = template.IsTopLevel ? "(top level)" : template.HeaderBlock!;
                ScanScope(headerScope, template.IsTopLevel ? null : template.HeaderBlock, headerLabel,
                    template.Fields, template, enums, issues, null, layoutBlock: headerBlock, encoding: document.Encoding);
            }

            if (!template.IsTopLevel)
            {
                // The class description sits outside the header block.
                foreach (var kv in document.Tokens.OfType<FaKeyValueToken>()
                             .Where(kv => MbchValidator.FindField(template, kv.Key) != null))
                {
                    CheckQuotedComment(kv, "(top level)", null, null, issues);
                }

                CheckTopLevelLayout(document, template, enums, issues);
            }
        }

        foreach (var blockField in template.Fields.Where(f => f.Type is "block" or "classList"))
        {
            string blockName = blockField.BlockName ?? blockField.Field;
            foreach (var block in document.Tokens.OfType<FaBlockToken>()
                         .Where(b => b.Key.Equals(blockName, StringComparison.OrdinalIgnoreCase)))
            {
                ScanScope(block.Children, block.Key, block.Key, blockField.Fields, template, enums, issues, block, encoding: document.Encoding);
            }
        }

        foreach (var blockList in template.Fields.Where(f => f.Type == "blockList"))
        {
            string listName = blockList.BlockName ?? blockList.Field;
            var blocks = TemplateBlocks.Find(document, blockList);

            foreach (var duplicate in blocks.GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() > 1))
            {
                issues.Add(new DiagnosticIssue(
                    DiagnosticSeverity.Error,
                    listName,
                    $"Block '{duplicate.Key}' is defined {duplicate.Count()} times - the game reads only the first.",
                    DiagnosticCodes.DuplicateBlock,
                    null,
                    DiagnosticFixKind.RemoveDuplicateBlock,
                    BlockKey: null,
                    Key: duplicate.Key,
                    CanonicalValue: null));
            }

            CheckNumbering(blocks, blockList, listName, issues);

            foreach (var block in blocks)
            {
                ScanScope(block.Children, block.Key, block.Key, blockList.Fields, template, enums, issues, block, encoding: document.Encoding);
            }
        }

        LineLayout.CheckBlockHeaders(document, template, issues);

        int unknownCount = index?.UnknownCount ?? document.Tokens.OfType<FaUnknownToken>().Count();
        for (int i = 0; i < unknownCount; i++)
        {
            issues.Add(new DiagnosticIssue(
                DiagnosticSeverity.Warning,
                "(top level)",
                "Unrecognized text is preserved verbatim and is ignored by the game parser.",
                DiagnosticCodes.UnknownText,
                null,
                DiagnosticFixKind.None,
                BlockKey: null,
                Key: null,
                CanonicalValue: null));
        }

        // File size limits only apply to whole-file formats. Serializing here for every
        // block of a large file would make scanning it quadratic.
        string serialized = template.IsBlockEntries ? string.Empty : document.Serialize();
        foreach (var issue in MbchValidator.CheckFileLimits(
                     template, document, serialized, enums, targetBlock, index))
        {
            // The layout check reports a brace that touches this value, with a fix. The load check
            // has at most one issue per block and key.
            if (issue.IsMajor && issues.Any(i => i.IsMajor && i.FixKind == DiagnosticFixKind.SplitLines &&
                    issue.Field.Equals($"{i.BlockKey}:{i.Key}", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            issues.Add(new DiagnosticIssue(
                issue.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
                issue.Field, issue.Message, issue.Code, null, DiagnosticFixKind.None, null, null, null, IsMajor: issue.IsMajor));
        }

        // The load check already explains some blank keys in more detail.
        var major = issues.Where(i => i.IsMajor).Select(i => i.Location).ToHashSet(StringComparer.OrdinalIgnoreCase);
        issues.RemoveAll(i => i.Message == BlankMessage(i.Key) &&
                              major.Contains(i.BlockKey == null ? i.Key! : $"{i.BlockKey}:{i.Key}"));

        return issues;
    }

    /// <summary>Checks the layout of fields outside the header block, such as the class description.
    /// Names of header fields mean nothing to the game there.</summary>
    private static void CheckTopLevelLayout(
        FaDocument document, FormatTemplate template, EnumDataService enums, List<DiagnosticIssue> issues)
    {
        const string location = "(top level)";
        FieldTemplate? FieldFor(string key) => template.Fields.FirstOrDefault(f =>
            f.Type == "multilineString" && f.Field.Equals(key, StringComparison.OrdinalIgnoreCase));
        bool IsKey(string key) => FieldFor(key) != null;

        var stray = LineLayout.FindStrayText(document.Tokens, template, IsKey);
        var ignored = stray.Values.SelectMany(t => t).ToHashSet();
        foreach (var token in stray.Keys.Where(t => IsKey(t.Key) && !ignored.Contains(t)))
        {
            issues.Add(LineLayout.StrayTextIssue(token, location, null, null));
        }

        foreach (var duplicate in document.Tokens.OfType<FaKeyValueToken>()
                     .Where(t => IsKey(t.Key) && !ignored.Contains(t))
                     .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{location} / {duplicate.Key}",
                $"Key '{duplicate.Key}' appears {duplicate.Count()} times - the game uses the first occurrence.",
                DiagnosticCodes.DuplicateKey, null, DiagnosticFixKind.RemoveDuplicateKey, null, duplicate.Key, null));
        }

        LineLayout.CheckScope(document.Tokens, location, null, null, template, IsKey, ignored, issues);
        foreach (var token in document.Tokens.OfType<FaKeyValueToken>().Where(t => !ignored.Contains(t)))
        {
            if (FieldFor(token.Key) is { } field)
            {
                LineLayout.CheckValue(token, field, location, null, null, template, IsKey,
                    text => MbchValidator.ValidateValue(token.Key, text, field, enums, false, document.Encoding) is not { IsError: true }, issues);
            }
        }
    }

    private static void CheckQuotedComment(
        FaKeyValueToken kv, string scope, string? blockKey, FaBlockToken? targetBlock, List<DiagnosticIssue> issues)
    {
        if (kv.IsValueQuoted && kv.Value.Contains("//"))
        {
            issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning, $"{scope} / {kv.Key}",
                "The game treats '//' as a comment even inside quotes, so it cuts the value off there.",
                DiagnosticCodes.QuotedCommentCut, null, DiagnosticFixKind.None, blockKey, kv.Key, null, targetBlock, Token: kv));
        }
    }

    private static string BlankMessage(string? key) =>
        $"'{key}' has no value, so the game reads the next text in the file as its value. " +
        "Enter a value or remove the key.";

    /// <summary>Reports numbered blocks that the game never reaches because it counts up
    /// from the first number and stops at the first missing one.</summary>
    private static void CheckNumbering(
        List<FaBlockToken> blocks, FieldTemplate list, string location, List<DiagnosticIssue> issues)
    {
        // Subclass blocks are numbered by class slot, so gaps are normal there.
        if (list.BlockNamesFrom != null || list.HideInForm || list.Numbering == "sparse")
        {
            return;
        }

        int missing = TemplateBlocks.FirstFreeNumber(blocks, list);
        var skipped = blocks.Where(b => TemplateBlocks.NumberOf(b, list) is { } n &&
                                        (n > missing || n < list.StartIndex))
            .Select(b => $"'{b.Key}'").ToList();
        if (skipped.Count == 0)
        {
            return;
        }

        string prefix = list.BlockName ?? list.Field;
        issues.Add(new DiagnosticIssue(
            DiagnosticSeverity.Warning,
            location,
            $"The game counts up from '{prefix}{list.StartIndex}' and stops at the first missing number. " +
            $"'{prefix}{missing}' is missing, so it skips {string.Join(", ", skipped)}.",
            DiagnosticCodes.NumberingGap, null, DiagnosticFixKind.None, BlockKey: null, Key: null, CanonicalValue: null));
    }
}
