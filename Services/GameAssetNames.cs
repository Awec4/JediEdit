using System;
using System.Collections.Generic;
using System.IO;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>Game-relative names registered by code, including when the profile
/// contains only an add-on. See ASSET-16 for sources and profile boundaries.</summary>
internal sealed class GameAssetNames
{
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _registrations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SortedSet<string>> _formats = new(StringComparer.OrdinalIgnoreCase);

    internal GameAssetNames(GameKind? kind)
    {
        Load("OpenJK");
        if (kind is GameKind.JA or GameKind.SWGL) Load("SinglePlayer");
        if (kind == GameKind.MB2) Load("MB2");
        if (kind == GameKind.SWGL) Load("SWGL");
    }

    private void Load(string name)
    {
        using var stream = typeof(GameAssetNames).Assembly.GetManifestResourceStream(
            $"JediEdit.Services.GameAssets.{name}.txt")!;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            bool format = AddFormat(line);
            if (!format) _names.Add(line);
            _registrations.TryAdd(format ? line.Replace("%i", "%d", StringComparison.Ordinal) : line, name);
        }
    }

    // Accept numeric and single-letter variants only. Broad formats such as
    // sound/%s/%s would otherwise make every file in a folder look used.
    internal static bool Supported(string path)
    {
        int slash = path.LastIndexOf('/');
        for (int i = path.IndexOf('%'); i >= 0; i = path.IndexOf('%', i + 1))
        {
            if (slash < 0 || i < slash || i + 1 >= path.Length || path[i + 1] is not ('d' or 'i' or 'c'))
                return false;
        }
        return true;
    }

    internal string? BuiltIn(string path)
    {
        if (_registrations.TryGetValue(path.Replace("%i", "%d", StringComparison.Ordinal), out var library))
            return library;
        foreach (var match in MatchesFor(path))
            if (match.Library != null) return match.Library;
        return null;
    }

    internal bool AddFormat(string path)
    {
        int slash = path.LastIndexOf('/');
        if (slash < 0 || !path.Contains('%') || !Supported(path)) return false;
        string folder = path[..slash];
        string format = path[(slash + 1)..].Replace("%i", "%d", StringComparison.Ordinal);
        if (!_formats.TryGetValue(folder, out var patterns)) _formats[folder] = patterns = new(StringComparer.OrdinalIgnoreCase);
        patterns.Add(format);
        return true;
    }

    internal bool Contains(string name)
    {
        if (_names.Contains(name)) return true;
        int slash = name.LastIndexOf('/');
        if (slash < 0 || !_formats.TryGetValue(name[..slash], out var patterns)) return false;
        foreach (string pattern in patterns)
            if (Matches(pattern, name.AsSpan(slash + 1))) return true;
        return false;
    }

    internal IEnumerable<(string Rule, string? Library)> MatchesFor(string name)
    {
        if (_names.Contains(name)) yield return (name, _registrations[name]);
        int slash = name.LastIndexOf('/');
        if (slash < 0 || !_formats.TryGetValue(name[..slash], out var patterns)) yield break;
        foreach (string pattern in patterns)
        {
            if (!Matches(pattern, name.AsSpan(slash + 1))) continue;
            string key = name[..(slash + 1)] + pattern;
            yield return (key, _registrations.GetValueOrDefault(key));
        }
    }

    private static bool Matches(ReadOnlySpan<char> format, ReadOnlySpan<char> name)
    {
        int i;
        while ((i = format.IndexOf('%')) >= 0)
        {
            if (!name.StartsWith(format[..i], StringComparison.OrdinalIgnoreCase) ||
                name.Length <= i || format.Length <= i + 1) return false;
            name = name[i..];
            switch (format[i + 1])
            {
                case 'c' when char.IsAsciiLetter(name[0]):
                    name = name[1..];
                    break;
                case 'd' when char.IsAsciiDigit(name[0]):
                    do { name = name[1..]; } while (!name.IsEmpty && char.IsAsciiDigit(name[0]));
                    break;
                default:
                    return false;
            }
            format = format[(i + 2)..];
        }
        return name.Equals(format, StringComparison.OrdinalIgnoreCase);
    }
}
