using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.Models.Game;

public enum AssetKind
{
    PlayerModel,
    Skin,
    Model,
    Image,
    Sound,
    Effect,
    Saber,
    Class,
    Map,
    Vehicle,
    VehicleWeapon,
    Npc,
    Team,
    Weapon,
    Other
}

public sealed record AssetSource(string EntryName, string? ArchivePath, string? LoosePath);

/// <summary>
/// Maps asset kinds to names discovered in loaded pk3s / loose folders
/// (feature 9 groundwork; pickers are restricted from M6).
/// </summary>
public sealed class AssetIndex
{
    private List<GameFile> _files;
    private readonly System.Threading.Lock _fileGate;
    private AssetCategories? _categories;
    private int _fileCount;
    private int _assetCount;
    private AssetCategoryCatalog? _catalog;

    internal AssetCategoryCatalog Catalog
    {
        get => _catalog ?? TemplateService.Default.Value.Categories;
        set
        {
            lock (_fileGate)
            {
                if (ReferenceEquals(_catalog, value)) return;
                _catalog = value;
                _categories = null;
            }
        }
    }

    // Called under the profile lock before the first replacement in a batch.
    internal void DetachFiles() => _files = [.. _files];

    public AssetIndex() : this([]) { }
    internal AssetIndex(List<GameFile> files, System.Threading.Lock? fileGate = null, ShaderResolver? shaders = null) =>
        (_files, _fileGate, Shaders) = (files, fileGate ?? new(), shaders ?? new());

    internal GameFile[] FileSnapshot()
    {
        lock (_fileGate) return _files.ToArray();
    }

    // GameProfile holds the same lock while installing files. Release it before
    // checking edits so a reader never waits for effect analysis under this lock.
    internal AssetCategories Categories
    {
        get
        {
            AssetCategories snapshot;
            lock (_fileGate)
            {
                int count = Count;
                if (_categories == null || _fileCount != _files.Count || _assetCount != count)
                {
                    _categories = new(_files, this);
                    _fileCount = _files.Count;
                    _assetCount = count;
                }
                snapshot = _categories;
            }
            snapshot.RefreshEdits();
            return snapshot;
        }
    }

    internal FolderSuggestions Suggestions { get; init; } = new();

    public ShaderResolver Shaders { get; }

    private readonly Dictionary<AssetKind, SortedSet<string>> _names = new();
    private readonly Dictionary<AssetKind, string[]> _snapshots = new();
    private (IReadOnlyCollection<string> Shaders, string[] Images, string[] Merged)? _shaderNames;
    private readonly Dictionary<string, AssetSource> _imageSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AssetSource> _archiveSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _looseRoots = new(ProfileSettings.PathComparer);
    // File name -> every loaded path with that name and its load order.
    private readonly Dictionary<string, Dictionary<string, int>> _looseFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private int _count;

    /// <summary>Returns a sorted snapshot so callers (including background form
    /// builders) can enumerate safely while a pk3 load is adding assets. The snapshot
    /// is shared until a name of that kind is added; every form reads it many times.</summary>
    public IReadOnlyList<string> GetNames(AssetKind kind) => Snapshot(kind);

    private string[] Snapshot(AssetKind kind)
    {
        lock (_gate)
        {
            if (!_names.TryGetValue(kind, out var set)) return [];
            if (!_snapshots.TryGetValue(kind, out var names)) _snapshots[kind] = names = set.ToArray();
            return names;
        }
    }

