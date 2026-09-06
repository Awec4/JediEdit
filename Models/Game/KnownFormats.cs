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
    MB3,
    SWGL
}

public static class GameKindExtensions
{
    public static string DisplayName(this GameKind kind) => kind switch
    {
        GameKind.JA => "Jedi Academy (base)",
        GameKind.MB2 => "Movie Battles II",
        GameKind.MB3 => "Movie Battles III",
        GameKind.SWGL => "SWGL",
        _ => kind.ToString()
    };
}

/// <summary>Extensions the editor loads as editable text entries.</summary>
public static class KnownFormats
{
    public static readonly string[] TextExtensions =
    [
        ".mbch", ".mbtc", ".npc", ".veh", ".sab", ".jkb", ".scl", ".team", ".siege",
        ".wpn", ".itm", ".vwp", ".efx", ".shader", ".dat", ".ent", ".cfg", ".txt"
    ];

    public static bool IsTextFormat(string entryName)
    {
        return TextExtensions.Contains(Path.GetExtension(entryName), StringComparer.OrdinalIgnoreCase);
    }
}
