using System;
using System.Collections.Generic;
using System.Linq;
using JediEdit.Services;
using JediEdit.Services.Preview;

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
        ContentKey = file;
    }

    public GameFile File { get; }
    internal AssetIndex? PlayerAssets { get; set; }
    internal Func<string, string, bool>? ResolveBotField { get; set; }
    internal Func<string?, GameFile?>? ResolveMap { get; set; }
    internal WeaponCatalog Weapons { get; set; } = WeaponCatalog.Empty;
    public string? BlockPath { get; init; }

    /// <summary>Index among the top-level blocks, used to target the exact
    /// instance when a file defines duplicate block names or anonymous blocks
    /// (for example items.dat and weapons.dat).</summary>
    public int BlockIndex { get; init; } = -1;

    public string DisplayName => BlockPath ?? File.FileName;

    internal static List<GameEntry> ForBlocks(GameFile file, bool includeEmpty, bool includeAnonymous = false)
    {
        var blocks = TopLevelBlocks(file.Document);
        var entries = new List<GameEntry>();
        for (int i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (block.Key.Length == 0 && !includeAnonymous)
            {
                continue;
            }

            entries.Add(new GameEntry(file)
            {
                BlockPath = block.Key.Length > 0 ? block.Key : null,
                BlockIndex = i
            });
        }

        if (includeEmpty && entries.Count == 0) entries.Add(new GameEntry(file));
        return entries;
    }

    internal static List<JediEdit.Models.Fa.FaBlockToken> TopLevelBlocks(JediEdit.Models.Fa.FaDocument document) =>
        document.Tokens.OfType<JediEdit.Models.Fa.FaBlockToken>().ToList();

    /// <summary>Resolves the top-level block this entry represents, if any.</summary>
    public JediEdit.Models.Fa.FaBlockToken? ResolveBlock() =>
        BlockPath == null && BlockIndex < 0 ? null : ResolveBlock(TopLevelBlocks(File.Document));

    /// <summary>Resolves this entry among the given top-level blocks. Use it for many
    /// entries of one file, or for a copy of its document.</summary>
    internal JediEdit.Models.Fa.FaBlockToken? ResolveBlock(List<JediEdit.Models.Fa.FaBlockToken> blocks)
    {
        if (BlockPath == null && BlockIndex < 0)
        {
            return null;
        }

        if (BlockPath == null)
        {
            return BlockIndex < blocks.Count && blocks[BlockIndex].Key.Length == 0
                ? blocks[BlockIndex]
                : null;
        }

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
    internal GameFile? PathWinner { get; set; }
    internal string PriorityReason { get; set; } = "";

    public string LocationSummary { get; internal set; } = string.Empty;
    public int IdenticalFileCount { get; internal set; } = 1;
    internal int ComparedLength { get; set; }
    internal GameFile ContentKey { get; set; }
    internal OverrideGroup? PathGroup { get; set; }
    internal OverrideGroup? MaterialGroup { get; set; }
    /// <summary>Definitions of the same material that Rend2 reads, when a .mtr file has one of them.</summary>
    internal OverrideGroup? Rend2Group { get; set; }
    /// <summary>How the entry differs between game renderers. Replaced as a whole, so workers can read it.</summary>
    internal IReadOnlyList<RendererNote> RendererNotes { get; set; } = [];
    public bool HasConflict => PathGroup?.Conflicting == true || MaterialGroup?.Conflicting == true ||
        // The rank of a .shader row describes the default renderer.
        (Extension == ".mtr" && Rend2Group?.Conflicting == true);
    public bool HasDuplicates => DuplicateCount > 1 || IdenticalFileCount > 1;

    public bool IsRelatedTo(GameEntry other) =>
        (IdenticalFileCount > 1 && ContentKey == other.ContentKey) ||
        (PathGroup != null && PathGroup == other.PathGroup) ||
        DefinesSameMaterial(other);

    internal bool DefinesSameMaterial(GameEntry other) =>
        (MaterialGroup != null && MaterialGroup == other.MaterialGroup) ||
        (Rend2Group != null && Rend2Group == other.Rend2Group);
}

