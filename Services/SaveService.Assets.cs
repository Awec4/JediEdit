using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record AssetReplacement(AssetMember Member, string Path, AssetStamp Stamp, string Sha256);

public sealed partial class SaveService
{
    internal static AssetReplacement Stage(AssetMember member, string path, CancellationToken token)
    {
        member.Stamp.Verify(member.Source);
        var stamp = AssetStamp.Read(path);
        string hash = CopyFile(path, stamp, Stream.Null, token);
        return new(member, path, stamp, hash);
    }

    internal static void ExportOriginal(AssetMember member, string target, CancellationToken token)
    {
        RequireNewFile(target);
        WriteAtomically(target, false, temp =>
        {
            member.Stamp.Verify(member.Source);
            using var output = File.Create(temp);
            if (member.Index is int index)
            {
                using var archive = ZipFile.OpenRead(member.Source);
                CheckMember(member, archive);
                CopyEntry(archive.Entries[index], output, token);
            }
            else
            {
                using var input = File.OpenRead(member.Source);
                CopyPayload(input, output, member.Size, token);
            }
            member.Stamp.Verify(member.Source);
            token.ThrowIfCancellationRequested();
        });
    }

    // Capture text edits on the UI thread. Source documents stay dirty after writing a copy.
    internal static Action PrepareAssets(IReadOnlyList<AssetReplacement> changes, IEnumerable<GameFile> files,
        string target, CancellationToken token)
    {
        RequireNewFile(target);
        if (changes.Count == 0) throw new InvalidOperationException("Stage a replacement before saving.");
        var first = changes.First();
        var source = first.Member;
        if (changes.Any(c => c.Member.Archived != source.Archived ||
            !ProfileSettings.PathComparer.Equals(c.Member.Source, source.Source)))
            throw new InvalidOperationException("Save one source at a time.");

        var dirty = files.Where(f => f.HasPendingEdits && ProfileSettings.PathComparer.Equals(
            source.Archived ? f.SourcePk3Path : f.LoosePath, source.Source)).ToArray();
        var text = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in dirty)
        {
            if (!source.Archived || changes.Any(c => c.Member.GamePath.Equals(file.NormalizedPath,
                    StringComparison.OrdinalIgnoreCase)) || !text.TryAdd(file.NormalizedPath, file.ToBytes()))
                throw new InvalidOperationException($"Resolve overlapping text edits in {file.EntryPath} first.");
        }

        if (source.Archived && !target.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a new .pk3 file.");

        return () => WriteAtomically(target, false, temp =>
        {
            source.Stamp.Verify(source.Source);
            if (source.Archived)
                WriteMembers(source.Source, temp, changes, text, token);
            else
            {
                using var output = File.Create(temp);
                WriteReplacement(first, output, token);
            }
            source.Stamp.Verify(source.Source);
            token.ThrowIfCancellationRequested();
        });
    }

    private static void RequireNewFile(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        if (File.Exists(target)) throw new IOException("Choose a new filename. The destination already exists.");
    }

    private static void WriteMembers(string path, string temp, IReadOnlyList<AssetReplacement> changes,
        Dictionary<string, byte[]> text, CancellationToken token)
    {
        using var archive = ZipFile.OpenRead(path);
        var replacements = changes.ToDictionary(c => c.Member.Index!.Value);
        foreach (var change in changes) CheckMember(change.Member, archive);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/')) name = name[..^1];
            if (AssetIndex.GamePath(name) == null || !names.Add(name))
                throw new InvalidDataException($"Unsafe or ambiguous archive path: {entry.FullName}");
        }

        using var output = ZipFile.Open(temp, ZipArchiveMode.Create);
        output.Comment = archive.Comment;
        for (int i = 0; i < archive.Entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = archive.Entries[i];
            var copy = output.CreateEntry(entry.FullName);
            copy.LastWriteTime = entry.LastWriteTime;
            copy.ExternalAttributes = entry.ExternalAttributes;
            copy.Comment = entry.Comment;
            using var stream = copy.Open();
            if (replacements.TryGetValue(i, out var change))
                WriteReplacement(change, stream, token);
            else if (text.Remove(Normalize(entry.FullName), out var bytes))
                stream.Write(bytes);
            else
                CopyEntry(entry, stream, token);
        }
        if (text.Count != 0) throw new InvalidDataException("An edited file is missing from the archive.");
    }

    private static void CheckMember(AssetMember member, ZipArchive archive)
    {
        if (member.Index is not int i || i >= archive.Entries.Count ||
            archive.Entries[i].FullName != member.Name || archive.Entries[i].Length != member.Size ||
            archive.Entries[i].Crc32 != member.Crc)
            throw new InvalidDataException("Archive contents changed. Reload the archive.");
    }

    private static void WriteReplacement(AssetReplacement change, Stream output, CancellationToken token)
    {
        if (CopyFile(change.Path, change.Stamp, output, token) != change.Sha256)
            throw new IOException($"Replacement changed. Select it again: {change.Path}");
    }

    private static string CopyFile(string path, AssetStamp stamp, Stream output, CancellationToken token)
    {
        stamp.Verify(path);
        using var input = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        CopyPayload(input, output, stamp.Length, token, hash);
        stamp.Verify(path);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void CopyEntry(ZipArchiveEntry entry, Stream output, CancellationToken token)
    {
        using var input = entry.Open();
        CopyPayload(input, output, entry.Length, token, entry: entry);
    }

    private static void CopyPayload(Stream input, Stream output, long remaining, CancellationToken token,
        IncrementalHash? hash = null, ZipArchiveEntry? entry = null)
    {
        Span<byte> buffer = stackalloc byte[16384];
        uint crc = 0;
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            int count = input.Read(buffer[..(int)Math.Min(buffer.Length, remaining)]);
            if (count == 0) throw new InvalidDataException("Unexpected end of asset.");
            hash?.AppendData(buffer[..count]);
            if (entry != null) crc = PayloadCrc32.Append(crc, buffer[..count]);
            output.Write(buffer[..count]);
            remaining -= count;
        }
        if (input.ReadByte() != -1) throw new InvalidDataException("Asset exceeds its declared size.");
        if (entry != null && crc != entry.Crc32)
            throw new InvalidDataException($"Archive checksum mismatch for {entry.FullName}.");
    }
}
