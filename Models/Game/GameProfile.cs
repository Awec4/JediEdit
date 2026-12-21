using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Models.Game;

/// <summary>
/// Unit of work (feature 1): owns loaded GameFiles, the asset index and the map
/// link graph for one game install / mod folder.
/// </summary>
public sealed class GameProfile
{
    private int _addOrderCounter;

    public GameProfile(ProfileSettings settings)
    {
        Settings = settings;
    }

    public ProfileSettings Settings { get; private set; }

    /// <summary>Updates profile metadata without discarding loaded files/assets.</summary>
    public void UpdateSettings(ProfileSettings settings)
    {
        Settings = settings;
    }

    public string Name => Settings.Name;
    public GameKind Kind => Settings.Kind;

    public List<GameFile> Files { get; } = new();

    public AssetIndex Assets { get; } = new();

    public MapLink MapLinks { get; } = new();

    public void AddFile(GameFile file)
    {
        // Assign the load order here (the old code passed 0 for every file, so
        // the duplicate resolver's loose-file tie-break never saw a real order).
        file.SetAddOrder(_addOrderCounter++);
        Files.Add(file);
    }

    public IEnumerable<GameEntry> BuildEntries()
    {
        var entries = Files.Select(f => new GameEntry(f)).ToList();
        DuplicateResolver.Resolve(entries);
        return entries;
    }
}