internal sealed class OverrideGroup(IEnumerable<GameEntry> entries)
{
    private readonly GameEntry[] _members = entries.ToArray();
    public bool Conflicting { get; private set; }

    public void Refresh()
    {
        Conflicting = false;
        foreach (var member in _members)
        {
            if (member.ContentKey == _members[0].ContentKey) continue;
            Conflicting = true;
            break;
        }
    }
}

/// <summary>
/// Resolves duplicates (feature 7): entries group by normalized path (lowercase,
/// '/'); the winner follows the game's search path (see <see cref="Pk3Ordering"/>):
/// mod folder over base, then pk3s over loose files, then the last-sorted pk3 or the
/// later-loaded loose file, then the last member within one pk3. dl_ pk3s rank last.
/// </summary>
public static class DuplicateResolver
{
    private const int UnknownLength = -1;

    public static void Resolve(IEnumerable<GameEntry> entries)
    {
        var rows = entries.ToList();
        ResolvePaths(rows);
        CompareContents(rows);
    }

    internal static void ResolvePaths(IEnumerable<GameEntry> entries)
    {
        foreach (var path in entries.GroupBy(e => e.File.NormalizedPath))
        {
            if (path.Count() > 1)
            {
                ResolvePath(path);
                continue;
            }

            var entry = path.First();
            entry.PathGroup = null;
            entry.PathWinner = null;
            entry.PriorityReason = "";
            entry.DuplicateCount = 1;
            entry.IsDuplicateWinner = entry.IsShadowed = false;
            entry.DuplicateSummary = string.Empty;
        }
    }

    internal static HashSet<OverrideGroup> CompareContents(IEnumerable<GameEntry> entries)
    {
        var rows = entries.ToLookup(e => e.File);
        var overrides = new HashSet<OverrideGroup>();
        foreach (var size in rows.GroupBy(group =>
                     group.Key.IsUnavailable || group.Key.IsUnloadedBinary ? UnknownLength : group.Key.ComparisonBytes.Length))
        {
            foreach (var group in size)
            {
                foreach (var entry in group)
                {
                    entry.LocationSummary = string.Empty;
                    entry.ContentKey = entry.File;
                    if (entry.PathGroup != null) overrides.Add(entry.PathGroup);
                    if (entry.MaterialGroup != null) overrides.Add(entry.MaterialGroup);
                    if (entry.Rend2Group != null) overrides.Add(entry.Rend2Group);
                    entry.ComparedLength = size.Key;
                    entry.IdenticalFileCount = 1;
                }
            }

            // The contents of files that were not loaded (unavailable placeholders and
            // browsable binary entries) are unknown, so they match nothing.
            if (size.Key == UnknownLength || size.Count() < 2) continue;
            foreach (var matches in size.GroupBy(group => group.Key, ContentComparer.Instance))
            {
                int count = matches.Count();
                if (count < 2) continue;
                string summary = $"Identical files ({count})\n" +
                    string.Join("\n", matches.Select(group => group.Key.SourceLocation));
                foreach (var group in matches)
                {
                    foreach (var entry in group)
                    {
                        entry.IdenticalFileCount = count;
                        entry.ContentKey = matches.Key;
                        entry.LocationSummary = summary;
                    }
                }
            }
        }
        foreach (var group in overrides) group.Refresh();
        return overrides;
    }

    private sealed class ContentComparer : IEqualityComparer<GameFile>
    {
        public static readonly ContentComparer Instance = new();

        public bool Equals(GameFile? x, GameFile? y) =>
            ReferenceEquals(x, y) || (x != null && y != null &&
                x.ComparisonBytes.AsSpan().SequenceEqual(y.ComparisonBytes));

        public int GetHashCode(GameFile file) => file.ContentHash;
    }

