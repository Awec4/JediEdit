using System;
using System.Collections.Generic;
using System.Linq;

namespace JediEdit.Services.Preview;

/// <summary>A sound that an effect starts, in milliseconds from its first frame.</summary>
internal sealed record EffectSound(long Start, string Label, string Name);

/// <summary>Finds the sounds that a clock passed while it played. Seeking passes nothing.</summary>
internal sealed class EffectSoundTrack
{
    private readonly EffectSound[] _sounds;
    private int _revision;
    private long _last;

    internal EffectSoundTrack(IEnumerable<EffectSound> sounds, PlaybackClock clock)
    {
        _sounds = [.. sounds.OrderBy(s => s.Start)];
        // A new version of an effect goes on at the same time and must not repeat what was heard.
        (_revision, _last) = (clock.Revision, clock.Travel == 0 ? -1 : clock.Travel);
    }

    internal IEnumerable<string> Names => _sounds.Select(s => s.Name);

    internal List<EffectSound> Advance(PlaybackClock clock)
    {
        var passed = new List<EffectSound>();
        long origin = clock.Origin.Ticks, to = clock.Travel, lap = clock.Duration.Ticks;
        if (clock.Revision != _revision) (_revision, _last) = (clock.Revision, origin == 0 ? -1 : origin);
        // Nothing starts until playback does, not even at zero.
        if (to <= _last || !clock.IsPlaying && to == origin) return passed;
        // After a long stall, only the last lap counts.
        long from = Math.Max(_last, to - lap - 1);
        // At the end without a loop, no further lap begins.
        long end = !clock.Loop && clock.Position == clock.Duration ? to - 1 : to;
        for (long start = Math.Max(from, 0) / lap * lap; start <= end; start += lap)
            foreach (var sound in _sounds)
            {
                long offset = sound.Start * TimeSpan.TicksPerMillisecond;
                if (offset < lap && start + offset > from && start + offset <= to) passed.Add(sound);
            }
        _last = to;
        return passed;
    }
}
