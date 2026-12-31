using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record PackageMerge(string Source, AssetStamp Stamp, IReadOnlySet<string> Replacements)
{
    internal static PackageMerge Preview(string source, PackageBundle bundle, CancellationToken token)
    {
        if (!source.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a base PK3.");
        var stamp = AssetStamp.Read(source);
        using var archive = ZipFile.OpenRead(source);
        var replacements = Inspect(archive, bundle.Members.Select(m => m.Path), token);
        stamp.Verify(source);
        return new(source, stamp, replacements);
    }

    internal void Verify(ZipArchive archive, IEnumerable<string> paths, CancellationToken token)
    {
        if (!Replacements.SetEquals(Inspect(archive, paths, token)))
            throw new InvalidDataException("The base PK3 changed. Update the preview.");
    }

    private static HashSet<string> Inspect(ZipArchive archive, IEnumerable<string> paths, CancellationToken token)
    {
        var names = new ArchivePaths();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            string path = entry.FullName.Replace('\\', '/');
            // Reserve aliases for collision checks only. Replacement requires the actual game path.
            bool folder = path.EndsWith('/');
            string[] parts = path.Split('/');
            for (int i = 0; i < parts.Length - (folder ? 1 : 0); i++)
            {
                parts[i] = parts[i].TrimEnd(' ', '.');
                if (parts[i].Length == 0)
                    throw new InvalidDataException($"Unsafe or ambiguous archive path: {path}");
            }
            names.Register(string.Join('/', parts), allowRepeatedFolders: true);
            if (!folder) files.Add(path);
        }
        var replacements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (files.Contains(path)) replacements.Add(path);
            else names.Register(path);
        }
        return replacements;
    }
}
