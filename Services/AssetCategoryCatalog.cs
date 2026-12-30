using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record AssetCategory
{
    public string Id { get; }
    public string Label { get; }
    internal BigInteger Tag { get; }
    internal AssetCategory(string id, string label, BigInteger tag) => (Id, Label, Tag) = (id, label, tag);
    public override string ToString() => Label;
    internal bool Matches(BigInteger tags) => Tag.IsZero || !(tags & Tag).IsZero;
    internal static readonly AssetCategory Any = new("", "All categories", 0);
}

internal sealed class AssetCategoryDefinition
{
    private readonly Dictionary<string, BigInteger> _tags = [];
    internal string Id { get; }
    internal string Label { get; }
    internal int Order { get; }
    internal string[] RefKinds { get; }
    internal string[] EntryExtensions { get; }
    internal string[] PathExtensions { get; }
    internal IReadOnlyList<AssetCategory> Options { get; }
    internal BigInteger Fallback { get; }
    internal BigInteger Supplemental { get; }
    internal bool Accumulate { get; }
    internal AssetCategoryRule[] Rules { get; }
    internal AssetCategoryRule[] FallbackRules { get; }
    internal AssetCategoryRule[] ContentRules { get; }
    internal AssetCategoryRule[] ShaderHints { get; }
    internal AssetCategoryRule[] EmitterHints { get; }
    internal AssetCategoryRule[] EvidenceRules { get; }
    internal Combination[] Combinations { get; }
    internal Link[] Links { get; }
    internal HashSet<string>? EffectFields { get; }
    internal readonly record struct Combination(BigInteger All, BigInteger None, BigInteger Hints, BigInteger Tag, bool Exclusive);
    internal readonly record struct Link(AssetCategoryRule Rule, BigInteger From, string? FromNameSuffix)
    {
        internal bool Applies(string path, BigInteger roles) =>
            (From == 0 || (roles & From) != 0) &&
            (FromNameSuffix == null || path.EndsWith(FromNameSuffix, StringComparison.Ordinal));
    }
    internal Dictionary<string, BigInteger> StageDefaults { get; } = [];
    internal MapSettings Maps { get; }
    internal string? TerrainShader { get; }
    internal Dictionary<string, BigInteger> SharedFields { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal BigInteger Tag(string id) => _tags.GetValueOrDefault(id);
    internal BigInteger Require(string id) => id != null && _tags.TryGetValue(id, out var tag)
        ? tag : throw new JsonException($"Unknown {Id} category '{id}'.");

    internal AssetCategoryDefinition(CategoryFile file, string directory)
    {
        if (file.Version != 1 || file.Id is not ("model" or "shader" or "effect") ||
            file.MatchMode is not ("First" or "Accumulate") || string.IsNullOrWhiteSpace(file.Label)
            || file.Label == "All assets" || file.RefKinds.Any(string.IsNullOrWhiteSpace)
            || file.EntryExtensions.Any(string.IsNullOrWhiteSpace) || file.PathExtensions.Any(string.IsNullOrWhiteSpace))
            throw new JsonException("Invalid category version, type, label, kind, extension or match mode.");
        (Id, Label, Order, RefKinds, EntryExtensions, Accumulate) =
            (file.Id, file.Label, file.Order, file.RefKinds, file.EntryExtensions, file.MatchMode == "Accumulate");
        PathExtensions = file.PathExtensions;
        if (Id == "model" && EntryExtensions.Length > 0 || Id == "effect" && PathExtensions.Length > 0
            || Id == "shader" && file.SharedFields.Count > 0)
            throw new JsonException($"Unsupported source mapping for {Id}.");
        if (Id != "effect" && (file.ContentRules.Length + file.ShaderHints.Length + file.EmitterHints.Length +
                file.SupplementalRoles.Length + file.EvidenceRules.Length + file.Combinations.Length + file.Links.Length > 0)
            || Id != "shader" && (file.StageDefaults.Count != 0 || file.TerrainShader != null) || Id != "model" && file.Maps != null
            || Id == "effect" && file.FallbackRules.Length != 0)
            throw new JsonException($"Unsupported rule section for {Id}.");
        TerrainShader = file.TerrainShader;
        if (TerrainShader != null && !TerrainShader.Contains("{name}", StringComparison.Ordinal))
            throw new JsonException("TerrainShader requires a {name} placeholder.");
        Maps = file.Maps ?? new();
        if (Maps.FolderMinimum < 1 || Maps.ArchiveMinimum < 1 || string.IsNullOrWhiteSpace(Maps.LightmapMarker))
            throw new JsonException("Invalid map settings.");
        var labels = new HashSet<string> { AssetCategory.Any.Label };
        var options = new List<AssetCategory> { AssetCategory.Any };
        foreach (var item in file.Categories)
        {
            var tag = BigInteger.One << _tags.Count;
            if (item == null || string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Label)
                || !labels.Add(item.Label) || !_tags.TryAdd(item.Id, tag)) throw new JsonException($"Invalid or duplicate category '{item?.Id}'.");
            options.Add(new(item.Id, item.Label, tag));
        }
        Options = options.AsReadOnly();
        Fallback = Require(file.Fallback);
        foreach (string id in file.SupplementalRoles) Supplemental |= Require(id);
        foreach (var (key, roles) in file.SharedFields)
        {
            if (roles is not { Length: > 0 }) throw new JsonException($"Missing roles for {key}.");
            SharedFields.Add(key, roles.Aggregate(BigInteger.Zero, (tags, id) => tags | Require(id)));
        }

        foreach (var (image, id) in file.StageDefaults)
            StageDefaults[image] = id == null ? 0 : Require(id);

        var evidence = new Dictionary<string, BigInteger>();
        EvidenceRules = file.EvidenceRules.Select(rule =>
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Id)) throw new JsonException("Missing evidence ID.");
            if (!evidence.ContainsKey(rule.Id)) evidence.Add(rule.Id, BigInteger.One << evidence.Count);
            return new AssetCategoryRule(evidence[rule.Id], rule.When, rule.Unless);
        }).ToArray();
        BigInteger Mask(string[]? ids, bool observations = false)
        {
            var bits = BigInteger.Zero;
            foreach (string id in ids ?? [])
            {
                if (!observations) bits |= Require(id);
                else if (id != null && evidence.TryGetValue(id, out var bit)) bits |= bit;
                else throw new JsonException($"Unknown evidence '{id}'.");
            }
            return bits;
        }

        Combinations = file.Combinations.Select(rule =>
        {
            if (rule?.All is not { Length: > 0 }) throw new JsonException("Expected evidence in All.");
            return new Combination(Mask(rule.All, true), Mask(rule.None, true), Mask(rule.Hints),
                Require(rule.Category), rule.Exclusive);
        }).ToArray();
        Links = file.Links.Select(rule =>
        {
            if (rule == null || rule.When.ValueKind != JsonValueKind.Object || !rule.When.TryGetProperty("Field", out _))
                throw new JsonException("Links require a Field condition.");
            return new Link(new AssetCategoryRule(Require(rule.Category), rule.When, default), Mask(rule.FromRoles), rule.FromNameSuffix);
        }).ToArray();

        Rules = Compile(file.Rules);
        FallbackRules = Compile(file.FallbackRules, fallback: true);
        ContentRules = Compile(file.ContentRules);
        ShaderHints = Compile(file.ShaderHints);
        EmitterHints = Compile(file.EmitterHints);
        if (Id == "effect")
        {
            var rules = ContentRules.Concat(EvidenceRules).Concat(Links.Select(link => link.Rule));
            var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "shader", "model", "sound", "shaders", "models", "sounds" };
            foreach (var rule in rules)
            {
                if (rule.Fields == null) { fields = null; break; }
                fields.UnionWith(rule.Fields);
            }
            EffectFields = fields;
        }

        static bool UsesArchive(JsonElement condition) => condition.ValueKind == JsonValueKind.Object
            && condition.TryGetProperty("Fact", out var fact) && fact.GetString() == "mapProp";

        AssetCategoryRule[] Compile(RuleFile[] rules, bool fallback = false)
        {
            var result = new List<AssetCategoryRule>();
            var stack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Expand(RuleFile[] entries)
            {
                foreach (var rule in entries)
                {
                    if (rule == null) throw new JsonException("Missing rule.");
                    if (rule.Include is not { } include)
                    {
                        // Archive discovery evaluates primary model rules itself.
                        if (!fallback && (UsesArchive(rule.When) || UsesArchive(rule.Unless)))
                            throw new JsonException("mapProp belongs in FallbackRules.");
                        result.Add(new(Require(rule.Category ?? ""), rule.When, rule.Unless));
                        continue;
                    }
                    if (rule.Category != null || rule.When.ValueKind != JsonValueKind.Undefined ||
                        rule.Unless.ValueKind != JsonValueKind.Undefined || !include.StartsWith("shared/", StringComparison.Ordinal)
                        || include.Length == 7 || include[7..].Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
                        || !stack.Add(include)) throw new JsonException($"Invalid or circular include '{include}'.");
                    Expand(AssetCategoryCatalog.Read<SharedRules>(Path.Combine(directory, include + ".json")).Rules);
                    stack.Remove(include);
                }
            }
            Expand(rules);
            return result.ToArray();
        }
    }

    internal static BigInteger Match(AssetCategoryRule[] rules, AssetEvidence evidence,
        bool accumulate = false, BigInteger tags = default)
    {
        foreach (var rule in rules)
        {
            if (!rule.Matches(evidence)) continue;
            tags |= rule.Tag;
            if (!accumulate) break;
            evidence = evidence with { Unclassified = false };
        }
        return tags;
    }
}

