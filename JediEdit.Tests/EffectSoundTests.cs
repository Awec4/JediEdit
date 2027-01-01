using JediEdit.Rendering;
using JediEdit.Services.Preview;
using static JediEdit.Tests.EffectFixtures;

namespace JediEdit.Tests;

public sealed class EffectSoundTests
{
    private const string Effect = "Sound;{;sound sound/start.wav;};Sound;{;delay 400;sounds;[;a.wav;b.wav;c.wav;d.wav;];};" +
        "FxRunner;{;delay 200;playfx child;};Particle;{;life 1000;}";

    private static EffectTimeline Index(int seed)
    {
        var profile = Profile(("test", Effect), ("child", "Sound;{;sound sound/nested.wav;}"));
        var effect = EffectLoader.Load(profile, profile.Files[0]);
        var timeline = new EffectTimeline();
        var scene = new EffectScene(effect, Prepare(effect, profile), new(default, 5), seed, false, null, timeline);
        scene.IndexEvents(timeline, TestContext.Current.CancellationToken);
        return timeline;
    }

    [Fact]
    public void SeedsChooseTheSameSoundsAgainIncludingNestedEffects()
    {
        var sounds = Index(3).Sounds().OrderBy(s => s.Start).ToArray();
        Assert.Equal([0, 200, 400], sounds.Select(s => s.Start));
        Assert.Equal(["sound/start.wav", "sound/nested.wav"], sounds.Take(2).Select(s => s.Name));
        Assert.StartsWith("child · ", sounds[1].Label);
        Assert.Equal(sounds, Index(3).Sounds().OrderBy(s => s.Start));
        string[] picks = [.. Enumerable.Range(0, 40).Select(seed => Index(seed).Sounds().Single(s => s.Start == 400).Name)];
        Assert.Equal(["a.wav", "b.wav", "c.wav", "d.wav"], picks.Distinct().Order());
    }

    [Fact]
    public void ClocksPassEachSoundOnceAndSeeksPassNone()
    {
        var time = new SoundPlayerTests.Clock();
        var clock = new PlaybackClock(TimeSpan.FromSeconds(1), time);
        EffectSound[] sounds = [new(0, "", "zero"), new(400, "", "mid"), new(900, "", "late")];
        var track = new EffectSoundTrack(sounds, clock);
        string Step(double seconds)
        {
            time.Advance(seconds);
            clock.Tick();
            return string.Join(' ', track.Advance(clock).Select(s => s.Name));
        }
        Assert.Equal("", Step(0.5));
        clock.Play();
        Assert.Equal("zero", Step(0));
        Assert.Equal("", Step(0.3));
        Assert.Equal("mid", Step(0.1));
        Assert.Equal("", Step(0));
        Assert.Equal("late zero mid", Step(1.05));
        // A stall of many laps does not play them all.
        Assert.Equal(3, Step(20).Split(' ').Length);

        clock.Seek(TimeSpan.FromMilliseconds(400));
        Assert.Equal("", Step(0));
        clock.Play();
        Assert.Equal("", Step(0.1));
        Assert.Equal("late", Step(0.45));
        // A new version of the effect goes on where the old one was.
        track = new EffectSoundTrack(sounds, clock);
        Assert.Equal("zero", Step(0.1));
        clock.Restart();
        Assert.Equal("zero", Step(0.01));

        clock.Loop = false;
        clock.Restart();
        Assert.Equal("zero mid late", Step(5));
        Assert.False(clock.IsPlaying);
        Assert.Equal("", Step(1));
        clock.Play();
        Assert.Equal("zero", Step(0));
    }
}
