using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

public sealed class AssetResolver(GameProfile profile)
{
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
        foreach (string root in profile.Assets.LooseRoots())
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

    private static AssetSource? FindLoose(string root, string[] parts)
    {
        string current = root;
        foreach (string part in parts)
        {
            if (!Directory.Exists(current))
            {
                return null;
            }

            // Match actual directory entries, never append an untrusted path or follow links.
            string? match = Directory.EnumerateFileSystemEntries(current)
                .FirstOrDefault(item => string.Equals(Path.GetFileName(item), part, StringComparison.OrdinalIgnoreCase));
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
