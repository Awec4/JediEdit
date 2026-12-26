using System;

namespace JediEdit.Services.Preview;

public readonly record struct Md3Sample(int First, int Second, float Fraction);

public sealed class Md3Timeline(TimeProvider? time = null)
{
    // MD3 stores poses without a clip rate. Preview at ten frames per second.
    private const long FrameTicks = TimeSpan.TicksPerSecond / 10;
    private readonly PlaybackClock _clock = new(TimeSpan.FromTicks(FrameTicks), time);
    public int Count { get; private set; }
    public double Frame => (double)_clock.Position.Ticks / FrameTicks;
    public bool IsPlaying => _clock.IsPlaying;
    public bool IsRunning => _clock.IsRunning;
    public double Speed { get => _clock.Speed; set => _clock.Speed = value; }
    public bool Loop
    {
        get => _clock.Loop;
        set
        {
            if (value == Loop) return;
            _clock.Loop = value;
            UpdateDuration();
        }
    }

    public Md3Sample Sample
    {
        get
        {
            if (Count < 2) return default;
            int first = (int)Frame;
            int second = first + 1 < Count ? first + 1 : Loop ? 0 : first;
            return new(first, second, (float)(Frame - first));
        }
    }

    public void Reset(int count)
    {
        Count = count;
        _clock.Seek(TimeSpan.Zero);
        UpdateDuration();
    }

    // Only a looping clip has an interval from the final pose back to the first.
    private void UpdateDuration() =>
        _clock.SetDuration(TimeSpan.FromTicks(Math.Max(1, Loop ? Count : Count - 1) * FrameTicks));

    public void Seek(double frame) => _clock.Seek(TimeSpan.FromTicks(
        (long)Math.Round(Math.Clamp(frame, 0, Math.Max(0, Count - 1)) * FrameTicks)));

    public void Step(int direction) => Seek(direction < 0 ? Math.Ceiling(Frame) - 1 : Math.Floor(Frame) + 1);
    public void Toggle()
    {
        if (IsPlaying) _clock.Pause();
        else if (Count > 1) _clock.Play();
    }

    public void SetSuspended(bool suspended) => _clock.SetSuspended(suspended);
    public void Tick() => _clock.Tick();
}
