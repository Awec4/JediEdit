using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace JediEdit.Services.Preview;

public readonly record struct Md3Sample(int First, int Second, float Fraction);

public sealed class Md3Timeline(TimeProvider? time = null)
{
    private readonly PlaybackClock _clock = new(TimeSpan.FromSeconds(.1), time);
    private bool _rawLoop = true;
    private AnimationClip? _clip;
    private bool _includeStart, _started;
    private ImmutableArray<AnimationClip> _sequence = [];
    public bool Queued => !_sequence.IsEmpty;
    public AnimationClip? Clip => Queued ? Locate(Frame).Clip : _clip;

    public void SetQueue(ImmutableArray<AnimationClip> clips, bool repeat)
    {
        if (clips.IsDefaultOrEmpty) { Reset(0); return; }
        _clock.Seek(TimeSpan.Zero);
        _includeStart = true;
        _started = false;
        _sequence = clips;
        Count = 0;
        foreach (var clip in clips) Count = checked(Count + clip.Count);
        _clock.Loop = repeat;
        UpdateDuration();
    }

    private (AnimationClip Clip, int Offset, long Ticks) Locate(double frame)
    {
        int offset = 0;
        long ticks = 0;
        foreach (var clip in _sequence)
        {
            if (frame < offset + clip.Count) return (clip, offset, ticks);
            ticks += Ticks(clip.Count, clip);
            offset += clip.Count;
        }
        var last = _sequence[^1];
        return (last, offset - last.Count, ticks - Ticks(last.Count, last));
    }

    private long Ticks(double frame, AnimationClip? clip) =>
        (long)Math.Round(frame * TimeSpan.TicksPerSecond / (_override ?? Math.Abs(clip?.Fps ?? 10)));
    public bool Interpolate { get; set; } = true;
    private int? _override;
    public int? FpsOverride
    {
        get => _override;
        set
        {
            if (value == _override) return;
            if (value is not (null or 15 or 20 or 40)) throw new ArgumentOutOfRangeException(nameof(value));
            _clock.Tick();
            double frame = Frame;
            bool playing = IsPlaying;
            _override = value;
            UpdateDuration();
            _clock.Seek(At(frame));
            _includeStart &= frame == 0 && !_started;
            if (playing) _clock.Play();
        }
    }
    public double Rate => _override ?? Math.Abs(Clip?.Fps ?? 10);
    private bool _forceWrap;
    public bool ForceWrap
    {
        get => _forceWrap;
        set
        {
            if (_forceWrap == value) return;
            _forceWrap = value;
            if (Queued) return;
            _clock.Loop = value || (Clip == null ? _rawLoop : Clip.LoopFrames >= 0);
            UpdateDuration();
        }
    }
    private int LoopStart => !Queued && !ForceWrap && Clip is { LoopFrames: > 0 } clip ? Count - clip.LoopFrames : 0;
    public int Count { get; private set; }
    public double Frame => FrameAt(_clock.Position);

    private double FrameAt(TimeSpan position)
    {
        double frame = 0;
        if (!Queued) frame = position.TotalSeconds * (_override ?? Math.Abs(_clip?.Fps ?? 10));
        else
        {
            long remaining = position.Ticks;
            foreach (var clip in _sequence)
            {
                long duration = Ticks(clip.Count, clip);
                if (remaining < duration)
                {
                    frame += remaining * (_override ?? Math.Abs(clip.Fps)) / TimeSpan.TicksPerSecond;
                    break;
                }
                remaining -= duration;
                frame += clip.Count;
            }
        }
        if (Count > 0 && frame >= Count) return Count - 1;
        // Seeking to a whole frame must survive rounding to clock ticks.
        double nearest = Math.Round(frame);
        return At(nearest) == position ? nearest : frame;
    }
    public bool IsPlaying => _clock.IsPlaying;
    public bool IsRunning => _clock.IsRunning;
    public double Speed { get => _clock.Speed; set => _clock.Speed = value; }
    public bool Loop
    {
        get => _clock.Loop;
        set
        {
            if (value == Loop) return;
            if (!value) _forceWrap = false;
            if (Clip == null) _rawLoop = value;
            _clock.Loop = value;
            UpdateDuration();
        }
    }

    public Md3Sample Sample => SampleAt(Frame);

