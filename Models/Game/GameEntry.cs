using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services;

namespace JediEdit.Models.Game;

/// <summary>
/// One grid row: a whole file (M1) or later a block inside one
/// (entryType "block" templates). Carries duplicate-resolution results.
/// </summary>
public sealed class GameEntry
{
    public GameEntry(GameFile file)
    {
        File = file;
    }

    public GameFile File { get; }
    public string? BlockPath { get; init; }

    public string DisplayName => File.FileName;

    public string Extension => File.Extension;

    public string Origin => File.OriginDescription;

    /// <summary>True when another copy of the same path wins the game's priority order.</summary>
    public bool IsShadowed { get; internal set; }

    /// <summary>True when this copy wins the priority order among duplicates.</summary>
    public bool IsDuplicateWinner { get; internal set; }

    /// <summary>How many copies of this path were loaded (1 = unique).</summary>
    public int DuplicateCount { get; internal set; } = 1;

    /// <summary>Origins of every copy, winner first.</summary>
    public string DuplicateSummary { get; internal set; } = string.Empty;
}

/// <summary>
/// Resolves duplicates (feature 7): entries group by normalized path (lowercase,
/// '/'); the winner follows game priority — dl_ paks, then paks by
/// <see cref="Pk3Ordering"/> (last-sorted wins), then loose files (later loaded
/// wins). Mirrors fs_dirbeforepak 0.
/// </summary>
public static class DuplicateResolver
{
    public static void Resolve(IEnumerable<GameEntry> entries)
    {
        foreach (var group in entries.GroupBy(e => e.File.NormalizedPath))
        {
            var ordered = group
                .OrderByDescending(e => Rank(e.File))
                .ThenByDescending(e => e.File, Comparer<GameFile>.Create(CompareWithinRank))
                .ToList();

            foreach (var entry in group)
            {
                entry.DuplicateCount = group.Count();
                entry.IsDuplicateWinner = false;
                entry.IsShadowed = false;
            }

            if (ordered.Count == 1)
            {
                ordered[0].DuplicateCount = 1;
                continue;
            }

            ordered[0].IsDuplicateWinner = true;
            foreach (var shadowed in ordered.Skip(1))
            {
                shadowed.IsShadowed = true;
            }

            ordered[0].DuplicateSummary = $"{ordered.Count} copies (winner: {ordered[0].File.OriginDescription})";
            foreach (var entry in ordered.Skip(1))
            {
                entry.DuplicateSummary = $"shadowed by {ordered[0].File.OriginDescription}";
            }
        }
    }

    private static int Rank(GameFile file) => file.SourcePk3Path != null
        ? (IsDownloadPak(file.SourcePk3Path) ? 2 : 1)
        : 0;

    private static int CompareWithinRank(GameFile a, GameFile b)
    {
        // pk3s: last-sorted (FS_PathCmp) wins; loose: later-loaded wins.
        if (a.SourcePk3Path != null && b.SourcePk3Path != null)
        {
            return Pk3Ordering.Compare(
                System.IO.Path.GetFileName(a.SourcePk3Path),
                System.IO.Path.GetFileName(b.SourcePk3Path));
        }

        return a.AddOrder.CompareTo(b.AddOrder);
    }

    private static bool IsDownloadPak(string pakPath)
    {
        var name = System.IO.Path.GetFileName(pakPath);
        return name.Length >= 3 && name.AsSpan(0, 3).Equals("dl_", StringComparison.OrdinalIgnoreCase);
    }
}
