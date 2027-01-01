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
    private readonly System.Threading.Lock _fileGate = new();
    private int _addOrderCounter;

    public GameProfile(ProfileSettings settings) : this(settings, null) { }

    internal GameProfile(ProfileSettings settings, ShaderResolver? shaders)
    {
        settings.NormalizePaths();
        Settings = settings;
        Assets = new(Files, _fileGate, shaders);
        Textures = new TextureLoader(this);
        Vehicles = new VehicleDiagnostics(this);
    }

    public ProfileSettings Settings { get; private set; }

    /// <summary>Updates profile metadata without discarding loaded files/assets.</summary>
    public void UpdateSettings(ProfileSettings settings)
    {
        settings.NormalizePaths();
        Settings = settings;
        ClearModelCaches();
        Textures.Clear();
    }

    public string Name => Settings.Name;
    public GameKind Kind => Settings.Kind;

    public List<GameFile> Files { get; } = new();

    public AssetIndex Assets { get; private set; }
    internal MapTargetIndex MapTargets { get; } = new();
    internal GlaCache Animations { get; } = new();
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

    /// <summary>The weapons with a pickup item, or null in games other than SWGL. As <see cref="MapLinks"/>, it
    /// is rebuilt on access after an edit: call it on the UI thread and hand the result to workers.</summary>
    public WeaponItems? WeaponItems(EnumDataService enums)
    {
        if (Kind != GameKind.SWGL) return null;
        if (_weaponItems == null || _weaponItems.Sources.Exists(s => s.File.Revision != s.Revision))
        {
            var sources = Files.Where(Services.WeaponItems.IsSource).Select(f => (File: f, f.Revision)).ToList();
            _weaponItems = new(new WeaponItems(sources.Select(s => s.File), enums), sources);
        }

        return _weaponItems.Items;
    }

    private sealed record WeaponSnapshot(WeaponCatalog Catalog, (GameFile File, int Revision)[] Sources)
    {
        internal bool Current => Sources.All(s => s.File.Revision == s.Revision);
    }

    private WeaponSnapshot? _weapons;

    internal WeaponCatalog Weapons
    {
        get
        {
            while (true)
            {
                (GameFile File, int Revision)[] sources;
                lock (_fileGate)
                {
                    if (_weapons is { Current: true }) return _weapons.Catalog;
                    sources = Files.Where(WeaponCatalog.IsSource).Select(f => (f, f.Revision)).ToArray();
                }

                // Form commits can already hold a document lock when refreshing the grid.
                // Never acquire a document lock while holding the inventory lock.
                var snapshot = new WeaponSnapshot(new WeaponCatalog(sources.Select(s => s.File)), sources);
                lock (_fileGate)
                {
                    if (_weapons is { Current: true }) return _weapons.Catalog;
                    if (!snapshot.Current || !Files.Where(WeaponCatalog.IsSource).SequenceEqual(sources.Select(s => s.File)))
                        continue;
                    _weapons = snapshot;
                    return snapshot.Catalog;
                }
            }
        }
    }

    private sealed record ItemSnapshot(WeaponItems Items, List<(GameFile File, int Revision)> Sources);

    // Null after the list of files changed.
    private ItemSnapshot? _weaponItems;

    /// <summary>What the loaded effects need. As <see cref="MapLinks"/>, it is rebuilt on access after an
    /// edit: call it on the UI thread and hand the result to workers.</summary>
    public EffectDependencies Effects(TemplateService templates)
    {
        var cache = _effectCache;
        if (_effects is { } effects && effects.Cache == cache && effects.Value.IsCurrent(this)) return effects.Value;
        var created = new EffectDependencies(this, templates, cache);
        _effects = (created, cache);
        return created;
    }

    /// <summary>The last result of <see cref="Effects"/>, possibly outdated.</summary>
    internal EffectDependencies? LastEffects => _effects?.Value;

    private (EffectDependencies Value, EffectDependencies.Cache Cache)? _effects;

    // Replaced when files or assets change.
    private EffectDependencies.Cache _effectCache = new();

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

    private void ClearModelCaches()
    {
        Animations.Clear();
        _effectCache = new();
        Vehicles.Clear();
    }

    internal void RegisterLooseAsset(string path)
    {
        ClearModelCaches();
        if (_looseSources.TryAdd(path, _addOrderCounter))
        {
            if (!_indexesOutdated) Assets.RegisterLooseFile(path, _addOrderCounter);
            _addOrderCounter++;
        }
        else
        {
            Textures.Clear();
        }
    }

    public void AddFile(GameFile file)
    {
        using var scope = _fileGate.EnterScope();
        file.SetAddOrder(_addOrderCounter++);
        if (file.LoosePath != null)
        {
            ClearModelCaches();
            _looseSources[file.LoosePath] = file.AddOrder;
            if (!_indexesOutdated) Assets.RegisterLooseFile(file.LoosePath, file.AddOrder);
        }
        Files.Add(file);
        if (IsLinkSource(file)) _mapLinks = null;
        if (WeaponCatalog.IsSource(file)) _weapons = null;
        if (Services.WeaponItems.IsSource(file)) _weaponItems = null;
        if (EffectDependencies.IsSource(file)) _effectCache = new();
        if (!_indexesOutdated && file.IsMaterialFile) Shaders.Register(file);
    }

    internal void InstallArchive(string path, List<AssetMember> entries, List<GameFile> files)
    {
        using var scope = _fileGate.EnterScope();
        ClearModelCaches();
        if (_archives.TryAdd(path, entries))
        {
            if (!_indexesOutdated)
                foreach (var entry in entries)
                    if (!entry.IsArchiveRoot && !entry.IsDirectory) Assets.AddFromArchiveEntry(entry.Name, path);
            foreach (var file in files) AddIndexedFile(file);
            return;
        }

        BeginReplacement();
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
        using var scope = _fileGate.EnterScope();
        if (!readPaths.Any(_looseSources.ContainsKey))
        {
            foreach (var file in files) AddIndexedFile(file);
            return;
        }

        var replacements = files.ToDictionary(f => f.LoosePath!, ProfileSettings.PathComparer);
        BeginReplacement();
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
        if (!_indexesOutdated) FileService.IndexTextFile(this, file);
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

    private void BeginReplacement()
    {
        if (_indexesOutdated) return;
        // Freeze the old inventory even if more sources arrive before the batch ends.
        Assets.DetachFiles();
        Shaders.Detach();
        _indexesOutdated = true;
    }

    private void RebuildIndexes()
    {
        using var scope = _fileGate.EnterScope();
        _mapLinks = null;
        _weaponItems = null;
        _weapons = null;
        _indexesOutdated = _deferIndexes;
        if (_deferIndexes) return;

        ClearModelCaches();
        Assets = new(Files, _fileGate) { Catalog = Assets.Catalog, Suggestions = Assets.Suggestions };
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
            if (file.IsMaterialFile) Shaders.Register(file);
            FileService.IndexTextFile(this, file);
        }
        Textures.Clear();
    }

    internal bool BotField(string field, string value)
    {
        value = value.Replace('\\', '/').TrimStart('/');
        if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return true;
        if (field == "personality") return BotPersonality(value) != null;
        if (field == "model")
        {
            string[] parts = value.Split('/');
            return parts.Length <= 2 && parts.All(p => p.Length > 0 && p is not "." and not "..") &&
                Assets.GetNames(AssetKind.PlayerModel).Contains(parts[0], StringComparer.OrdinalIgnoreCase);
        }
        return Assets.GetNames(AssetKind.Saber).Contains(value, StringComparer.OrdinalIgnoreCase);
    }

    internal GameFile? BotPersonality(string value)
    {
        string? path = AssetIndex.GamePath(value.Replace('\\', '/').TrimStart('/'));
        if (path == null || !path.EndsWith(".jkb", StringComparison.OrdinalIgnoreCase)) return null;
        var winner = DuplicateResolver.Winner(Files.Where(f => f.Extension == ".jkb" &&
            (path.Equals(f.NormalizedPath, StringComparison.OrdinalIgnoreCase) ||
             f.LoosePath != null && f.LoosePath.Replace('\\', '/').EndsWith("/" + path, StringComparison.OrdinalIgnoreCase))));
        return winner is { IsUnavailable: false } ? winner : null;
    }

    internal GameFile? ArenaMap(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
            name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '"')) return null;
        string path = $"maps/{name}.bsp";
        return DuplicateResolver.Winner(Files.Where(f => f.Extension == ".bsp" &&
            (f.NormalizedPath.Equals(path, StringComparison.OrdinalIgnoreCase) ||
             f.LoosePath != null && f.NormalizedPath.Equals($"{name}.bsp", StringComparison.OrdinalIgnoreCase))));
    }

    public IEnumerable<GameEntry> BuildEntries(JediEdit.Services.TemplateService? templates = null)
    {
        var entries = new List<GameEntry>();
        bool materialRows = templates?.FindForExtension(".shader")?.IsBlockEntries == true;
        foreach (var file in Files)
        {
            var template = templates?.FindForFile(file.EntryPath, Kind);
            if (file.IsMaterialFile && materialRows)
            {
                // Includes one ranked whole-file row for an unavailable placeholder.
                entries.AddRange(Shaders.EntriesFor(file));
            }
            // One whole-file row: the placeholder takes part in duplicate resolution
            // (it can be the winner the game uses) but has no blocks.
            else if (file.IsUnavailable || template?.Format == "holster" && file.IsRichText)
            {
                entries.Add(new GameEntry(file));
            }
            else if (template?.IsBlockEntries == true)
            {
                bool staged = template.Fields.Any(f => f.Type == "anonymousBlocks");
                // Formats such as items.dat and .wpn consist of anonymous blocks and must
                // stay reachable while empty. Elsewhere anonymous blocks have no usable name.
                bool anonymous = template.HasAnonymousEntries;
                entries.AddRange(GameEntry.ForBlocks(file, includeEmpty: staged || anonymous, includeAnonymous: anonymous));
            }
            else
            {
                entries.Add(new GameEntry(file));
            }
        }

        // Shader rows have already been ranked by both file path and material name.
        DuplicateResolver.ResolvePaths(entries.Where(e => !materialRows || !e.File.IsMaterialFile));
        if (materialRows)
        {
            foreach (var entry in entries.Where(e => e.File.IsMaterialFile))
                entry.RendererNotes = Shaders.CompareRenderers(entry);
        }
        WeaponCatalog? weapons = null;
        foreach (var entry in entries.Where(e => e.Extension == ".wpn"))
            entry.Weapons = weapons ??= Weapons;
        foreach (var entry in entries.Where(e => e.Extension == ".arena")) entry.ResolveMap = ArenaMap;
        foreach (var entry in entries.Where(e => KnownFormats.IsBot(e.File.EntryPath))) entry.ResolveBotField = BotField;
        if (Kind == GameKind.SWGL)
            foreach (var entry in entries.Where(e => KnownFormats.IsPlayerDefinition(e.File.EntryPath)))
                entry.PlayerAssets = Assets;
        DuplicateResolver.CompareContents(entries);
        return entries;
    }
}
