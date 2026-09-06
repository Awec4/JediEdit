using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

public sealed record MapTeamLink(string MapName, string TeamName, string SourceDescription);

/// <summary>
/// Map linkage graph (feature 11 groundwork): maps (.siege) → team names, and
/// .siege/.team UseTeam references. UI consumption lands in M3.
/// </summary>
public sealed class MapLink
{
    private readonly List<MapTeamLink> _links = new();

    public IReadOnlyList<MapTeamLink> Links => _links;

    public IEnumerable<string> TeamsForMap(string mapName) =>
        _links.Where(l => string.Equals(l.MapName, mapName, StringComparison.OrdinalIgnoreCase))
            .Select(l => l.TeamName)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    public void AddFromSiegeDocument(GameFile file, FaDocument document)
    {
        string mapName = System.IO.Path.GetFileNameWithoutExtension(file.EntryPath);

        var teamsBlock = document.FindBlock("Teams");
        if (teamsBlock != null)
        {
            foreach (var kv in teamsBlock.Children.OfType<FaKeyValueToken>())
            {
                if (kv.Key.StartsWith("team", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
                {
                    _links.Add(new MapTeamLink(mapName, kv.Value, file.OriginDescription));
                }
            }
        }

        foreach (var kv in document.Tokens.OfType<FaKeyValueToken>())
        {
            if (string.Equals(kv.Key, "UseTeam", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0)
            {
                _links.Add(new MapTeamLink(mapName, kv.Value, file.OriginDescription));
            }
        }

        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            var useTeam = block.Children.OfType<FaKeyValueToken>()
                .FirstOrDefault(k => string.Equals(k.Key, "UseTeam", StringComparison.OrdinalIgnoreCase));
            if (useTeam != null && useTeam.Value.Length > 0)
            {
                _links.Add(new MapTeamLink(mapName, useTeam.Value, file.OriginDescription));
            }
        }
    }
}
