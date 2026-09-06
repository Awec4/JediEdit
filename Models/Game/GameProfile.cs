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

    public ProfileSettings Settings { get; }

    public string Name => Settings.Name;
    public GameKind Kind => Settings.Kind;

    public List<GameFile> Files { get; } = new();

    public AssetIndex Assets { get; } = new();

    public MapLink MapLinks { get; } = new();

    public int AddFile(GameFile file)
    {
        Files.Add(file);
        return _addOrderCounter++;
    }

    public IEnumerable<GameEntry> BuildEntries()
    {
        var entries = Files.Select(f => new GameEntry(f)).ToList();
        DuplicateResolver.Resolve(entries);
        return entries;
    }
}
