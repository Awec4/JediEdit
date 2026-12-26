using System;
using System.Collections.Generic;
using System.IO;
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
        ".wpn", ".itm", ".vwp", ".efx", ".shader", ".mtr", ".dat", ".ent", ".cfg", ".txt"
    ];

    public static bool IsTextFormat(string entryName)
    {
        return TextExtensions.Contains(Path.GetExtension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Extensions that never expose a structured form in the editor.</summary>
    public static readonly string[] FormlessExtensions = [".txt", ".dat"];

    /// <summary>Structured file names that opt back into forms and raw editing
    /// even though their extension is formless/read-only by default.</summary>
    public static readonly string[] StructuredDatFiles = ["items.dat", "weapons.dat"];

    /// <summary>Extensions whose raw text is intentionally read-only.</summary>
    public static readonly string[] ReadOnlyRawExtensions = [".dat"];

    public static bool HasStructuredDatForm(string entryName)
    {
        return IsDatFormat(entryName) &&
               StructuredDatFiles.Contains(Path.GetFileName(entryName), StringComparer.OrdinalIgnoreCase);
    }

    public static bool HasForm(string entryName)
    {
        return HasStructuredDatForm(entryName) ||
               !FormlessExtensions.Contains(Path.GetExtension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    public static bool AllowsRawEditing(string entryName)
    {
        return HasStructuredDatForm(entryName) ||
               !ReadOnlyRawExtensions.Contains(Path.GetExtension(entryName), StringComparer.OrdinalIgnoreCase);
    }

    internal static bool IsWeaponData(string entryName) =>
        Path.GetFileName(entryName).Equals("weapons.dat", StringComparison.OrdinalIgnoreCase);

    public static bool IsDatFormat(string entryName)
    {
        return Path.GetExtension(entryName).Equals(".dat", StringComparison.OrdinalIgnoreCase);
    }
}
