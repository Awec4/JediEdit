using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

/// <summary>Finds missing shaders, models, sounds and effects behind an effect, and effects that start
/// themselves. It follows nested effects through the files the game would use. Create it on the UI thread,
/// because it captures unsaved edits. After that, workers can share it: it parses its own copies.</summary>
public sealed class EffectDependencies
{
    private const string Extension = ".efx";

    // Real chains are a few effects long. This only protects the stack.
    private const int MaxDepth = 200;

    private sealed record Reference(AssetReference Asset, string Label, string Key, FaBlockToken? Block);

    /// <summary>Parsed references by file, kept while the assets stay the same. A new revision replaces the old one.</summary>
    internal sealed class Cache
    {
        internal readonly ConcurrentDictionary<GameFile, (int Revision, object References)> Files = new();
        internal readonly ConcurrentDictionary<(string Kind, string Name), bool> Assets = new();
    }

    private readonly GameProfile _profile;
    private readonly FieldTemplate? _primitives;
    private readonly Cache _cache;
    private readonly Dictionary<GameFile, (int Revision, string? EditedText)> _files;
    private readonly Dictionary<string, GameFile> _winners;
    private readonly ConcurrentDictionary<string, List<Reference>?> _unloaded = new(StringComparer.Ordinal);
    private readonly AssetResolver _resolver;
    private readonly Func<string, AssetSource?> _images;
    private readonly Lazy<HashSet<string>> _shaders;
    private readonly IReadOnlyCollection<string> _shaderNames;

    internal EffectDependencies(GameProfile profile, TemplateService templates, Cache cache,
        IEnumerable<GameFile>? proposed = null, IReadOnlyCollection<string>? shaderNames = null)
    {
        _profile = profile;
        _cache = cache;
        _primitives = templates.FindForExtension(Extension)?.RepeatedBlocks;
        var sources = profile.Files.Where(IsSource);
        if (proposed != null)
        {
            var replacements = proposed.Where(IsSource).ToList();
            var names = replacements.Select(f => Key(AssetReferences.EffectName(f))).ToHashSet(StringComparer.Ordinal);
            sources = replacements.Concat(sources.Where(f => !names.Contains(Key(AssetReferences.EffectName(f)))));
        }
        _files = sources.ToDictionary(f => f, f => (f.Revision, f.EditedText));
        _winners = _files.Keys.GroupBy(f => Key(AssetReferences.EffectName(f)), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => DuplicateResolver.Winner(g)!, StringComparer.Ordinal);
        _resolver = AssetResolver.ForScan(profile);
        _images = profile.Textures.CreateScanProbe();
        _shaderNames = shaderNames ?? profile.Shaders.Names;
        _shaders = new(() => _shaderNames.Select(AssetIndex.NormalizeImageKey).ToHashSet(StringComparer.Ordinal));
    }

    internal static bool IsSource(GameFile file) => file.Extension == Extension;

    /// <summary>False after an effect was edited or the list of materials changed.</summary>
    internal bool IsCurrent(GameProfile profile) => ReferenceEquals(_shaderNames, profile.Shaders.Names) &&
        _files.All(f => f.Key.Revision == f.Value.Revision);

    private static string Key(string effect) => AssetReferences.KeyOf(new AssetReference("effect", effect)).Name;

    /// <summary>Checks everything <paramref name="document"/>, a copy or the document of
    /// <paramref name="file"/>, needs.</summary>
    internal IReadOnlyList<DiagnosticIssue> Scan(GameFile file, FaDocument document)
    {
        var references = Read(document);
        Remember(file, references);
        string root = Key(AssetReferences.EffectName(file));
        var issues = new List<DiagnosticIssue>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { root };
        var reported = new HashSet<(string, string)>();
        foreach (var reference in references)
        {
            void Report(string message, string code) => issues.Add(new DiagnosticIssue(DiagnosticSeverity.Warning,
                $"{reference.Label} / {reference.Key}", message, code, null, DiagnosticFixKind.None,
                reference.Block?.Key, reference.Key, null, reference.Block));
            Follow(reference.Asset, [root], visited, reported, Report);
        }

        return issues;
    }

    private void Follow(AssetReference asset, List<string> path, HashSet<string> visited,
        HashSet<(string, string)> reported, Action<string, string> report)
    {
        string name = asset.Name.Trim();
        var key = AssetReferences.KeyOf(asset);
        bool nested = path.Count > 1;
        string Chain(string last) => string.Join(" → ", path.Append(last));
        if (asset.Kind != "effect")
        {
            if (!Exists(asset, key) && (!nested || reported.Add(key))) report(Missing(asset.Kind), DiagnosticCodes.MissingAsset);
            return;
        }

        int start = path.IndexOf(key.Name);
        if (start >= 0)
        {
            report($"{(start == 0 ? "This" : "A nested")} effect starts itself again and may never end: {Chain(key.Name)}", DiagnosticCodes.EffectCycle);
            return;
        }

        if (References(key.Name) is not { } references)
        {
            if (!nested || reported.Add(key)) report(Missing("effect"), DiagnosticCodes.MissingAsset);
            return;
        }

        if (!visited.Add(key.Name) || path.Count >= MaxDepth) return;
        path.Add(key.Name);
        foreach (var next in references) Follow(next.Asset, path, visited, reported, report);
        path.RemoveAt(path.Count - 1);

        string Missing(string kind) => nested
            ? $"Missing {Describe(kind)} '{name}' in a nested effect: {Chain(name)}"
            : $"Missing {Describe(kind)} '{name}'.";
    }

