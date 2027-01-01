using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;

namespace JediEdit.Services.Preview;

internal sealed record AnimationEvent(AnimationClip Clip, int Frame, bool Upper, string Effect, string? Bolt, int Chance);

/// <summary>A sound record. The game picks one of the names at random. A chance of 0 always plays.</summary>
internal sealed record AnimationSound(AnimationClip Clip, int Frame, bool Upper, ImmutableArray<string> Names, int Chance);

internal sealed record AnimationEventSet(AnimationEvent[] Effects, AnimationSound[] Sounds)
{
    internal static readonly AnimationEventSet Empty = new([], []);
}

internal static class AnimationEvents
{
    internal static async Task<AnimationEventSet> LoadAsync(GameProfile profile, string glaPath,
        ImmutableArray<AnimationClip> clips, List<string> warnings, CancellationToken token)
    {
        string path = glaPath.Replace('\\', '/').TrimStart('/');
        path = path[..(path.LastIndexOf('/') + 1)] + "animevents.cfg";
        try
        {
            const int limit = 1024 * 1024;
            var file = DuplicateResolver.Winner(profile.Files.Where(f => f.Extension == ".cfg" &&
                (f.EntryPath.Replace('\\', '/').Equals(path, StringComparison.OrdinalIgnoreCase) ||
                 f.LoosePath?.Replace('\\', '/').EndsWith("/" + path, StringComparison.OrdinalIgnoreCase) == true)));
            if (file?.IsUnavailable == true) throw new InvalidDataException(file.UnavailableReason);
            if (file?.DeclaredSize > limit) throw new InvalidDataException("Event file exceeds 1 MiB.");
            string? text = file?.CurrentText;
            return await Task.Run(() =>
            {
                if (text == null)
                {
                    if (new AssetResolver(profile).Resolve(path) is not { } source) return AnimationEventSet.Empty;
                    text = Encoding.UTF8.GetString(AssetResolver.ReadSource(source, limit, token));
                }
                token.ThrowIfCancellationRequested();
                // MAX_RANDOM_ANIM_SOUNDS is eight in single player and four in multiplayer.
                return Parse(text, clips, warnings, profile.Kind is GameKind.JA or GameKind.SWGL ? 8 : 4);
            }, token);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException or OverflowException)
        {
            warnings.Add($"Cannot read {path}. {ex.Message}");
            return AnimationEventSet.Empty;
        }
    }

    internal static IReadOnlyDictionary<string, AnimationClip> SiblingClips(GameProfile profile, GameFile events)
    {
        // A bare loose filename must not bind to another player's animation.cfg.
        string sibling = events.NormalizedPath[..(events.NormalizedPath.LastIndexOf('/') + 1)] + "animation.cfg";
        string? directory = Path.GetDirectoryName(events.LoosePath);
        var file = DuplicateResolver.Winner(profile.Files.Where(f =>
            f.FileName.Equals("animation.cfg", StringComparison.OrdinalIgnoreCase) &&
            (directory != null && f.LoosePath != null
                ? ProfileSettings.PathComparer.Equals(directory, Path.GetDirectoryName(f.LoosePath))
                : f.NormalizedPath == sibling && (directory == null || sibling.Contains('/')))));
        if (file is not { IsUnavailable: false, IsTextContent: true }) return new Dictionary<string, AnimationClip>();
        return AnimationClip.Parse(file.CurrentText, int.MaxValue).ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
    }

    internal static IEnumerable<(FaKeyValueToken Line, bool Upper)> Records(FaDocument document)
    {
        foreach (var token in document.Tokens)
        {
            if (token is FaKeyValueToken line) yield return (line, false);
            if (token is not FaBlockToken block) continue;
            bool upper = block.Key.Equals("UPPEREVENTS", StringComparison.OrdinalIgnoreCase);
            if (!upper && !block.Key.Equals("LOWEREVENTS", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var entry in block.Children.OfType<FaKeyValueToken>()) yield return (entry, upper);
        }
    }

    internal static AnimationEventSet Parse(string text, ImmutableArray<AnimationClip> clips, List<string> warnings, int variants = 4)
    {
        var names = clips.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var document = FaParser.Parse(text.TrimStart('\uFEFF'), anonymousNestedBlocks: false, commentsEndWords: true);
        var events = new List<AnimationEvent>();
        var sounds = new List<AnimationSound>();
        foreach (var (line, upper) in Records(document)) Read(line, upper);
        return new([.. events], [.. sounds]);

        void Read(FaKeyValueToken line, bool upper)
        {
            string[] parts = line.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0].ToUpperInvariant() is "AEV_SOUND" or "AEV_SOUNDCHAN")
            {
                ReadSound(line.Key, parts, upper);
                return;
            }
            if (parts.Length == 0 || !parts[0].Equals("AEV_EFFECT", StringComparison.OrdinalIgnoreCase)) return;
            int chance = 0;
            if (parts.Length is < 4 or > 5 || !names.TryGetValue(line.Key, out var clip) ||
                !int.TryParse(parts[1], CultureInfo.InvariantCulture, out int offset) || (uint)offset >= clip.Count ||
                parts[2].Trim('"').Length == 0 || parts[3].Trim('"').Length == 0 ||
                parts.Length == 5 && (!int.TryParse(parts[4], CultureInfo.InvariantCulture, out chance) || chance is < 0 or > 100))
            {
                warnings.Add($"animevents.cfg · Invalid AEV_EFFECT for {line.Key}. Check the clip, frame, effect, bolt and chance.");
                return;
            }
            string bolt = parts[3].Trim('"');
            bool origin = bolt.Equals("none", StringComparison.OrdinalIgnoreCase) || bolt.Equals("null", StringComparison.OrdinalIgnoreCase);
            events.Add(new(clip, clip.Start + offset, upper, parts[2].Trim('"'), origin ? null : bolt, chance));
        }

        // AEV_SOUND frame name lowest highest chance. AEV_SOUNDCHAN has a channel before the name.
        void ReadSound(string key, string[] parts, bool upper)
        {
            int at = parts[0].Length == "AEV_SOUND".Length ? 2 : 3;
            string name = parts.ElementAtOrDefault(at)?.Trim('"') ?? "";
            int offset = 0, low = 0, high = 0, chance = 0;
            bool Number(int index, ref int value) =>
                index >= parts.Length || int.TryParse(parts[index], CultureInfo.InvariantCulture, out value);
            if (name.Length == 0 || parts.Length > at + 4 || !names.TryGetValue(key, out var clip) ||
                !Number(1, ref offset) || (uint)offset >= clip.Count || !Number(at + 1, ref low) || !Number(at + 2, ref high) ||
                !Number(at + 3, ref chance) || chance is < 0 or > 100)
            {
                warnings.Add($"animevents.cfg · Invalid {parts[0]} for {key}. Check the clip, frame, sound, range and chance.");
                return;
            }
            string pattern = name.Replace("%i", "%d", StringComparison.Ordinal);
            bool several = low > 0 && high >= low && pattern.Contains("%d", StringComparison.Ordinal);
            sounds.Add(new(clip, clip.Start + offset, upper, several
                ? [.. Enumerable.Range(low, Math.Min(variants, high - low + 1)).Select(n =>
                    pattern.Replace("%d", n.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))]
                : [name], chance));
        }
    }
}
