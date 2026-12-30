using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Rendering;

namespace JediEdit.Services.Preview;

/// <summary>Indexes named definitions, never inferring a material from the filename. Every target lists
/// <c>.shader</c> files. For each one, Rend2 reads the <c>.mtr</c> at the same path instead if it has any content.</summary>
public sealed partial class ShaderResolver
{
    /// <param name="Winners">Definitions Classic and Vulkan use.</param>
    /// <param name="Rend2">Definitions Rend2 uses. The same instance as <paramref name="Winners"/> without replacements.</param>
    /// <param name="Shaders">The active .shader file for each .mtr path.</param>
    /// <param name="Replacements">The .mtr files Rend2 reads, by the .shader file they replace.</param>
    private sealed record Index(Dictionary<GameFile, List<GameEntry>> Rows, Dictionary<string, GameEntry> Winners,
        Dictionary<string, GameEntry> Rend2, Dictionary<string, GameFile> Shaders,
        Dictionary<GameFile, GameFile> Replacements);

    private readonly List<GameFile> _files = new();
    private readonly object _gate = new();
    private Index? _index;

    // A read-only scan must not leave subscriptions on the profile's long-lived files.
    internal static ShaderResolver Snapshot(IEnumerable<GameFile> files)
    {
        var resolver = new ShaderResolver();
        resolver._files.AddRange(files);
        return resolver;
    }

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

    // Existing pickers can still resolve materials against this inventory.
    internal void Detach()
    {
        lock (_gate)
        {
            foreach (var file in _files) file.DocumentReplaced -= Invalidate;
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

    /// <summary>Material names in the default renderer. The same instance until the index is rebuilt.</summary>
    public IReadOnlyCollection<string> Names => Current.Winners.Keys;

    public GameEntry? Resolve(string name, GameRenderer target = GameRenderer.Classic) =>
        Winners(Current, target).GetValueOrDefault(Normalize(name));

    /// <summary>The definition a model, skin or effect means. They often name a material with an image extension.</summary>
    internal GameEntry? ResolveReference(string name, GameRenderer target = GameRenderer.Classic)
    {
        name = name.Trim();
        return Resolve(name, target) ?? (Path.GetExtension(name) is { Length: > 0 } extension
            ? Resolve(name[..^extension.Length], target) : null);
    }

    internal IEnumerable<GameEntry> EntriesFor(GameFile file) => Current.Rows[file];

    /// <summary>The .mtr file Rend2 reads instead of <paramref name="shader"/>, if its text was
    /// not loaded and its definitions are therefore unknown.</summary>
    internal GameFile? UnavailableReplacement(GameFile shader) =>
        Current.Replacements.GetValueOrDefault(shader) is { IsUnavailable: true } file ? file : null;

    private static Dictionary<string, GameEntry> Winners(Index index, GameRenderer target) =>
        target == GameRenderer.Rend2 ? index.Rend2 : index.Winners;

    private Index BuildIndex()
    {
        var ordered = DuplicateResolver.ByPriority(_files).ToList();
        // Even an empty replacement masks every definition in the lower-priority file.
        var rows = ordered.ToDictionary(file => file, file => GameEntry.ForBlocks(file, includeEmpty: true));
        // The extension is part of the path, so .shader and .mtr copies are ranked separately.
        DuplicateResolver.ResolvePaths(rows.Values.SelectMany(entries => entries));

        var active = ordered.Where(file => !rows[file][0].IsShadowed).ToList();
        var shaders = active.Where(file => file.Extension == ".shader").ToList();
        var materials = active.Where(file => file.Extension == ".mtr").ToDictionary(file => file.NormalizedPath);

        var replacements = new Dictionary<GameFile, GameFile>();
        foreach (var shader in shaders)
        {
            if (materials.TryGetValue(MaterialPath(shader), out var material) &&
                (material.IsUnavailable || material.ComparisonBytes.Length > 0))
                replacements.Add(shader, material);
        }

        var winners = Rank(shaders.SelectMany(file => rows[file]), rend2: false);
        // A replacement takes the place of its .shader file in the load order.
        var rend2 = replacements.Count == 0 ? winners
            : Rank(shaders.SelectMany(file => rows[replacements.GetValueOrDefault(file, file)]), rend2: true);
        return new Index(rows, winners, rend2, shaders.ToDictionary(MaterialPath), replacements);
    }

    private static Dictionary<string, GameEntry> Rank(IEnumerable<GameEntry> active, bool rend2)
    {
        var winners = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in active.Where(e => e.BlockPath != null)
                     .GroupBy(e => Normalize(e.BlockPath!), StringComparer.OrdinalIgnoreCase))
        {
            // Within one archive or document the first loaded definition breaks ties.
            var winner = group.First();
            winners.Add(group.Key, winner);
            int count = group.Count();
            if (count == 1) continue;
            // .shader rows show their rank in the default renderer, which the first pass has set.
            if (rend2 && group.All(e => e.Extension == ".shader")) continue;

            string source = $"{winner.File.OriginDescription}, {winner.File.EntryPath}, block {winner.BlockIndex + 1}";
            var materialGroup = new OverrideGroup(group);
            foreach (var entry in group)
            {
                if (rend2) entry.Rend2Group = materialGroup;
                else entry.MaterialGroup = materialGroup;
                if (rend2 && entry.Extension == ".shader") continue;
                entry.IsDuplicateWinner = entry == winner;
                entry.IsShadowed = entry != winner;
                entry.DuplicateCount = count;
                entry.DuplicateSummary = entry == winner
                    ? $"{count} definitions of '{group.Key}' (winner: {source}{DuplicateResolver.DownloadNote(entry.File)})"
                    : $"Material '{entry.BlockPath}' is shadowed by {source}{DuplicateResolver.DownloadNote(entry.File)}.";
            }
        }

        return winners;
    }

    internal static string Normalize(string name) => name.Trim().Replace('\\', '/');

    private static string MaterialPath(GameFile shader) => Path.ChangeExtension(shader.NormalizedPath, ".mtr");
}
