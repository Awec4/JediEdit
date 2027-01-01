using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace JediEdit.Services;

internal sealed record McpEdit(string Block, int Occurrence, string Field, string OldValue, string NewValue);

internal sealed partial class McpTools
{
    private readonly ReferenceIndex _references = new(templates);

    private static string Reason(McpCatalog.Item item)
    {
        if (item.Copies is not { } copies) return "Only copy";
        copies[0].Member.PriorityAgainst((item.Winner ? copies[1] : item).Member, out string reason);
        return reason;
    }

    // ProfileLoader messages can include absolute paths from I/O exceptions.
    private static IEnumerable<string> Failures(McpCatalog catalog) =>
        catalog.Failures.Take(10).Select(f =>
        {
            string source = f.Split(": ", 2)[0];
            var member = catalog.Items.FirstOrDefault(i => i.File is { IsUnavailable: true } &&
                i.Member.Archived && f.StartsWith($"{source}: {i.Member.Name}: ", StringComparison.Ordinal));
            return member == null ? $"{source} could not be loaded"
                : $"{source}: {member.Member.GamePath} could not be loaded";
        });

    [McpServerTool(Name = "find_references", ReadOnly = true)]
    [Description("Find references to entries in a search result, including shadowed sources. Page with offset and limit (1-100).")]
    public async Task<string> FindReferences(int id, int offset = 0, int limit = 30, CancellationToken cancellation = default)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new McpException("Use offset >= 0 and limit 1-100.");
        var catalog = _catalog.Value;
        if (catalog.Resolve(id).File is not { IsUnavailable: false, IsTextContent: true } file)
            throw new McpException("Choose a loaded text result.");
        string game = settings.Kind.TemplateId();
        List<GameEntry> entries = templates.FindForFile(file.EntryPath, settings.Kind)?.IsBlockEntries == true
            ? GameEntry.ForBlocks(file, includeEmpty: true, includeAnonymous: true) : [new GameEntry(file)];
        var targets = entries.SelectMany(e => AssetReferences.To(e, game)).Distinct().ToList();
        var sources = catalog.Items.Where(i => i.File is { IsUnavailable: false, IsTextContent: true } f &&
            ReferenceIndex.IsScannable(f, templates.FindForFile(f.EntryPath, settings.Kind))).ToDictionary(i => i.File!);
        var found = await _references.FindAsync(sources.Keys, targets, game, cancellation);
        return JsonSerializer.Serialize(new
        {
            Searched = targets.Count == 0 ? [] : sources.Keys.Select(f => f.Extension).Distinct().Order().ToArray(),
            FailureCount = catalog.Failures.Count, Failures = Failures(catalog),
            More = found.Count - offset > limit,
            Matches = found.Skip(offset).Take(limit).Select(hit =>
            {
                var source = sources[hit.File];
                return new { id = source.Id, source.Member.GamePath, Source = Path.GetFileName(source.Member.Source),
                    source.Winner, hit.Found.BlockIndex, Field = hit.Found.Location };
            })
        });
    }

    private static string Hash(GameFile file) => Convert.ToHexString(SHA256.HashData(file.RawBytes));

    [McpServerTool(Name = "preview_edits", ReadOnly = true)]
    [Description("Preview 1-128 existing field replacements using preview_asset ContentHash. Block is a block name, Occurrence is zero-based in document order. Use empty Block and 0 for root fields. Returns full UTF-8 text up to 16384 characters. Writes nothing.")]
    public string PreviewEdits(int id, string contentHash, McpEdit[] edits)
    {
        var item = _catalog.Value.Resolve(id);
        if (item.File is not { IsUnavailable: false, IsTextContent: true } file ||
            file.BomLength != 0 || (file.Encoding.CodePage != Encoding.UTF8.CodePage && !Ascii.IsValid(file.RawBytes)))
            throw new McpException("Choose loaded UTF-8 text without a BOM.");
        try
        {
            item.Member.Stamp.Verify(item.Member.Source);
            item.VerifyPayload(file.RawBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new McpException("Cannot verify this source. Reload and preview again.");
        }
        if (Hash(file) != contentHash) throw new McpException("Content hash mismatch.");
        if (edits is not { Length: > 0 and <= 128 }) throw new McpException("Supply 1-128 edits.");
        var template = Template(item.Member.GamePath);
        if (!template.MatchesShape(file.Document)) throw new McpException("Unsupported record layout.");
        string original = file.CurrentText;
        if (original.Length > 16384 || !Encoding.UTF8.GetBytes(original).AsSpan().SequenceEqual(file.RawBytes))
            throw new McpException("Expected at most 16384 characters of round-trippable UTF-8 text.");
        var document = file.ParseCopy(null);
        var before = Issues(document);
        var seen = new HashSet<FaKeyValueToken>();
        foreach (var edit in edits)
        {
            if (edit?.Block == null || edit.Occurrence < 0 || string.IsNullOrWhiteSpace(edit.Field) ||
                edit.NewValue == null || edit.NewValue.Length > 16384 || edit.NewValue.IndexOfAny(['\r','\n','\0','"']) >= 0)
                throw new McpException("Invalid edit. Use a single-line value without quotes.");
            var token = Resolve(document, edit);
            if (!seen.Add(token) || token.Value != edit.OldValue)
                throw new McpException("Repeated edit or old value mismatch.");
            if (token.Value != edit.NewValue)
                token.SetValue(edit.NewValue, token.IsValueQuoted || edit.NewValue.Length == 0);
        }
        string text = document.Serialize();
        if (text.Length > 16384 || Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)) != text)
            throw new McpException("Result exceeds the preview limit or is invalid UTF-8.");
        var result = file.ParseCopy(text);
        if (!template.MatchesShape(result) || edits.Any(e => Resolve(result, e).Value != e.NewValue))
            throw new McpException("Value would change the file structure.");
        var after = Issues(result);
        string[] oldLines = original.ReplaceLineEndings("\n").Split('\n');
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        if (oldLines.Length != lines.Length) throw new McpException("Line count changed.");
        return JsonSerializer.Serialize(new
        {
            Text = text, ChangedLines = Enumerable.Range(0, lines.Length).Where(i => lines[i] != oldLines[i])
                .Select(i => new { Line = i + 1, Before = oldLines[i], After = lines[i] }),
            NewIssues = after.Except(before).Take(100), RemovedIssues = before.Except(after).Take(100)
        });

        string[] Issues(FaDocument doc) => FileDiagnosticsService.Scan(doc, template, _enums)
            .Select(i => $"{i.Severity} {i.Code} {i.Location}: {i.Message}").ToArray();
    }

    private static FaKeyValueToken Resolve(FaDocument document, McpEdit edit)
    {
        if (edit.Block.Length == 0 && edit.Occurrence != 0)
            throw new McpException("Root fields require occurrence zero.");
        var scope = edit.Block.Length == 0 ? document.Tokens
            : Blocks(document.Tokens).Where(b => b.Key.Equals(edit.Block, StringComparison.OrdinalIgnoreCase))
                .Skip(edit.Occurrence).FirstOrDefault()?.Children;
        var matches = scope?.OfType<FaKeyValueToken>().Where(t =>
            t.Key.Equals(edit.Field, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches is [{ HasValue: true } token] ? token :
            throw new McpException("Missing block, missing value or ambiguous repeated field.");

        static IEnumerable<FaBlockToken> Blocks(IEnumerable<FaToken> tokens)
        {
            foreach (var block in tokens.OfType<FaBlockToken>())
            {
                yield return block;
                foreach (var child in Blocks(block.Children)) yield return child;
            }
        }
    }
}
