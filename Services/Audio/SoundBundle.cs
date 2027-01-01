using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services.Audio;

/// <summary>One copy of a sound to export under its current path, with any staged bytes.</summary>
internal sealed record SoundSelection(AssetMember Member, string GamePath, AssetReplacement? Payload);

internal sealed record SoundBundleItem(string Path, long Bytes, string Source, string Sha256, string Reason)
{
    public string Description => string.Create(CultureInfo.InvariantCulture, $"{Bytes:N0} bytes · {Source} · {Reason}");
    public string AccessibleName => $"{Path}, {Description}";
}

/// <summary>Selected sounds together with the documents that name them. Writes exactly the bytes that were reviewed.</summary>
internal sealed class SoundBundle
{
    private const long MaxBytes = 512L * FileSizeLimits.MiB;
    private readonly Dictionary<string, byte[]> _payload = new(StringComparer.OrdinalIgnoreCase);
    private readonly ArchivePaths _paths = new();
    private readonly List<SoundBundleItem> _items = [];
    private readonly List<string> _notes = [];

    internal IReadOnlyList<SoundBundleItem> Items => _items;
    /// <summary>Names without a file, sounds left out and documents that could not be checked.</summary>
    internal IReadOnlyList<string> Notes => _notes;
    internal long TotalBytes => _items.Sum(i => i.Bytes);

    private SoundBundle() { }

    internal static SoundBundle Plan(GameProfile? profile, TemplateService templates, IReadOnlyList<SoundSelection> sounds,
        CancellationToken token)
    {
        if (sounds.Count == 0) throw new InvalidOperationException("Select at least one sound.");
        var bundle = new SoundBundle();
        foreach (var sound in sounds)
        {
            token.ThrowIfCancellationRequested();
            if (bundle._payload.ContainsKey(sound.GamePath))
                throw new InvalidOperationException($"Several copies of {sound.GamePath} are selected. Keep one of them.");
            bundle.Add(sound.GamePath, SaveService.ReadMember(sound.Member, sound.Payload, AssetResolver.MaxAssetBytes, token),
                // The list of sources travels with the PK3, so it must not name local folders.
                (sound.Member.Archived ? sound.Member.Origin : $"Loose file {Path.GetFileName(sound.Member.Source)}") +
                (sound.Payload == null ? "" : ", staged replacement"), "Selected sound");
            if (!sound.Member.IsArchiveRoot && !sound.GamePath.Equals(sound.Member.GamePath, StringComparison.OrdinalIgnoreCase))
                bundle.Note($"{sound.GamePath} was {sound.Member.GamePath}. Documents with the old name are not included.");
        }
        if (profile == null) bundle.Note("No profile is open, so no documents were checked.");
        else bundle.AddDocuments(profile, new ReferenceIndex(templates).ScanLiterals(profile, token), token);
        return bundle;
    }

