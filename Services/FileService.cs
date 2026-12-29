using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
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
        var entries = new List<AssetMember>();
        int files = 0;

        pk3Path = Path.GetFullPath(pk3Path);
        var stamp = AssetStamp.Read(pk3Path);
        using var archive = ZipFile.OpenRead(pk3Path);
        for (int i = 0; i < archive.Entries.Count; i++)
        {
            var entry = archive.Entries[i];
            var member = AssetMember.FromEntry(pk3Path, stamp, entry, i);
            entries.Add(member);
            if (member.IsDirectory) continue;
            files++;

            if (!KnownFormats.IsTextFormat(entry.FullName))
            {
                continue;
            }

            byte[] bytes = ReadEntryBytes(entry, MaxTextEntryBytes);
            var file = new GameFile(bytes, entry.FullName, pk3Path, null, 0) { ArchiveIndex = i, SourceStamp = stamp };
            if (ShouldSkipUnsupportedDat(file))
            {
                continue;
            }

            textFiles.Add(file);
        }

        if (files == 0) entries.Add(AssetMember.ArchiveRoot(pk3Path, stamp));
        profile.InstallArchive(pk3Path, entries, textFiles);
        return new Pk3LoadResult(textFiles, files);
    }

    /// <summary>Loads editable text and records other assets without reading their contents.
    /// With <paramref name="failures"/>, a file that cannot be read is listed there and the
    /// others still load.</summary>
    public IReadOnlyList<GameFile> LoadLooseFiles(
        GameProfile profile, IEnumerable<string> filePaths, List<string>? failures = null,
        List<string>? accepted = null)
    {
        var loaded = new List<GameFile>();
        var readPaths = new HashSet<string>(ProfileSettings.PathComparer);
        foreach (string path in ProfileSettings.UniquePaths(filePaths))
        {
            if (!File.Exists(path))
            {
                continue;
            }

            if (!KnownFormats.IsTextFormat(path))
            {
                profile.RegisterLooseAsset(path);
                accepted?.Add(path);
                continue;
            }

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception ex) when (failures != null && ex is IOException or UnauthorizedAccessException)
            {
                failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
                continue;
            }

            accepted?.Add(path);
            readPaths.Add(path);
            string entryName = Path.GetFileName(path);
            // Model folders routinely contain separate files named modeldata.cfg.
            string fullPath = Path.GetFullPath(path).Replace('\\', '/');
            int models = fullPath.LastIndexOf("/models/", StringComparison.OrdinalIgnoreCase);
            if (models >= 0)
            {
                entryName = fullPath[(models + 1)..];
            }
            else if (entryName.Equals("modeldata.cfg", StringComparison.OrdinalIgnoreCase))
            {
                entryName = fullPath;
            }
            // Keep the virtual shader directory so a PK3 can replace the entire loose file.
            if (Path.GetExtension(entryName).ToLowerInvariant() is ".shader" or ".mtr" &&
                string.Equals(Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path))), "shaders",
                    StringComparison.OrdinalIgnoreCase))
            {
                entryName = "shaders/" + entryName;
            }
            var file = new GameFile(bytes, entryName, null, path, 0);
            if (ShouldSkipUnsupportedDat(file))
            {
                profile.RegisterLooseAsset(path);
                continue;
            }

            loaded.Add(file);
        }

        profile.InstallLooseFiles(loaded, readPaths);
        return loaded;
    }

    internal static void IndexTextFile(GameProfile profile, GameFile file)
    {
        switch (file.Extension)
        {
            case ".team":
            case ".mbtc": IndexTeamNames(profile, file, file.Document); break;
            case ".sab": IndexSaberNames(profile, file.Document); break;
            case ".mbch":
            case ".scl": IndexClassNames(profile, file); break;
            // The game refers to these by block name; one file can define several.
            case ".vwp": IndexBlockKeys(profile, file, AssetKind.VehicleWeapon); break;
            case ".veh": IndexBlockKeys(profile, file, AssetKind.Vehicle); break;
            case ".npc": IndexBlockKeys(profile, file, AssetKind.Npc); break;
            case ".wpn": IndexWeaponClasses(profile, file); break;
            // Archives add their effects by path.
            case ".efx" when file.LoosePath != null:
                profile.Assets.Add(AssetKind.Effect, AssetReferences.KeyOf(new AssetReference("effect", AssetReferences.EffectName(file))).Name);
                break;
            case ".dat" when KnownFormats.IsWeaponData(file.EntryPath): IndexWeaponClasses(profile, file); break;
        }
    }

    /// <summary>Non-text .dat payloads are binary data: they cannot be edited as
    /// text and parsing/displaying them can produce garbage, so they are not
    /// loaded as entries.</summary>
    private static bool ShouldSkipUnsupportedDat(GameFile file)
    {
        return KnownFormats.IsDatFormat(file.EntryPath) && !file.IsTextContent;
    }

    private static void IndexWeaponClasses(GameProfile profile, GameFile file)
    {
        foreach (var block in file.Document.Tokens.OfType<FaBlockToken>())
        {
            if (AssetReferences.WeaponClass(block) is { } name) profile.Assets.Add(AssetKind.Weapon, name);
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

    /// <summary>Indexes .mbch/.scl class names (internal name and file stem) so
    /// team class-slot pickers can suggest loaded classes (plan M3).</summary>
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

    /// <summary>Indexes team names (file stem and authored name) so .siege
    /// UseTeam pickers can suggest loaded .team/.mbtc themes.</summary>
    private static void IndexTeamNames(GameProfile profile, GameFile file, FaDocument document)
    {
        foreach (string alias in MapLink.FileAliases(file, document))
        {
            profile.Assets.Add(AssetKind.Team, alias);
        }
    }

    /// <summary>Indexes saber names (top-level block keys of .sab files) so
    /// fileRef pickers can offer loaded sabers (plan Â§M2).</summary>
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

    internal static byte[] ReadEntryBytes(ZipArchiveEntry entry, int limit, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (entry.Length > limit)
        {
            throw new InvalidDataException($"Entry '{entry.FullName}' exceeds the {limit} byte limit.");
        }

        using var stream = entry.Open();
        int length = (int)entry.Length;
        var bytes = new byte[length];
        uint crc = 0;
        int position = 0;
        while (position < length)
        {
            int read = stream.Read(bytes, position, Math.Min(length - position, 81920));
            cancellation.ThrowIfCancellationRequested();
            if (read == 0)
                throw new InvalidDataException($"Entry '{entry.FullName}' is shorter than its declared {length} bytes.");
            crc = PayloadCrc32.Append(crc, bytes.AsSpan(position, read));
            position += read;
        }
        int extra = stream.ReadByte();
        cancellation.ThrowIfCancellationRequested();
        if (extra != -1)
            throw new InvalidDataException($"Entry '{entry.FullName}' is longer than its declared {length} bytes.");
        // ZipArchive can expose EOF at the declared length even if the member continues.
        if (crc != entry.Crc32)
            throw new InvalidDataException($"Entry '{entry.FullName}' has an incorrect declared length or checksum.");
        return bytes;
    }

    internal static byte[] ReadBounded(Stream stream, string name, int limit, CancellationToken cancellation = default)
    {
        using var buffer = new MemoryStream();
        byte[] chunk = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                int read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, limit - buffer.Length + 1));
                cancellation.ThrowIfCancellationRequested();
                if (read == 0) return buffer.ToArray();
                if (buffer.Length + read > limit)
                    throw new InvalidDataException($"Asset '{name}' exceeds the {limit} byte limit.");
                buffer.Write(chunk, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }
}