    private Md3Sample SampleAt(double frame)
    {
        if (Count == 0) return default;
        int first = (int)frame;
        var (clip, offset, _) = Queued ? Locate(frame) : (_clip, 0, 0L);
        int Source(int index) => clip == null ? index :
            clip.Start + (clip.Fps < 0 ? clip.Count - 1 - (index - offset) : index - offset);
        if (!Interpolate || Queued && first + 1 == offset + clip!.Count)
            return new(Source(first), Source(first), 0);
        int second = first + 1 < Count ? first + 1 : Loop ? LoopStart : first;
        return new(Source(first), Source(second), (float)(frame - first));
    }

    private long Wrapped(long ticks)
    {
        long duration = _clock.Duration.Ticks;
        if (ticks < duration || !Loop) return Math.Clamp(ticks, 0, duration);
        long start = At(LoopStart).Ticks;
        return start + (ticks - duration) % (duration - start);
    }

    internal Md3Sample SampleAgo(long ticks) =>
        SampleAt(FrameAt(TimeSpan.FromTicks(Wrapped(_clock.Travel - ticks))));

    internal readonly record struct Crossing(long Age, AnimationClip? Clip, int Source);
    internal readonly record struct Cursor(int Revision, long Travel, bool Started);
    internal Cursor Position => new(_clock.Revision, _clock.Travel, _started);
    internal bool StartedFromBeginning(Cursor previous) =>
        _started && _includeStart && previous.Revision != _clock.Revision;

    // Walk backwards so a delayed UI tick retains the most recent events even at extreme rates.
    internal void Crossings(Cursor previous, List<Crossing> result)
    {
        if (Count == 0 || !Position.Started) return;
        if (!_includeStart && previous.Revision != _clock.Revision) return;
        long from = _includeStart && (!previous.Started || previous.Revision != _clock.Revision) ? -1 : previous.Travel;
        long at = _clock.Travel;
        for (int i = 0; i < 256 && at > from; i++)
        {
            long position = Wrapped(at);
            int frame = (int)FrameAt(TimeSpan.FromTicks(position));
            long boundary = at - position + At(frame).Ticks;
            if (boundary <= from) break;
            result.Add(new(_clock.Travel - boundary, Queued ? Locate(frame).Clip : _clip, SampleAt(frame).First));
            at = boundary - 1;
            if (at < 0) break;
        }
    }

    public void Reset(int count, AnimationClip? clip = null)
    {
        _clock.Seek(TimeSpan.Zero);
        _includeStart = true;
        _started = false;
        _sequence = [];
        _clip = clip;
        Count = clip?.Count ?? count;
        _clock.Loop = ForceWrap || (clip == null ? _rawLoop : clip.LoopFrames >= 0);
        UpdateDuration();
    }

    private TimeSpan At(double frame)
    {
        if (!Queued) return TimeSpan.FromTicks(Ticks(frame, _clip));
        var (clip, offset, ticks) = Locate(frame);
        return TimeSpan.FromTicks(ticks + Ticks(frame - offset, clip));
    }

    private void UpdateDuration()
    {
        int revision = _clock.Revision;
        _clock.SetDuration(At(Math.Max(1, Loop || Queued ? Count : Count - 1)), At(Loop ? LoopStart : 0));
        if (_started && revision != _clock.Revision) _includeStart = false;
    }

    internal bool AtEnd => !Loop && _clock.Position == _clock.Duration;

    internal void SeekTo(Md3Timeline primary)
    {
        _includeStart = primary._includeStart && primary._clock.Travel == 0;
        _started = false;
        _clock.Seek(TimeSpan.FromTicks(Wrapped(primary._clock.Position.Ticks)));
    }

    public void Seek(double frame)
    {
        _includeStart = false;
        _started = false;
        _clock.Seek(At(Math.Clamp(frame, 0, Math.Max(0, Count - 1))));
    }

    public void Step(int direction)
    {
        double next = direction < 0 ? Math.Ceiling(Frame) - 1 : Math.Floor(Frame) + 1;
        if ((Queued ? Loop : ForceWrap) && Count > 0) next = (next + Count) % Count;
        Seek(next);
    }
    public void Toggle()
    {
        if (IsPlaying) _clock.Pause();
        else if (Count > 1)
        {
            if (_clock.Position == _clock.Duration) _includeStart = true;
            _clock.Play();
            _started = true;
        }
    }

    internal void Hold(bool held) => _clock.Hold(held);
    public void SetSuspended(bool suspended) => _clock.SetSuspended(suspended);
    public void Tick() => _clock.Tick();
}
