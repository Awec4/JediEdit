using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using static JediEdit.Services.AssetCategoryDefinition;

namespace JediEdit.Services;

internal sealed partial class AssetCategories
{
    private readonly AssetIndex? _assets;
    private readonly Dictionary<string, HashSet<string>> _mapNames = new(ProfileSettings.PathComparer);
    private Dictionary<string, HashSet<string>>? _propFolders;
    private readonly Dictionary<string, BigInteger> _materialHints = [];

    // Keep browsing independent of binary reads. Only use these weaker folder clues when
    // the map and the otherwise unidentified static model come from the same archive.
    private bool IsMapProp(string path)
    {
        if (_assets == null || !path.StartsWith("models/")) return false;
        EnsureMaps();
        if (_mapNames.Count == 0) return false;
        EnsureRoles(models: true);
        _propFolders ??= FindPropFolders(_assets);
        var source = _assets.FindArchiveSource(path);
        if (source == null) _assets.TryGetImageSource(path, out source);
        return source?.ArchivePath is { } archive && _propFolders.TryGetValue(archive, out var folders) &&
            folders.Contains(path[..path.LastIndexOf('/')]);
    }

    private Dictionary<string, HashSet<string>> FindPropFolders(AssetIndex assets)
    {
        var folders = new Dictionary<string, HashSet<string>>(ProfileSettings.PathComparer);
        foreach (string path in assets.GetNames(AssetKind.Model))
        {
            if (!path.StartsWith("models/") || !path.EndsWith(".md3") || _modelRoles.ContainsKey(path) ||
                (_models != null && Match(_models.Rules, Evidence(path)) != 0) ||
                assets.FindArchiveSource(path)?.ArchivePath is not { } archive ||
                !_mapNames.TryGetValue(archive, out var maps)) continue;
            int slash = path.LastIndexOf('/');
            if (slash <= "models".Length) continue;
            string root = path.Split('/')[1];
            string suffix = root[(root.LastIndexOf('_') + 1)..];
            // Short map codes are ambiguous. Require a matching material too, e.g. statue_head.md3 and head.jpg.
            bool namedPart = maps.Contains(suffix) && HasPartImage(assets, path, slash, archive);
            bool numberedMap = maps.Any(map => map.Length >= _maps.FolderMinimum && root.StartsWith(map, StringComparison.Ordinal) &&
                root.Length > map.Length && char.IsAsciiDigit(root[map.Length]));
            if (!namedPart && !numberedMap && !HasNumberedSkin(assets, path, archive)) continue;

            if (!folders.TryGetValue(archive, out var paths)) folders[archive] = paths = [];
            paths.Add(path[..slash]);
        }
        return folders;
    }

    private static bool HasPartImage(AssetIndex assets, string path, int slash, string archive)
    {
        string stem = path[(slash + 1)..^4];
        string part = stem[(stem.LastIndexOf('_') + 1)..];
        return assets.TryGetImageSource(path[..(slash + 1)] + part, out var source) &&
            ProfileSettings.PathComparer.Equals(archive, source.ArchivePath);
    }

    private static bool HasNumberedSkin(AssetIndex assets, string path, string archive)
    {
        // A single crate.skin may supply the materials for crate1.md3, crate2.md3, etc.
        int end = path.Length - ".md3".Length;
        int start = end;
        while (start > 0 && char.IsAsciiDigit(path[start - 1])) start--;
        return start < end && start > path.LastIndexOf('/') + 1 &&
            ProfileSettings.PathComparer.Equals(archive, assets.FindArchiveSource(path[..start] + ".skin")?.ArchivePath);
    }

    private readonly Dictionary<GameFile, List<FaBlockToken>> _blocks = [];

    private BigInteger MaterialCategory(string path)
    {
        var shaders = _assets!.Shaders;
        var hint = Match(_shaders!.FallbackRules, Evidence(path));
        if (hint != 0) return _materialHints[path] = hint;
        var entry = shaders.Resolve(path) ?? shaders.Resolve(path, GameRenderer.Rend2);
        if (entry == null) return _materialHints[path] = _shaders.Fallback;
        if (!_blocks.TryGetValue(entry.File, out var blocks))
            _blocks[entry.File] = blocks = GameEntry.TopLevelBlocks(entry.File.Document);
        return _materialHints[path] = entry.ResolveBlock(blocks) is { } block ? StageCategory(block) : _shaders.Fallback;
    }

    internal BigInteger StagedShader(FaBlockToken block)
    {
        using var scope = _gate.EnterScope();
        string path = Normalize(block.Key);
        var category = ShaderPath(path);
        if (category != _shaders!.Fallback) return category;
        var hint = Match(_shaders.FallbackRules, Evidence(path));
        return hint != 0 ? hint : StageCategory(block);
    }

    private BigInteger StageCategory(FaBlockToken block)
    {
        // Follow image paths once, never another shader. A shared render input alone
        // should not override a more specific texture in a later stage.
        var fallback = _shaders!.Fallback;
        var category = fallback;
        var defaultTag = BigInteger.Zero;
        foreach (var stage in block.Children.OfType<FaBlockToken>().Where(s => s.IsAnonymous))
        {
            foreach (var pair in stage.Children.OfType<FaKeyValueToken>())
            {
                if (pair.Key.ToLowerInvariant() is not ("map" or "clampmap")) continue;
                string image = Normalize(pair.Value);
                if (_shaders.StageDefaults.TryGetValue(image, out var stageDefault))
                {
                    defaultTag |= stageDefault;
                    continue;
                }
                var hint = ShaderPath(image);
                if (hint == fallback || (category != fallback && category != hint)) return fallback;
                category = hint;
            }
        }
        return category == fallback && defaultTag != 0 ? defaultTag : category;
    }
}