    private void AddDocuments(GameProfile profile, LiteralScan scan, CancellationToken token)
    {
        // The game ignores the extension of a sound name.
        static string Stem(string path) => path.LastIndexOf('.') is var dot && dot > path.LastIndexOf('/') ? path[..dot] : path;
        var selected = _payload.Keys.ToLookup(Stem, StringComparer.OrdinalIgnoreCase);
        var uses = scan.Occurrences.Where(h => h.Kind == "sound").ToLookup(h => h.File);
        var gaps = scan.Gaps.Where(g => g.Kind == "sound").ToLookup(g => g.Source, StatisticsInventory.Identities);
        foreach (var copies in profile.Files.Where(f => uses.Contains(f)).GroupBy(f => PackageBundle.GamePath(f, profile.Settings),
                     StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            string[] Named(GameFile file) => uses[file].SelectMany(h => selected[Stem(h.GamePath)])
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            if (!copies.Any(f => Named(f).Length > 0)) continue;
            // Another copy can win without naming any sound.
            var winner = DuplicateResolver.Winner(profile.Files.Where(f =>
                PackageBundle.GamePath(f, profile.Settings).Equals(copies.Key, StringComparison.OrdinalIgnoreCase)))!;
            var names = Named(winner);
            if (names.Length == 0)
            {
                Note($"{copies.Key} names a selected sound only in an overridden copy. It is not included.");
                continue;
            }
            Add(ArchivePaths.Destination(copies.Key), winner.ToBytes(),
                winner.OriginDescription + (winner.HasPendingEdits ? ", with unsaved edits" : ""), "Names " + string.Join(", ", names));
            foreach (var hit in uses[winner].Where(h => !selected.Contains(Stem(h.GamePath)))
                         .DistinctBy(h => h.GamePath, StringComparer.OrdinalIgnoreCase))
                Note(hit.Winner == null ? $"{copies.Key} names {hit.Spelling}, which has no file."
                    : $"{copies.Key} also names {hit.GamePath}, which is not selected.");
            var id = new AssetIdentity(winner.SourcePk3Path ?? winner.LoosePath ?? winner.EntryPath, winner.ArchiveIndex);
            var listed = uses[winner].Select(h => h.Start).ToHashSet();
            foreach (var gap in gaps[id].Where(g => g.Start is not int at || !listed.Contains(at)))
                Note($"{copies.Key} names {gap.Name}, which was not checked. {gap.Reason}");
        }
        int unread = scan.Gaps.Count(g => g.Start == null);
        if (unread > 0) Note($"{unread:N0} {(unread == 1 ? "document" : "documents")} of the profile could not be checked for sound names.");
    }

    // A missing quote in a document can make a name run over several lines.
    private void Note(string text) => _notes.Add(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private void Add(string path, byte[] bytes, string source, string reason)
    {
        _paths.Register(path);
        if (TotalBytes + bytes.Length > MaxBytes) throw new InvalidDataException("The selection exceeds the 512 MiB limit.");
        _payload.Add(path, bytes);
        _items.Add(new(path, bytes.Length, source, Convert.ToHexString(SHA256.HashData(bytes)), reason));
    }

    internal static string ReportPath(string target) => Path.ChangeExtension(target, ".sources.txt");

    /// <summary>Writes a new PK3 with the list of sources beside it, or neither. The PK3 appears last,
    /// after every member was compared, so it never exists without its list.</summary>
    internal void Save(string target, CancellationToken token, IProgress<ArchiveProgress>? progress = null)
    {
        string report = ReportPath(target);
        if (File.Exists(report)) throw new IOException($"Choose a new filename. {Path.GetFileName(report)} already exists.");
        bool listed = false;
        try
        {
            SaveService.SaveNewPackage(target, _payload, token, progress, temp =>
            {
                Verify(temp);
                token.ThrowIfCancellationRequested();
                try { SaveService.WriteNewCopy(report, Encoding.UTF8.GetBytes(Report(Path.GetFileName(target)))); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new IOException($"The list of sources could not be written. Nothing was saved. {ex.Message}", ex);
                }
                listed = true;
            });
        }
        catch
        {
            if (listed) SaveService.DeleteIfExists(report);
            throw;
        }
    }

    internal void Verify(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        bool same = archive.Entries.Count == _items.Count && _items.All(item =>
        {
            // Item paths are unique, so equal counts also rule out extra and repeated entries.
            if (archive.GetEntry(item.Path) is not { } entry || entry.Length != item.Bytes) return false;
            using var stream = entry.Open();
            return Convert.ToHexString(SHA256.HashData(stream)) == item.Sha256;
        });
        if (!same) throw new InvalidDataException("The new PK3 does not match the reviewed files. Nothing was saved.");
    }

    internal string Report(string name)
    {
        var text = new StringBuilder($"Sources of {name}\n");
        foreach (var item in _items)
            text.Append(CultureInfo.InvariantCulture, $"\n{item.Path}\n  {item.Source}\n  {item.Reason}\n  {item.Bytes:N0} bytes, SHA-256 {item.Sha256}\n");
        if (_notes.Count > 0) text.Append("\nNot resolved or not included\n").AppendJoin('\n', _notes.Select(n => "  " + n)).Append('\n');
        return text.ToString();
    }
}
