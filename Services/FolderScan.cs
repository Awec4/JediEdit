using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record FolderScan(string[] TopLevel, string[] All, int Skipped)
{
    internal int NestedCount => All.Length - TopLevel.Length;
    internal string SkipMessage => Skipped == 0 ? "" : $"Skipped {Skipped} inaccessible folders or links.";

    internal static FolderScan Read(string folder, CancellationToken cancellation = default,
        Func<DirectoryInfo, IEnumerable<FileSystemInfo>>? enumerate = null)
    {
        enumerate ??= directory => directory.EnumerateFileSystemInfos();
        var root = new DirectoryInfo(folder);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);
        var top = new List<string>();
        var all = new List<string>();
        int skipped = 0;
        while (pending.TryPop(out var directory))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    skipped++;
                    continue;
                }
                foreach (var item in enumerate(directory))
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        skipped++;
                        continue;
                    }
                    if (item is DirectoryInfo child) pending.Push(child);
                    else if (KnownFormats.IsTextFormat(FileService.LooseEntryName(item.FullName)) || KnownFormats.IsBrowsableBinaryFormat(item.Name))
                    {
                        all.Add(item.FullName);
                        if (directory == root) top.Add(item.FullName);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }
        }

        static string[] Sorted(List<string> paths) => paths.Order(StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => path, StringComparer.Ordinal).ToArray();
        return new FolderScan(Sorted(top), Sorted(all), skipped);
    }
}
