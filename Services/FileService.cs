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
    /// <summary>Upper bound for a single text entry read from a pk3. Real
    /// text assets are far smaller; this prevents a corrupt or hostile archive
    /// from exhausting memory via an oversized/lying declared length.</summary>
    public const int MaxTextEntryBytes = 16 * 1024 * 1024;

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
            profile.Assets.AddFromArchiveEntry(entry.FullName, pk3Path);

            if (!KnownFormats.IsTextFormat(entry.FullName))
            {
                continue;
            }

            byte[] bytes = ReadEntryBytes(entry);
            var file = new GameFile(bytes, entry.FullName, pk3Path, null, 0);
            if (ShouldSkipUnsupportedDat(file))
            {
                continue;
            }

            profile.AddFile(file);
            textFiles.Add(file);

            if (IsSiegeFile(entry.FullName))
            {
                profile.MapLinks.AddFromSiegeDocument(file, file.Document);
            }

            if (IsTeamFile(entry.FullName))
            {
                profile.MapLinks.AddFromTeamDocument(file, file.Document);
            }

            if (IsMbtcFile(entry.FullName))
            {
                profile.MapLinks.AddFromMbtcDocument(file, file.Document);
            }

            if (IsSaberFile(entry.FullName))
            {
                IndexSaberNames(profile, file.Document);
            }

            if (IsMbchFile(entry.FullName))
            {
                IndexClassNames(profile, file);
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
            if (ShouldSkipUnsupportedDat(file))
            {
                continue;
            }

            profile.AddFile(file);
            loaded.Add(file);

            if (IsSiegeFile(path))
            {
                profile.MapLinks.AddFromSiegeDocument(file, file.Document);
            }

            if (IsTeamFile(path))
            {
                profile.MapLinks.AddFromTeamDocument(file, file.Document);
            }

            if (IsMbtcFile(path))
            {
                profile.MapLinks.AddFromMbtcDocument(file, file.Document);
            }

            if (IsSaberFile(path))
            {
                IndexSaberNames(profile, file.Document);
            }

            if (IsMbchFile(path))
            {
                IndexClassNames(profile, file);
            }

            IndexLooseAssetName(profile, file);
        }

        return loaded;
    }

    /// <summary>Non-text .dat payloads are binary data: they cannot be edited as
    /// text and parsing/displaying them can produce garbage, so they are not
    /// loaded as entries.</summary>
    private static bool ShouldSkipUnsupportedDat(GameFile file)
    {
        return KnownFormats.IsDatFormat(file.EntryPath) && !file.IsTextContent;
    }

    private static void IndexLooseAssetName(GameProfile profile, GameFile file)
    {
        switch (Path.GetExtension(file.FileName).ToLowerInvariant())
        {
            case ".vwp":
                profile.Assets.Add(AssetKind.VehicleWeapon, Path.GetFileNameWithoutExtension(file.FileName));
                break;
            case ".veh":
                IndexBlockKeys(profile, file, AssetKind.Vehicle);
                break;
            case ".npc":
                IndexBlockKeys(profile, file, AssetKind.Npc);
                break;
        }
    }

    private static void IndexBlockKeys(GameProfile profile, GameFile file, AssetKind kind)
    {
        foreach (var block in file.Document.Tokens.OfType<FaBlockToken>())
        {
            if (block.Key.Length > 0)
            {
                profile.Assets.Add(kind, block.Key);
            }
        }
    }

    private static bool IsSaberFile(string path) =>
        Path.GetExtension(path).Equals(".sab", StringComparison.OrdinalIgnoreCase);

    private static bool IsMbchFile(string path) =>
        Path.GetExtension(path).Equals(".mbch", StringComparison.OrdinalIgnoreCase);

    private static bool IsTeamFile(string path) =>
        Path.GetExtension(path).Equals(".team", StringComparison.OrdinalIgnoreCase);

    private static bool IsMbtcFile(string path) =>
        Path.GetExtension(path).Equals(".mbtc", StringComparison.OrdinalIgnoreCase);

    /// <summary>Indexes .mbch class names (internal name and file stem) so mbtc
    /// class-slot fileRef pickers can suggest loaded classes (plan M3).</summary>
    private static void IndexClassNames(GameProfile profile, GameFile file)
    {
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        profile.Assets.Add(AssetKind.Class, stem);

        string? name = file.Document.FindBlock("ClassInfo")?.Children
            .OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals("name", StringComparison.OrdinalIgnoreCase))
            ?.Value;
        if (!string.IsNullOrWhiteSpace(name))
        {
            profile.Assets.Add(AssetKind.Class, name.Trim());
        }
    }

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
        if (entry.Length > MaxTextEntryBytes)
        {
            throw new InvalidDataException(
                $"Entry '{entry.FullName}' is {entry.Length} bytes; exceeds the {MaxTextEntryBytes} byte text-entry limit.");
        }

        using var stream = entry.Open();
        // Never size the buffer from the untrusted declared length alone;
        // start small and enforce the cap while actually reading.
        int capacity = (int)Math.Clamp(entry.Length, 0L, 64L * 1024);
        using var buffer = new MemoryStream(capacity);
        byte[] chunk = new byte[81920];
        int total = 0;
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            total += read;
            if (total > MaxTextEntryBytes)
            {
                throw new InvalidDataException(
                    $"Entry '{entry.FullName}' exceeds the {MaxTextEntryBytes} byte text-entry limit.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
