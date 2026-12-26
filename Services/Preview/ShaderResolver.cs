using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

/// <summary>Indexes named definitions, never inferring a material from the filename.</summary>
public sealed class ShaderResolver
{
    private sealed record Index(Dictionary<GameFile, List<GameEntry>> Rows, Dictionary<string, GameEntry> Winners);

    private readonly List<GameFile> _files = new();
    private readonly object _gate = new();
    private Index? _index;

    // Loading stays lazy. Stage and property edits leave names intact and ResolveBlock
    // reads the current document. Raw replacements and reverts can change the names.
    internal void Register(GameFile file)
    {
        lock (_gate)
        {
            _files.Add(file);
            file.DocumentReplaced += Invalidate;
            _index = null;
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            foreach (var file in _files) file.DocumentReplaced -= Invalidate;
            _files.Clear();
            _index = null;
        }
    }

    private void Invalidate()
    {
        lock (_gate) _index = null;
    }

    private Index Current
    {
        get
        {
            lock (_gate) return _index ??= BuildIndex();
        }
    }

    /// <summary>The same instance until the index is rebuilt.</summary>
    public IReadOnlyCollection<string> Names => Current.Winners.Keys;

    public GameEntry? Resolve(string name) => Current.Winners.GetValueOrDefault(Normalize(name));

    internal IEnumerable<GameEntry> EntriesFor(GameFile file) => Current.Rows[file];

    private Index BuildIndex()
    {
        var ordered = DuplicateResolver.ByPriority(_files).ToList();
        // Even an empty replacement masks every definition in the lower-priority file.
        var rows = ordered.ToDictionary(file => file, file => GameEntry.ForBlocks(file, includeEmpty: true));
        DuplicateResolver.ResolvePaths(rows.Values.SelectMany(entries => entries));

        var winners = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);
        var active = ordered.SelectMany(file => rows[file])
            .Where(e => !e.IsShadowed && e.BlockPath != null);
        foreach (var group in active.GroupBy(e => Normalize(e.BlockPath!), StringComparer.OrdinalIgnoreCase))
        {
            // Within one archive or document the first loaded definition breaks ties.
            var winner = group.First();
            winners.Add(group.Key, winner);
            int count = group.Count();
            if (count == 1) continue;

            string source = $"{winner.File.OriginDescription}, {winner.File.EntryPath}, block {winner.BlockIndex + 1}";
            var materialGroup = new OverrideGroup(group);
            foreach (var entry in group)
            {
                entry.MaterialGroup = materialGroup;
                entry.IsDuplicateWinner = entry == winner;
                entry.IsShadowed = entry != winner;
                entry.DuplicateCount = count;
                entry.DuplicateSummary = entry == winner
                    ? $"{count} definitions of '{group.Key}' (winner: {source}{DuplicateResolver.DownloadNote(entry.File)})"
                    : $"Material '{entry.BlockPath}' is shadowed by {source}{DuplicateResolver.DownloadNote(entry.File)}.";
            }
        }

        return new Index(rows, winners);
    }

    private static string Normalize(string name) => name.Trim().Replace('\\', '/');
}
