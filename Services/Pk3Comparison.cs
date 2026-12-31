using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public enum Pk3MemberChange { Added, Removed, Changed }

/// <summary>One member of an archive at a compared path, in archive order.</summary>
public sealed record Pk3MemberInfo(string Name, int Index, long Size, uint Crc32, bool IsWinner);

/// <summary>Comparison of one game path (case- and slash-insensitive) between two
/// archives. <see cref="Change"/> is null when the winning members are unchanged.</summary>
public sealed record Pk3PathComparison(
    string GamePath,
    string NormalizedPath,
    Pk3MemberChange? Change,
    bool NamesDifferOnlyByCaseOrSlash,
    IReadOnlyList<Pk3MemberInfo> LeftMembers,
    IReadOnlyList<Pk3MemberInfo> RightMembers,
    long LeftSize,
    long RightSize,
    string? LeftSha256,
    string? RightSha256,
    string? Error)
{
    public Pk3MemberInfo? LeftWinner => LeftMembers.LastOrDefault(m => m.IsWinner);
    public Pk3MemberInfo? RightWinner => RightMembers.LastOrDefault(m => m.IsWinner);
}

public sealed record Pk3ComparisonResult(
    string LeftPath,
    string RightPath,
    IReadOnlyList<Pk3PathComparison> Paths,
    AssetStamp LeftStamp,
    AssetStamp RightStamp);

public sealed record Pk3ComparisonProgress(int PathsDone, int PathsTotal);

/// <summary>
/// Compares two pk3 archives by game path (AUD-19) without adding either to a profile.
/// Size and CRC from the central directories decide first; bytes are read only for
/// same-size text members (bounded by the text limit), which also catches members
/// whose checksum lies. Neither archive may change while comparing: stamps captured
/// at the start are verified before the byte reads and again at the end.
/// </summary>
public static class Pk3Comparison
{
    public static Pk3ComparisonResult Compare(string leftPath, string rightPath, CancellationToken token = default,
        IProgress<Pk3ComparisonProgress>? progress = null) =>
        Compare(leftPath, rightPath, token, progress, afterIndexing: null);

    internal static Pk3ComparisonResult Compare(string leftPath, string rightPath, CancellationToken token,
        IProgress<Pk3ComparisonProgress>? progress, Action? afterIndexing, int textLimit = FileService.MaxTextEntryBytes)
    {
        token.ThrowIfCancellationRequested();
        var leftStamp = AssetStamp.Read(leftPath);
        var rightStamp = AssetStamp.Read(rightPath);
        var left = Index(leftPath, token);
        var right = Index(rightPath, token);

        afterIndexing?.Invoke();
        leftStamp.Verify(leftPath);
        rightStamp.Verify(rightPath);

        var keys = left.Keys.Concat(right.Keys.Where(k => !left.ContainsKey(k))).ToList();
        var results = new List<Pk3PathComparison>(keys.Count);
        using var leftArchive = ZipFile.OpenRead(leftPath);
        using var rightArchive = ZipFile.OpenRead(rightPath);
        for (int i = 0; i < keys.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            results.Add(ComparePath(keys[i],
                left.TryGetValue(keys[i], out var l) ? l : [],
                right.TryGetValue(keys[i], out var r) ? r : [],
                leftArchive, rightArchive, token, textLimit));
            progress?.Report(new Pk3ComparisonProgress(i + 1, keys.Count));
        }

        leftStamp.Verify(leftPath);
        rightStamp.Verify(rightPath);
        return new Pk3ComparisonResult(leftPath, rightPath, results, leftStamp, rightStamp);
    }

    private static Dictionary<string, List<Pk3MemberInfo>> Index(string path, CancellationToken token)
    {
        var grouped = new Dictionary<string, List<Pk3MemberInfo>>(StringComparer.Ordinal);
        using var archive = ZipFile.OpenRead(path);
        for (int i = 0; i < archive.Entries.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var entry = archive.Entries[i];
            if (entry.FullName.EndsWith('/')) continue;
            string key = Normalize(entry.FullName);
            if (!grouped.TryGetValue(key, out var list))
            {
                grouped[key] = list = [];
            }

            list.Add(new Pk3MemberInfo(entry.FullName, i, entry.Length, entry.Crc32, IsWinner: false));
        }

        foreach (var list in grouped.Values)
        {
            list[^1] = list[^1] with { IsWinner = true };
        }

        return grouped;
    }

    private static Pk3PathComparison ComparePath(string key, List<Pk3MemberInfo> left,
        List<Pk3MemberInfo> right, ZipArchive leftArchive, ZipArchive rightArchive, CancellationToken token, int textLimit)
    {
        var leftWinner = left.LastOrDefault(m => m.IsWinner);
        var rightWinner = right.LastOrDefault(m => m.IsWinner);
        string display = (leftWinner ?? rightWinner)!.Name;
        if (leftWinner == null || rightWinner == null)
        {
            return new Pk3PathComparison(display, key,
                leftWinner == null ? Pk3MemberChange.Added : Pk3MemberChange.Removed,
                NamesDifferOnlyByCaseOrSlash: false, left, right,
                leftWinner?.Size ?? -1, rightWinner?.Size ?? -1,
                LeftSha256: null, RightSha256: null, Error: null);
        }

        // Normalized paths are equal, so any remaining raw difference is case or slash direction.
        bool namesDifferOnlyByCaseOrSlash =
            !string.Equals(leftWinner.Name, rightWinner.Name, StringComparison.Ordinal);
        bool sameSize = leftWinner.Size == rightWinner.Size;
        bool sameCrc = leftWinner.Crc32 == rightWinner.Crc32;
        bool isText = KnownFormats.IsTextFormat(display);
        string? leftHash = null, rightHash = null, error = null;
        Pk3MemberChange? change;

        if (sameSize && sameCrc && !isText)
        {
            change = null;
        }
        else if (sameSize && isText && leftWinner.Size <= textLimit &&
                 rightWinner.Size <= textLimit)
        {
            // Both match on size (and usually checksum): the bytes decide for text.
            // A damaged member is reported here instead of failing the comparison.
            byte[]? leftBytes = ReadWinner(leftArchive, leftWinner, "Left", token, out error);
            byte[]? rightBytes = error == null ? ReadWinner(rightArchive, rightWinner, "Right", token, out error) : null;
            if (leftBytes != null)
            {
                leftHash = Convert.ToHexString(SHA256.HashData(leftBytes));
            }

            if (rightBytes != null)
            {
                rightHash = Convert.ToHexString(SHA256.HashData(rightBytes));
            }

            change = leftBytes != null && rightBytes != null && leftBytes.AsSpan().SequenceEqual(rightBytes)
                ? null
                : Pk3MemberChange.Changed;
        }
        else if (sameSize && sameCrc)
        {
            // Text over the read limit: size and checksum are all that can be compared.
            change = null;
        }
        else
        {
            change = Pk3MemberChange.Changed;
        }

        return new Pk3PathComparison(display, key, change, namesDifferOnlyByCaseOrSlash, left, right,
            leftWinner.Size, rightWinner.Size, leftHash, rightHash, error);
    }

    private static byte[]? ReadWinner(ZipArchive archive, Pk3MemberInfo winner, string side,
        CancellationToken token, out string? error)
    {
        error = null;
        try
        {
            return FileService.ReadEntryBytes(archive.Entries[winner.Index], checked((int)winner.Size), token);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            error = $"{side} member cannot be read: {ex.Message}";
            return null;
        }
    }

    internal static string Normalize(string name) => name.Replace('\\', '/').ToLowerInvariant();
}