internal sealed record CategoryItem(string Id, string Label);
internal sealed record RuleFile(string? Category = null, JsonElement When = default,
    JsonElement Unless = default, string? Include = null);
internal sealed record SharedRules(RuleFile[] Rules);
internal sealed record EvidenceRule(string Id, JsonElement When, JsonElement Unless = default);
internal sealed record CombinationRule(string Category, string[] All, string[]? None = null,
    string[]? Hints = null, bool Exclusive = false);
internal sealed record LinkRule(string Category, JsonElement When, string[]? FromRoles = null, string? FromNameSuffix = null);
internal sealed record MapSettings(int FolderMinimum = 5, int ArchiveMinimum = 3, string LightmapMarker = "/lm_");
internal sealed record CategoryFile(int Version, string Id, string Label, int Order, string[] RefKinds,
    string[] EntryExtensions, string MatchMode, string Fallback, CategoryItem[] Categories, RuleFile[] Rules)
{
    public string? TerrainShader { get; init; }
    public MapSettings? Maps { get; init; }
    public Dictionary<string, string?> StageDefaults { get; init; } = [];
    public EvidenceRule[] EvidenceRules { get; init; } = [];
    public CombinationRule[] Combinations { get; init; } = [];
    public LinkRule[] Links { get; init; } = [];
    public string[] PathExtensions { get; init; } = [];
    public RuleFile[] FallbackRules { get; init; } = [];
    public RuleFile[] ContentRules { get; init; } = [];
    public RuleFile[] ShaderHints { get; init; } = [];
    public RuleFile[] EmitterHints { get; init; } = [];
    public string[] SupplementalRoles { get; init; } = [];
    public Dictionary<string, string[]> SharedFields { get; init; } = [];
}

