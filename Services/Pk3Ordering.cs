using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Services;

/// <summary>
/// Mirrors the OpenJK search path (codemp/qcommon/files.cpp, fs_dirbeforepak 0):
/// - FS_Startup adds base first and the mod folder (fs_game) after it, and later
///   folders are searched first, so anything in the mod folder beats anything in base.
/// - Within a folder, FS_AddGameDirectory puts pk3s ahead of loose files, and the pk3
///   whose name sorts last (FS_PathCmp) ahead of the others.
/// - "dl_" pk3s are skipped unless the server references them, so they rank last.
/// </summary>
public static class Pk3Ordering
{
    private static readonly string[] VirtualRoots =
    [
        "botfiles", "botroutes", "effects", "ext_data", "fffx", "fonts", "forcecfg", "gfx",
        "levelshots", "maps", "menu", "models", "music", "scripts", "shaders", "sound",
        "strings", "textures", "ui", "video"
    ];

    // Path.GetFileName ignores '\\' outside Windows, but PathCmp and profiles accept both.
    private static readonly char[] Separators = ['/', '\\'];

    /// <summary>Compares two pk3 paths: positive when the game prefers a over b.</summary>
    public static int Compare(string a, string b)
    {
        int result = IsDownloadPak(b).CompareTo(IsDownloadPak(a));
        if (result == 0)
        {
            result = FolderTier(a).CompareTo(FolderTier(b));
        }

        return result != 0 ? result : PathCmp(FileName(a), FileName(b));
    }

    /// <summary>Search tier of a pk3's folder: 1 for base, 2 for a mod folder. A pk3 opened
    /// from anywhere else counts as part of the mod folder.</summary>
    public static int FolderTier(string pk3Path)
    {
        int end = pk3Path.LastIndexOfAny(Separators);
        return end >= 0 && IsBase(pk3Path[..end]) ? 1 : 2;
    }

    /// <summary>Search tier of a loose file: 1 below base, 2 below another folder laid out like
    /// a game folder (MBII/shaders/x.shader), 0 when the path does not show where it belongs.</summary>
    public static int LooseFolderTier(string loosePath)
    {
        int tier = 0;
        foreach (string folder in GameFolders(loosePath))
        {
            if (IsBase(folder))
            {
                return 1;
            }

            tier = 2;
        }

        return tier;
    }

    /// <summary>The folders a loose file's game path may start from, outermost first:
    /// C:/MBII for C:/MBII/gfx/x.tga. More than one if asset folder names repeat in the path.</summary>
    internal static IEnumerable<string> GameFolders(string loosePath)
    {
        int end = loosePath.IndexOfAny(Separators);
        while (end >= 0)
        {
            int next = loosePath.IndexOfAny(Separators, end + 1);
            if (next >= 0 && VirtualRoots.Contains(loosePath[(end + 1)..next], StringComparer.OrdinalIgnoreCase))
            {
                yield return loosePath[..end];
            }

            end = next;
        }
    }

    /// <summary>The highest value of <see cref="FolderTier"/> and <see cref="LooseFolderTier"/>.</summary>
    internal const int TopTier = 2;

    /// <summary>The lowest <see cref="LooseFolderTier"/> that beats this pk3, or any tier without
    /// one. Above <see cref="TopTier"/> when no loose file can win.</summary>
    internal static int MinLooseTier(string? pk3Path) =>
        pk3Path == null || IsDownloadPak(pk3Path) ? 0 : FolderTier(pk3Path) + 1;

    /// <summary>True for pk3s the game downloaded from a server.</summary>
    public static bool IsDownloadPak(string? pk3Path) =>
        pk3Path != null && FileName(pk3Path).StartsWith("dl_", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the folders the games are installed with.</summary>
    internal static bool IsGameFolderName(string folder) =>
        IsBase(folder) || FileName(folder).Equals("MBII", StringComparison.OrdinalIgnoreCase);

    internal static bool IsAssetFolderName(string folder) =>
        VirtualRoots.Contains(FileName(folder), StringComparer.OrdinalIgnoreCase);

    private static bool IsBase(string folder) => FileName(folder).Equals("base", StringComparison.OrdinalIgnoreCase);

    private static string FileName(string path) => path[(path.LastIndexOfAny(Separators) + 1)..];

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
}
