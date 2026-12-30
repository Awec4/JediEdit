using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using static JediEdit.Services.AssetCategoryDefinition;

namespace JediEdit.Services;

public sealed class AssetCategorySource
{
    private readonly AssetIndex _assets;
    private readonly string _kind;
    private readonly AssetCategoryDefinition _type;
    internal string TypeId => _type.Id;
    internal IReadOnlyList<AssetCategory> Options => _type.Options;

    private AssetCategorySource(AssetIndex assets, string kind, AssetCategoryDefinition type) =>
        (_assets, _kind, _type) = (assets, kind, type);

    internal static AssetCategorySource? For(AssetIndex? assets, string? kind) =>
        assets != null && kind != null && assets.Catalog.ForKind(kind) is { } type ? new(assets, kind, type) : null;

    internal Func<string, bool>? Filter(AssetCategory category)
    {
        if (category == AssetCategory.Any) return null;
        return name =>
        {
            var categories = _assets.Categories;
            return category.Matches(_type.Id switch
            {
                "effect" => categories.Effect(name),
                "shader" => categories.Shader(name),
                _ => categories.Model(name, folder: _kind == "model")
            });
        };
    }
}

/// <summary>One profile snapshot. Only the catalog is shared across profiles.</summary>
internal sealed partial class AssetCategories
{
    private readonly System.Threading.Lock _gate = new();
    private readonly AssetCategoryDefinition? _models, _shaders, _effectType;
    private readonly HashSet<string> _mapFolders = [];
    private readonly HashSet<string> _saberEffectFolders = [];
    private readonly HashSet<string> _weaponEffectFolders = [];
    private readonly Dictionary<string, BigInteger> _modelRoles = [];
    private readonly Dictionary<string, BigInteger> _roles = [];
    private readonly Dictionary<string, BigInteger> _effects = [];
    private readonly List<(GameFile File, int Revision)> _sources = [];
    private long _editVersion = GameFile.EditVersion;
    internal long Revision { get; private set; }
    private bool _mapsReady, _muzzlesReady, _modelsReady, _rolesReady;
    private readonly Dictionary<string, BigInteger> _modelHints = [];

    internal void RefreshEdits()
    {
        using var scope = _gate.EnterScope();
        long version = GameFile.EditVersion;
        if (_editVersion == version) return;
        _editVersion = version;
        for (int i = 0; i < _sources.Count; i++)
        {
            var (file, revision) = _sources[i];
            if (file.Revision == revision) continue;
            Revision = version;
            _effectsReady = false;
            _sources[i] = (file, file.Revision);
            if (file.IsMaterialFile) _blocks.Remove(file);
            if (EffectDependencies.IsSource(file))
            {
                _effectHints.Remove(file);
                _effects.Clear();
                _incoming = null;
            }
            var roles = _catalog.Roles(file);
            if (roles == null && !file.IsMaterialFile) continue;
            // Custom rules can consult sibling, vehicle and terrain facts across types.
            _muzzlesReady = false;
            _weaponEffectFolders.Clear();
            _modelHints.Clear();
            _materialHints.Clear();
            _shaderDirectory = null;
            _propFolders = null;
            if (roles?.Values.Any(r => r.Type == "model") == true)
            {
                _modelRoles.Clear();
                _modelsReady = false;
            }
            _rolesReady = false;
            _roles.Clear();
            _saberEffectFolders.Clear();
            _effects.Clear();
            _incoming = null;
            _roleVersion++;
        }
    }

    private readonly AssetCategoryCatalog _catalog;
    private readonly MapSettings _maps;

    internal AssetCategories(IEnumerable<GameFile> files, AssetIndex? assets = null)
    {
        _assets = assets;
        _catalog = assets?.Catalog ?? TemplateService.Default.Value.Categories;
        _models = _catalog.Find("model");
        _maps = _models?.Maps ?? new();
        _shaders = _catalog.Find("shader");
        _effectType = _catalog.Find("effect");
        foreach (var file in files)
        {
            var fields = _catalog.Roles(file);
            if (fields == null && !file.IsMaterialFile && !EffectDependencies.IsSource(file)) continue;
            _sources.Add((file, file.Revision));
        }
    }

