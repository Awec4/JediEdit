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
    Other
}

/// <summary>
/// Maps asset kinds to names discovered in loaded pk3s / loose folders
/// (feature 9 groundwork; pickers are restricted from M6).
/// </summary>
public sealed class AssetIndex
{
    private readonly Dictionary<AssetKind, SortedSet<string>> _names = new();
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

    public void AddFromArchiveEntry(string entryName)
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
            case ".tga" or ".jpg" or ".jpeg" or ".png" or ".pcx":
                Add(AssetKind.Image, path);
                break;
            case ".wav" or ".mp3":
                Add(AssetKind.Sound, path);
                break;
            case ".efx":
                Add(AssetKind.Effect, System.IO.Path.GetFileNameWithoutExtension(path));
                break;
        }
    }
}
