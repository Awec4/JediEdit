using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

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

    public void AddFromSiegeDocument(GameFile file, FaDocument document)
    {
        string mapName = Path.GetFileNameWithoutExtension(file.EntryPath);

        foreach (var kv in document.Tokens.OfType<FaKeyValueToken>())
        {
            if (string.Equals(kv.Key, "UseTeam", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
            {
                AddMapTeam(mapName, kv.Value.Trim(), file.OriginDescription);
            }
        }

        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            var useTeam = block.Children.OfType<FaKeyValueToken>()
                .FirstOrDefault(k => string.Equals(k.Key, "UseTeam", StringComparison.OrdinalIgnoreCase));
            if (useTeam != null && useTeam.Value.Length > 0)
            {
                AddMapTeam(mapName, useTeam.Value.Trim(), file.OriginDescription);
            }
        }
    }

    /// <summary>Indexes a JA .team file: its Classes block values name .scl files.</summary>
    public void AddFromTeamDocument(GameFile file, FaDocument document)
    {
        var aliases = FileAliases(file, document);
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

            foreach (string alias in aliases)
            {
                AddTeamClass(alias, kv.Value.Trim(), file.OriginDescription);
            }
        }
    }

    /// <summary>Indexes an MBTC team file: Classes and SubclassesForClassN block
    /// values name .mbch files.</summary>
    public void AddFromMbtcDocument(GameFile file, FaDocument document)
    {
        var aliases = FileAliases(file, document);

        var classes = document.Tokens.OfType<FaBlockToken>()
            .FirstOrDefault(b => b.Key.Equals("Classes", StringComparison.OrdinalIgnoreCase));
        if (classes != null)
        {
            foreach (var kv in classes.Children.OfType<FaKeyValueToken>())
            {
                if (kv.Key.StartsWith("class", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
                {
                    foreach (string alias in aliases)
                    {
                        AddTeamClass(alias, kv.Value.Trim(), file.OriginDescription);
                    }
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
                    foreach (string alias in aliases)
                    {
                        AddTeamClass(alias, kv.Value.Trim(), file.OriginDescription);
                    }
                }
            }
        }
    }

    private void AddMapTeam(string mapName, string teamName, string source)
    {
        lock (_gate)
        {
            if (_links.Any(l =>
                    string.Equals(l.MapName, mapName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(l.TeamName, teamName, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            _links.Add(new MapTeamLink(mapName, teamName, source));
        }
    }

    private void AddTeamClass(string teamName, string className, string source)
    {
        lock (_gate)
        {
            if (_teamClasses.Any(l =>
                    string.Equals(l.TeamName, teamName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(l.ClassName, className, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            _teamClasses.Add(new TeamClassLink(teamName, className, source));
        }
    }

    /// <summary>Names a team/class file is referenced by: the file stem and the
    /// internal `name` value (which can differ from the filename).</summary>
    private static IReadOnlyList<string> FileAliases(GameFile file, FaDocument document)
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
