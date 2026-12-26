using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services;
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
        settings.NormalizePaths();
        Settings = settings;
        Textures = new TextureLoader(this);
        Vehicles = new VehicleDiagnostics(this);
    }

    public ProfileSettings Settings { get; private set; }

    /// <summary>Updates profile metadata without discarding loaded files/assets.</summary>
    public void UpdateSettings(ProfileSettings settings)
    {
        settings.NormalizePaths();
        Settings = settings;
        Vehicles.Clear();
        Textures.Clear();
    }

    public string Name => Settings.Name;
    public GameKind Kind => Settings.Kind;

    public List<GameFile> Files { get; } = new();

    public AssetIndex Assets { get; private set; } = new();
    public VehicleDiagnostics Vehicles { get; }
    public TextureLoader Textures { get; }
    public ShaderResolver Shaders => Assets.Shaders;

    /// <summary>Links between maps, teams and classes. Rebuilt on access after one of the
    /// files they come from was loaded, edited or reverted. This reads documents that the user
    /// can edit, so call it on the UI thread and hand the result, which never changes, to workers.</summary>
    public MapLink MapLinks
    {
        get
        {
            if (_mapLinks == null || _mapLinks.Sources.Exists(s => s.File.Revision != s.Revision))
            {
                var sources = Files.Where(IsLinkSource).Select(f => (File: f, f.Revision)).ToList();
                _mapLinks = new(MapLink.From(sources.Select(s => s.File)), sources);
            }

            return _mapLinks.Links;
        }
    }

    private static bool IsLinkSource(GameFile file) => file.Extension is ".siege" or ".team" or ".mbtc";

    private sealed record LinkSnapshot(MapLink Links, List<(GameFile File, int Revision)> Sources);

    // Null after the list of files changed.
    private LinkSnapshot? _mapLinks;

    // Keep archive inventories so a refresh can remove stale names without
    // reopening other sources or losing their in-memory edits.
    private readonly Dictionary<string, List<AssetMember>> _archives = new(ProfileSettings.PathComparer);
    private readonly Dictionary<string, int> _looseSources = new(ProfileSettings.PathComparer);

    internal IEnumerable<AssetMember> ArchiveMembers => _archives.Values.SelectMany(entries => entries);
    internal IReadOnlyDictionary<string, int> LooseSources => _looseSources;

    internal void RegisterLooseAsset(string path)
    {
        Vehicles.Clear();
        if (_looseSources.TryAdd(path, _addOrderCounter))
        {
            Assets.RegisterLooseFile(path, _addOrderCounter++);
        }
        else
        {
            Textures.Clear();
        }
    }

    public void AddFile(GameFile file)
    {
        file.SetAddOrder(_addOrderCounter++);
        if (file.LoosePath != null)
        {
            Vehicles.Clear();
            _looseSources[file.LoosePath] = file.AddOrder;
            Assets.RegisterLooseFile(file.LoosePath, file.AddOrder);
        }
        Files.Add(file);
        if (IsLinkSource(file)) _mapLinks = null;
        if (file.Extension == ".shader") Shaders.Register(file);
    }

    internal void InstallArchive(string path, List<AssetMember> entries, List<GameFile> files)
    {
        Vehicles.Clear();
        if (_archives.TryAdd(path, entries))
        {
            foreach (var entry in entries)
                if (!entry.IsArchiveRoot && !entry.IsDirectory) Assets.AddFromArchiveEntry(entry.Name, path);
            foreach (var file in files) AddIndexedFile(file);
            return;
        }

        _archives[path] = entries;
        bool Matches(GameFile file) => ProfileSettings.PathComparer.Equals(file.SourcePk3Path, path);
        int index = Files.FindIndex(Matches);
        Files.RemoveAll(Matches);
        foreach (var file in files) file.SetAddOrder(_addOrderCounter++);
        Files.InsertRange(index < 0 ? Files.Count : index, files);
        RebuildIndexes();
    }

    internal void InstallLooseFiles(List<GameFile> files, HashSet<string> readPaths)
    {
        if (!readPaths.Any(_looseSources.ContainsKey))
        {
            foreach (var file in files) AddIndexedFile(file);
            return;
        }

        var replacements = files.ToDictionary(f => f.LoosePath!, ProfileSettings.PathComparer);
        for (int i = Files.Count - 1; i >= 0; i--)
        {
            if (Files[i].LoosePath is not string path || !readPaths.Contains(path)) continue;
            if (replacements.Remove(path, out var replacement))
            {
                replacement.SetAddOrder(Files[i].AddOrder);
                Files[i] = replacement;
            }
            else
            {
                // A previously editable .dat can become binary.
                Files.RemoveAt(i);
            }
        }

        foreach (var file in replacements.Values) AddFile(file);
        RebuildIndexes();
    }

    private void AddIndexedFile(GameFile file)
    {
        AddFile(file);
        FileService.IndexTextFile(this, file);
    }

    private bool _deferIndexes;
    private bool _indexesOutdated;

    /// <summary>Runs several installs. Replacing a source needs a full index rebuild,
    /// so this does one at the end instead of one per source. Until then the indexes
    /// can still describe replaced files.</summary>
    internal void InstallTogether(Action install)
    {
        _deferIndexes = true;
        try
        {
            install();
        }
        finally
        {
            _deferIndexes = false;
            if (_indexesOutdated) RebuildIndexes();
        }

        // Read the files here, on the loading thread, instead of when the first form opens.
        _ = MapLinks;
    }

    private void RebuildIndexes()
    {
        _mapLinks = null;
        _indexesOutdated = _deferIndexes;
        if (_deferIndexes) return;

        Shaders.Clear();
        Vehicles.Clear();
        Assets = new();
        foreach (var (path, entries) in _archives)
        {
            foreach (var entry in entries)
                if (!entry.IsArchiveRoot && !entry.IsDirectory) Assets.AddFromArchiveEntry(entry.Name, path);
        }
        foreach (var (path, order) in _looseSources.OrderBy(pair => pair.Value))
        {
            Assets.RegisterLooseFile(path, order);
        }
        foreach (var file in Files)
        {
            if (file.Extension == ".shader") Shaders.Register(file);
            FileService.IndexTextFile(this, file);
        }
        Textures.Clear();
    }

    public IEnumerable<GameEntry> BuildEntries(JediEdit.Services.TemplateService? templates = null)
    {
        var entries = new List<GameEntry>();
        bool materialRows = templates?.FindForExtension(".shader")?.IsBlockEntries == true;
        foreach (var file in Files)
        {
            var template = templates?.FindForFile(file.EntryPath);
            if (file.Extension == ".shader" && materialRows)
            {
                entries.AddRange(Shaders.EntriesFor(file));
            }
            else if (template?.IsBlockEntries == true)
            {
                bool staged = template.Fields.Any(f => f.Type == "anonymousBlocks");
                // File-name scoped formats (items.dat) consist of anonymous blocks and must
                // stay reachable while empty. Elsewhere anonymous blocks have no usable name.
                bool fileScoped = template.FileNames is { Count: > 0 };
                entries.AddRange(GameEntry.ForBlocks(file, includeEmpty: staged || fileScoped, includeAnonymous: fileScoped));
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
