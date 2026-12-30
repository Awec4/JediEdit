using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using static JediEdit.Services.AssetCategoryDefinition;

namespace JediEdit.Services;

internal sealed partial class AssetCategories
{
    private sealed record EffectHints(string Path, BigInteger Tags, List<(string Name, BigInteger Role)> Links,
        BigInteger Roles, long? RoleVersion);
    private long _roleVersion;
    private bool _usesRoleFacts;
    private bool _effectsReady;

    internal int EffectAnalysisCount { get; private set; }

    internal void WarmEffects(CancellationToken token = default)
    {
        using var scope = _gate.EnterScope();
        token.ThrowIfCancellationRequested();
        if (_effectsReady || _effectType == null) return;
        try
        {
            WarmWinners(token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            System.Diagnostics.Debug.WriteLine($"Effect warm-up failed: {ex}");
        }
    }

    private void WarmWinners(CancellationToken token)
    {
        var winners = Winners();
        if (winners.Count == 0) return;
        EnsureRoles(models: false);
        _incoming ??= ReadLinks(winners, token);
        foreach (string path in winners.Keys)
        {
            token.ThrowIfCancellationRequested();
            if (!_effects.ContainsKey(path)) _effects[path] = ClassifyEffect(path, winners, _incoming);
        }
        _effectsReady = true;
    }

    private readonly ConditionalWeakTable<GameFile, EffectHints> _effectHints = new();

    private Dictionary<string, GameFile>? _winners;
    private Dictionary<string, BigInteger>? _incoming;

    private Dictionary<string, GameFile> Winners()
    {
        if (_winners != null) return _winners;
        var winners = new Dictionary<string, GameFile>();
        var groups = _sources.Select(s => s.File).Where(EffectDependencies.IsSource)
            .GroupBy(f => EffectName(Normalize(AssetReferences.EffectName(f))));
        foreach (var group in groups)
            if (DuplicateResolver.Winner(group) is { IsUnavailable: false, IsTextContent: true } winner)
                winners[group.Key] = winner;
        return _winners = winners;
    }

    // Only potential link sources need analysis before a target can be classified.
    private Dictionary<string, BigInteger> ReadLinks(IReadOnlyDictionary<string, GameFile> winners,
        CancellationToken token = default)
    {
        var incoming = new Dictionary<string, BigInteger>();
        if (_effectType!.Links.Length == 0) return incoming;
        foreach (var (path, file) in winners)
        {
            token.ThrowIfCancellationRequested();
            var roles = EffectByName(path);
            foreach (var link in _effectType.Links)
            {
                if (!link.Applies(path, roles)) continue;
                foreach (var (target, role) in Analyze(file, path, roles).Links)
                    incoming[target] = incoming.GetValueOrDefault(target) | role;
                break;
            }
        }
        return incoming;
    }

    internal Func<string, BigInteger> BrowserEffects(IEnumerable<string> affected,
        IReadOnlyDictionary<string, GameFile> replacements)
    {
        using var scope = _gate.EnterScope();
        EnsureRoles(models: false);
        var winners = new Dictionary<string, GameFile>(Winners());
        foreach (string path in affected) winners.Remove(EffectName(Normalize(path)));
        foreach (var (path, file) in replacements) winners[EffectName(Normalize(path))] = file;
        var incoming = ReadLinks(winners);
        var results = new Dictionary<string, BigInteger>();
        return name =>
        {
            using var read = _gate.EnterScope();
            string path = EffectName(Normalize(name));
            if (!results.TryGetValue(path, out var tags))
                results[path] = tags = ClassifyEffect(path, winners, incoming);
            return tags;
        };
    }

    private BigInteger ClassifyEffect(string path, Dictionary<string, GameFile> winners,
        Dictionary<string, BigInteger>? incoming)
    {
        var roles = EffectByName(path);
        var tags = roles;
        if (winners.TryGetValue(path, out var file))
        {
            tags = Analyze(file, path, roles).Tags;
            // Only direct links to otherwise unclassified definitions can supply another role.
            if (roles == 0)
                tags |= (incoming ?? (_incoming ??= ReadLinks(winners))).GetValueOrDefault(path);
        }
        return tags == 0 ? _effectType!.Fallback : tags;
    }

    private EffectHints Analyze(GameFile source, string path, BigInteger roles)
    {
        if (_effectHints.TryGetValue(source, out var cached) && cached.Path == path && cached.Roles == roles &&
            (cached.RoleVersion == null || cached.RoleVersion == _roleVersion)) return cached;
        EffectAnalysisCount++;
        _usesRoleFacts = false;
        var links = new List<(string, BigInteger)>();
        BigInteger hints;
        try
        {
            hints = ReadPrimitives(source.Document, path, roles, links);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            // Broken advisory evidence must not prevent loading or leak partial links.
            System.Diagnostics.Debug.WriteLine($"Effect analysis failed for {path}: {ex}");
            hints = 0;
            links.Clear();
        }
        // A smoke puff in a known shot does not describe the whole effect.
        var result = new EffectHints(path, roles == 0 ? hints : roles | (hints & _effectType!.Supplemental),
            links, roles, _usesRoleFacts ? _roleVersion : null);
        _effectHints.AddOrUpdate(source, result);
        return result;
    }

    private BigInteger ReadPrimitives(FaDocument document, string path, BigInteger roles,
        List<(string, BigInteger)> links)
    {
        var type = _effectType!;
        var tags = BigInteger.Zero;
        var observations = BigInteger.Zero;
        string file = path[(path.LastIndexOf('/') + 1)..];
        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            string kind = block.Key.ToLowerInvariant();
            var evidence = new AssetEvidence(this, path, file, kind, Block: block);
            tags |= Match(type.ContentRules, evidence, accumulate: true);
            observations |= Match(type.EvidenceRules, evidence, accumulate: true);
            foreach (var (key, value) in Fields(block, type.EffectFields))
            {
                string field = key switch { "shaders" => "shader", "models" => "model", "sounds" => "sound", _ => key };
                string resource = field switch
                {
                    "shader" => AssetIndex.NormalizeImageKey(value),
                    "emitfx" => EffectName(value),
                    _ => value
                };
                var item = evidence with { Field = field, Value = resource, Resource = resource[(resource.LastIndexOf('/') + 1)..] };
                tags |= Match(type.ContentRules, item, accumulate: true);
                observations |= Match(type.EvidenceRules, item, accumulate: true);
                if (field == "shader") tags |= Match(type.ShaderHints, item);
                if (field == "model" && kind == "emitter") tags |= Match(type.EmitterHints, item);
                foreach (var link in type.Links)
                    if (link.Applies(path, roles) && link.Rule.Matches(item))
                        links.Add((EffectName(value), link.Rule.Tag));
            }
        }
        foreach (var rule in type.Combinations)
        {
            if ((observations & rule.All) != rule.All || (observations & rule.None) != 0 ||
                (tags & rule.Hints) != rule.Hints) continue;
            if (rule.Exclusive) return rule.Tag;
            tags |= rule.Tag;
        }
        return tags;
    }

    private static bool HasField(FaBlockToken block, string name, string? flag = null) =>
        block.Children.OfType<FaKeyValueToken>().Any(pair => pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase) &&
            (flag == null || pair.Value.Split((char[]?)null).Contains(flag, StringComparer.OrdinalIgnoreCase)));

    private static IEnumerable<(string Key, string Value)> Fields(FaBlockToken block, HashSet<string>? fields)
    {
        foreach (var token in block.Children)
        {
            if (token is FaKeyValueToken pair && pair.HasValue)
            {
                if (fields != null && !fields.Contains(pair.Key)) continue;
                string key = pair.Key.ToLowerInvariant();
                yield return (key, Normalize(pair.Value));
            }
            if (token is FaListToken list && (fields == null || fields.Contains(list.Key)))
                foreach (var item in list.Items) yield return (list.Key.ToLowerInvariant(), Normalize(item.Value));
        }
    }
}