internal sealed class AssetCategoryCatalog
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };

    internal static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
        ?? throw new JsonException("Expected a category definition.");

    internal IReadOnlyList<AssetCategoryDefinition> Types { get; }
    internal AssetCategoryDefinition? Find(string id) => Types.FirstOrDefault(t => t.Id == id);
    internal AssetCategoryDefinition? ForKind(string? kind) => Types.FirstOrDefault(t => t.RefKinds.Contains(kind));
    internal AssetCategoryDefinition? ForExtension(string? ext) => Types.FirstOrDefault(t => t.EntryExtensions.Contains(ext));
    internal readonly record struct Role(string Type, BigInteger Tags);
    private readonly Dictionary<string, Dictionary<string, Role>> _sources = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyDictionary<string, Role>? Roles(GameFile file) =>
        _sources.GetValueOrDefault(file.FileName) ?? _sources.GetValueOrDefault(file.Extension);

    internal AssetCategoryCatalog(string directory, IReadOnlyList<FormatTemplate> formats, List<string> problems)
    {
        var types = new List<AssetCategoryDefinition>();
        Types = types;
        if (!Directory.Exists(directory)) return;
        foreach (string path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                var type = new AssetCategoryDefinition(Read<CategoryFile>(path), directory);
                var extensions = type.EntryExtensions.Concat(type.PathExtensions).ToArray();
                if (extensions.Any(e => !e.StartsWith('.') || e != e.ToLowerInvariant()) ||
                    extensions.Distinct().Count() != extensions.Length ||
                    types.Any(t => t.Id == type.Id || t.Label == type.Label || t.RefKinds.Intersect(type.RefKinds).Any()
                    || t.EntryExtensions.Concat(t.PathExtensions).Intersect(extensions).Any()))
                    throw new JsonException("Duplicate asset type, label, reference kind or extension.");
                types.Add(type);
            }
            catch (Exception ex) when (TemplateService.IsLoadFailure(ex) || ex is NotSupportedException)
            {
                problems.Add($"asset-categories/{Path.GetFileName(path)}: {ex.Message}");
            }
        }
        Types = types.OrderBy(t => t.Order).ToArray();

        var shared = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in Types)
            foreach (var (key, tags) in type.SharedFields)
                shared[key] = new(type.Id, tags);
        foreach (var format in formats)
        {
            var roles = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in Descendants(format.Fields))
            {
                if (field.AssetRoles is not { Count: > 0 } ids) continue;
                var type = ForKind(AssetReferences.KindOf(field));
                if (type == null || type.Id == "shader" || ids.Any(id => id == null || type.Tag(id).IsZero))
                {
                    problems.Add($"formats/{format.Format}: invalid AssetRoles for {field.Field} ({string.Join(", ", ids)}).");
                    continue;
                }
                var role = new Role(type.Id, ids.Aggregate(BigInteger.Zero, (tags, id) => tags | type.Tag(id)));
                roles[field.Field] = role;
                if (!field.SharedAssetRoles) continue;
                if (shared.TryGetValue(field.Field, out var previous) && previous != role)
                    problems.Add($"formats/{format.Format}: conflicting shared roles for {field.Field}.");
                else shared[field.Field] = role;
            }
            if (roles.Count == 0) continue;
            foreach (string key in format.FileNames is { Count: > 0 } names ? names : format.Extensions)
                _sources[key] = roles;
        }
        // Legacy keys also occur outside the format that declares them. Local meanings take priority.
        foreach (var roles in _sources.Values)
            foreach (var (key, role) in shared)
                roles.TryAdd(key, role);
    }

    private static IEnumerable<FieldTemplate> Descendants(IEnumerable<FieldTemplate> fields)
    {
        foreach (var field in fields)
        {
            yield return field;
            foreach (var child in Descendants(field.Fields)) yield return child;
        }
    }
}
