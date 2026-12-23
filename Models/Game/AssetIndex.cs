using System;
using System.Collections.Generic;
using System.Linq;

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
    Other
}

public sealed record ImageAssetSource(string EntryName, string? ArchivePath, string? LoosePath);

/// <summary>
/// Maps asset kinds to names discovered in loaded pk3s / loose folders
/// (feature 9 groundwork; pickers are restricted from M6).
/// </summary>
public sealed class AssetIndex
{
    private readonly Dictionary<AssetKind, SortedSet<string>> _names = new();
    private readonly Dictionary<string, ImageAssetSource> _imageSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private int _count;

    /// <summary>Returns a snapshot so callers (including background form
    /// builders) can enumerate safely while a pk3 load is adding assets.</summary>
    public IReadOnlyCollection<string> GetNames(AssetKind kind)
    {
        lock (_gate)
        {
            return _names.TryGetValue(kind, out var set)
                ? set.ToArray()
                : Array.Empty<string>();
        }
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
                _count++;
            }
        }
    }

    /// <summary>Resolves an image path/shader name (with or without extension)
    /// to the loaded pk3 entry that contains it.</summary>
    public bool TryGetImageSource(string imagePath, out ImageAssetSource source)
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

    public void AddFromArchiveEntry(string entryName, string? sourcePk3Path = null)
    {
        string path = entryName.Replace('\\', '/').ToLowerInvariant();
        string lower = path.ToLowerInvariant();

        if (lower.StartsWith("models/players/") && lower.EndsWith(".glm"))
        {
            // models/players/<model>/<file>.glm
            var parts = path.Split('/');
            if (parts.Length >= 4)
            {
                Add(AssetKind.PlayerModel, parts[2]);
                return;
            }

            // A malformed shorter path is not a player model; fall through so
            // it can still be indexed as a generic model.
        }

        if (lower.StartsWith("models/players/") && lower.EndsWith(".skin"))
        {
            var parts = path.Split('/');
            if (parts.Length >= 4)
            {
                Add(AssetKind.Skin, $"{parts[2]}/{System.IO.Path.GetFileNameWithoutExtension(parts[^1])}");
            }

            return;
        }

        string ext = System.IO.Path.GetExtension(lower);
        switch (ext)
        {
            case ".md3" or ".glm":
                Add(AssetKind.Model, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
            case ".bsp":
                Add(AssetKind.Map, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
            case ".tga" or ".jpg" or ".jpeg" or ".png" or ".pcx" or ".bmp":
                Add(AssetKind.Image, path);
                if (sourcePk3Path != null)
                {
                    string entryPath = entryName.Replace('\\', '/');
                    lock (_gate)
                    {
                        _imageSources[NormalizeImageKey(path)] =
                            new ImageAssetSource(entryPath, sourcePk3Path, null);
                    }
                }

                break;
            case ".wav" or ".mp3":
                Add(AssetKind.Sound, path);
                break;
            case ".efx":
                Add(AssetKind.Effect, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
            case ".vwp":
                Add(AssetKind.VehicleWeapon, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
            case ".veh":
                Add(AssetKind.Vehicle, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
            case ".npc":
                Add(AssetKind.Npc, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
        }
    }
}
