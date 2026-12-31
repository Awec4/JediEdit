using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed class GameFolderScan
{
    private readonly Dictionary<AssetKind, HashSet<string>> _names = new();
    public int Skipped { get; private set; }
    public int Count => _names.Values.Sum(set => set.Count);

    public IReadOnlySet<string>? Names(AssetKind kind) => _names.GetValueOrDefault(kind);

    private void Add(string name)
    {
        if (AssetIndex.GamePath(name) is not { } path ||
            AssetIndex.PathName(path.ToLowerInvariant()) is not { } asset ||
            string.IsNullOrWhiteSpace(asset.Name)) return;
        if (!_names.TryGetValue(asset.Kind, out var set))
            _names[asset.Kind] = set = new(StringComparer.OrdinalIgnoreCase);
        set.Add(asset.Name);
    }

    public static GameFolderScan Read(string folder, CancellationToken cancellation = default)
    {
        var result = new GameFolderScan();
        var pending = new Stack<(DirectoryInfo Directory, string? Prefix, bool Root)>();
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        try
        {
            pending.Push((new DirectoryInfo(folder), null, true));
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            result.Skipped++;
        }

        while (pending.TryPop(out var current))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                foreach (var item in current.Directory.EnumerateFileSystemInfos("*", options))
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (item is DirectoryInfo directory)
                    {
                        if (current.Prefix != null || Pk3Ordering.IsAssetFolderName(item.Name))
                            pending.Push((directory, current.Prefix + item.Name + "/", false));
                        else if (current.Root)
                            // A mod may have any name. Only inspect its top-level PK3s and asset folders.
                            pending.Push((directory, null, false));
                    }
                    else if (current.Prefix != null)
                        result.Add(current.Prefix + item.Name);
                    else if (item.Extension.Equals(".pk3", StringComparison.OrdinalIgnoreCase))
                        result.ReadArchive(item.FullName, cancellation);
                }
            }
            catch (Exception ex) when (Unreadable(ex))
            {
                result.Skipped++;
            }
        }
        return result;
    }

    private void ReadArchive(string path, CancellationToken cancellation)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var entry in zip.Entries)
            {
                cancellation.ThrowIfCancellationRequested();
                Add(entry.FullName);
            }
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            Skipped++;
        }
    }

    private static bool Unreadable(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