    private void EnsureMaps()
    {
        if (_mapsReady) return;
        _mapsReady = true;
        var assets = _assets;
        // Custom props sometimes use the map name without the game or mode prefix.
        foreach (string map in assets?.GetNames(AssetKind.Map) ?? [])
        {
            string name = Normalize(map);
            _mapFolders.Add(name);
            string suffix = name[(name.LastIndexOf('_') + 1)..];
            if (suffix.Length >= _maps.FolderMinimum) _mapFolders.Add(suffix);
            if (assets?.FindArchiveSource($"maps/{name}.bsp")?.ArchivePath is { } archive)
            {
                if (!_mapNames.TryGetValue(archive, out var names)) _mapNames[archive] = names = [];
                if (suffix.Length >= _maps.ArchiveMinimum) names.Add(suffix);
            }
            int first = name.IndexOf('_');
            if (first > 0 && first < name.LastIndexOf('_'))
                _mapFolders.Add(name[(first + 1)..].Replace("_", ""));
        }
        // External lightmaps can use a different directory name from the BSP.
        foreach (string image in assets?.GetNames(AssetKind.Image) ?? [])
        {
            if (!image.StartsWith("maps/", StringComparison.OrdinalIgnoreCase)) continue;
            int end = image.IndexOf(_maps.LightmapMarker, 5, StringComparison.OrdinalIgnoreCase);
            if (end > 5) _mapFolders.Add(Normalize(image[5..end]));
        }
    }

    private void EnsureMuzzles()
    {
        if (_muzzlesReady) return;
        _muzzlesReady = true;
        var assets = _assets;
        if (_effectType != null && assets != null)
        {
            var muzzle = _effectType.Tag("muzzle");
            var rules = _effectType.Rules.Where(r => r.Tag == muzzle).ToArray();
            foreach (string effect in assets.GetNames(AssetKind.Effect))
            {
                string path = EffectName(Normalize(effect));
                int slash = path.LastIndexOf('/');
                if (slash > 0 && Match(rules, Evidence(path)) != 0) _weaponEffectFolders.Add(path[..slash]);
            }
        }
    }

    private void EnsureRoles(bool models)
    {
        if (models ? _modelsReady : _rolesReady) return;
        if (models) _modelsReady = true;
        else _rolesReady = true;
        foreach (var (file, _) in _sources)
        {
            var fields = _catalog.Roles(file);
            if (fields == null || !fields.Values.Any(r => (r.Type == "model") == models) || file.IsUnavailable || file.IsUnloadedBinary) continue;
            foreach (var pair in file.Document.Descendants().OfType<FaKeyValueToken>())
            {
                if (!fields.TryGetValue(pair.Key, out var role) || (role.Type == "model") != models) continue;
                string name = Normalize(pair.Value);
                if (role.Type == "model")
                {
                    _modelRoles[name] = _modelRoles.GetValueOrDefault(name) | role.Tags;
                    continue;
                }
                name = EffectName(name);
                if (name.Length == 0 || name == "none") continue;
                _roles[name] = _roles.GetValueOrDefault(name) | role.Tags;
                int slash = name.LastIndexOf('/');
                if (slash > 0 && (role.Tags & EffectTag("saber")) != 0) _saberEffectFolders.Add(name[..slash]);
            }
        }
    }

    private static string Normalize(string name) => name.Trim().Replace('\\', '/').TrimStart('/').ToLowerInvariant();

    private static string EffectName(string path)
    {
        if (path.StartsWith("effects/", StringComparison.Ordinal)) path = path[8..];
        return path.EndsWith(".efx", StringComparison.Ordinal) ? path[..^4] : path;
    }

    private AssetEvidence Evidence(string path) => new(this, path, path[(path.LastIndexOf('/') + 1)..]);

    private static string PlayerFolder(string path)
    {
        var parts = path.AsSpan().Split('/');
        return parts.MoveNext() && parts.MoveNext() && parts.MoveNext() ? path[parts.Current] : "";
    }

    private bool IsVehicle(string folder)
    {
        EnsureRoles(models: true);
        return _models != null && (_modelRoles.GetValueOrDefault(folder) & _models.Tag("vehicle")) != 0;
    }

