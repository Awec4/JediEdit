using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

public sealed record MapFiles(GameFile Map, IReadOnlySet<GameFile> Teams, IReadOnlySet<GameFile> Classes,
    IReadOnlyList<string> MissingTeams, IReadOnlyList<string> MissingClasses);

public sealed record MapTeamLink(string MapName, string TeamName, string SourceDescription);

public sealed record TeamClassLink(string TeamName, string ClassName, string SourceDescription);

/// <summary>
/// Cross-file linkage graph: maps (.siege) → team config names (UseTeam),
/// teams (.mbtc/.team) → class files (.mbch/.scl). Consumed by the form's
/// "Used by maps" display and future map browsing filters.
/// </summary>
public sealed class MapLink
{
    private readonly object _gate = new();
    private readonly List<MapTeamLink> _links = new();
    private readonly List<TeamClassLink> _teamClasses = new();
    // Neither name can contain a NUL, so the joined key is unambiguous.
    private readonly HashSet<string> _linkKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _teamClassKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<GameFile, HashSet<string>> _teamsByMap = new();
    private readonly Dictionary<GameFile, IReadOnlyList<string>> _teamAliases = new();
    private readonly Dictionary<GameFile, HashSet<string>> _classesByTeamFile = new();

    public IReadOnlyList<MapTeamLink> Links
    {
        get
        {
            lock (_gate)
            {
                return _links.ToList();
            }
        }
    }

    public IReadOnlyList<TeamClassLink> TeamClasses
    {
        get
        {
            lock (_gate)
            {
                return _teamClasses.ToList();
            }
        }
    }

