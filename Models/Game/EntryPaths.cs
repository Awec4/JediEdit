using System.IO;

namespace JediEdit.Models.Game;

/// <summary>Splits paths at both slashes. Archives and profiles can contain backslashes, which
/// <see cref="Path"/> only treats as separators on Windows.</summary>
internal static class EntryPaths
{
    internal static readonly char[] Separators = ['/', '\\'];

    public static string FileName(string entryPath) =>
        entryPath[(entryPath.LastIndexOfAny(Separators) + 1)..];

    /// <summary>The file name without its last extension.</summary>
    public static string Stem(string entryPath) => Path.GetFileNameWithoutExtension(FileName(entryPath));

    public static string Extension(string entryPath) => Path.GetExtension(FileName(entryPath));
}
