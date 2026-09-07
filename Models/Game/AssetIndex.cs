using System;
using System.Collections.Generic;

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

    public IReadOnlyCollection<string> GetNames(AssetKind kind) =>
        _names.TryGetValue(kind, out var set) ? set : (IReadOnlyCollection<string>)Array.Empty<string>();

    public int Count { get; private set; }

    public void Add(AssetKind kind, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        if (!_names.TryGetValue(kind, out var set))
        {
            set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            _names[kind] = set;
        }

        if (set.Add(name))
        {
            Count++;
        }
    }

    public void AddFromArchiveEntry(string entryName)
    {
        string path = entryName.Replace('\\', '/').ToLowerInvariant();
        string lower = path.ToLowerInvariant();

        if (lower.StartsWith("models/players/") && lower.EndsWith(".glm"))
        {
            // models/players/<model>/*.glm
            var parts = path.Split('/');
            if (parts.Length >= 3)
            {
                Add(AssetKind.PlayerModel, parts[2]);
            }

            return;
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
