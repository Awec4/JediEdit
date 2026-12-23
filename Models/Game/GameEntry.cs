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

    /// <summary>Index among the top-level named blocks, used to target the exact
    /// instance when a file defines duplicate block names.</summary>
    public int BlockIndex { get; init; } = -1;

    public string DisplayName => BlockPath ?? File.FileName;

    internal static List<GameEntry> ForBlocks(GameFile file, bool includeEmpty)
    {
        var entries = file.Document.Tokens.OfType<JediEdit.Models.Fa.FaBlockToken>()
            .Where(b => b.Key.Length > 0)
            .Select((b, i) => new GameEntry(file) { BlockPath = b.Key, BlockIndex = i })
            .ToList();
        if (includeEmpty && entries.Count == 0) entries.Add(new GameEntry(file));
        return entries;
    }

    /// <summary>Resolves the top-level block this entry represents, if any.</summary>
    public JediEdit.Models.Fa.FaBlockToken? ResolveBlock()
    {
        if (BlockPath == null)
        {
            return null;
        }

        var blocks = File.Document.Tokens
            .OfType<JediEdit.Models.Fa.FaBlockToken>()
            .Where(b => b.Key.Length > 0)
            .ToList();
        if (BlockIndex >= 0 && BlockIndex < blocks.Count &&
            blocks[BlockIndex].Key.Equals(BlockPath, StringComparison.OrdinalIgnoreCase))
        {
            return blocks[BlockIndex];
        }

        return blocks.FirstOrDefault(b => b.Key.Equals(BlockPath, StringComparison.OrdinalIgnoreCase));
    }

    public string Extension => File.Extension;

    public string Origin => File.OriginDescription;

    /// <summary>True when another file or material definition takes priority.</summary>
    public bool IsShadowed { get; internal set; }

    /// <summary>True when this copy wins the priority order among duplicates.</summary>
    public bool IsDuplicateWinner { get; internal set; }

    /// <summary>Competing file copies or active material definitions (1 = unique).</summary>
    public int DuplicateCount { get; internal set; } = 1;

    /// <summary>Source of the winning file or definition.</summary>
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
            var files = group.Select(e => e.File).Distinct().ToList();
            var ordered = ByPriority(files).ToList();
            var entriesByFile = group.GroupBy(e => e.File).ToDictionary(
                g => g.Key, g => g.ToList());

            foreach (var file in files)
            {
                foreach (var entry in entriesByFile[file])
                {
                    entry.DuplicateCount = files.Count;
                    entry.IsDuplicateWinner = false;
                    entry.IsShadowed = false;
                    entry.DuplicateSummary = string.Empty;
                }
            }

            if (ordered.Count == 1)
            {
                continue;
            }

            string summary = $"{ordered.Count} copies (winner: {ordered[0].OriginDescription})";
            foreach (var entry in entriesByFile[ordered[0]])
            {
                entry.IsDuplicateWinner = true;
                entry.DuplicateSummary = summary;
            }

            string shadowedSummary = $"shadowed by {ordered[0].OriginDescription}";
            foreach (var shadowedFile in ordered.Skip(1))
            {
                foreach (var entry in entriesByFile[shadowedFile])
                {
                    entry.IsShadowed = true;
                    entry.DuplicateSummary = shadowedSummary;
                }
            }
        }
    }

    internal static IOrderedEnumerable<GameFile> ByPriority(IEnumerable<GameFile> files) =>
        files.OrderByDescending(Rank)
            .ThenByDescending(e => e, Comparer<GameFile>.Create(CompareWithinRank));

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
