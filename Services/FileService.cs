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

public sealed record Pk3LoadResult(IReadOnlyList<GameFile> TextFiles, int TotalEntries,
    IReadOnlyList<string> Failures);

/// <summary>
/// Loads text entries and asset names from pk3 archives and loose files into a
/// profile (feature 1).
/// </summary>
public sealed class FileService
{
    /// <summary>Upper bound for a single text entry read from a pk3. Real
    /// text assets are far smaller; this prevents a corrupt or hostile archive
    /// from exhausting memory via an oversized/lying declared length.</summary>
    public const int MaxTextEntryBytes = FileSizeLimits.DefaultTextMiB * FileSizeLimits.MiB;

    /// <summary>Upper bound for all text read from one pk3 (AUD-07). Members past it
    /// stay in the asset list as unavailable placeholders instead of being read.</summary>
    public const long MaxArchiveTextBytes = (long)FileSizeLimits.DefaultArchiveMiB * FileSizeLimits.MiB;

    /// <summary>
    /// Indexes a pk3: every recognized text entry becomes a GameFile (bytes only;
    /// parsing is lazy), every entry feeds the AssetIndex. A text member that is over
    /// the size limit, past the archive text budget or damaged becomes an unavailable
    /// placeholder (see <see cref="GameFile.UnavailableReason"/>) and is reported in
    /// <see cref="Pk3LoadResult.Failures"/>; the other members still load.
    /// </summary>
    public Pk3LoadResult LoadPk3(GameProfile profile, string pk3Path) =>
        LoadPk3(profile, pk3Path, MaxTextEntryBytes, MaxArchiveTextBytes);

    internal Pk3LoadResult LoadPk3(GameProfile profile, string pk3Path, int maxEntryBytes, long maxArchiveTextBytes)
    {
        var textFiles = new List<GameFile>();
        var entries = new List<AssetMember>();
        var failures = new List<string>();
        int files = 0;
        long textBytesSeen = 0;
        bool budgetExhausted = false;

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

            // Browsable binary (.bsp): list the map without reading its bytes, so it
            // neither uses the text budget nor becomes a not-loaded error.
            if (KnownFormats.IsBrowsableBinaryFormat(entry.FullName))
            {
                textFiles.Add(new GameFile([], entry.FullName, pk3Path, null, 0)
                {
                    ArchiveIndex = i,
                    SourceStamp = stamp,
                    DeclaredSize = entry.Length,
                    IsUnloadedBinary = true
                });
                continue;
            }

            if (!KnownFormats.IsTextFormat(entry.FullName))
            {
                continue;
            }

            string? unavailable = null;
            byte[]? bytes = null;
            // An oversized member is never read, so it must not use up the archive budget.
            if (entry.Length > maxEntryBytes)
            {
                unavailable = $"exceeds the {maxEntryBytes:N0} byte text limit ({entry.Length:N0} bytes)";
            }
            else if (budgetExhausted || textBytesSeen + entry.Length > maxArchiveTextBytes)
            {
                budgetExhausted = true;
                unavailable = $"the archive text budget of {maxArchiveTextBytes:N0} bytes is exhausted";
            }
            else
            {
                textBytesSeen += entry.Length;
                try
                {
                    bytes = ReadEntryBytes(entry, maxEntryBytes);
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException)
                {
                    unavailable = $"cannot be read: {ex.Message}";
                }
            }

            if (unavailable == null)
            {
                var file = new GameFile(bytes!, entry.FullName, pk3Path, null, 0) { ArchiveIndex = i, SourceStamp = stamp };
                if (ShouldSkipUnsupportedDat(file))
                {
                    continue;
                }

                textFiles.Add(file);
                continue;
            }

            // A binary .dat past the limits is not a text entry at all, as when it is
            // read in full above; leave it to the asset list without a placeholder.
            if (KnownFormats.IsDatFormat(entry.FullName) && IsBinarySample(() =>
            {
                using var stream = entry.Open();
                return ReadSample(stream);
            }))
            {
                continue;
            }

            textFiles.Add(new GameFile([], entry.FullName, pk3Path, null, 0)
            {
                ArchiveIndex = i,
                SourceStamp = stamp,
                UnavailableReason = unavailable,
                DeclaredSize = entry.Length
            });
            failures.Add($"{entry.FullName}: {unavailable}");
        }