    internal bool HasFact(string fact, in AssetEvidence evidence)
    {
        // Primitive rules can consult profile facts independently of the effect's name roles.
        if (evidence.Block != null && fact is "vehicleModel" or "vehicleFolder" or "hasSaberSibling" or "hasMuzzleSibling" or "terrainMask" or "mapProp")
            _usesRoleFacts = true;
        string path = evidence.Path;
        switch (fact)
        {
            case "vehicleFolder":
                return path.StartsWith("models/players/", StringComparison.Ordinal) && IsVehicle(PlayerFolder(path));
            case "mapFolder":
                string folder = evidence.Folder;
                if (folder.Length == 0) return false;
                EnsureMaps();
                string suffix = folder[(folder.LastIndexOf('_') + 1)..];
                return _mapFolders.Contains(folder) || suffix.Length >= _maps.FolderMinimum && _mapFolders.Contains(suffix);
            case "mapProp": return IsMapProp(path);
            case "lightmap":
                int slash = path.IndexOf('/');
                if (slash <= 0 || path.Length - slash != 33) return false;
                EnsureMaps();
                return _mapFolders.Contains(path[..slash]) &&
                    path.AsSpan(slash + 1).IndexOfAnyExcept("0123456789abcdef") < 0;
            case "terrainMask":
                if (_assets == null || path.Contains('/') || _shaders?.TerrainShader is not { } pattern) return false;
                string terrain = pattern.Replace("{name}", System.IO.Path.GetFileNameWithoutExtension(path), StringComparison.Ordinal);
                return _assets.Shaders.Resolve(terrain) != null || _assets.Shaders.Resolve(terrain, Rendering.GameRenderer.Rend2) != null;
            case "hasMuzzleSibling":
                EnsureMuzzles();
                goto case "hasSaberSibling";
            case "hasSaberSibling":
                EnsureRoles(models: false);
                int end = path.LastIndexOf('/');
                return end > 0 && (fact == "hasMuzzleSibling" ? _weaponEffectFolders : _saberEffectFolders).Contains(path[..end]);
            case "primitive": return evidence.Block != null && evidence.Field.Length == 0;
            case "unclassified": return evidence.Unclassified;
            case "vehicleModel": return _models != null && IsVehicle(PlayerFolder(evidence.Value));
            case "bounce": return evidence.Block != null && HasField(evidence.Block, "bounce");
            case "useModel": return evidence.Block != null && HasField(evidence.Block, "flags", "usemodel");
            default: throw new ArgumentOutOfRangeException(nameof(fact));
        }
    }

    internal BigInteger Model(string name, bool folder = false)
    {
        using var scope = _gate.EnterScope();
        if (_models == null) return 0;
        EnsureRoles(models: true);
        string path = Normalize(name);
        if (folder && !path.Contains('/') && _models.Tag(IsVehicle(path) ? "vehicle" : "player") is { IsZero: false } folderTag)
            return folderTag;
        if (_modelHints.TryGetValue(path, out var cached)) return cached;
        return _modelHints[path] = ModelPath(path);
    }

    private BigInteger ModelPath(string path)
    {
        if (_models == null) return 0;
        var roles = _modelRoles.GetValueOrDefault(path) & ~_models.Tag("vehicle");
        if (roles != 0) return roles;
        var evidence = Evidence(path);
        var tag = Match(_models.Rules, evidence, _models.Accumulate);
        if (tag == 0) tag = Match(_models.FallbackRules, evidence);
        return tag == 0 ? _models.Fallback : tag;
    }

    private string? _shaderDirectory;
    private BigInteger _directoryTag;

    internal BigInteger Shader(string name)
    {
        using var scope = _gate.EnterScope();
        if (_shaders == null) return 0;
        string path = Normalize(name);
        // Browser rows arrive in path order. Reuse only a non-fallback first
        // match whose rule and all preceding rules are constant for siblings.
        var directory = path.AsSpan(0, path.LastIndexOf('/') + 1);
        if (_shaderDirectory != null && directory.SequenceEqual(_shaderDirectory)) return _directoryTag;
        if (_materialHints.TryGetValue(path, out var cached)) return cached;
        BigInteger category;
        if (_shaders.Accumulate || directory.IsEmpty) category = ShaderPath(path);
        else
        {
            var evidence = Evidence(path);
            category = _shaders.Fallback;
            bool reusable = true;
            foreach (var rule in _shaders.Rules)
            {
                reusable = reusable && rule.SameForDirectory(directory);
                if (!rule.Matches(evidence)) continue;
                category = rule.Tag;
                if (reusable && category != _shaders.Fallback)
                {
                    _shaderDirectory = directory.ToString();
                    return _directoryTag = category;
                }
                break;
            }
        }
        if (category != _shaders.Fallback || _assets == null) return _materialHints[path] = category;
        return MaterialCategory(path);
    }

    private BigInteger ShaderPath(string path)
    {
        var type = _shaders!;
        var tag = Match(type.Rules, Evidence(path), type.Accumulate);
        return tag == 0 ? type.Fallback : tag;
    }

    private BigInteger EffectTag(string id) => _effectType?.Tag(id) ?? 0;

    internal BigInteger Effect(string name)
    {
        using var scope = _gate.EnterScope();
        if (_effectType == null) return 0;
        string path = EffectName(Normalize(name));
        EnsureRoles(models: false);
        if (!_effects.TryGetValue(path, out var tags))
            _effects[path] = tags = ClassifyEffect(path, Winners(), null);
        return tags;
    }

    private BigInteger EffectByName(string path)
    {
        var roles = _roles.GetValueOrDefault(path);
        var type = _effectType!;
        return Match(type.Rules, Evidence(path) with { Unclassified = roles == 0 }, type.Accumulate, roles);
    }
}
