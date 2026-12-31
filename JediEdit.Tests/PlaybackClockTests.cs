using System.Numerics;
using JediEdit.Rendering;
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
    public void ExactReversePosesWrapAcrossTheWholeClipAndRateChangesKeepMaterialTime()
    {
        var timeline = new Md3Timeline(_time) { Interpolate = false, ForceWrap = true };
        timeline.Reset(12, new("reverse", 3, 5, -1, -12.5));
        timeline.Seek(1.5);
        Assert.Equal(new Md3Sample(6, 6, 0), timeline.Sample);
        _clock.Seek(TimeSpan.FromSeconds(3));
        foreach (int rate in new[] { 15, 20, 40 })
        {
            timeline.FpsOverride = rate;
            Assert.Equal(rate, timeline.Rate);
            Assert.Equal(1.5, timeline.Frame, 5);
        }
        timeline.Step(-1);
        Assert.Equal(1, timeline.Frame);
        timeline.Seek(0);
        timeline.Step(-1);
        Assert.Equal(3, timeline.Sample.First);
        timeline.Step(1);
        Assert.Equal(7, timeline.Sample.First);
        timeline.FpsOverride = null;
        timeline.ForceWrap = false;
        Assert.False(timeline.Loop);
        Assert.Equal(12.5, timeline.Rate);
        timeline.Interpolate = true;
        timeline.Seek(.5);
        Assert.Equal(new Md3Sample(7, 6, .5f), timeline.Sample);
        Assert.Equal(TimeSpan.FromSeconds(3), _clock.Position);
    }

    [Fact]
    public void ClipRangesMustFitTheSkeletonAndRatesMustBePlayable()
    {
        var clips = AnimationClip.Parse("""
            BOTH_BAD -1 2 0 10
            BOTH_EMPTY 0 0 0 20
            BOTH_LONG 7 2 0 20
            BOTH_OVERFLOW 2147483647 2 0 20
            BOTH_ZERO 0 3 0 0
            BOTH_INVALID 0 3 0 NaN
            BOTH_LOOP 0 3 4 10
            BOTH_RUN 0 2 0 20
            both_run 3 5 2 -12.5 // last valid definition wins
            """, 8);
        Assert.Equal(new AnimationClip("both_run", 3, 5, 2, -12.5), Assert.Single(clips));
    }

    [Fact]
    public void ReverseClipLoopsOnlyItsTailEvenWhenATickSkipsSeveralCycles()
    {
        var timeline = new Md3Timeline(_time);
        timeline.Reset(10, new("reverse", 3, 5, 2, -20));
        Assert.Equal(new Md3Sample(7, 6, 0), timeline.Sample);
        timeline.Toggle();
        _time.Advance(.225);
        timeline.Tick();
        Assert.Equal(new Md3Sample(3, 4, .5f), timeline.Sample);
        _time.Advance(.25);
        timeline.Tick();
        Assert.Equal(new Md3Sample(4, 3, .5f), timeline.Sample);
        timeline.Loop = false;
        _time.Advance(.1);
        timeline.Tick();
        Assert.False(timeline.IsPlaying);
        Assert.Equal(new Md3Sample(3, 3, 0), timeline.Sample);
        timeline.Reset(10, new("still", 9, 1, -1, 30));
        timeline.Toggle();
        Assert.False(timeline.IsPlaying);
        Assert.Equal(new Md3Sample(9, 9, 0), timeline.Sample);
        timeline.Reset(10, new("forward", 1, 5, 0, 30));
        timeline.Seek(1);
        timeline.Step(1);
        Assert.Equal(new Md3Sample(3, 4, 0), timeline.Sample);
        timeline.Seek(4);
        Assert.Equal(new Md3Sample(5, 1, 0), timeline.Sample);
    }

    [Fact]
    public void Md3MidpointAndLoopSeamMoveVerticesAndRotateTagsOnTheSameClock()
    {
        var scene = ModelPreviewScene.Create(Md3Reader.Read(Md3ReaderTests.Fixture(), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        var animation = scene.Md3!;
        var timeline = new Md3Timeline(_time);
        timeline.Reset(scene.FrameCount);
        timeline.Toggle();
        _time.Advance(.05);
        timeline.Tick();
        Assert.Equal(new Md3Sample(0, 1, .5f), timeline.Sample);
        var middle = new PreviewVertex[scene.Vertices.Length];
        var last = new PreviewVertex[middle.Length];
        animation.WriteVertices(timeline.Sample, middle);
        animation.WriteVertices(new(1, 1, 0), last);
        Assert.NotEqual(scene.Vertices.Span[0].Position, last[0].Position);
        for (int i = 0; i < middle.Length; i++)
        {
            var first = scene.Vertices.Span[i];
            Assert.Equal(first.UV, middle[i].UV);
            Assert.InRange(Vector3.Distance(Vector3.Lerp(first.Position, last[i].Position, .5f),
                middle[i].Position), 0, .00001f);
            Assert.True(float.IsFinite(middle[i].Color.Length()));
        }
        var tag = animation.Tag(timeline.Sample, 0);
        Assert.Equal(new Vector3(2.5f, 3.5f, 4.5f), tag.Origin);
        Assert.InRange(Vector3.Distance(Vector3.Normalize(new(1, 1, 0)), tag.AxisX), 0, .00001f);
        Assert.InRange(Vector3.Distance(Vector3.Cross(tag.AxisX, tag.AxisY), tag.AxisZ), 0, .00001f);
        _time.Advance(.1);
        timeline.Tick();
        Assert.Equal(new Md3Sample(1, 0, .5f), timeline.Sample);
        Assert.Equal(tag.Origin, animation.Tag(timeline.Sample, 0).Origin);
        var seam = new PreviewVertex[middle.Length];
        animation.WriteVertices(timeline.Sample, seam);
        Assert.Equal(middle, seam);
        _time.Advance(.05);
        timeline.Tick();
        Assert.Equal(new Md3Sample(0, 1, 0), timeline.Sample);
    }

    [Fact]
    public void Md3ScrubAndStepPauseAndNonLoopStopsExactlyAtLastPose()
    {
        var timeline = new Md3Timeline(_time) { Loop = false, Speed = 2 };
        timeline.Reset(4);
        timeline.Toggle();
        _time.Advance(.025);
        timeline.SetSuspended(true);
        _time.Advance(100);
        timeline.SetSuspended(false);
        timeline.Tick();
        Assert.Equal(.5, timeline.Frame);
        timeline.Step(1);
        Assert.False(timeline.IsPlaying);
        Assert.Equal(1, timeline.Frame);
        timeline.Seek(2.6);
        timeline.Step(-1);
        Assert.Equal(2, timeline.Frame);
        timeline.Toggle();
        _time.Advance(1);
        timeline.Tick();
        Assert.False(timeline.IsRunning);
        Assert.Equal(new Md3Sample(3, 3, 0), timeline.Sample);
        timeline.Toggle();
        Assert.Equal(0, timeline.Frame);
        timeline.Seek(1.25);
        Assert.Equal(new Md3Sample(1, 2, .25f), timeline.Sample);
        Assert.False(timeline.IsPlaying);
    }

    [Fact]
    public void Md3SwitchResetsAndSinglePoseCannotStart()
    {
        var timeline = new Md3Timeline(_time);
        timeline.Reset(8);
        timeline.Seek(7);
        timeline.Toggle();
        _time.Advance(.025);
        timeline.Reset(1);
        timeline.Toggle();
        timeline.Step(1);
        timeline.Tick();
        Assert.False(timeline.IsPlaying);
        Assert.Equal(default, timeline.Sample);
        Assert.Equal(0, timeline.Frame);
        timeline.Reset(2);
        Assert.Equal(new Md3Sample(0, 1, 0), timeline.Sample);
    }

    [Fact]
    public void HoldSamplesElapsedTimeAndPreservesPlayState()
    {
        var clock = new PlaybackClock(TimeSpan.FromSeconds(10), _time);
        clock.Play();
        _time.Advance(.75);
        clock.Hold(true);
        clock.Pause();
        clock.Seek(TimeSpan.Zero);
        _time.Advance(4);
        clock.Hold(false);
        Assert.Equal(.75, clock.Position.TotalSeconds);
        Assert.True(clock.IsRunning);
        _time.Advance(.25);
        clock.Tick();
        Assert.Equal(1, clock.Position.TotalSeconds);
    }

    [Fact]
    public void SplitScrubbingUsesElapsedTimeAcrossDifferentClipRates()
    {
        var primary = new Md3Timeline(_time);
        var secondary = new Md3Timeline(_time);
        primary.SetQueue([new("slow", 0, 2, 0, 10), new("fast", 2, 4, 0, 20)], false);
        secondary.Reset(8, new("upper", 0, 8, 0, 10));
        primary.Seek(2);
        secondary.SeekTo(primary);
        Assert.Equal(2, secondary.Frame);
        primary.Seek(4);
        secondary.SeekTo(primary);
        Assert.Equal(3, secondary.Frame);
        secondary.Reset(2, new("loop", 0, 2, 2, 10));
        secondary.SeekTo(primary);
        Assert.Equal(1, secondary.Frame);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShorterDurationWhileHeldRestoresPlayStateOnRelease(bool playing)
    {
        _clock.Seek(TimeSpan.FromSeconds(2));
        if (playing) _clock.Play();
        _clock.Hold(true);
        _clock.SetDuration(TimeSpan.FromMilliseconds(800));
        _time.Advance(1);
        Assert.Equal(TimeSpan.FromSeconds(2), _clock.Position);
        Assert.False(_clock.IsRunning);

        _clock.Hold(false);
        Assert.Equal(playing, _clock.IsRunning);
        _time.Advance(.1);
        _clock.Tick();
        Assert.Equal(TimeSpan.FromMilliseconds(playing ? 100 : 800), _clock.Position);
    }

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
