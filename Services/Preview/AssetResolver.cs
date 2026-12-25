using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

public sealed class AssetResolver(GameProfile profile)
{
    // Set only for bulk scans. Longer-lived resolvers must see files added on disk.
    private ConcurrentDictionary<string, Dictionary<string, string>?>? _listings;
    private string[]? _looseRoots;

    /// <summary>A resolver for one bulk scan. It lists each loose directory once,
    /// so discard it after the scan or it will miss later changes on disk.</summary>
    internal static AssetResolver ForScan(GameProfile profile) =>
        new(profile) { _listings = new(StringComparer.Ordinal), _looseRoots = profile.Assets.LooseRoots() };

    public const int MaxAssetBytes = 64 * 1024 * 1024;

    public AssetSource? Resolve(string gamePath)
    {
        string path = AssetIndex.GamePath(gamePath)
            ?? throw new ArgumentException("Expected a relative game path.", nameof(gamePath));
        if (profile.Assets.FindLoadedSource(path) is { } source)
        {
            return source.LoosePath == null || IsRegularFile(source.LoosePath) ? source : null;
        }

        string[] parts = path.Split('/');
        foreach (string root in _looseRoots ?? profile.Assets.LooseRoots())
        {
            if (FindLoose(root, parts) is { } loose)
            {
                return loose;
            }
        }

        string? directory = profile.Settings.GameDirectory;
        return string.IsNullOrWhiteSpace(directory) ? null : FindLoose(Path.GetFullPath(directory), parts);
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
            var entry = archive.GetEntry(source.EntryName)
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