    /// <summary>Shader and image names in one sorted list. Merging them is slow in a large
    /// profile, so the list is kept until either source changes.</summary>
    public IReadOnlyList<string> GetShaderNames()
    {
        // Outside the lock: building the shader index parses files.
        var shaders = Shaders.Names;
        var images = Snapshot(AssetKind.Image);
        lock (_gate)
        {
            if (_shaderNames is { } cached && ReferenceEquals(cached.Shaders, shaders) &&
                ReferenceEquals(cached.Images, images))
            {
                return cached.Merged;
            }
        }

        var merged = shaders.Union(images, StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        lock (_gate) _shaderNames = (shaders, images, merged);
        return merged;
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _count;
            }
        }
    }

    public void Add(AssetKind kind, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        lock (_gate)
        {
            if (!_names.TryGetValue(kind, out var set))
            {
                set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                _names[kind] = set;
            }

            if (set.Add(name))
            {
                _snapshots.Remove(kind);
                _count++;
            }
        }
    }

    /// <summary>Resolves an image path/shader name (with or without extension)
    /// to the loaded pk3 entry that contains it.</summary>
    public bool TryGetImageSource(string imagePath, out AssetSource source)
    {
        lock (_gate)
        {
            if (_imageSources.TryGetValue(NormalizeImageKey(imagePath), out var found))
            {
                source = found;
                return true;
            }
        }

        source = default!;
        return false;
    }

    internal static string NormalizeImageKey(string imagePath)
    {
        string path = imagePath.Replace('\\', '/').Trim().TrimStart('/').ToLowerInvariant();
        string ext = System.IO.Path.GetExtension(path);
        if (ext is ".tga" or ".jpg" or ".jpeg" or ".png" or ".pcx" or ".bmp")
        {
            path = path[..^ext.Length];
        }

        return path;
    }

    public static bool IsPreviewModel(string path) =>
        path.EndsWith(".md3", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase);

    public string[] GetModelPaths() => GetPaths(IsPreviewModel);

    public string[] GetSkinPaths() => GetPaths(path => path.EndsWith(".skin", StringComparison.OrdinalIgnoreCase));

    // Watched folders supply suggestions only. They must not change loose-file priority.
    private readonly HashSet<string> _discovered = new(StringComparer.OrdinalIgnoreCase);

    internal void DiscoverPath(string path)
    {
        lock (_gate) _discovered.Add(path);
    }

    internal string[] SkeletonsIn(string directory) => GetPaths(p => p.EndsWith(".gla", StringComparison.OrdinalIgnoreCase), directory);

    internal string[] SkinsIn(string directory) => GetPaths(p => p.EndsWith(".skin", StringComparison.OrdinalIgnoreCase), directory);

    private string[] GetPaths(Func<string, bool> include, string? directory = null)
    {
        lock (_gate)
        {
            var loose = _looseFiles.Where(p => include(p.Key)).SelectMany(p => p.Value.Keys).Select(AssetMember.LooseGamePath);
            return _archiveSources.Keys.Concat(_discovered).Where(include).Concat(loose)
                .Where(p => directory == null || p.LastIndexOf('/') + 1 == directory.Length &&
                    p.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    internal static string? GamePath(string name)
    {
        string path = name.Replace('\\', '/');
        if (path.Contains(':') || path.Contains('\0') ||
            path.Split('/').Any(part => part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.')))
        {
            return null;
        }

        return path;
    }

    internal void RegisterLooseFile(string path, int addOrder)
    {
        string fullPath = Path.GetFullPath(path);
        lock (_gate)
        {
            string name = Path.GetFileName(fullPath);
            if (!_looseFiles.TryGetValue(name, out var copies))
            {
                _looseFiles[name] = copies = new(ProfileSettings.PathComparer);
            }

            copies[fullPath] = addOrder;
            foreach (string folder in Pk3Ordering.GameFolders(fullPath))
            {
                _looseRoots[Path.TrimEndingDirectorySeparator(folder + Path.DirectorySeparatorChar)] = addOrder;
            }

            _looseRoots[Path.GetDirectoryName(fullPath)!] = addOrder;
        }
    }

    /// <summary>Folders to search for loose files, with the load order of their latest file.</summary>
    internal (string Path, int Order)[] LooseRoots()
    {
        lock (_gate)
        {
            return _looseRoots.Select(pair => (pair.Key, pair.Value)).ToArray();
        }
    }

    /// <summary>Loaded loose files whose path ends with this game path.</summary>
    internal (string Path, int Order)[] LooseFiles(string gamePath)
    {
        lock (_gate)
        {
            return !_looseFiles.TryGetValue(Path.GetFileName(gamePath), out var copies) ? [] :
                copies.Where(pair => pair.Key.Replace('\\', '/').EndsWith("/" + gamePath, StringComparison.OrdinalIgnoreCase))
                    .Select(pair => (pair.Key, pair.Value)).ToArray();
        }
    }

    internal AssetSource? FindArchiveSource(string path)
    {
        lock (_gate) return _archiveSources.GetValueOrDefault(path);
    }

    private void IndexSource(Dictionary<string, AssetSource> index, string key, AssetSource source)
    {
        lock (_gate)
        {
            // Members arrive in archive order, and the game finds the last one at a path.
            if (!index.TryGetValue(key, out var current) ||
                (ProfileSettings.PathComparer.Equals(source.ArchivePath, current.ArchivePath) &&
                 SamePath(source.EntryName, current.EntryName)) ||
                Pk3Ordering.Compare(source.ArchivePath!, current.ArchivePath!) > 0)
            {
                index[key] = source;
                // A new winning source or a sibling skin can change map prop evidence without adding a name.
                _categories = null;
            }
        }
    }

    private static bool SamePath(string a, string b) =>
        a.Replace('\\', '/').Equals(b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>The member the game reads for this path, unlike <see cref="ZipArchive.GetEntry"/>,
    /// which returns the first of several with one name.</summary>
    internal static ZipArchiveEntry? FindMember(ZipArchive archive, string entryName) =>
        archive.Entries.LastOrDefault(entry => SamePath(entry.FullName, entryName));

    public void AddFromArchiveEntry(string entryName, string? sourcePk3Path = null)
    {
        if (GamePath(entryName) is not { } normalized)
        {
            return;
        }

        string path = normalized.ToLowerInvariant();

        AssetSource? source = null;
        if (sourcePk3Path != null)
        {
            source = new AssetSource(entryName, sourcePk3Path, null);
            IndexSource(_archiveSources, path, source);
        }

        if (PathName(path) is not { } asset) return;
        Add(asset.Kind, asset.Name);
        if (asset.Kind == AssetKind.Image && source != null)
            IndexSource(_imageSources, NormalizeImageKey(path), source);
    }

    internal static (AssetKind Kind, string Name)? PathName(string path)
    {
        string ext = Path.GetExtension(path);
        if (path.StartsWith("models/players/", StringComparison.Ordinal) && ext is ".glm" or ".skin")
        {
            var parts = path.Split('/');
            if (parts.Length >= 4)
                return ext == ".glm"
                    ? (AssetKind.PlayerModel, parts[2])
                    : (AssetKind.Skin, $"{parts[2]}/{Path.GetFileNameWithoutExtension(parts[^1])}");
        }

        return ext switch
        {
            ".md3" or ".glm" => (AssetKind.Model, path),
            ".bsp" => (AssetKind.Map, Path.GetFileNameWithoutExtension(path)),
            ".tga" or ".jpg" or ".jpeg" or ".png" or ".pcx" or ".bmp" => (AssetKind.Image, path),
            ".wav" or ".mp3" => (AssetKind.Sound, path),
            ".efx" when path.StartsWith("effects/", StringComparison.Ordinal) =>
                (AssetKind.Effect, path["effects/".Length..^ext.Length]),
            _ => null
        };
    }
}
