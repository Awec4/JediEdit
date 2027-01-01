using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public enum OriginalFileState { Unchanged, Changed, Missing, Unreadable }

/// <summary>Uncompressed bytes written so far and in total while saving an archive
/// (AUD-03). Reports arrive on the writing thread; consumers marshal them.</summary>
public sealed record ArchiveProgress(long BytesDone, long BytesTotal);

/// <summary>
/// Save flows (feature 12): loose files save as copies by default (explicit
/// overwrite requires confirmation upstream); pk3-sourced files are written into
/// a NEW pk3 built from the source archive with edited entries replaced. Writing
/// into an existing pk3 is always refused.
/// </summary>
public sealed partial class SaveService
{
    public void SaveLooseAsCopy(GameFile file, string targetPath)
    {
        RefuseUnavailable(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        if (IsOriginalPath(file, targetPath))
        {
            OverwriteLoose(file);
            return;
        }

        WriteNewCopy(targetPath, file.ToBytes());
    }

    public static bool IsOriginalPath(GameFile file, string targetPath) =>
        file.LoosePath != null &&
        ProfileSettings.PathComparer.Equals(Path.GetFullPath(targetPath), Path.GetFullPath(file.LoosePath));

    /// <summary>Compares a loose file on disk with what was loaded or last saved.</summary>
    public OriginalFileState CheckOriginal(GameFile file) => ReadOriginal(file).State;

    /// <summary>Reads the loose original and compares it with the loaded baseline, returning
    /// the bytes seen so a later overwrite can verify that exactly those bytes are still on
    /// disk (null when the file was missing or unreadable at read time).</summary>
    internal (OriginalFileState State, byte[]? Bytes) ReadOriginal(GameFile file)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(file.LoosePath!);
            return (bytes.AsSpan().SequenceEqual(file.RawBytes) ? OriginalFileState.Unchanged : OriginalFileState.Changed, bytes);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (OriginalFileState.Missing, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (OriginalFileState.Unreadable, null);
        }
    }

    /// <summary>A placeholder has no loaded text to write (AUD-07); writing its empty
    /// bytes would silently replace the source, so every save of the file itself is
    /// refused. Copying the source member through a pk3 save stays possible. The same
    /// applies to a browsable binary (.bsp), whose bytes are deliberately not loaded.</summary>
    private static void RefuseUnavailable(GameFile file)
    {
        if (file.IsUnavailable)
        {
            throw new InvalidOperationException(
                $"Text was not loaded: {file.UnavailableReason}. Nothing was saved; repair or reload the source first.");
        }

        if (file.IsUnloadedBinary)
        {
            throw new InvalidOperationException(
                "Compiled map bytes are not loaded. Nothing was saved; export the original from Assets, " +
                "or save the source archive, which copies it unchanged.");
        }
    }

    public void OverwriteLoose(GameFile file)
    {
        RefuseUnavailable(file);
        if (file.LoosePath == null)
        {
            throw new InvalidOperationException("Only loose files can be overwritten in place.");
        }

        byte[] bytes = file.ToBytes();
        WriteBytesAtomically(file.LoosePath, bytes);
        file.MarkSaved(bytes);
    }

    /// <summary>Overwrites only if the original is still as <paramref name="confirmed"/>, the
    /// <see cref="ReadOriginal"/> result the user confirmed overwriting: the same bytes, or
    /// still missing or still unreadable. This closes the window between the overwrite
    /// confirmation and publication: a change made while the dialog was up (or afterwards,
    /// before this write) is refused instead of silently discarded. A residual race remains
    /// between this check and the atomic replace itself; no portable compare-and-swap file
    /// API exists, so another writer in that instant can still win.</summary>
    internal void OverwriteLoose(GameFile file, (OriginalFileState State, byte[]? Bytes) confirmed)
    {
        RefuseUnavailable(file);
        if (file.LoosePath == null)
        {
            throw new InvalidOperationException("Only loose files can be overwritten in place.");
        }

        byte[] bytes = file.ToBytes();
        var current = ReadOriginal(file);
        if (current.State != confirmed.State ||
            !current.Bytes.AsSpan().SequenceEqual(confirmed.Bytes))
        {
            throw new InvalidDataException("The file changed on disk after you confirmed the overwrite. " +
                "Nothing was saved. Check its contents and try saving again.");
        }

        WriteBytesAtomically(file.LoosePath, bytes);
        file.MarkSaved(bytes);
    }

