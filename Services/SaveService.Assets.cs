using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

internal abstract record AssetReplacement(long Length, string Sha256);
internal sealed record FileReplacement(string Path, AssetStamp Stamp, string Sha256)
    : AssetReplacement(Stamp.Length, Sha256);
internal abstract record MemoryReplacement(byte[] Bytes)
    : AssetReplacement(Bytes.Length, Convert.ToHexString(SHA256.HashData(Bytes)));
internal sealed record TextReplacement(byte[] Bytes, DetectedEncoding Encoding) : MemoryReplacement(Bytes);
internal sealed record PngReplacement(byte[] Bytes) : MemoryReplacement(Bytes);
internal sealed record BuildReplacement(byte[] Bytes, string Label, string? Input = null, string? Revision = null) : MemoryReplacement(Bytes)
{
    internal IReadOnlyDictionary<string, string>? SkeletalFiles { get; init; }
    internal MapBuildRecipe? MapRecipe { get; init; }
    internal ModuleBuild? Module { get; init; }
}
internal sealed record ModelReplacement(byte[] Bytes) : MemoryReplacement(Bytes);
internal sealed record SoundReplacement(byte[] Bytes) : MemoryReplacement(Bytes);

// A new row reads either a staged file or an existing member by index. A null destination
// omits an original member. No operation changes the identity used to read source bytes.
internal sealed record AssetEdit(AssetMember Member, string? Destination,
    AssetReplacement? Payload = null, bool IsNew = false, string? DuplicatedFrom = null);

public sealed partial class SaveService
{
    internal static AssetReplacement Stage(AssetMember member, string path, CancellationToken token)
    {
        member.Stamp.Verify(member.Source);
        path = Path.GetFullPath(path);
        var stamp = AssetStamp.Read(path);
        string hash = CopyFile(path, stamp, Stream.Null, token);
        return new FileReplacement(path, stamp, hash);
    }

    /// <summary>Reads exactly this member by its index, or the replacement staged for it.</summary>
    internal static byte[] ReadMember(AssetMember member, AssetReplacement? payload, int limit, CancellationToken token,
        ZipArchive? opened = null)
    {
        member.Stamp.Verify(member.Source);
        if ((payload?.Length ?? member.Size) > limit)
            throw new InvalidDataException($"Asset '{member.GamePath}' exceeds the {limit} byte limit.");
        using var output = new MemoryStream();
        if (payload != null) WriteReplacement(payload, output, token);
        else if (member.Index is int index)
        {
            using var owned = opened == null ? ZipFile.OpenRead(member.Source) : null;
            var archive = opened ?? owned!;
            CheckMember(member, archive);
            CopyEntry(archive.Entries[index], output, token);
        }
        else
        {
            using var input = File.OpenRead(member.Source);
            CopyPayload(input, output, member.Size, token);
        }
        member.Stamp.Verify(member.Source);
        return output.ToArray();
    }

    internal static void ExportOriginal(AssetMember member, string target, CancellationToken token,
        IProgress<ArchiveProgress>? progress = null)
    {
        RequireNewFile(target);
        long done = 0;
        void Report(long delta)
        {
            done += delta;
            progress?.Report(new ArchiveProgress(done, member.Size));
        }

        progress?.Report(new ArchiveProgress(0, member.Size));
        WriteAtomically(target, false, temp =>
        {
            member.Stamp.Verify(member.Source);
            using var output = File.Create(temp);
            if (member.Index is int index)
            {
                using var archive = ZipFile.OpenRead(member.Source);
                CheckMember(member, archive);
                CopyEntry(archive.Entries[index], output, token, Report);
            }
            else
            {
                using var input = File.OpenRead(member.Source);
                CopyPayload(input, output, member.Size, token, onBytes: Report);
            }
            member.Stamp.Verify(member.Source);
            token.ThrowIfCancellationRequested();
        });
    }

