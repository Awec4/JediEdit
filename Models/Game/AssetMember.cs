using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Services;

namespace JediEdit.Models.Game;

public readonly record struct AssetStamp(long Length, DateTime Modified)
{
    public static AssetStamp Read(string path)
    {
        var file = new FileInfo(path);
        return new(file.Length, file.LastWriteTimeUtc);
    }

    internal void Verify(string path)
    {
        if (Read(path) != this)
            throw new IOException($"File changed. Reload before continuing: {path}");
    }
}

// ZIP names need not be unique. Keep the central-directory index, including skipped folders.
public sealed record AssetMember(string Source, AssetStamp Stamp, string Name, long Size,
    int? Index, uint Crc, int AddOrder)
{
    public bool IsArchiveRoot { get; private init; }
    internal bool IsDirectory => Archived && GamePath.EndsWith('/');
    public bool Archived => Index.HasValue || IsArchiveRoot;
    public string GamePath { get; } = Name.Replace('\\', '/');
    public string Origin => IsArchiveRoot ? Path.GetFileName(Source) :
        Archived ? $"{Path.GetFileName(Source)} · #{Index + 1}" : Source;
    public string SizeText => $"{Size:N0} B";

    internal static AssetMember ArchiveRoot(string path, AssetStamp stamp) =>
        new(path, stamp, "", 0, null, 0, 0) { IsArchiveRoot = true };

    internal static AssetMember FromEntry(string path, AssetStamp stamp, ZipArchiveEntry entry, int index) =>
        new(path, stamp, entry.FullName, entry.Length, index, entry.Crc32, 0);

    internal static AssetMember Loose(string path, int order)
    {
        var stamp = AssetStamp.Read(path);
        return new(path, stamp, LooseGamePath(path), stamp.Length, null, 0, order);
    }

    /// <summary>The path below the game folder, or the file name if no such folder is recognized.</summary>
    internal static string LooseGamePath(string path) => (Pk3Ordering.GameFolders(path).FirstOrDefault() is string root
        ? path[(root.Length + 1)..] : Path.GetFileName(path)).Replace('\\', '/');

    internal int PriorityAgainst(AssetMember other) => PriorityAgainst(other, out _);

    internal int PriorityAgainst(AssetMember other, out string reason)
    {
        if (Archived && other.Archived)
        {
            int order = Pk3Ordering.Compare(Source, other.Source);
            // The game finds the last of several members at one path.
            if (ProfileSettings.PathComparer.Equals(Source, other.Source))
            {
                reason = "Last member in the same archive";
                return Nullable.Compare(Index, other.Index);
            }
            reason = order == 0 ? "First loaded at equal priority"
                : Pk3Ordering.IsDownloadPak(Source) != Pk3Ordering.IsDownloadPak(other.Source)
                    ? "Download packages rank last"
                : Pk3Ordering.FolderTier(Source) != Pk3Ordering.FolderTier(other.Source)
                    ? "Higher game folder priority" : "Later archive name in game sort order";
            return order;
        }
        if (Archived) return -other.PriorityAgainst(this, out reason);
        int tier = Pk3Ordering.LooseFolderTier(Source);
        if (other.Archived)
        {
            reason = Pk3Ordering.IsDownloadPak(other.Source) ? "Download packages rank last"
                : tier == Pk3Ordering.FolderTier(other.Source) ? "Archive before loose file in the same tier"
                : "Higher game folder priority";
            return tier >= Pk3Ordering.MinLooseTier(other.Source) ? 1 : -1;
        }
        int result = tier.CompareTo(Pk3Ordering.LooseFolderTier(other.Source));
        reason = result != 0 ? "Higher game folder priority" : "Later loose file in load order";
        return result != 0 ? result : AddOrder.CompareTo(other.AddOrder);
    }
}