    /// <summary>What an external-change check of a pk3 source found: the archive stamp moved
    /// since load, the edits whose member bytes no longer match their loaded baseline, or a
    /// read error. The caller decides: edited conflicts are refused, an unrelated-only change
    /// needs the user's explicit go-ahead before the current contents are copied. Pass
    /// <paramref name="Stamp"/> to <see cref="PrepareNewPk3"/> so that the write uses the
    /// archive that was checked.</summary>
    internal sealed record SourceChangeReport(
        bool ChangedSinceLoad, IReadOnlyList<GameFile> ChangedEdits, string? Error, AssetStamp? Stamp = null);

    internal static SourceChangeReport CheckSource(
        string sourcePk3Path, IReadOnlyList<GameFile> filesToWrite, AssetStamp? loadedStamp)
    {
        AssetStamp current;
        try
        {
            current = AssetStamp.Read(sourcePk3Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new SourceChangeReport(false, filesToWrite, ex.Message);
        }

        var conflicts = new List<GameFile>();
        try
        {
            using var archive = ZipFile.OpenRead(sourcePk3Path);
            var members = archive.Entries.Where(e => !e.FullName.EndsWith('/')).ToLookup(e => Normalize(e.FullName));
            foreach (var file in filesToWrite)
            {
                var matches = members[file.NormalizedPath].ToArray();
                // Duplicate matches are ambiguity (SAVE-02), not an external change;
                // preparation refuses those with their own message.
                if (matches.Length == 0 ||
                    (matches.Length == 1 && !EntryMatchesBaseline(matches[0], file.RawBytes)))
                {
                    conflicts.Add(file);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Another program can hold the archive open although its stamp is readable.
            return new SourceChangeReport(false, filesToWrite, ex.Message);
        }

        return new SourceChangeReport(
            loadedStamp is { } stamp && current != stamp, conflicts, null, current);
    }

    private static bool EntryMatchesBaseline(ZipArchiveEntry entry, byte[] baseline) =>
        entry.Length == baseline.Length &&
        FileService.ReadEntryBytes(entry, baseline.Length).AsSpan().SequenceEqual(baseline);

    internal static void WriteNewCopy(string targetPath, byte[] bytes)
        => WriteAtomically(targetPath, false, temp => File.WriteAllBytes(temp, bytes));

    internal static void WriteBytesAtomically(string targetPath, byte[] bytes)
        => WriteAtomically(targetPath, true, temp => File.WriteAllBytes(temp, bytes));

    internal static void SaveNewPackage(string targetPath, IReadOnlyDictionary<string, byte[]> assets,
        CancellationToken token = default, IProgress<ArchiveProgress>? progress = null, Action<string>? verify = null)
    {
        RequireNewFile(targetPath);
        long total = assets.Values.Sum(b => (long)b.Length);
        long done = 0;
        progress?.Report(new ArchiveProgress(0, total));
        WriteAtomically(targetPath, false, temp =>
        {
            using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var paths = new ArchivePaths();
                foreach (var (path, bytes) in assets)
                {
                    token.ThrowIfCancellationRequested();
                    string name = ArchivePaths.Destination(path);
                    paths.Register(name);
                    using var entry = archive.CreateEntry(name).Open();
                    entry.Write(bytes);
                    done += bytes.Length;
                    progress?.Report(new ArchiveProgress(done, total));
                }
            }

            verify?.Invoke(temp);
            token.ThrowIfCancellationRequested();
        });
    }

    internal static void WriteAtomically(string targetPath, bool overwrite, Action<string> write)
    {
        string fullTarget = Path.GetFullPath(targetPath);
        string directory = Path.GetDirectoryName(fullTarget) ?? ".";
        string tempPath = Path.Combine(directory, $".{Path.GetFileName(fullTarget)}.{Guid.NewGuid():N}.tmp");
        try
        {
            write(tempPath);
            File.Move(tempPath, fullTarget, overwrite);
        }
        finally
        {
            DeleteIfExists(tempPath);
        }
    }

    internal static void DeleteIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort temp cleanup; the original exception wins.
        }
    }

    /// <summary>
    /// Writes a new pk3 containing every entry of <paramref name="sourcePk3Path"/>,
    /// replacing entries that match edited files. The target must not exist, and every
    /// edited file must still have an entry in the source.
    /// </summary>
    public void SaveToNewPk3(string sourcePk3Path, string targetPk3Path, IReadOnlyList<GameFile> editedFiles)
    {
        PrepareNewPk3(sourcePk3Path, targetPk3Path, editedFiles)();
    }

