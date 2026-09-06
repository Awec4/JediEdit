using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>
/// Save flows (feature 12): loose files save as copies by default (explicit
/// overwrite requires confirmation upstream); pk3-sourced files are written into
/// a NEW pk3 built from the source archive with edited entries replaced. Writing
/// into an existing pk3 is always refused.
/// </summary>
public sealed class SaveService
{
    public void SaveLooseAsCopy(GameFile file, string targetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        File.WriteAllBytes(targetPath, file.ToBytes());
    }

    public void OverwriteLoose(GameFile file)
    {
        if (file.LoosePath == null)
        {
            throw new InvalidOperationException("Only loose files can be overwritten in place.");
        }

        File.WriteAllBytes(file.LoosePath, file.ToBytes());
        file.ClearDirty();
    }

    /// <summary>
    /// Writes a new pk3 containing every entry of <paramref name="sourcePk3Path"/>,
    /// replacing entries that match edited files. The target must not exist.
    /// </summary>
    public void SaveToNewPk3(string sourcePk3Path, string targetPk3Path, IReadOnlyList<GameFile> editedFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPk3Path);
        if (File.Exists(targetPk3Path))
        {
            throw new InvalidOperationException(
                $"Refusing to overwrite {targetPk3Path}: saves never write into an existing pk3.");
        }

        var editedByPath = editedFiles
            .Where(f => string.Equals(f.SourcePk3Path, sourcePk3Path, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => f.NormalizedPath, f => f.ToBytes(), StringComparer.OrdinalIgnoreCase);

        using var source = ZipFile.OpenRead(sourcePk3Path);
        using var target = new ZipFileStream(targetPk3Path);

        foreach (var entry in source.Entries)
        {
            if (entry.FullName.EndsWith('/'))
            {
                continue;
            }

            var newEntry = target.Archive.CreateEntry(entry.FullName, CompressionLevel.Optimal);
            using var output = newEntry.Open();
            if (editedByPath.TryGetValue(Normalize(entry.FullName), out byte[]? replacement))
            {
                output.Write(replacement, 0, replacement.Length);
            }
            else
            {
                using var input = entry.Open();
                input.CopyTo(output);
            }
        }
    }

    private static string Normalize(string entryName) =>
        entryName.Replace('\\', '/').ToLowerInvariant();

    /// <summary>Small wrapper so the destination archive is always created fresh.</summary>
    private sealed class ZipFileStream : IDisposable
    {
        public ZipFileStream(string path)
        {
            Archive = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        }

        public ZipArchive Archive { get; }

        public void Dispose() => Archive.Dispose();
    }
}
