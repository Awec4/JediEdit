using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Services;

/// <summary>
/// Mirrors OpenJK pk3 ordering (codemp/qcommon/files.cpp):
/// - paksort (files.cpp:3025) puts "dl_" paks last (they then sit at the head of
///   fs_searchpaths and win), everything else compares with FS_PathCmp
///   (files.cpp:2780): case-insensitive, '\' and ':' read as '/'.
/// - FS_AddGameDirectory sorts ascending and pushes each pack onto the head of
///   the search path, so the pack whose name sorts LAST is searched first.
/// Priority rule (feature 7): dl_ paks &gt; last-sorted pak &gt; ... &gt; loose files
/// (fs_dirbeforepak 0). Kept data-driven via <see cref="Game.GameProfile"/>.
/// </summary>
public static class Pk3Ordering
{
    /// <summary>paksort equivalent: negative = a sorts first (lower priority).</summary>
    public static int Compare(string? a, string? b)
    {
        bool aDl = IsDownloadPak(a);
        bool bDl = IsDownloadPak(b);
        if (aDl && !bDl)
        {
            return 1;
        }

        if (!aDl && bDl)
        {
            return -1;
        }

        return PathCmp(a, b);
    }

    /// <summary>FS_PathCmp equivalent.</summary>
    public static int PathCmp(string? a, string? b)
    {
        int i = 0, j = 0;
        while (true)
        {
            int c1 = i < a?.Length ? a[i++] : 0;
            int c2 = j < b?.Length ? b[j++] : 0;

            if (c1 is >= 'a' and <= 'z')
            {
                c1 -= 'a' - 'A';
            }

            if (c2 is >= 'a' and <= 'z')
            {
                c2 -= 'a' - 'A';
            }

            if (c1 is '\\' or ':')
            {
                c1 = '/';
            }

            if (c2 is '\\' or ':')
            {
                c2 = '/';
            }

            if (c1 != c2)
            {
                return c1 < c2 ? -1 : 1;
            }

            if (c1 == 0)
            {
                return 0;
            }
        }
    }

    /// <summary>Returns the candidates ordered winner-first.</summary>
    public static IEnumerable<string> SortByPriority(IEnumerable<string> pakFileNames)
    {
        return pakFileNames
            .OrderByDescending(n => n, Comparer<string>.Create((a, b) => Compare(a, b)));
    }

    private static bool IsDownloadPak(string? name) =>
        name is { Length: >= 3 }
        && name.AsSpan(0, 3).Equals("dl_", StringComparison.OrdinalIgnoreCase);
}