    public IEnumerable<string> TeamsForMap(string mapName)
    {
        lock (_gate)
        {
            return _links
                .Where(l => string.Equals(l.MapName, mapName, StringComparison.OrdinalIgnoreCase))
                .Select(l => l.TeamName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>Maps whose .siege UseTeam references the given team name/alias.</summary>
    public IReadOnlyList<string> MapsForTeam(string teamName)
    {
        lock (_gate)
        {
            return _links
                .Where(l => string.Equals(l.TeamName, teamName, StringComparison.OrdinalIgnoreCase))
                .Select(l => l.MapName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(m => m, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>Team config names that reference the given class file name/alias.</summary>
    public IReadOnlyList<string> TeamsUsingClass(string className)
    {
        lock (_gate)
        {
            return _teamClasses
                .Where(l => string.Equals(l.ClassName, className, StringComparison.OrdinalIgnoreCase))
                .Select(l => l.TeamName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public IReadOnlyList<string> MapsForClass(string className)
    {
        var maps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string team in TeamsUsingClass(className))
        {
            foreach (string map in MapsForTeam(team))
            {
                maps.Add(map);
            }
        }

        return maps.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Maps that use the selected file: direct UseTeam matches for
    /// .mbtc/.team, or the team→class chain for .mbch/.scl.</summary>
    public IReadOnlyList<string> MapsUsingFile(GameFile file, FaDocument document)
    {
        var aliases = FileAliases(file, document);
        var maps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (file.Extension is ".mbtc" or ".team")
        {
            foreach (string alias in aliases)
            {
                foreach (string map in MapsForTeam(alias))
                {
                    maps.Add(map);
                }
            }
        }
        else if (file.Extension is ".mbch" or ".scl")
        {
            foreach (string alias in aliases)
            {
                foreach (string map in MapsForClass(alias))
                {
                    maps.Add(map);
                }
            }
        }

        return maps.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static MapLink From(IEnumerable<GameFile> files)
    {
        var links = new MapLink();
        foreach (var file in files)
        {
            switch (file.Extension)
            {
                case ".siege": links.AddFromSiegeDocument(file, file.Document); break;
                case ".team": links.AddFromTeamDocument(file, file.Document); break;
                case ".mbtc": links.AddFromMbtcDocument(file, file.Document); break;
            }
        }

        return links;
    }

    /// <summary>The .siege files of the given maps, one per path. Does not read any document.</summary>
    public IReadOnlyList<GameFile> SiegeFilesFor(IEnumerable<string> mapNames)
    {
        var wanted = new HashSet<string>(mapNames, StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            return OnePerPath(_teamsByMap.Keys.Where(f => wanted.Contains(EntryPaths.Stem(f.EntryPath))));
        }
    }

    /// <summary>The team files with the given extension that list a class under any of the given
    /// names, one per path. Does not read any document.</summary>
    public IReadOnlyList<GameFile> TeamFilesUsing(IReadOnlyList<string> classNames, string extension)
    {
        lock (_gate)
        {
            return OnePerPath(_classesByTeamFile
                .Where(team => team.Key.Extension == extension && classNames.Any(team.Value.Contains))
                .Select(team => team.Key));
        }
    }

    private static List<GameFile> OnePerPath(IEnumerable<GameFile> files) => files
        .GroupBy(f => f.NormalizedPath)
        .Select(copies => DuplicateResolver.Winner(copies)!)
        .OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase)
        .ToList();

    public void AddFromSiegeDocument(GameFile file, FaDocument document)
    {
        lock (_gate) _teamsByMap[file] = new(StringComparer.OrdinalIgnoreCase);
        string mapName = EntryPaths.Stem(file.EntryPath);

        foreach (var kv in document.Tokens.OfType<FaKeyValueToken>())
        {
            if (string.Equals(kv.Key, "UseTeam", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
            {
                AddMapTeam(file, mapName, kv.Value.Trim(), file.OriginDescription);
            }
        }

        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            var useTeam = block.Children.OfType<FaKeyValueToken>()
                .FirstOrDefault(k => string.Equals(k.Key, "UseTeam", StringComparison.OrdinalIgnoreCase));
            if (useTeam != null && useTeam.Value.Length > 0)
            {
                AddMapTeam(file, mapName, useTeam.Value.Trim(), file.OriginDescription);
            }
        }
    }

    /// <summary>Indexes a JA .team file: its Classes block values name .scl files.</summary>
    public void AddFromTeamDocument(GameFile file, FaDocument document)
    {
        var aliases = FileAliases(file, document);
        lock (_gate) _teamAliases[file] = aliases;
        var classes = document.FindBlock("Classes");
        if (classes == null)
        {
            return;
        }

        foreach (var kv in classes.Children.OfType<FaKeyValueToken>())
        {
            if (!kv.Key.StartsWith("class", StringComparison.OrdinalIgnoreCase) || kv.Value.Length == 0)
            {
                continue;
            }

            AddTeamClass(file, aliases, kv.Value.Trim());
        }
    }

    /// <summary>Indexes an MBTC team file: Classes and SubclassesForClassN block
    /// values name .mbch files.</summary>
    public void AddFromMbtcDocument(GameFile file, FaDocument document)
    {
        var aliases = FileAliases(file, document);
        lock (_gate) _teamAliases[file] = aliases;

        var classes = document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals("Classes", StringComparison.OrdinalIgnoreCase));
        if (classes != null)
        {
            foreach (var kv in classes.Children.OfType<FaKeyValueToken>())
            {
                if (kv.Key.StartsWith("class", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
                {
                    AddTeamClass(file, aliases, kv.Value.Trim());
                }
            }
        }

        foreach (var block in document.Tokens.OfType<FaBlockToken>()
                     .Where(b => b.Key.StartsWith("SubclassesForClass", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var kv in block.Children.OfType<FaKeyValueToken>())
            {
                if (kv.Key.StartsWith("subclass", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
                {
                    AddTeamClass(file, aliases, kv.Value.Trim());
                }
            }
        }
    }

    /// <summary>Follow the winning map and team copies using captured aliases, without reading documents.</summary>
    public MapFiles FilesForMap(GameFile map, IEnumerable<(GameFile File, IReadOnlyList<string> Names)> classes)
    {
        lock (_gate)
        {
            var winner = DuplicateResolver.Winner(_teamsByMap.Keys.Where(f => f.NormalizedPath == map.NormalizedPath))
                ?? throw new ArgumentException("Unknown map", nameof(map));
            var teams = new HashSet<GameFile>();
            var found = new HashSet<GameFile>();
            var missingTeams = new List<string>();
            var missingClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var aliases = classes.ToDictionary(c => c.File, c => c.Names);
            var byName = OnePerPath(aliases.Keys).SelectMany(f => aliases[f].Select(name => (f, name)))
                .ToLookup(c => c.f.Extension + "/" + c.name, c => c.f, StringComparer.OrdinalIgnoreCase);
            var candidates = OnePerPath(_teamAliases.Keys);
            foreach (string name in _teamsByMap[winner])
            {
                var team = DuplicateResolver.Winner(candidates.Where(f =>
                    _teamAliases[f].Contains(name, StringComparer.OrdinalIgnoreCase)));
                if (team == null)
                {
                    missingTeams.Add(name);
                    continue;
                }
                if (!teams.Add(team) || !_classesByTeamFile.TryGetValue(team, out var names)) continue;
                string prefix = team.Extension == ".mbtc" ? ".mbch/" : ".scl/";
                foreach (string value in names)
                {
                    if (DuplicateResolver.Winner(byName[prefix + value]) is { } file) found.Add(file);
                    else missingClasses.Add(value);
                }
            }
            return new(winner, teams, found, missingTeams, missingClasses.ToList());
        }
    }

    private void AddMapTeam(GameFile file, string mapName, string teamName, string source)
    {
        lock (_gate)
        {
            _teamsByMap[file].Add(teamName);
            if (_linkKeys.Add($"{mapName}\0{teamName}"))
            {
                _links.Add(new MapTeamLink(mapName, teamName, source));
            }
        }
    }

    private void AddTeamClass(GameFile file, IReadOnlyList<string> teamNames, string className)
    {
        lock (_gate)
        {
            if (!_classesByTeamFile.TryGetValue(file, out var classes))
            {
                _classesByTeamFile.Add(file, classes = new(StringComparer.OrdinalIgnoreCase));
            }

            classes.Add(className);
            foreach (string teamName in teamNames)
            {
                if (_teamClassKeys.Add($"{teamName}\0{className}"))
                {
                    _teamClasses.Add(new TeamClassLink(teamName, className, file.OriginDescription));
                }
            }
        }
    }

    /// <summary>Names a team/class file is referenced by: the file stem and the
    /// internal `name` value (which can differ from the filename).</summary>
    public static IReadOnlyList<string> FileAliases(GameFile file, FaDocument document)
    {
        var aliases = new List<string>();
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        if (stem.Length > 0)
        {
            aliases.Add(stem);
        }

        string? name = document.FindBlock("ClassInfo")?.Children
                           .OfType<FaKeyValueToken>()
                           .FirstOrDefault(t => t.Key.Equals("name", StringComparison.OrdinalIgnoreCase))
                           ?.Value
                       ?? document.Tokens.OfType<FaKeyValueToken>()
                           .FirstOrDefault(t => t.Key.Equals("name", StringComparison.OrdinalIgnoreCase))
                           ?.Value;

        name = name?.Trim();
        if (!string.IsNullOrEmpty(name) &&
            !aliases.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            aliases.Add(name);
        }

        return aliases;
    }
}
