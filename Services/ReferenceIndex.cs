using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>A reference found in a file. <paramref name="BlockIndex"/> is the entry it belongs
/// to in formats with one entry per block, otherwise -1.</summary>
public sealed record FoundReference(int BlockIndex, string Location, AssetReference Reference,
    int Start, int Length, int Revision);

/// <summary>Finds which files refer to an entry. Files are read in the background once and
/// again only after an edit or for another game. Call it from the UI thread.</summary>
public sealed partial class ReferenceIndex(TemplateService templates)
{
    internal static int ValueStart(int offset, FaKeyValueToken token) =>
        offset + token.Key.Length + (token.IsKeyQuoted ? 2 : 0)
        + token.KeySeparator.Length + (token.IsValueQuoted ? 1 : 0);

    private sealed record Scanned(int Revision, ILookup<(string Kind, string Name), FoundReference> References);

    private readonly SemaphoreSlim _gate = new(1);
    private Dictionary<GameFile, Scanned> _files = new();
    private string? _gameId;
    internal Action<GameFile>? FileScannedForTests { get; set; }

    /// <summary>References in <paramref name="files"/> to any of <paramref name="targets"/>,
    /// in fields that the game reads.</summary>
    public async Task<IReadOnlyList<(GameFile File, FoundReference Found)>> FindAsync(
        IEnumerable<GameFile> files, IReadOnlyList<AssetReference> targets, string? gameId,
        CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (targets.Count == 0) return [];

        await _gate.WaitAsync(cancellation);
        try
        {
            // A release can win the race with cancellation of a queued wait.
            // Check before even the first MoveNext on the profile's files.
            cancellation.ThrowIfCancellationRequested();
            var keys = targets.Select(AssetReferences.KeyOf).Distinct().ToList();
            var sources = new List<GameFile>();
            // Workers parse their own copy, because the user can edit the document meanwhile.
            var known = gameId == _gameId ? _files : new();
            var current = new Dictionary<GameFile, Scanned>();
            var stale = new List<(GameFile File, FormatTemplate? Template, int Revision, string? EditedText)>();
            foreach (var file in files.Distinct())
            {
                cancellation.ThrowIfCancellationRequested();
                var template = templates.FindForGame(file.EntryPath, gameId);
                if (!IsScannable(file, template)) continue;
                sources.Add(file);
                if (known.TryGetValue(file, out var scanned) && scanned.Revision == file.Revision) current[file] = scanned;
                else stale.Add((file, template, file.Revision, file.EditedText));
            }

            var results = new Scanned?[stale.Count];
            var options = new ParallelOptions
            {
                CancellationToken = cancellation,
                MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2)
            };
            try
            {
                await Task.Run(() => Parallel.For(0, stale.Count, options, i =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    var (file, template, revision, text) = stale[i];
                    results[i] = new Scanned(revision, Scan(file.Extension, template, file.ParseCopy(text), gameId, revision)
                        .ToLookup(found => AssetReferences.KeyOf(found.Reference)));
                    FileScannedForTests?.Invoke(file);
                }), cancellation);
            }
            finally
            {
                // Parallel.For has joined all workers, including on cancellation.
                for (int i = 0; i < stale.Count; i++)
                    if (results[i] is { } result) current[stale[i].File] = result;
                _files = current;
                _gameId = gameId;
            }

            cancellation.ThrowIfCancellationRequested();
            return sources.SelectMany(file => keys.SelectMany(key => current[file].References[key])
                .Select(found => (file, found))).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    // Materials refer to images only, and there can be thousands of them.
    internal static bool IsScannable(GameFile file, FormatTemplate? template) =>
        file.Extension is ".efx" or ".ent" || (template != null && !file.IsMaterialFile);

    /// <summary>All references to entries in one document.</summary>
    internal static List<FoundReference> Scan(string extension, FormatTemplate? template, FaDocument document,
        string? gameId, int revision = 0) => ScanAll(extension, template, document, gameId, revision)
            .Where(r => AssetReferences.PointsAtEntry(r.Reference.Kind)).ToList();