    private static string Describe(string kind) => kind == "modelPath" ? "model" : kind;

    private bool Exists(AssetReference asset, (string Kind, string Name) key) =>
        (asset.Kind == "shader" && _shaders.Value.Contains(key.Name)) ||
        _cache.Assets.GetOrAdd(key, _ => AssetReferences.FindSource(_profile, asset, _resolver, _images) != null);

    /// <summary>The references of the effect the game would load, or null when there is none.</summary>
    private List<Reference>? References(string key)
    {
        if (_winners.TryGetValue(key, out var file)) return References(file);
        // A loose file in the game folder that is not part of the profile's file list.
        return _unloaded.GetOrAdd(key, _ =>
        {
            string path = $"effects/{key}{Extension}";
            try
            {
                if (AssetIndex.GamePath(path) == null || _resolver.Resolve(path) is not { } source) return null;
                byte[] bytes = AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes);
                return Read(new GameFile(bytes, path, null, source.LoosePath, 0).ParseCopy(null));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return null;
            }
        });
    }

    private List<Reference> References(GameFile file)
    {
        var (revision, editedText) = _files[file];
        if (_cache.Files.TryGetValue(file, out var cached) && cached.Revision == revision) return (List<Reference>)cached.References;
        var references = Read(file.ParseCopy(editedText));
        Remember(file, references);
        return references;
    }

    private void Remember(GameFile file, List<Reference> references)
    {
        // Without the blocks, so that the cache does not keep whole documents alive.
        if (_files.TryGetValue(file, out var state))
            _cache.Files[file] = (state.Revision, references.ConvertAll(r => r with { Block = null }));
    }

    internal static IEnumerable<AssetReference> Assets(FaDocument document, FormatTemplate template) =>
        Read(document, template.RepeatedBlocks).Select(r => r.Asset);

    private List<Reference> Read(FaDocument document) => Read(document, _primitives);

    private static List<Reference> Read(FaDocument document, FieldTemplate? primitives)
    {
        var found = new List<Reference>();
        if (primitives == null) return found;
        foreach (var (block, label) in TemplateBlocks.Repeated(document.Tokens, primitives))
        {
            foreach (var field in primitives.Fields.Where(f => f.Type == "list"))
            {
                foreach (var token in block.Children)
                {
                    var (key, values) = token switch
                    {
                        FaKeyValueToken pair when field.Matches(pair.Key) => (pair.Key, (IEnumerable<string>)[pair.Value]),
                        FaListToken list when field.Matches(list.Key) => (list.Key, list.Items.Select(i => i.Value)),
                        _ => ("", [])
                    };
                    found.AddRange(values.SelectMany(value => AssetReferences.Parse(field, key, value))
                        .Select(asset => new Reference(asset, label, key, block)));
                }
            }
        }

        return found;
    }

    /// <summary>Already checked files that need, directly or through other effects, an asset that matches.</summary>
    private HashSet<GameFile> Dependents(Func<(string Kind, string Name), bool> matches)
    {
        var needs = _cache.Files.ToDictionary(f => f.Key,
            f => ((List<Reference>)f.Value.References).Select(r => AssetReferences.KeyOf(r.Asset)).ToHashSet());
        var result = new HashSet<GameFile>();
        var effects = new HashSet<string>(StringComparer.Ordinal);
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var (file, keys) in needs)
            {
                if (result.Contains(file) || !keys.Any(k => matches(k) || (k.Kind == "effect" && effects.Contains(k.Name)))) continue;
                result.Add(file);
                string name = Key(AssetReferences.EffectName(file));
                if (_winners.GetValueOrDefault(name) == file) effects.Add(name);
                grew = true;
            }
        }

        return result;
    }

    /// <summary>The effects whose checks can differ from <paramref name="before"/>, because an effect or
    /// material they need was edited. The edited files themselves are not included.</summary>
    internal HashSet<GameFile> AffectedSince(EffectDependencies? before)
    {
        if (before == null || ReferenceEquals(before, this)) return [];
        var edited = _files.Where(f => before._files.GetValueOrDefault(f.Key).Revision != f.Value.Revision)
            .Select(f => f.Key).ToHashSet();
        var effects = _winners.Where(w => edited.Contains(w.Value)).Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
        var materials = new HashSet<string>(StringComparer.Ordinal);
        if (!ReferenceEquals(before._shaderNames, _shaderNames))
        {
            materials.UnionWith(_shaders.Value);
            materials.SymmetricExceptWith(before._shaders.Value);
        }

        if (effects.Count == 0 && materials.Count == 0) return [];
        var affected = Dependents(k => (k.Kind == "effect" && effects.Contains(k.Name)) ||
            (k.Kind == "shader" && materials.Contains(k.Name)));
        affected.ExceptWith(edited);
        return affected;
    }
}
