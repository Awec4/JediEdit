using System;

namespace JediEdit.Services.Preview;

public readonly record struct Md3Sample(int First, int Second, float Fraction);

public sealed class Md3Timeline(TimeProvider? time = null)
{
    private readonly PlaybackClock _clock = new(TimeSpan.FromSeconds(.1), time);
    private bool _rawLoop = true;
    public AnimationClip? Clip { get; private set; }
    private double Rate => Math.Abs(Clip?.Fps ?? 10);
    private int LoopStart => Clip is { LoopFrames: > 0 } clip ? Count - clip.LoopFrames : 0;
    public int Count { get; private set; }
    public double Frame
    {
        get
        {
            double frame = _clock.Position.TotalSeconds * Rate;
            // Seeking to a whole frame must survive rounding to clock ticks.
            double nearest = Math.Round(frame);
            return At(nearest) == _clock.Position ? nearest : frame;
        }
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
            if (Clip == null) _rawLoop = value;
            _clock.Loop = value;
            UpdateDuration();
        }
    }

    public Md3Sample Sample
    {
        get
        {
            if (Count == 0) return default;
            double frame = Frame;
            int first = (int)frame;
            int second = first + 1 < Count ? first + 1 : Loop ? LoopStart : first;
            return new(Source(first), Source(second), (float)(frame - first));
        }
    }

    private int Source(int frame) => Clip is { } clip
        ? clip.Start + (clip.Fps < 0 ? Count - 1 - frame : frame) : frame;

    public void Reset(int count, AnimationClip? clip = null)
    {
        _clock.Seek(TimeSpan.Zero);
        Clip = clip;
        Count = clip?.Count ?? count;
        _clock.Loop = clip == null ? _rawLoop : clip.LoopFrames >= 0;
        UpdateDuration();
    }

    private TimeSpan At(double frame) =>
        TimeSpan.FromTicks((long)Math.Round(frame * TimeSpan.TicksPerSecond / Rate));

    private void UpdateDuration() =>
        _clock.SetDuration(At(Math.Max(1, Loop ? Count : Count - 1)), At(Loop ? LoopStart : 0));

    public void Seek(double frame) => _clock.Seek(At(Math.Clamp(frame, 0, Math.Max(0, Count - 1))));

    public void Step(int direction) => Seek(direction < 0 ? Math.Ceiling(Frame) - 1 : Math.Floor(Frame) + 1);
    public void Toggle()
    {
        if (IsPlaying) _clock.Pause();
        else if (Count > 1) _clock.Play();
    }

    public void SetSuspended(bool suspended) => _clock.SetSuspended(suspended);
    public void Tick() => _clock.Tick();
}
