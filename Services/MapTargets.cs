using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;

namespace JediEdit.Services;

public sealed record MapTargets(string Hint, IReadOnlyDictionary<string, string> Labels)
{
    internal static MapTargets Empty(string hint) => new(hint, new Dictionary<string, string>());

    internal static (int Start, int End) Segment(string value, int caret)
    {
        caret = Math.Clamp(caret, 0, value.Length);
        int start = value.AsSpan(0, caret).LastIndexOf('|') + 1;
        int end = value.IndexOf('|', caret);
        if (end < 0) end = value.Length;
        while (start < end && char.IsWhiteSpace(value[start])) start++;
        while (end > start && char.IsWhiteSpace(value[end - 1])) end--;
        return (start, end);
    }

    internal static string Complete(string value, int caret, string choice)
    {
        var (start, end) = Segment(value, caret);
        return value[..start] + choice + value[end..];
    }
}

internal sealed class MapTargetIndex
{
    private readonly Dictionary<string, (AssetMember Member, MapTargets Targets)> _cache = new(StringComparer.OrdinalIgnoreCase);
    internal Action? AfterReadForTests { get; set; }

    internal MapTargets Read(GameProfile profile, string siege, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string stem = "maps/" + EntryPaths.Stem(siege);
        AssetMember? Resolve()
        {
            var assets = new AssetResolver(profile);
            var source = assets.Resolve(stem + ".ent") ?? assets.Resolve(stem + ".bsp");
            if (source == null) return null;
            if (source.LoosePath is { } path) return AssetMember.Loose(path, profile.LooseSources.GetValueOrDefault(path));
            return profile.ArchiveMembers.LastOrDefault(m =>
                ProfileSettings.PathComparer.Equals(m.Source, source.ArchivePath) &&
                m.GamePath.Equals(source.EntryName.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
                ?? throw new IOException("Map inventory changed. Reload the profile.");
        }

        var member = Resolve();
        if (member == null) return MapTargets.Empty($"No map found for {stem} (.ent or .bsp). Free text is available.");
        member.Stamp.Verify(member.Source);
        lock (_cache)
            if (_cache.TryGetValue(stem, out var cached) && cached.Member == member) return cached.Targets;

        byte[] bytes = member.GamePath.EndsWith(".ent", StringComparison.OrdinalIgnoreCase)
            ? SaveService.ReadMember(member, null, 16 * 1024 * 1024, token)
            : BspEntityReader.Read(member, token).Bytes;
        AfterReadForTests?.Invoke();
        var file = new GameFile(bytes, member.GamePath, null, null, 0);
        var labels = Parse(file.CurrentText.TrimEnd('\0'), token);
        var result = new MapTargets($"{member.GamePath} · {member.Origin} · {labels.Count} target names", labels);
        token.ThrowIfCancellationRequested();
        member.Stamp.Verify(member.Source);
        if (Resolve() != member) throw new IOException("Map source changed while reading targets. Reopen the form.");
        lock (_cache) _cache[stem] = (member, result);
        return result;
    }

    private static Dictionary<string, string> Parse(string text, CancellationToken token)
    {
        var names = new Dictionary<string, (int Count, HashSet<string> Classes)>(StringComparer.OrdinalIgnoreCase);
        string? key = null, name = null, type = null;
        bool inside = false;
        foreach (string word in AssetReferences.Words(text))
        {
            token.ThrowIfCancellationRequested();
            if (word == "{")
            {
                inside = true;
                key = name = type = null;
            }
            else if (word == "}" && inside)
            {
                inside = false;
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!names.TryGetValue(name, out var target)) target = (0, new(StringComparer.OrdinalIgnoreCase));
                if (!string.IsNullOrEmpty(type)) target.Classes.Add(type);
                names[name] = (target.Count + 1, target.Classes);
            }
            else if (inside && key == null) key = word;
            else if (inside)
            {
                if (string.Equals(key, "targetname", StringComparison.OrdinalIgnoreCase)) name = word.Trim();
                if (string.Equals(key, "classname", StringComparison.OrdinalIgnoreCase)) type = word.Trim();
                key = null;
            }
        }
        if (inside) throw new InvalidDataException("Unterminated map entity.");
        return names.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(pair => pair.Key,
            pair => $"{pair.Key} · {pair.Value.Count} · {string.Join(", ", pair.Value.Classes.Order(StringComparer.OrdinalIgnoreCase))}",
            StringComparer.OrdinalIgnoreCase);
    }
}
