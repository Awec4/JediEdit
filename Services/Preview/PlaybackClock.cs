using System;

namespace JediEdit.Services.Preview;

/// <summary>One timeline per preview. The host drives Tick only while IsRunning.</summary>
public sealed class PlaybackClock
{
    private readonly TimeProvider _time;
    private long _timestamp;
    private TimeSpan _loopStart;
    private double _speed = 1;
    private bool _loop = true;
    private bool _suspended;

    public PlaybackClock(TimeSpan duration, TimeProvider? time = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        Duration = duration;
        _time = time ?? TimeProvider.System;
    }

    public TimeSpan Duration { get; private set; }

    public void SetDuration(TimeSpan duration, TimeSpan loopStart = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        if (loopStart < TimeSpan.Zero || loopStart >= duration)
            throw new ArgumentOutOfRangeException(nameof(loopStart));
        Advance();
        _loopStart = loopStart;
        Duration = duration;
        if (Position > Duration) Seek(Duration);
    }

    public TimeSpan Position { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool IsRunning => IsPlaying && !_suspended;

    public double Speed
    {
        get => _speed;
        set
        {
            if (!double.IsFinite(value) || value <= 0 || value > 16)
                throw new ArgumentOutOfRangeException(nameof(value));
            Advance();
            _speed = value;
        }
    }

    public bool Loop
    {
        get => _loop;
        set
        {
            Advance();
            _loop = value;
        }
    }

    public void Play()
    {
        if (IsPlaying) return;
        if (Position == Duration) Position = TimeSpan.Zero;
        _timestamp = _time.GetTimestamp();
        IsPlaying = true;
    }

    public void Pause()
    {
        Advance();
        IsPlaying = false;
    }

    public void Seek(TimeSpan position)
    {
        IsPlaying = false;
        Position = TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, Duration.Ticks));
    }

    public void Restart()
    {
        Seek(TimeSpan.Zero);
        Play();
    }

    public void SetSuspended(bool suspended)
    {
        if (_suspended == suspended) return;
        Advance();
        _suspended = suspended;
    }

    public void Tick() => Advance();

    private void Advance()
    {
        long now = _time.GetTimestamp();
        if (IsRunning)
        {
            var elapsed = _time.GetElapsedTime(_timestamp, now) * _speed;
            Position += elapsed;
            if (Position >= Duration)
            {
                if (_loop)
                {
                    long length = Duration.Ticks - _loopStart.Ticks;
                    Position = _loopStart + TimeSpan.FromTicks((Position.Ticks - Duration.Ticks) % length);
                }
                else
                {
                    Position = Duration;
                    IsPlaying = false;
                }
            }
        }

        _timestamp = now;
    }
}