        if (files == 0) entries.Add(AssetMember.ArchiveRoot(pk3Path, stamp));
        profile.InstallArchive(pk3Path, entries, textFiles);
        return new Pk3LoadResult(textFiles, files, failures);
    }

    /// <summary>The diagnostic for a placeholder file: one error, no fix.</summary>
    internal static DiagnosticIssue UnavailableIssue(GameFile file) => new(
        DiagnosticSeverity.Error,
        "(file)",
        $"Text not loaded: {file.UnavailableReason}",
        DiagnosticCodes.MemberNotLoaded,
        null,
        DiagnosticFixKind.None,
        BlockKey: null,
        Key: null,
        CanonicalValue: null);

    private static byte[] ReadSample(Stream stream)
    {
        var sample = new byte[16384];
        int read = 0;
        while (read < sample.Length)
        {
            int count = stream.Read(sample, read, sample.Length - read);
            if (count == 0) break;
            read += count;
        }

        return sample[..read];
    }

    /// <summary>True when the first bytes are not text. A sample that cannot be read
    /// counts as text, so a damaged member still gets its placeholder.</summary>
    private static bool IsBinarySample(Func<byte[]> readSample)
    {
        byte[] sample;
        try
        {
            sample = readSample();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return false;
        }

        var detected = EncodingDetector.Detect(sample);
        return !EncodingDetector.IsTextContent(detected.Encoding, detected.BomLength, sample);
    }

    /// <summary>Loads editable text and records other assets without reading their contents.
    /// With <paramref name="failures"/>, a file that cannot be read is listed there and the
    /// others still load. A text file over the same size limit as pk3 members becomes an
    /// unavailable placeholder (and a listed failure) instead of being read.</summary>
    public IReadOnlyList<GameFile> LoadLooseFiles(
        GameProfile profile, IEnumerable<string> filePaths, List<string>? failures = null,
        List<string>? accepted = null) =>
        ReadLooseFiles(filePaths, failures, accepted).Install(profile);

    internal IReadOnlyList<GameFile> LoadLooseFiles(
        GameProfile profile, IEnumerable<string> filePaths, List<string>? failures,
        List<string>? accepted, int maxTextBytes) =>
        ReadLooseFiles(filePaths, failures, accepted, maxTextBytes).Install(profile);

    internal sealed class LooseBatch(List<GameFile> files, HashSet<string> readPaths, List<string> assets)
    {
        internal IReadOnlyList<GameFile> Install(GameProfile profile)
        {
            foreach (string path in assets) profile.RegisterLooseAsset(path);
            profile.InstallLooseFiles(files, readPaths);
            return files;
        }
    }

    internal static LooseBatch ReadLooseFiles(IEnumerable<string> filePaths, List<string>? failures,
        List<string>? accepted, int maxTextBytes = MaxTextEntryBytes,
        CancellationToken cancellation = default, Action<int>? report = null)
    {
        var loaded = new List<GameFile>();
        var readPaths = new HashSet<string>(ProfileSettings.PathComparer);
        var assets = new List<string>();
        int completed = 0;
        foreach (string path in ProfileSettings.UniquePaths(filePaths))
        {
            if (completed > 0) report?.Invoke(completed);
            cancellation.ThrowIfCancellationRequested();
            completed++;
            if (!File.Exists(path))
            {
                failures?.Add($"{Path.GetFileName(path)}: file not found");
                continue;
            }

            // Browsable binary (.bsp): list the map without reading its bytes.
            if (KnownFormats.IsBrowsableBinaryFormat(path))
            {
                long binaryLength;
                try
                {
                    binaryLength = new FileInfo(path).Length;
                }
                catch (Exception ex) when (failures != null && ex is (IOException or UnauthorizedAccessException))
                {
                    failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
                    continue;
                }

                accepted?.Add(path);
                readPaths.Add(path);
                loaded.Add(new GameFile([], LooseEntryName(path), null, path, 0)
                {
                    DeclaredSize = binaryLength,
                    IsUnloadedBinary = true
                });
                continue;
            }

            if (!KnownFormats.IsTextFormat(LooseEntryName(path)))
            {
                assets.Add(path);
                accepted?.Add(path);
                continue;
            }

            long length;
            bool oversized;
            bool binary = false;
            byte[] bytes = [];
            try
            {
                length = new FileInfo(path).Length;
                oversized = length > maxTextBytes;
                if (!oversized)
                {
                    bytes = File.ReadAllBytes(path);
                }
                else if (KnownFormats.IsDatFormat(path))
                {
                    binary = IsBinarySample(() =>
                    {
                        using var stream = File.OpenRead(path);
                        return ReadSample(stream);
                    });
                }
            }
            catch (Exception ex) when (failures != null && ex is (IOException or UnauthorizedAccessException))
            {
                failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
                continue;
            }

            if (oversized)
            {
                // As with a pk3 member, a binary .dat past the limit is not an entry.
                if (binary)
                {
                    assets.Add(path);
                    accepted?.Add(path);
                    readPaths.Add(path);
                    continue;
                }

                string reason = $"exceeds the {maxTextBytes:N0} byte text limit ({length:N0} bytes)";
                accepted?.Add(path);
                readPaths.Add(path);
                loaded.Add(new GameFile([], LooseEntryName(path), null, path, 0)
                {
                    UnavailableReason = reason,
                    DeclaredSize = length
                });
                failures?.Add($"{Path.GetFileName(path)}: {reason}");
                continue;
            }

            accepted?.Add(path);
            readPaths.Add(path);
            var file = new GameFile(bytes, LooseEntryName(path), null, path, 0);
            if (ShouldSkipUnsupportedDat(file))
            {
                assets.Add(path);
                continue;
            }

            loaded.Add(file);
        }

        report?.Invoke(completed);
        cancellation.ThrowIfCancellationRequested();
        return new LooseBatch(loaded, readPaths, assets);
    }

    /// <summary>The game path of a loose file: below <c>models/</c> when there is one,
    /// the full path for a stray <c>modeldata.cfg</c>, and <c>shaders/</c> for loose
    /// shader definitions, so a pk3 can replace the whole file.</summary>
    internal static string LooseEntryName(string path)
    {
        string entryName = Path.GetFileName(path);
        string fullPath = Path.GetFullPath(path).Replace('\\', '/');
        if (fullPath.EndsWith("/" + KnownFormats.MapList, StringComparison.OrdinalIgnoreCase))
            return fullPath[^KnownFormats.MapList.Length..];
        int characters = fullPath.LastIndexOf("/ext_data/characters/", StringComparison.OrdinalIgnoreCase);
        if (characters >= 0 && KnownFormats.IsPlayerDefinition(fullPath[(characters + 1)..]))
            return fullPath[(characters + 1)..];
        int parent = fullPath.LastIndexOf('/', Math.Max(0, fullPath.LastIndexOf('/') - 1));
        if (KnownFormats.IsBot(fullPath[(parent + 1)..])) return fullPath[(parent + 1)..];
        int models = fullPath.LastIndexOf("/models/", StringComparison.OrdinalIgnoreCase);
        if (models >= 0)
        {
            entryName = fullPath[(models + 1)..];
        }
        else if (entryName.Equals("modeldata.cfg", StringComparison.OrdinalIgnoreCase))
        {
            entryName = fullPath;
        }

        if (Path.GetExtension(entryName).ToLowerInvariant() is ".shader" or ".mtr" &&
            string.Equals(Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path))), "shaders",
                StringComparison.OrdinalIgnoreCase))
        {
            entryName = "shaders/" + entryName;
        }

        return entryName;
    }

    internal static void IndexTextFile(GameProfile profile, GameFile file)
    {
        // An unavailable placeholder has no text to index; indexing its file name
        // would suggest contents the game copy does not show us. A browsable binary
        // entry (.bsp) likewise has no loaded text to index.
        if (file.IsUnavailable || file.IsUnloadedBinary) return;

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

    /// <summary>Lists loose text files and browsable binary files (.bsp) in a folder
    /// (non-recursive), for folder loading.</summary>
    public static IReadOnlyList<string> EnumerateLooseTextFiles(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
                .Where(p => KnownFormats.IsTextFormat(LooseEntryName(p)) || KnownFormats.IsBrowsableBinaryFormat(p))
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
