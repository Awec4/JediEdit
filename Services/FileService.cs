using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record Pk3LoadResult(IReadOnlyList<GameFile> TextFiles, int TotalEntries);

/// <summary>
/// Loads text entries and asset names from pk3 archives and loose files into a
/// profile (feature 1).
/// </summary>
public sealed class FileService
{
    /// <summary>
    /// Indexes a pk3: every recognized text entry becomes a GameFile (bytes only;
    /// parsing is lazy), every entry feeds the AssetIndex.
    /// </summary>
    public Pk3LoadResult LoadPk3(GameProfile profile, string pk3Path)
    {
        var textFiles = new List<GameFile>();
        int total = 0;

        using var archive = ZipFile.OpenRead(pk3Path);
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith('/'))
            {
                continue;
            }

            total++;
            profile.Assets.AddFromArchiveEntry(entry.FullName);

            if (!KnownFormats.IsTextFormat(entry.FullName))
            {
                continue;
            }

            byte[] bytes = ReadEntryBytes(entry);
            var file = new GameFile(bytes, entry.FullName, pk3Path, null, 0);
            profile.AddFile(file);
            textFiles.Add(file);

            if (IsSiegeFile(entry.FullName))
            {
                profile.MapLinks.AddFromSiegeDocument(file, file.Document);
            }

            if (IsSaberFile(entry.FullName))
            {
                IndexSaberNames(profile, file.Document);
            }
        }

        return new Pk3LoadResult(textFiles, total);
    }

    /// <summary>Loads loose text files into the profile and indexes their names.</summary>
    public IReadOnlyList<GameFile> LoadLooseFiles(GameProfile profile, IEnumerable<string> filePaths)
    {
        var loaded = new List<GameFile>();
        foreach (string path in filePaths)
        {
            if (!File.Exists(path))
            {
                continue;
            }

            byte[] bytes = File.ReadAllBytes(path);
            string entryName = Path.GetFileName(path);
            var file = new GameFile(bytes, entryName, null, path, 0);
            profile.AddFile(file);
            loaded.Add(file);

            if (IsSiegeFile(path))
            {
                profile.MapLinks.AddFromSiegeDocument(file, file.Document);
            }

            if (IsSaberFile(path))
            {
                IndexSaberNames(profile, file.Document);
            }
        }

        return loaded;
    }

    private static bool IsSaberFile(string path) =>
        Path.GetExtension(path).Equals(".sab", StringComparison.OrdinalIgnoreCase);

    /// <summary>Indexes saber names (top-level block keys of .sab files) so
    /// fileRef pickers can offer loaded sabers (plan §M2).</summary>
    private static void IndexSaberNames(GameProfile profile, FaDocument document)
    {
        foreach (var block in document.Tokens.OfType<FaBlockToken>())
        {
            if (block.Key.Length > 0)
            {
                profile.Assets.Add(AssetKind.Saber, block.Key);
            }
        }
    }

    private static bool IsSiegeFile(string path) =>
        Path.GetExtension(path).Equals(".siege", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lists loose text files in a folder (non-recursive), for folder loading.</summary>
    public static IReadOnlyList<string> EnumerateLooseTextFiles(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
                .Where(KnownFormats.IsTextFormat)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static byte[] ReadEntryBytes(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream((int)Math.Min(entry.Length, int.MaxValue));
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
