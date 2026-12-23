using JediEdit.Services.Preview;

namespace JediEdit.Tests;

public sealed class PlaybackClockTests
{
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(double seconds) => _ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }

    private readonly ManualTime _time = new();
    private readonly PlaybackClock _clock;

    public PlaybackClockTests() => _clock = new(TimeSpan.FromSeconds(8), _time);

    [Fact]
    public void PauseAndSpeedChangesSampleElapsedTimeAtPreviousRate()
    {
        _time.Advance(100);
        _clock.Play();
        _time.Advance(1);
        _clock.Speed = 2;
        _time.Advance(2);
        _clock.Pause();
        Assert.Equal(5, _clock.Position.TotalSeconds);
        _time.Advance(100);
        _clock.Play();
        _time.Advance(0.5);
        _clock.Tick();
        Assert.Equal(6, _clock.Position.TotalSeconds);
    }

    [Fact]
    public void LoopPreservesRemainderAcrossMultipleCycles()
    {
        _clock.Play();
        _time.Advance(24.25);
        _clock.Tick();
        Assert.Equal(0.25, _clock.Position.TotalSeconds);
        _time.Advance(7.75);
        _clock.Tick();
        Assert.Equal(TimeSpan.Zero, _clock.Position);
        Assert.True(_clock.IsRunning);
    }

    [Fact]
    public void NonLoopStopsAtEndAndPlayStartsOver()
    {
        _clock.Loop = false;
        _clock.Play();
        _time.Advance(9);
        _clock.Tick();
        Assert.Equal(_clock.Duration, _clock.Position);
        Assert.False(_clock.IsPlaying);
        _clock.Play();
        Assert.Equal(TimeSpan.Zero, _clock.Position);
        Assert.True(_clock.IsRunning);
    }

    [Fact]
    public void SeekPausesAndClampsWhileRestartPlaysImmediately()
    {
        _clock.Play();
        _clock.Seek(TimeSpan.FromSeconds(-1));
        Assert.Equal(TimeSpan.Zero, _clock.Position);
        _clock.Seek(TimeSpan.FromSeconds(10));
        Assert.Equal(_clock.Duration, _clock.Position);
        _clock.Seek(TimeSpan.FromSeconds(4));
        _time.Advance(3);
        _clock.Tick();
        Assert.False(_clock.IsPlaying);
        Assert.Equal(4, _clock.Position.TotalSeconds);
        _clock.Restart();
        Assert.Equal(TimeSpan.Zero, _clock.Position);
        Assert.True(_clock.IsRunning);
    }

    [Fact]
    public void HiddenTimeIsExcludedAndPauseSurvivesReopen()
    {
        _clock.Play();
        _time.Advance(1);
        _clock.SetSuspended(true);
        Assert.True(_clock.IsPlaying);
        Assert.False(_clock.IsRunning);
        _time.Advance(300);
        _clock.SetSuspended(false);
        _time.Advance(0.5);
        _clock.Tick();
        Assert.Equal(1.5, _clock.Position.TotalSeconds);
        _clock.Pause();
        _clock.SetSuspended(true);
        _clock.SetSuspended(false);
        Assert.False(_clock.IsPlaying);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidRatesAreRejected(double speed)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _clock.Speed = speed);
        Assert.Equal(1, _clock.Speed);
    }
}