    internal static List<FoundReference> ScanAll(string extension, FormatTemplate? template, FaDocument document,
        string? gameId, int revision = 0, bool literalPaths = false)
    {
        var found = new List<FoundReference>();
        // Effects list their references in any block, and none of them needs a form field.
        if (template == null || extension == ".efx")
        {
            ScanWords(extension, document.Serialize(), gameId, found, revision, literalPaths);
            return found;
        }

        if (template.IsBlockEntries)
        {
            var blocks = GameEntry.TopLevelBlocks(document);
            for (int i = 0; i < blocks.Count; i++) ScanScope(blocks[i].Children, template.Fields, template, i, "");
            return found;
        }

        var header = template.HeaderBlock is { } name ? document.FindBlock(name)?.Children : document.Tokens;
        if (header != null) ScanFields(header, template.Fields, template, -1, "");
        foreach (var field in template.Fields.Where(f => f.IsForGame(gameId)))
        {
            var blocks = field.Type switch
            {
                "blockList" => TemplateBlocks.Find(document, field),
                "block" or "classList" => document.Tokens.OfType<FaBlockToken>().Where(b =>
                    b.Key.Equals(field.BlockName ?? field.Field, StringComparison.OrdinalIgnoreCase)).Take(1).ToList(),
                _ => []
            };
            foreach (var block in blocks) ScanScope(block.Children, field.Fields, null, -1, block.Key + " / ");
        }

        return found;

        void ScanScope(List<FaToken> scope, List<FieldTemplate> fields, FormatTemplate? template,
            int blockIndex, string location)
        {
            ScanFields(scope, fields, template, blockIndex, location);
            if (literalPaths)
                foreach (var stages in fields.Where(f => f.Type == "anonymousBlocks" && f.IsForGame(gameId)))
                    foreach (var stage in scope.OfType<FaBlockToken>().Where(b => b.Key.Length == 0))
                        ScanFields(stage.Children, stages.Fields, null, blockIndex, location);
            foreach (var named in TemplateBlocks.NamedBlocks(fields).Where(f => f.IsForGame(gameId)))
            {
                foreach (var block in scope.OfType<FaBlockToken>().Where(b => TemplateBlocks.IsBlockOf(b, named)))
                    ScanScope(block.Children, named.Fields, null, blockIndex, $"{location}{named.Label} / ");
            }

            foreach (var list in fields.Where(f => f.Type == "blockList" && f.IsForGame(gameId)))
            {
                foreach (var block in TemplateBlocks.FindInScope(scope, list))
                    ScanScope(block.Children, list.Fields, null, blockIndex, $"{location}{block.Key} / ");
            }
        }

        // Only the main fields have a template for matching dynamic fields.
        void ScanFields(List<FaToken> scope, List<FieldTemplate> fields, FormatTemplate? template,
            int blockIndex, string location)
        {
            string? Sibling(string key) => FaDocument.FindEffective(scope, key, template?.LastValueWins == true)?.Value;
            foreach (var token in scope.OfType<FaKeyValueToken>())
            {
                var field = template != null
                    ? template.ScalarFieldsByName.GetValueOrDefault(token.Key) ?? MbchValidator.FindField(template, token.Key)
                    : fields.FirstOrDefault(f => f.IsScalar && f.Field.Equals(token.Key, StringComparison.OrdinalIgnoreCase));
                if (field?.IsForGame(gameId) != true) continue;

                // The label of a dynamic field describes a group of keys.
                string label = field.Field.Equals(token.Key, StringComparison.OrdinalIgnoreCase) && field.Label.Length > 0
                    ? field.Label : token.Key;
                if (AssetReferences.KindOf(field) == null) continue;
                int start = ValueStart(document.OffsetOf(token), token);
                if (literalPaths && field.RefKind is "image" or "images" && field.IsReferenceForGame(gameId))
                {
                    var words = AssetReferences.PositionedWords(token.Value);
                    foreach (var word in field.RefKind == "images" ? words.Skip(1) : words.Take(1))
                        found.Add(new(blockIndex, location + label, new("image", word.Text),
                            start + word.Start, word.Text.Length, revision));
                    continue;
                }
                // Parse each list member separately so aliases and repeated names retain their source spelling.
                bool list = field.RefKind == "skin" || field.RefKind == WeaponNames.RefKind && field.Type is "enum" or "enumFlags";
                int offset = 0;
                do
                {
                    int separator = list ? token.Value.IndexOf('|', offset) : -1;
                    string part = token.Value[offset..(separator < 0 ? token.Value.Length : separator)];
                    string value = part.Trim();
                    foreach (var reference in AssetReferences.Parse(field, token.Key, value, Sibling, gameId))
                        found.Add(new FoundReference(blockIndex, location + label, reference,
                            start + offset + part.Length - part.TrimStart().Length, value.Length, revision));
                    offset = separator + 1;
                } while (offset > 0);
            }
        }
    }

    /// <summary>Effects and map entities have no template. Only keys with a known meaning count.</summary>
    private static void ScanWords(string extension, string text, string? gameId, List<FoundReference> found,
        int revision, bool literalPaths)
    {
        var words = AssetReferences.PositionedWords(text).ToList();
        for (int i = 0; i + 1 < words.Count; i++)
        {
            string key = words[i].Text;
            string? kind = (extension, key.ToLowerInvariant()) switch
            {
                (".efx", "shader" or "shaders") => "shader",
                (".efx", "sound" or "sounds") when literalPaths => "sound",
                (".efx", "model" or "models") when literalPaths => "modelPath",
                (".efx", "playfx" or "impactfx" or "deathfx" or "emitfx") => "effect",
                (".ent", "npc_type") => "npc",
                (".ent", "npc_weapon") when gameId == GameKind.SWGL.TemplateId() => WeaponNames.RefKind,
                (".ent", "fxfile") => "effect",
                _ => null
            };
            if (kind == null)
            {
                // Entities are pairs, so the value of an unknown key is not a key itself.
                if (extension == ".ent" && !IsBrace(key) && !IsBrace(words[i + 1].Text)) i++;
                continue;
            }

            // An effect lists its values as [ a b ], or writes a single one directly.
            bool list = words[i + 1].Text == "[";
            i += list ? 2 : 1;
            for (; i < words.Count && words[i].Text is not ("]" or "{" or "}"); i++)
            {
                var (value, start) = words[i];
                if (kind == WeaponNames.RefKind)
                {
                    foreach (var reference in AssetReferences.Weapons(WeaponNames.SpawnerClasses(value.Trim())))
                        found.Add(new FoundReference(-1, key, reference, start, value.Length, revision));
                }
                else if (value.Length > 0)
                {
                    found.Add(new FoundReference(-1, key, new AssetReference(kind, value), start, value.Length, revision));
                }
                if (!list) break;
            }
        }

        static bool IsBrace(string word) => word is "{" or "}";
    }
}
