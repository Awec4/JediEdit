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

internal static class AnimationEvents
{
    internal static async Task<AnimationEvent[]> LoadAsync(GameProfile profile, string glaPath,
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
                    if (new AssetResolver(profile).Resolve(path) is not { } source) return [];
                    text = Encoding.UTF8.GetString(AssetResolver.ReadSource(source, limit, token));
                }
                token.ThrowIfCancellationRequested();
                return Parse(text, clips, warnings);
            }, token);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException or OverflowException)
        {
            warnings.Add($"Cannot read {path}. {ex.Message}");
            return [];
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

    internal static AnimationEvent[] Parse(string text, ImmutableArray<AnimationClip> clips, List<string> warnings)
    {
        var names = clips.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        var document = FaParser.Parse(text.TrimStart('\uFEFF'), anonymousNestedBlocks: false, commentsEndWords: true);
        var events = new List<AnimationEvent>();
        foreach (var (line, upper) in Records(document)) Read(line, upper);
        return [.. events];

        void Read(FaKeyValueToken line, bool upper)
        {
            string[] parts = line.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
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
    }
}
