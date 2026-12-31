using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JediEdit.Models.Game;

namespace JediEdit.Services;

// The game compares names case-insensitively, even on case-sensitive hosts.
internal sealed class ArchivePaths
{
    // Null denotes a file. Store each folder component once instead of allocating
    // every full prefix of a deeply nested archive path.
    private readonly Dictionary<string, ArchivePaths?> _children = new(StringComparer.OrdinalIgnoreCase);
    private bool _explicitFolder;

    internal static string Destination(string name)
    {
        if (AssetIndex.GamePath(name) is not { } path ||
            path.Any(c => char.IsControl(c) || "<>\"|?*".Contains(c)) ||
            Encoding.UTF8.GetByteCount(path) > ushort.MaxValue ||
            path.Split('/').Any(IsDevice))
            throw new InvalidDataException("Use a relative game path with a filename, such as textures/stone.tga.");
        return path;
    }

    private static bool IsDevice(string component)
    {
        string stem = component.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
             stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }

    internal static bool Conflicts(string a, string b) =>
        a.Equals(b, StringComparison.OrdinalIgnoreCase) ||
        (a.Length > b.Length && a[b.Length] == '/' && a.StartsWith(b, StringComparison.OrdinalIgnoreCase)) ||
        (b.Length > a.Length && b[a.Length] == '/' && b.StartsWith(a, StringComparison.OrdinalIgnoreCase));

    internal void Register(string name, bool allowRepeatedFolders = false)
    {
        string path = name.Replace('\\', '/');
        bool folder = path.EndsWith('/');
        if (folder) path = path[..^1];
        if (AssetIndex.GamePath(path) == null)
            throw new InvalidDataException($"Unsafe or ambiguous archive path: {name}");

        var parent = this;
        string[] parts = path.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            bool file = !folder && i == parts.Length - 1;
            if (!parent._children.TryGetValue(part, out var child))
            {
                child = file ? null : new ArchivePaths();
                parent._children.Add(part, child);
                if (file) return;
            }
            if (file || child == null)
                throw new InvalidDataException($"Conflicting archive path: {name}");
            parent = child;
        }
        if (parent._explicitFolder && !allowRepeatedFolders) throw new InvalidDataException($"Duplicate archive folder: {name}");
        parent._explicitFolder = true;
    }
}