    /// <summary>Captures the files as they are now and returns the write, which can then
    /// run on another thread while the user keeps editing. Two files for one normalized
    /// member name are ambiguous (without a member ordinal there is no way to tell which
    /// edit belongs where), so they are refused here, as the asset writer refuses them.
    /// <paramref name="confirmedStamp"/> is the source as <see cref="CheckSource"/> saw it,
    /// before any dialog; without it the source as it is now is the baseline.</summary>
    internal static Action PrepareNewPk3(string sourcePk3Path, string targetPk3Path,
        IReadOnlyList<GameFile> editedFiles, AssetStamp? confirmedStamp = null,
        CancellationToken token = default, IProgress<ArchiveProgress>? progress = null)
    {
        var edits = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var baselines = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in editedFiles.Where(f => f.SourcePk3Path != null &&
                     ProfileSettings.PathComparer.Equals(f.SourcePk3Path, sourcePk3Path)))
        {
            RefuseUnavailable(file);
            if (!edits.TryAdd(file.NormalizedPath, file.ToBytes()))
                throw new InvalidOperationException($"Resolve overlapping text edits in {file.EntryPath} first.");
            baselines[file.NormalizedPath] = file.RawBytes;
        }

        // The write re-verifies the source stamp and the loaded member bytes, so an external
        // change after the check is refused instead of silently merged. An unreadable source
        // fails when the write opens it.
        AssetStamp? stamp = confirmedStamp;
        try
        {
            stamp ??= AssetStamp.Read(sourcePk3Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return () => WriteArchive(sourcePk3Path, targetPk3Path, edits, baselines: baselines, sourceStamp: stamp,
            token: token, progress: progress);
    }

    internal static void SaveModel(string? source, string target, string entryName, byte[] original, byte[] replacement)
    {
        if (!target.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a new .pk3 file.");
        if (AssetIndex.GamePath(entryName) == null || !entryName.EndsWith(".glm", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid model entry path.");
        WriteArchive(source, target, new() { [source == null ? entryName : Normalize(entryName)] = replacement }, original);
    }

    internal static void SaveMergedPackage(PackageMerge merge, string target, IReadOnlyDictionary<string, byte[]> assets,
        CancellationToken token, IProgress<ArchiveProgress>? progress) =>
        WriteArchive(merge.Source, target, new(assets, StringComparer.OrdinalIgnoreCase),
            sourceStamp: merge.Stamp, token: token, progress: progress, merge: merge);

    private static void WriteArchive(string? sourcePk3Path, string targetPk3Path,
        Dictionary<string, byte[]> editedByPath, byte[]? originalModel = null,
        IReadOnlyDictionary<string, byte[]>? baselines = null, AssetStamp? sourceStamp = null,
        CancellationToken token = default, IProgress<ArchiveProgress>? progress = null, PackageMerge? merge = null)
    {
        token.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPk3Path);
        if (File.Exists(targetPk3Path))
        {
            throw new InvalidOperationException(
                $"Refusing to overwrite {targetPk3Path}: saves never write into an existing pk3.");
        }

        WriteAtomically(targetPk3Path, false, tempPath =>
        {
            using (var source = sourcePk3Path == null ? null : ZipFile.OpenRead(sourcePk3Path))
            using (var target = new ZipFileStream(tempPath))
            {
                if (sourceStamp is { } stamp && sourcePk3Path != null)
                {
                    stamp.Verify(sourcePk3Path);
                }
                merge?.Verify(source!, editedByPath.Keys, token);
                if (source == null)
                {
                    var model = editedByPath.Single();
                    using var stream = target.Archive.CreateEntry(model.Key, CompressionLevel.Optimal).Open();
                    stream.Write(model.Value);
                    progress?.Report(new ArchiveProgress(model.Value.Length, model.Value.Length));
                }
                else if (originalModel != null)
                {
                    var matches = source.Entries.Where(e => editedByPath.ContainsKey(Normalize(e.FullName))).ToArray();
                    if (matches.Length != 1 || matches[0].Length != originalModel.Length ||
                        !FileService.ReadEntryBytes(matches[0], originalModel.Length, default).AsSpan().SequenceEqual(originalModel))
                        throw new InvalidDataException("The source model changed or is ambiguous. Reload its archive before editing.");
                }

                // One edit must never replace several members that share a normalized
                // name (exact, case-only or slash variants). Refuse before writing any
                // entry; the temp archive is discarded. Untouched duplicates beside an
                // unrelated edit are copied byte for byte below.
                if (source != null && merge == null && editedByPath.Count > 0)
                {
                    var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var firstNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in source.Entries)
                    {
                        if (entry.FullName.EndsWith('/')) continue;
                        string key = Normalize(entry.FullName);
                        if (!editedByPath.ContainsKey(key)) continue;
                        counts[key] = counts.GetValueOrDefault(key) + 1;
                        firstNames.TryAdd(key, entry.FullName);
                    }

                    foreach (var (key, count) in counts)
                    {
                        if (count > 1)
                        {
                            throw new InvalidDataException(
                                $"Cannot assign a text edit to duplicate members: {firstNames[key]}. Nothing was saved.");
                        }
                    }
                }

                // Uncompressed total for progress (AUD-03): replacements count at
                // their new length, everything else at the source length.
                long total = merge == null ? 0 : editedByPath
                    .Where(pair => !merge.Replacements.Contains(pair.Key)).Sum(pair => (long)pair.Value.Length);
                if (source != null)
                {
                    foreach (var entry in source.Entries)
                    {
                        total += !entry.FullName.EndsWith('/') &&
                            editedByPath.TryGetValue(Normalize(entry.FullName), out byte[]? replacementBytes)
                            ? replacementBytes.Length : entry.Length;
                    }
                }

                long done = 0;
                void Report(long delta)
                {
                    if (progress == null) return;
                    done += delta;
                    progress.Report(new ArchiveProgress(done, total));
                }

                if (progress != null) progress.Report(new ArchiveProgress(0, total));

                var missing = source == null ? [] : editedByPath.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in source?.Entries.AsEnumerable() ?? Enumerable.Empty<ZipArchiveEntry>())
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.FullName.EndsWith('/'))
                    {
                        // Preserve explicit directory entries (including empty ones),
                        // with their timestamp and attributes, as the asset writer does.
                        // A directory entry carrying payload bytes (malformed, but seen in
                        // the wild) keeps them too, matching the asset writer's copy.
                        var directory = target.Archive.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                        directory.LastWriteTime = entry.LastWriteTime;
                        directory.ExternalAttributes = entry.ExternalAttributes;
                        directory.Comment = entry.Comment;
                        if (entry.Length > 0)
                        {
                            using var dirOutput = directory.Open();
                            CopyEntry(entry, dirOutput, token, Report);
                        }

                        continue;
                    }

                    var newEntry = target.Archive.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                    using var output = newEntry.Open();
                    if (editedByPath.TryGetValue(Normalize(entry.FullName), out byte[]? replacement))
                    {
                        if (baselines != null && baselines.TryGetValue(Normalize(entry.FullName), out byte[]? baseline) &&
                            !EntryMatchesBaseline(entry, baseline))
                        {
                            throw new InvalidDataException(
                                $"{entry.FullName} changed on disk since it was loaded. Nothing was saved. " +
                                "Reload the archive, then reapply your edits.");
                        }

                        missing.Remove(Normalize(entry.FullName));
                        output.Write(replacement, 0, replacement.Length);
                        Report(replacement.Length);
                    }
                    else
                    {
                        // Checked copy (AUD-07): an oversized member copies unchanged,
                        // a damaged one refuses the save instead of propagating bytes
                        // the CRC does not cover. The temp archive is discarded.
                        CopyEntry(entry, output, token, Report);
                    }
                }

                if (merge != null)
                {
                    foreach (string path in missing)
                    {
                        token.ThrowIfCancellationRequested();
                        using var stream = target.Archive.CreateEntry(path).Open();
                        stream.Write(editedByPath[path]);
                        Report(editedByPath[path].Length);
                    }
                    missing.Clear();
                }

                // A cancel that landed with the last bytes is still honored here; once
                // this method returns, WriteAtomically moves the finished file into
                // place and canceling is no longer possible.
                token.ThrowIfCancellationRequested();

                if (missing.Count > 0)
                {
                    throw new InvalidDataException(
                        $"{Path.GetFileName(sourcePk3Path)} changed since it was opened and no longer contains " +
                        $"{string.Join(", ", missing.Order())}. Nothing was saved. Copy your edits from Raw, then reopen the archive.");
                }

                if (sourceStamp is { } stampAfter && sourcePk3Path != null)
                {
                    stampAfter.Verify(sourcePk3Path);
                }
            }
        });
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