    private static void ResolvePath(IEnumerable<GameEntry> group)
    {
        var files = group.Select(e => e.File).Distinct().ToList();
        var decision = files.Count > 1 ? Decide(files) : default;
        var winner = decision.Winner;
        var matches = winner == null ? null : new OverrideGroup(group);
        // An unavailable winner still wins (AUD-07): say so instead of letting the
        // next copy look usable.
        string unavailable = winner?.UnavailableReason is { } reason ? $" (text not loaded: {reason})" : string.Empty;
        string summary = winner == null ? string.Empty : $"{files.Count} copies (winner: {winner.OriginDescription}{DownloadNote(winner)}{unavailable})";
        string shadowed = winner == null ? string.Empty : $"shadowed by {winner.OriginDescription}{unavailable}";
        foreach (var entry in group)
        {
            entry.PathGroup = matches;
            entry.PathWinner = winner;
            entry.PriorityReason = winner == null ? "" : entry.File == winner ? decision.Reason : Explain(winner, entry.File);
            entry.DuplicateCount = files.Count;
            entry.IsDuplicateWinner = entry.File == winner;
            entry.IsShadowed = winner != null && entry.File != winner;
            entry.DuplicateSummary = entry.IsShadowed ? shadowed + DownloadNote(entry.File) : summary;
        }
    }

    internal static (GameFile? Winner, string Reason) Decide(IEnumerable<GameFile> files)
    {
        var ranked = ByPriority(files).ToArray();
        var winner = FirstCopy(ranked);
        var second = ranked.FirstOrDefault(f => f != winner);
        return (winner, winner == null || second == null ? "" : Explain(winner, second));
    }

    private static string Explain(GameFile winner, GameFile other)
    {
        static AssetMember Member(GameFile file) => new(file.SourcePk3Path ?? file.LoosePath ?? file.EntryPath,
            default, file.EntryPath, 0, file.SourcePk3Path == null ? null : file.ArchiveIndex ?? 0, 0, file.AddOrder);
        Member(winner).PriorityAgainst(Member(other), out string reason);
        return reason;
    }

    /// <summary>The copy the game uses, or null without files. If its pk3 has several members at that
    /// path, OpenJK finds the last one (FS_LoadZipFile). <see cref="ByPriority"/> leaves them in load
    /// order, because files at different paths in one pk3 do not compete.</summary>
    internal static GameFile? Winner(IEnumerable<GameFile> files) => FirstCopy(ByPriority(files).ToArray());

    private static GameFile? FirstCopy(GameFile[] ranked)
    {
        if (ranked.FirstOrDefault() is not { SourcePk3Path: { } archive } first) return ranked.FirstOrDefault();
        return ranked.Where(f => ProfileSettings.PathComparer.Equals(f.SourcePk3Path, archive) &&
            f.NormalizedPath == first.NormalizedPath).MaxBy(f => f.ArchiveIndex ?? -1);
    }

    internal static IOrderedEnumerable<GameFile> ByPriority(IEnumerable<GameFile> files) =>
        files.OrderBy(file => Pk3Ordering.IsDownloadPak(file.SourcePk3Path))
            .ThenByDescending(Tier)
            .ThenByDescending(file => file.SourcePk3Path != null)
            .ThenByDescending(file => file, Comparer<GameFile>.Create(CompareWithinRank));

    /// <summary>Explains why a dl_ pk3 loses, or why its files may be missing in game.</summary>
    internal static string DownloadNote(GameFile file) => Pk3Ordering.IsDownloadPak(file.SourcePk3Path)
        ? "; dl_ pk3s load only on servers that use them"
        : string.Empty;

    private static int Tier(GameFile file) => file.SourcePk3Path != null
        ? Pk3Ordering.FolderTier(file.SourcePk3Path)
        : Pk3Ordering.LooseFolderTier(file.LoosePath ?? file.EntryPath);

    private static int CompareWithinRank(GameFile a, GameFile b)
    {
        // pk3s: last-sorted (FS_PathCmp) wins; loose: later-loaded wins.
        if (a.SourcePk3Path != null && b.SourcePk3Path != null)
        {
            return Pk3Ordering.Compare(a.SourcePk3Path, b.SourcePk3Path);
        }

        return a.AddOrder.CompareTo(b.AddOrder);
    }
}