    // WriteMembers reads edits by original path, including for duplicates without
    // their own payload. Parse the captured bytes under each resulting name.
    private static Dictionary<string, byte[]> CaptureTextEdits(IReadOnlyList<AssetEdit> changes,
        IEnumerable<GameFile> files, out List<GameFile> outputs,
        out Dictionary<string, byte[]> baselines)
    {
        outputs = [];
        baselines = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var text = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var source = changes.First().Member;
        var dirty = files.Where(f => f.HasPendingEdits && ProfileSettings.PathComparer.Equals(
            source.Archived ? f.SourcePk3Path : f.LoosePath, source.Source)).ToArray();
        foreach (var file in dirty)
        {
            if (file.IsUnavailable)
            {
                throw new InvalidOperationException(
                    $"{file.EntryPath}: text was not loaded ({file.UnavailableReason}). Nothing was saved.");
            }

            var related = changes.Where(c => c.Member.GamePath.Equals(file.NormalizedPath,
                StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!source.Archived || related.Any(c => !c.IsNew && (c.Destination == null || c.Payload != null)) ||
                text.ContainsKey(file.NormalizedPath))
                throw new InvalidOperationException($"Resolve overlapping text edits in {file.EntryPath} first.");

            byte[] bytes;
            try
            {
                bytes = file.ToBytes();
            }
            catch (UnsupportedCharacterException ex)
            {
                throw new InvalidDataException(SavePreflight.FormatBlockingProblems([$"{file.FileName} - {ex.Message}"]), ex);
            }

            text.Add(file.NormalizedPath, bytes);
            baselines[file.NormalizedPath] = file.RawBytes;
            string original = related.FirstOrDefault(c => !c.IsNew)?.Destination ?? file.EntryPath;
            outputs.Add(original == file.EntryPath ? file : Destination(original));
            foreach (var copy in related.Where(c => c.IsNew && c.Payload == null && c.Destination != null))
                outputs.Add(Destination(copy.Destination!));

            GameFile Destination(string path) => new(bytes, path, source.Source, null, file.AddOrder);
        }

        return text;
    }

    // Capture text edits on the UI thread. Source documents stay dirty after writing a copy.
    internal static Action PrepareAssets(IReadOnlyList<AssetEdit> changes, IEnumerable<GameFile> files,
        string target, CancellationToken token, TemplateService templates, out List<GameFile> outputs,
        IProgress<ArchiveProgress>? progress = null)
    {
        RequireNewFile(target);
        if (changes.Count == 0) throw new InvalidOperationException("Stage a change before saving.");
        var first = changes.First();
        var source = first.Member;
        if (changes.Any(c => c.Member.Archived != source.Archived ||
            !ProfileSettings.PathComparer.Equals(c.Member.Source, source.Source)))
            throw new InvalidOperationException("Save one source at a time.");

        var text = CaptureTextEdits(changes, files, out outputs, out var baselines);
        var problems = SavePreflight.FindBlockingProblems(outputs, templates);
        if (problems.Count > 0)
            throw new InvalidDataException(SavePreflight.FormatBlockingProblems(problems));

        if (source.Archived && !target.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a new .pk3 file.");

        return () => WriteAtomically(target, false, temp =>
        {
            source.Stamp.Verify(source.Source);
            foreach (var change in changes)
            {
                if (change.Destination == null || change.Payload is not BuildReplacement { Module: { } link } module) continue;
                var original = ReadMember(change.Member, null, AssetResolver.MaxAssetBytes, token);
                if (Convert.ToHexString(SHA256.HashData(original)) != link.SourceSha256 || module.Sha256 != link.OutputSha256)
                    throw new InvalidDataException("Module revision changed. Link the build again.");
            }
            if (source.Archived)
                WriteMembers(source.Source, temp, changes, text, baselines, token, progress);
            else
            {
                using var output = File.Create(temp);
                long total = first.Payload!.Length;
                long done = 0;
                void Report(long delta)
                {
                    done += delta;
                    progress?.Report(new ArchiveProgress(done, total));
                }

                progress?.Report(new ArchiveProgress(0, total));
                WriteReplacement(first.Payload, output, token, Report);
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

    private static void WriteMembers(string path, string temp, IReadOnlyList<AssetEdit> changes,
        Dictionary<string, byte[]> text, IReadOnlyDictionary<string, byte[]> baselines, CancellationToken token,
        IProgress<ArchiveProgress>? progress = null)
    {
        using var archive = ZipFile.OpenRead(path);
        var edits = changes.Where(c => !c.IsNew).ToDictionary(c => c.Member.Index!.Value);
        var additions = changes.Where(c => c.IsNew).ToArray();
        foreach (var change in changes)
        {
            if (!change.Member.IsArchiveRoot) CheckMember(change.Member, archive);
            if (change.Destination != null && (change.IsNew || change.Destination != change.Member.GamePath))
                ArchivePaths.Destination(change.Destination);
        }

        // Source members are identified by index. Only surviving paths must form a
        // valid tree. Text edits still need an unambiguous original name.
        var destinations = new ArchivePaths();
        var missing = text.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var outputNames = new string?[archive.Entries.Count];
        for (int i = 0; i < archive.Entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = archive.Entries[i];
            if (text.Count != 0)
            {
                string key = Normalize(entry.FullName);
                if (text.ContainsKey(key) && !missing.Remove(key))
                    throw new InvalidDataException($"Cannot assign a text edit to duplicate members: {entry.FullName}");
            }
            string? name = entry.FullName;
            if (edits.TryGetValue(i, out var edit) && edit.Destination != edit.Member.GamePath)
                name = edit.Destination;
            outputNames[i] = name;
            if (name != null) destinations.Register(name);
        }
        foreach (var addition in additions) destinations.Register(addition.Destination!);
        if (missing.Count != 0)
            throw new InvalidDataException("An edited file is missing from the archive.");

        // Uncompressed total for progress (AUD-03), mirroring WriteEntry's sources.
        long total = 0;
        for (int i = 0; i < archive.Entries.Count; i++)
        {
            if (outputNames[i] == null) continue;
            var entry = archive.Entries[i];
            total += edits.TryGetValue(i, out var edit) && edit.Payload is { } payload ? payload.Length
                : text.TryGetValue(Normalize(entry.FullName), out var bytes) ? bytes.Length
                : entry.Length;
        }

        foreach (var addition in additions)
        {
            total += addition.Payload?.Length
                ?? (addition.Member.Index is int i ? archive.Entries[i].Length : addition.Member.Size);
        }

        // Charge both streaming passes so a large package stays cancellable during verification.
        bool verify = changes.Any(c => c.Destination != null && (c.Payload is ModelReplacement or BuildReplacement || AssetFormatCheck.IsCinematic(c.Destination) ||
            c.Destination.EndsWith(".glm", StringComparison.OrdinalIgnoreCase)));
        if (verify) total = checked(total * 2);
        long done = 0;
        void Report(long delta)
        {
            if (progress == null) return;
            done += delta;
            progress.Report(new ArchiveProgress(done, total));
        }

        if (progress != null) progress.Report(new ArchiveProgress(0, total));

        // Model builds must round trip the entire archive before the atomic move.
        var expected = new List<VerifiedMember>();
        using (var output = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            output.Comment = archive.Comment;
            for (int i = 0; i < archive.Entries.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                if (outputNames[i] is not string name) continue;
                edits.TryGetValue(i, out var edit);
                WriteEntry(output, name, archive.Entries[i], edit?.Payload, edit != null);
            }
            foreach (var addition in additions)
            {
                token.ThrowIfCancellationRequested();
                WriteEntry(output, addition.Destination!, addition.Member.Index is int i ? archive.Entries[i] : null,
                    addition.Payload, true);
            }
        }
        foreach (var change in changes)
        {
            if (change.Destination != null && change.Payload is BuildReplacement { Input: { } input } build &&
                !expected.Any(m => m.Name.Replace('\\', '/').Equals(input, StringComparison.OrdinalIgnoreCase) && m.Sha256 == build.Revision))
                throw new InvalidDataException($"Rebuild {change.Destination}. The source {input} changed.");
        }
        // Both halves of a build and every input must survive subsequent edits together.
        foreach (var revision in changes.Where(c => c.Destination != null).Select(c => c.Payload)
            .OfType<BuildReplacement>().Select(b => b.SkeletalFiles).OfType<IReadOnlyDictionary<string, string>>().Distinct())
        {
            var missingFiles = new HashSet<string>(revision.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in expected)
            {
                string name = entry.Name.Replace('\\', '/');
                if (revision.TryGetValue(name, out string? hash) && hash == entry.Sha256) missingFiles.Remove(name);
            }
            if (missingFiles.Count != 0)
                throw new InvalidDataException($"Rebuild the skeletal pair. Missing or changed {missingFiles.First()}.");
        }
        if (verify) VerifyModelArchive(temp, expected, token, Report);

        void WriteEntry(ZipArchive output, string name, ZipArchiveEntry? entry, AssetReplacement? payload, bool edited)
        {
            var copy = output.CreateEntry(name);
            if (entry != null)
            {
                copy.LastWriteTime = entry.LastWriteTime;
                copy.ExternalAttributes = entry.ExternalAttributes;
                copy.Comment = entry.Comment;
            }
            using var stream = copy.Open();
            bool model = payload is ModelReplacement || edited && name.EndsWith(".glm", StringComparison.OrdinalIgnoreCase);
            if (payload != null)
            {
                if (verify) expected.Add(new(name, payload.Length, payload.Sha256, model));
                WriteReplacement(payload, stream, token, Report);
            }
            else if (entry == null)
                throw new InvalidDataException($"No input for {name}.");
            else if (text.TryGetValue(Normalize(entry.FullName), out var bytes))
            {
                // The text edit was made against the loaded member bytes; refuse to merge
                // it over a member that changed on disk since (the source stamp check in
                // PrepareAssets catches whole-archive changes, this catches the member
                // itself even if the stamp happens to match).
                if (baselines.TryGetValue(Normalize(entry.FullName), out var baseline) &&
                    !EntryMatchesBaseline(entry, baseline))
                {
                    throw new InvalidDataException(
                        $"{entry.FullName} changed on disk since it was loaded. Nothing was saved. Reload the archive, then reapply your edits.");
                }

                if (verify) expected.Add(new(name, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)), model));
                stream.Write(bytes);
                Report(bytes.Length);
            }
            else if (verify)
            {
                using var input = entry.Open();
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                CopyPayload(input, stream, entry.Length, token, hash, entry, Report);
                expected.Add(new(name, entry.Length, Convert.ToHexString(hash.GetHashAndReset()), model, Strict: false));
            }
            else
                CopyEntry(entry, stream, token, Report);
        }
    }

    internal sealed record VerifiedMember(string Name, long Length, string Sha256, bool Model, bool Strict = true);

    internal static void VerifyModelArchive(string path, IReadOnlyList<VerifiedMember> expected, CancellationToken token,
        Action<long>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count != expected.Count) throw new InvalidDataException("Unexpected archive member count.");
        for (int i = 0; i < expected.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var member = expected[i];
            var entry = archive.Entries[i];
            if (entry.FullName != member.Name || entry.Length != member.Length)
                throw new InvalidDataException($"Archive verification failed for member #{i + 1} · {member.Name}.");
            if (member.Model && entry.Length > AssetResolver.MaxAssetBytes)
                throw new InvalidDataException($"Model exceeds the validation limit · {member.Name}.");
            using var model = member.Model ? new MemoryStream((int)entry.Length) : null;
            using var input = entry.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            CopyPayload(input, model ?? Stream.Null, entry.Length, token, hash, entry, progress);
            if (Convert.ToHexString(hash.GetHashAndReset()) != member.Sha256)
                throw new InvalidDataException($"Archive payload mismatch · {member.Name}.");
            if (model != null) ModelValidation.ReadMesh(member.Name, model.GetBuffer(), 0, token, strict: member.Strict);
        }
    }

    internal static void CheckMember(AssetMember member, ZipArchive archive)
    {
        if (member.Index is not int i || i >= archive.Entries.Count ||
            archive.Entries[i].FullName != member.Name || archive.Entries[i].Length != member.Size ||
            archive.Entries[i].Crc32 != member.Crc)
            throw new InvalidDataException("Archive contents changed. Reload the archive.");
    }

    private static void WriteReplacement(AssetReplacement change, Stream output, CancellationToken token,
        Action<long>? onBytes = null)
    {
        if (change is MemoryReplacement memory)
        {
            token.ThrowIfCancellationRequested();
            output.Write(memory.Bytes);
            onBytes?.Invoke(memory.Bytes.Length);
            return;
        }
        var file = (FileReplacement)change;
        if (CopyFile(file.Path, file.Stamp, output, token, onBytes) != file.Sha256)
            throw new IOException($"Replacement changed. Select it again: {file.Path}");
    }

    private static string CopyFile(string path, AssetStamp stamp, Stream output, CancellationToken token,
        Action<long>? onBytes = null)
    {
        stamp.Verify(path);
        using var input = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        CopyPayload(input, output, stamp.Length, token, hash, onBytes: onBytes);
        stamp.Verify(path);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void CopyEntry(ZipArchiveEntry entry, Stream output, CancellationToken token,
        Action<long>? onBytes = null)
    {
        using var input = entry.Open();
        CopyPayload(input, output, entry.Length, token, entry: entry, onBytes: onBytes);
    }

    private static void CopyPayload(Stream input, Stream output, long remaining, CancellationToken token,
        IncrementalHash? hash = null, ZipArchiveEntry? entry = null, Action<long>? onBytes = null)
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
            onBytes?.Invoke(count);
            remaining -= count;
        }
        if (input.ReadByte() != -1) throw new InvalidDataException("Asset exceeds its declared size.");
        if (entry != null && crc != entry.Crc32)
            throw new InvalidDataException($"Archive checksum mismatch for {entry.FullName}.");
    }
}
