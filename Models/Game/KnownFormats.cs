using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;

namespace JediEdit.Models.Game;

public enum GameKind
{
    JA,
    MB2,
    SWGL
}

public static class GameKindExtensions
{
    public static string DisplayName(this GameKind kind) => kind switch
    {
        GameKind.JA => "Jedi Academy (base)",
        GameKind.MB2 => "Movie Battles II",
        GameKind.SWGL => "SWGL",
        _ => kind.ToString()
    };

    /// <summary>Game id used by template <c>Games</c> lists.</summary>
    public static string TemplateId(this GameKind kind) => kind switch
    {
        GameKind.JA => "ja",
        GameKind.MB2 => "mb2",
        GameKind.SWGL => "swgl",
        _ => kind.ToString().ToLowerInvariant()
    };
}

/// <summary>Extensions the editor loads as editable text entries.</summary>
public static class KnownFormats
{
    public static readonly string[] TextExtensions =
    [
        ".mbch", ".mbtc", ".npc", ".veh", ".sab", ".jkb", ".scl", ".team", ".siege",
        ".wpn", ".itm", ".vwp", ".efx", ".shader", ".mtr", ".dat", ".ent", ".arena", ".icarus", ".cfg", ".txt"
    ];

    public static bool IsTextFormat(string entryName)
    {
        return TextExtensions.Contains(EntryPaths.Extension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Binary extensions listed as read-only rows so maps can be browsed
    /// among the loaded files. Their bytes are never loaded as text; the row only
    /// carries the path, source and declared size (see GameFile.IsUnloadedBinary).</summary>
    public static readonly string[] BrowsableBinaryExtensions = [".bsp"];

    public static bool IsBrowsableBinaryFormat(string entryName)
    {
        return BrowsableBinaryExtensions.Contains(EntryPaths.Extension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Extensions that never expose a structured form in the editor.</summary>
    public static readonly string[] FormlessExtensions = [".txt", ".icarus", ".dat", ".bsp"];

    /// <summary>Structured file names that opt back into forms and raw editing
    /// even though their extension is formless/read-only by default.</summary>
    public static readonly string[] StructuredDatFiles = ["items.dat", "weapons.dat"];

    /// <summary>Extensions whose raw text is intentionally read-only.</summary>
    public static readonly string[] ReadOnlyRawExtensions = [".dat", ".bsp"];

    public static bool HasStructuredDatForm(string entryName)
    {
        return IsDatFormat(entryName) &&
               StructuredDatFiles.Contains(EntryPaths.FileName(entryName), StringComparer.OrdinalIgnoreCase);
    }

    public static bool HasForm(string entryName)
    {
        return HasStructuredDatForm(entryName) ||
               !FormlessExtensions.Contains(EntryPaths.Extension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    public static bool AllowsRawEditing(string entryName)
    {
        return HasStructuredDatForm(entryName) ||
               !ReadOnlyRawExtensions.Contains(EntryPaths.Extension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    internal static bool IsWeaponData(string entryName) =>
        EntryPaths.FileName(entryName).Equals("weapons.dat", StringComparison.OrdinalIgnoreCase);

    public static bool IsDatFormat(string entryName)
    {
        return EntryPaths.Extension(entryName).Equals(".dat", StringComparison.OrdinalIgnoreCase);
    }
}
