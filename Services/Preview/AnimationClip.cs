using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using JediEdit.Models.Fa;

namespace JediEdit.Services.Preview;

public sealed record AnimationClip(string Name, int Start, int Count, int LoopFrames, double Fps)
{
    internal static ImmutableArray<AnimationClip> Load(AssetResolver resolver, string glaPath,
        int frames, CancellationToken token)
    {
        string path = glaPath.Replace('\\', '/').TrimStart('/');
        try
        {
            var bytes = resolver.ReadBytes(path[..(path.LastIndexOf('/') + 1)] + "animation.cfg", 1024 * 1024, token);
            return Parse(Encoding.UTF8.GetString(bytes), frames);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException or OverflowException)
        {
            // Optional metadata must never prevent browsing a valid skeleton.
            return [];
        }
    }

    public static ImmutableArray<AnimationClip> Parse(string text, int frames)
    {
        var clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        var tokens = FaParser.Parse(text.TrimStart('\uFEFF'), anonymousNestedBlocks: false, commentsEndWords: true);
        foreach (var line in tokens.Tokens.OfType<FaKeyValueToken>())
        {
            if (ParseLine(line.Key, line.Value, frames) is { } clip) clips[line.Key] = clip;
        }
        return [.. clips.Values.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)];
    }

    internal static AnimationClip? ParseLine(string name, string value, int frames)
    {
        var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4 ||
            !int.TryParse(parts[0], CultureInfo.InvariantCulture, out int start) || start < 0 ||
            !int.TryParse(parts[1], CultureInfo.InvariantCulture, out int count) || count < 1 || start > frames - count ||
            !int.TryParse(parts[2], CultureInfo.InvariantCulture, out int loop) || loop < -1 || loop > count ||
            !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double fps) ||
            !double.IsFinite(fps) || fps == 0) return null;

        // Each interval needs at least one tick. Leave headroom for elapsed time before wrapping.
        double ticks = TimeSpan.TicksPerSecond / Math.Abs(fps);
        if (ticks < 1 || ticks * count > TimeSpan.MaxValue.Ticks / 2) return null;

        return new(name, start, count, loop, fps);
    }
}
