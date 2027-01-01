using JediEdit.Models.Game;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class EventSoundsTests : TempFolderTests
{
    private readonly SoundPlayerTests.Clock _clock = new();
    private readonly List<SoundPlayerTests.FakeOutput> _outputs = [];
    private readonly object _owner = new();
    private readonly SoundOptions _options;

    public EventSoundsTests()
    {
        _options = new()
        {
            Volume = 1,
            Output = () =>
            {
                var output = new SoundPlayerTests.FakeOutput();
                _outputs.Add(output);
                return output;
            }
        };
    }

    private async Task<EventSoundsViewModel> Create(bool enabled, params string[] names)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sound"));
        File.WriteAllBytes(Path.Combine(_dir, "sound", "quarter.wav"), SoundPlayerTests.Wav(1, 8192));
        File.WriteAllBytes(Path.Combine(_dir, "sound", "broken.wav"), [1, 2, 3]);
        var sounds = new EventSoundsViewModel(() => _options, _clock) { Enabled = enabled };
        sounds.SetSounds(new GameProfile(new() { GameDirectory = _dir }), names);
        await sounds.Loading;
        return sounds;
    }

    private async Task Start(EventSoundsViewModel sounds)
    {
        sounds.Start(_owner);
        await sounds.Opening;
    }

    private static async Task Cue(EventSoundsViewModel sounds, string name = "sound/quarter.wav")
    {
        sounds.Cue("RUN frame 1", name);
        await sounds.Starting;
    }

    [Fact]
    public async Task MutedEventsAreMarkedWithoutOpeningADevice()
    {
        var sounds = await Create(false, "sound/quarter.wav");
        Assert.True(sounds.HasSounds);
        await Start(sounds);
        await Cue(sounds);
        Assert.Equal("RUN frame 1 · sound/quarter.wav · muted", sounds.Marker);
        sounds.Enabled = true;
        await sounds.Loading;
        await Start(sounds);
        sounds.Cue("BACK frame 2", "sound/quarter.wav", "silent in reverse");
        await sounds.Starting;
        Assert.Equal("BACK frame 2 · sound/quarter.wav · silent in reverse", sounds.Marker);
        Assert.All(Assert.Single(_outputs).Pump(0.1), sample => Assert.Equal(0, sample));
    }

    [Fact]
    public async Task OverlappingSoundsMixWithinTheVoiceLimit()
    {
        var sounds = await Create(true, "sound/quarter.wav");
        await Start(sounds);
        await Cue(sounds);
        Assert.Equal("RUN frame 1 · sound/quarter.wav", sounds.Marker);
        Assert.All(_outputs[0].Pump(0.1), sample => Assert.Equal(0.25f, sample, 0.001f));
        await Cue(sounds);
        Assert.All(_outputs[0].Pump(0.1), sample => Assert.Equal(0.5f, sample, 0.001f));
        for (int i = 0; i < 30; i++) await Cue(sounds);
        Assert.Equal(SoundMixer.MaxVoices, sounds.Voices);
        Assert.All(_outputs[0].Pump(0.1), sample => Assert.Equal(1, sample));
        _outputs[0].Pump(1);
        Assert.Equal(0, sounds.Voices);
        Assert.Single(_outputs);
    }

    [Fact]
    public async Task BurstOfDistinctEventSoundsEvictsClipsBeforeExceedingCacheBudget()
    {
        const int bytesPerClip = SoundClip.Rate * SoundClip.Channels * sizeof(float);
        var sounds = new EventSoundsViewModel(() => _options, _clock) { Enabled = true, CacheLimit = 2 * bytesPerClip };
        string[] names = ["first.wav", "second.wav", "third.wav", "fourth.wav"];
        foreach (string name in names) File.WriteAllBytes(Path.Combine(_dir, name), SoundPlayerTests.Wav(1));
        sounds.SetSounds(new GameProfile(new() { GameDirectory = _dir }), names);
        await sounds.Loading;
        await Start(sounds);
        var burst = names.Select(name =>
        {
            sounds.Cue("burst", name);
            return sounds.Starting;
        }).ToArray();
        await Task.WhenAll(burst);
        Assert.Equal(names.Length, sounds.Voices);
        Assert.Equal(sounds.CacheLimit, sounds.CachedBytes);
        await Cue(sounds, names[0]);
        Assert.Equal(names.Length + 1, sounds.Voices);
        Assert.Equal(sounds.CacheLimit, sounds.CachedBytes);
        sounds.SetSounds(null, []);
        Assert.Equal(0, sounds.CachedBytes);
    }

    [Fact]
    public async Task SilenceStopsAtOnceAndFinishLetsSoundsEnd()
    {
        var sounds = await Create(true, "sound/quarter.wav");
        await Start(sounds);
        await Cue(sounds);
        sounds.Silence(new object());
        Assert.True(sounds.IsOpen(_owner));
        sounds.Silence(_owner);
        Assert.All(_outputs[0].Pump(0.1), sample => Assert.Equal(0, sample));
        await Cue(sounds);
        Assert.EndsWith("not ready", sounds.Marker);
        Assert.Equal(0, sounds.Voices);

        await Start(sounds);
        await Cue(sounds);
        sounds.Finish(_owner);
        for (int i = 0; i < 9; i++)
        {
            Assert.All(_outputs[1].Pump(0.1), sample => Assert.Equal(0.25f, sample, 0.001f));
            _clock.Advance(0.1);
            sounds.Tick();
        }
        Assert.True(sounds.IsOpen(_owner));
        for (int i = 0; i < 5; i++)
        {
            _outputs[1].Pump(0.1);
            _clock.Advance(0.1);
            sounds.Tick();
        }
        Assert.False(sounds.IsOpen(_owner));
    }

    [Fact]
    public async Task MissingBrokenAndPlayerSoundsAreReported()
    {
        var sounds = await Create(true, "sound/quarter.wav", "sound/gone.wav", "*jump1.mp3", "sound/broken.wav");
        Assert.Equal("2 of 4 sounds cannot be played. sound/gone.wav (missing), *jump1.mp3 (depends on the player model)", sounds.Message);
        await Start(sounds);
        await Cue(sounds, "sound/gone.wav");
        Assert.EndsWith("sound/gone.wav · missing", sounds.Marker);
        await Cue(sounds, "sound/broken.wav");
        Assert.EndsWith("cannot be decoded", sounds.Marker);
        Assert.Equal(0, sounds.Voices);
    }

    [Fact]
    public async Task OtherSoundsAndAnotherProfileStopEvents()
    {
        var sounds = await Create(true, "sound/quarter.wav");
        await Start(sounds);
        await Cue(sounds);
        using var player = new SoundPlayerViewModel(_options, _clock);
        await player.LoadAsync(_ => SoundPlayerTests.Wav(1), TestContext.Current.CancellationToken);
        player.Play();
        await player.Opening;
        sounds.Tick();
        // The timeline still runs, but it does not take the device back from the user's choice.
        await Start(sounds);
        Assert.True(player.IsPlaying);
        Assert.Equal(2, _outputs.Count);
        player.Stop();

        sounds.Silence(_owner);
        await Start(sounds);
        await Cue(sounds);
        sounds.SetSounds(null, []);
        Assert.False(sounds.IsOpen(_owner));
        Assert.False(sounds.HasSounds);
        Assert.Equal(0, sounds.Voices);
        Assert.All(_outputs[2].Pump(0.1), sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void RecordsGiveFrameChannelNameRangeAndChance()
    {
        var clips = System.Collections.Immutable.ImmutableArray.Create(new AnimationClip("RUN", 10, 20, 0, 20));
        var warnings = new List<string>();
        var sounds = AnimationEvents.Parse("""
            UPPEREVENTS
            {
            RUN AEV_SOUND 3 sound/step%d.wav 2 9 0
            RUN AEV_SOUNDCHAN 4 CHAN_VOICE *deflect3.mp3 1 3 50
            RUN AEV_SOUNDCHAN 5 CHAN_AUTO sound/once.wav 0 0 0
            RUN AEV_SOUND 20 sound/late.wav 0 0 0
            WALK AEV_SOUND 1 sound/other.wav 0 0 0
            RUN AEV_SOUND 1 sound/chance.wav 0 0 101
            RUN AEV_FOOTSTEP 8 footstep_r 0
            }
            """, clips, warnings).Sounds;
        Assert.Equal(3, sounds.Length);
        Assert.Equal((13, true, 0), (sounds[0].Frame, sounds[0].Upper, sounds[0].Chance));
        Assert.Equal(["sound/step2.wav", "sound/step3.wav", "sound/step4.wav", "sound/step5.wav"], sounds[0].Names);
        Assert.Equal((14, 50), (sounds[1].Frame, sounds[1].Chance));
        Assert.Equal(["*deflect3.mp3"], sounds[1].Names);
        Assert.Equal(["sound/once.wav"], sounds[2].Names);
        Assert.Equal(3, warnings.Count);
    }
}
