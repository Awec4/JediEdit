using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services.Preview;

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
        Textures = new TextureLoader(this);
    }

    public ProfileSettings Settings { get; private set; }

    /// <summary>Updates profile metadata without discarding loaded files/assets.</summary>
    public void UpdateSettings(ProfileSettings settings)
    {
        Settings = settings;
        Textures.Clear();
    }

    public string Name => Settings.Name;
    public GameKind Kind => Settings.Kind;

    public List<GameFile> Files { get; } = new();

    public AssetIndex Assets { get; } = new();
    public TextureLoader Textures { get; }
    public ShaderResolver Shaders => Assets.Shaders;

    public MapLink MapLinks { get; } = new();

    internal void RegisterLooseAsset(string path) => Assets.RegisterLooseFile(path, _addOrderCounter++);

    public void AddFile(GameFile file)
    {
        // Assign the load order here (the old code passed 0 for every file, so
        // the duplicate resolver's loose-file tie-break never saw a real order).
        file.SetAddOrder(_addOrderCounter++);
        if (file.LoosePath != null)
        {
            Assets.RegisterLooseFile(file.LoosePath, file.AddOrder);
        }
        Files.Add(file);
        if (file.Extension == ".shader")
        {
            Shaders.Register(file);
        }
    }

    public IEnumerable<GameEntry> BuildEntries(JediEdit.Services.TemplateService? templates = null)
    {
        var entries = new List<GameEntry>();
        bool materialRows = templates?.FindForExtension(".shader")?.IsBlockEntries == true;
        foreach (var file in Files)
        {
            var template = templates?.FindForExtension(file.Extension);
            if (file.Extension == ".shader" && materialRows)
            {
                entries.AddRange(Shaders.EntriesFor(file));
            }
            else if (template?.IsBlockEntries == true)
            {
                entries.AddRange(GameEntry.ForBlocks(file, template.Fields.Any(f => f.Type == "anonymousBlocks")));
            }
            else
            {
                entries.Add(new GameEntry(file));
            }
        }

        // Shader rows have already been ranked by both file path and material name.
        DuplicateResolver.ResolvePaths(entries.Where(e => !materialRows || e.Extension != ".shader"));
        DuplicateResolver.CompareContents(entries);
        return entries;
    }
}
