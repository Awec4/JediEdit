using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

public sealed class AssetResolver(GameProfile profile)
{
    // Set only for bulk scans. Longer-lived resolvers must see files added on disk.
    private ConcurrentDictionary<string, Dictionary<string, string>?>? _listings;
    private (string Path, int Order)[]? _looseRoots;
    private ConcurrentDictionary<string, ILookup<int, string>>? _rankedRoots;

    /// <summary>A resolver for one bulk scan. It lists each loose directory once,
    /// so discard it after the scan or it will miss later changes on disk.</summary>
    internal static AssetResolver ForScan(GameProfile profile) =>
        new(profile) { _listings = new(StringComparer.Ordinal), _looseRoots = profile.Assets.LooseRoots(),
            _rankedRoots = new(StringComparer.OrdinalIgnoreCase) };

    internal Action<string>? TrackSource { get; init; }

    public const int MaxAssetBytes = 64 * 1024 * 1024;

    public GlaAnimation ResolveGla(GlmModel mesh, CancellationToken cancellation = default) =>
        profile.Animations.Load(this, mesh, cancellation);

    public AssetSource? Resolve(string gamePath)
    {
        string path = AssetIndex.GamePath(gamePath)
            ?? throw new ArgumentException("Expected a relative game path.", nameof(gamePath));
        var archive = profile.Assets.FindArchiveSource(path);
        var source = LooseCopies([path], archive?.ArchivePath).FirstOrDefault() ?? archive;
        if (source != null) TrackSource?.Invoke(source.ArchivePath ?? source.LoosePath!);
        return source;
    }

    /// <summary>Loose copies of these game paths, best first, by the same rules as
    /// <see cref="DuplicateResolver"/>. Loaded files come before others in the same tier.
    /// With <paramref name="overPk3"/>, only copies the game prefers over that pk3.
    /// The paths must share one directory.</summary>
    internal IEnumerable<AssetSource> LooseCopies(IReadOnlyList<string> gamePaths, string? overPk3)
    {
        int minTier = Pk3Ordering.MinLooseTier(overPk3);
        if (minTier > Pk3Ordering.TopTier)
        {
            yield break;
        }

        var files = gamePaths.SelectMany(path => profile.Assets.LooseFiles(path).Select(file => (file.Path, file.Order, path.Length)))
            .OrderByDescending(file => file.Order).ToArray();
        string directory = gamePaths[0][..(gamePaths[0].LastIndexOf('/') + 1)];
        var roots = _rankedRoots?.GetOrAdd(directory, RankRoots) ?? RankRoots(directory);
        string[][] paths = gamePaths.Select(path => path.Split('/')).ToArray();
        for (int tier = Pk3Ordering.TopTier; tier >= minTier; tier--)
        {
            foreach (var (file, _, length) in files)
            {
                if (Pk3Ordering.LooseFolderTier(file) == tier && IsRegularFile(file))
                {
                    yield return new AssetSource(file[^length..].Replace('\\', '/'), null, file);
                }
            }

            foreach (string root in roots[tier])
            {
                foreach (string[] parts in paths)
                {
                    if (FindLoose(root, parts) is { } loose)
                    {
                        yield return loose;
                    }
                }
            }
        }
    }

    /// <summary>Loose roots grouped by the tier their files in this directory get, latest first.</summary>
    private ILookup<int, string> RankRoots(string directory)
    {
        var roots = (_looseRoots ?? profile.Assets.LooseRoots()).OrderByDescending(root => root.Order)
            .Select(root => root.Path);
        if (!string.IsNullOrWhiteSpace(profile.Settings.GameDirectory))
        {
            roots = roots.Append(Path.GetFullPath(profile.Settings.GameDirectory));
        }

        return roots.ToLookup(root => Pk3Ordering.LooseFolderTier(Path.Combine(root, directory + "x")));
    }

    private static bool IsRegularFile(string path) =>
        File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private AssetSource? FindLoose(string root, string[] parts)
    {
        string current = root;
        foreach (string part in parts)
        {
            string? match = FindEntry(current, part);
            if (match == null || File.GetAttributes(match).HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }

            current = match;
        }

        return File.Exists(current)
            ? new AssetSource(Path.GetRelativePath(root, current).Replace('\\', '/'), null, current)
            : null;
    }

    /// <summary>Matches actual directory entries, never appending an untrusted path.</summary>
    private string? FindEntry(string directory, string name)
    {
        if (_listings == null)
        {
            return !Directory.Exists(directory) ? null : Directory.EnumerateFileSystemEntries(directory)
                .FirstOrDefault(item => string.Equals(Path.GetFileName(item), name, StringComparison.OrdinalIgnoreCase));
        }

        var entries = _listings.GetOrAdd(directory, static path =>
        {
            if (!Directory.Exists(path)) return null;
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in Directory.EnumerateFileSystemEntries(path)) names.TryAdd(Path.GetFileName(item), item);
            return names;
        });
        return entries != null && entries.TryGetValue(name, out string? match) ? match : null;
    }

    public byte[] ReadBytes(string gamePath, int limit = MaxAssetBytes, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaxAssetBytes);
        var source = Resolve(gamePath) ?? throw new FileNotFoundException("Asset not found.", gamePath);
        return ReadSource(source, limit, cancellation);
    }

    internal static byte[] ReadSource(AssetSource source, int limit, CancellationToken cancellation = default)
    {
        if (source.ArchivePath != null)
        {
            using var archive = ZipFile.OpenRead(source.ArchivePath);
            var entry = AssetIndex.FindMember(archive, source.EntryName)
                ?? throw new FileNotFoundException("Archive entry no longer exists.", source.EntryName);
            return FileService.ReadEntryBytes(entry, limit, cancellation);
        }

        using var stream = File.OpenRead(source.LoosePath!);
        if (stream.Length > limit)
        {
            throw new InvalidDataException($"Asset '{source.EntryName}' exceeds the {limit} byte limit.");
        }

        return FileService.ReadBounded(stream, source.EntryName, limit, cancellation);
    }
}
