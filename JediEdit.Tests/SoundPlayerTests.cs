using System.Buffers.Binary;
using System.IO.Compression;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class SoundPlayerTests : TempFolderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A quarter second of a 441 Hz tone, encoded for this test with LAME at 32 kbps.
    internal static readonly byte[] Mp3 = Convert.FromBase64String(
        "//sQxAAABCgRa7QwgDC2CK33HiACAABKbjlFoADu5wIAAAZB8HwfPggCAIawf5Q5w//9/KeHwAAI4wGBAIBAAAAAAAGIENgKFzeJrgZnCw4dRO" +
        "p/G4UB8BMb8CBU71A0JfnQaQAACgP/+xLEAgIEhBtDvcAAMLQDpfWfZE6IAAABDMMqlYUIwQbt0ptAtmIAeEAVOZQZQZrTzv1p9AAkAxBAAetG" +
        "wAnmtsYKobJlOOrmWyHGYLgHhwtmSSZARlsoLxQPde3/u/R/9yoACAQDFpT/+xDEAwJFIB0uTPsicI4Dp7WO7EbJGOCcwaQqDMiX6M2kKwwZAG" +
        "SiJF8GiGFGhJlwb///////7AJgGI5p41oBc5gUJhm3jR9ygYeEl4FiLrSEfi26fq/3f+r5CgAAABAZIiZ8obhSfP/7EsQGAgWEHyKNe0JQtQPl" +
        "9a9gTHAYjAq5u12rnAUKyYioIALSBZMYhqZ3wYkoy2mCXNf0gQAQNwABeI4ACpUxEAwNw+THohNMhUQMwQARDzs0lA2Desv3CLblf+r/7/X9VQ" +
        "AAABgBhv/7EMQDAAUwHzWMdwJwnoOn9Y7oRgMSU1LpHAZiSIBypZR0SIAQRotNLdHYRTYDTb8z///Of//5QAAgCYACMQASqDV8DJQQJBjnfB/p" +
        "gBDgAEig09dECX9tX//9f2//96oAAACjiBhg//sSxAOCRYwdL6z3ImCAg6dZjuhGAJEl6ghk6RDHwST53Fz+oRw4+gN4FhiA0Q2JbSkKzXs+z/" +
        "0//cggn1bEneMQBo1mMX+nv3gQgX/XWrxPtv7xr/93//s+2gAADEgxIAFMQVmPUJMQ//sQxAcChdgfJQ17QnCcg6Zxn2xG8FQ3JjkDfBBMDCID" +
        "uoTHrRhoIOYoTgKqK/X9P/2///5UB0EAuZJUsGEOIWDIMEVt40zOAJiBAhAYPA48GK0SczP1f//////ZAIAAEVDHw99H/4b/+xLEBYKFSCEiTX" +
        "tiUKOEZOG/ZEwToAwbzjmAMMT8B03I0MaOgKgjkQVRh8aC6K//d//6AggAAkKjQgPRDGAAdcwq/HzC4HnHAiDPxAV5OgJzEVTHaO91X/////Qq" +
        "AAAAepA2A6zHUSz/+xDEBYNFYB01jHcCcI0DpgWfbEY8hiaB5zolp1WCoGJwBjLdigB27P6jZmvZ9///t+3/n0pfCIERoBbswCQ5DDUe+Pn7AA" +
        "biIIRoIg4MGUmZEZ//d//7agABwM+AH8ZAqAwSIzGJ/P/7EsQHgAVwHTs1wAAwzJLudx5wAv40A/ssDKg4ARACwIMDAAwECG6TgRt/9v/p+n7g" +
        "AAI4BAIBAIBAIAAAAMjLyIPkKMres9z7rzdkVHgUJ/mECv+TJsf/5NDGf/8wgpv+XC1FIeFhPv/7EMQCAAT8ZWIZA4AAAAA0g4AABCAguFJLHE" +
        "RV1YLRR4jlyP5IbFRz/MLsOnfFzIM/igOAs39YJkxBTUUzLjEwMKqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq");

    internal static byte[] Wav(double seconds, short level = 16384, int rate = 48_000, uint? declared = null)
    {
        int frames = (int)(seconds * rate);
        var data = new byte[44 + frames * 2];
        "RIFF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), data.Length - 8);
        "WAVEfmt "u8.CopyTo(data.AsSpan(8));
        data[16] = 16;
        data[20] = data[22] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(24), rate);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(28), rate * 2);
        data[32] = 2;
        data[34] = 16;
        "data"u8.CopyTo(data.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(40), declared ?? (uint)(frames * 2));
        for (int i = 0; i < frames; i++) BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(44 + i * 2), level);
        return data;
    }

    internal sealed class Clock : TimeProvider
    {
        private long _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        public void Advance(double seconds) => _now += TimeSpan.FromSeconds(seconds).Ticks;
    }

    internal sealed class FakeOutput : ISoundOutput
    {
        private FillSound? _fill;
        public bool Disposed { get; private set; }
        public Exception? Error { get; init; }
        public void Start(FillSound fill) => _fill = Error == null ? fill : throw Error;
        public void Dispose() => Disposed = true;
        /// <summary>Plays the given time and returns the samples the device would get.</summary>
        public float[] Pump(double seconds)
        {
            var buffer = new float[(int)(seconds * SoundClip.Rate) * SoundClip.Channels];
            Array.Fill(buffer, float.NaN);
            _fill!(buffer);
            return buffer;
        }
    }

    private readonly Clock _clock = new();
    private readonly List<FakeOutput> _outputs = [];
    private FakeOutput Output => _outputs[^1];

    private async Task<SoundPlayerViewModel> Load(byte[] bytes, Func<FakeOutput>? create = null)
    {
        var player = new SoundPlayerViewModel(new SoundOptions
        {
            Volume = 1,
            Output = () =>
            {
                var output = create?.Invoke() ?? new FakeOutput();
                _outputs.Add(output);
                return output;
            }
        }, _clock);
        await player.LoadAsync(_ => bytes, Token);
        return player;
    }

    [Fact]
    public async Task PlaysOnlyOnRequestAppliesVolumeAndReturnsToTheStartAtTheEnd()
    {
        using var player = await Load(Wav(1));
        Assert.Equal(1, player.Duration, 3);
        Assert.Empty(_outputs);
        player.Toggle();
        Assert.Equal("Stop", player.PlayLabel);
        await player.Opening;
        Assert.All(Output.Pump(0.25), sample => Assert.Equal(0.5f, sample, 0.001f));
        player.Volume = 0.5;
        Assert.All(Output.Pump(0.25), sample => Assert.Equal(0.25f, sample, 0.001f));
        player.Tick();
        Assert.Equal(0.5, player.Position, 3);
        // The rest of the buffer after the last sample has to be silent.
        var tail = Output.Pump(1);
        Assert.Equal(0.25f, tail[0], 0.001f);
        Assert.Equal(0, tail[^1]);
        player.Tick();
        Assert.True(player.IsPlaying);
        _clock.Advance(0.3);
        Output.Pump(0.01);
        player.Tick();
        Assert.False(player.IsPlaying);
        Assert.Equal(0, player.Position);
        await player.Closing;
        Assert.True(Output.Disposed);
        Assert.Equal("", player.Message);
    }

    [Fact]
    public async Task SeeksWhileStoppedAndPlayingAndStopRewinds()
    {
        using var player = await Load(Wav(1));
        player.Position = 0.75;
        player.Toggle();
        await player.Opening;
        Assert.Equal(0.25, Output.Pump(1).Count(s => s != 0) / 2.0 / SoundClip.Rate, 3);
        player.Tick();
        // Seeking back after the last sample keeps the sound going.
        player.Position = 0.5;
        Assert.Equal(0.5, Output.Pump(1).Count(s => s != 0) / 2.0 / SoundClip.Rate, 3);
        player.Position = double.NaN;
        player.Position = 99;
        Assert.Equal(1, player.Position, 3);
        player.Position = 0.2;
        player.Toggle();
        Assert.Equal(0, player.Position);
        Assert.All(Output.Pump(0.1), sample => Assert.Equal(0, sample));
    }

    [Fact]
    public async Task LostDeviceStopsAndKeepsThePosition()
    {
        using var player = await Load(Wav(2));
        player.Toggle();
        await player.Opening;
        Output.Pump(0.5);
        player.Tick();
        _clock.Advance(0.9);
        player.Tick();
        Assert.True(player.IsPlaying);
        _clock.Advance(0.2);
        player.Tick();
        Assert.False(player.IsPlaying);
        Assert.Contains("output stopped", player.Message);
        Assert.Equal(0.5, player.Position, 3);
        player.Toggle();
        await player.Opening;
        Assert.Equal(2, _outputs.Count);
        Assert.Equal("", player.Message);
        Output.Pump(0.25);
        player.Tick();
        Assert.Equal(0.75, player.Position, 3);
    }

    [Fact]
    public async Task UnavailableDeviceIsReportedAndPlayingAgainWorks()
    {
        bool broken = true;
        using var player = await Load(Wav(1), () => new FakeOutput { Error = broken ? new InvalidOperationException("no device") : null });
        player.Toggle();
        await player.Opening;
        Assert.False(player.IsPlaying);
        Assert.Contains("no device", player.Message);
        Assert.True(Output.Disposed);
        broken = false;
        player.Toggle();
        await player.Opening;
        Assert.True(player.IsPlaying);
    }

    [Fact]
    public async Task RapidSwitchingReleasesEveryDeviceAndStaysSilentAfterwards()
    {
        using var gate = new ManualResetEventSlim();
        var player = await Load(Wav(1), () =>
        {
            gate.Wait(Token);
            return new FakeOutput();
        });
        var openings = new List<Task>();
        for (int i = 0; i < 20; i++)
        {
            player.Toggle();
            openings.Add(player.Opening);
            player.Toggle();
        }
        player.Toggle();
        openings.Add(player.Opening);
        gate.Set();
        await Task.WhenAll(openings);
        player.Dispose();
        await player.Closing;
        Assert.NotEmpty(_outputs);
        Assert.All(_outputs, output =>
        {
            Assert.True(output.Disposed);
            Assert.All(output.Pump(0.01), sample => Assert.Equal(0, sample));
        });
        player.Toggle();
        Assert.False(player.IsPlaying);
    }

    [Fact]
    public async Task DecodesMp3AndIgnoresAFalseLength()
    {
        using var player = await Load(Mp3);
        Assert.InRange(player.Duration, 0.2, 0.35);
        player.Toggle();
        await player.Opening;
        Assert.InRange(Output.Pump(0.2).Max(), 0.2f, 0.5f);
        using var oversized = await Load(Wav(0.5, rate: 22_050, declared: 0x7ffffff0));
        Assert.Equal(0.5, oversized.Duration, 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5000)]
    public async Task UndecodableSoundFailsToLoad(int size)
    {
        var bytes = new byte[size];
        new Random(1).NextBytes(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(() => Load(bytes));
    }

    [Fact]
    public async Task CanceledLoadLeavesNothingToPlay()
    {
        using var cancel = new CancellationTokenSource();
        using var player = new SoundPlayerViewModel(new SoundOptions { Output = () => new FakeOutput() }, _clock);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => player.LoadAsync(_ =>
        {
            cancel.Cancel();
            return Wav(1);
        }, cancel.Token));
        Assert.False(player.CanPlay);
    }

    [Fact]
    public async Task OnlyOneSoundPlaysAtATime()
    {
        var options = new SoundOptions { Output = () => new FakeOutput() };
        using var first = new SoundPlayerViewModel(options, _clock);
        using var second = new SoundPlayerViewModel(options, _clock);
        await first.LoadAsync(_ => Wav(1), Token);
        await second.LoadAsync(_ => Wav(1), Token);
        first.Play();
        second.Play();
        Assert.False(first.IsPlaying);
        Assert.True(second.IsPlaying);
        // Stopping a sound that was already replaced leaves the other one alone.
        first.Stop();
        second.Stop();
        first.Play();
        Assert.True(first.IsPlaying);
    }

    private (EntryFormViewModel Form, FieldSoundViewModel Sound, Func<string, FieldViewModel> Field) OpenSaber()
    {
        void Pack(string name, double seconds)
        {
            using var zip = ZipFile.Open(Path.Combine(_dir, name), ZipArchiveMode.Create);
            using var output = zip.CreateEntry("sound/on.wav").Open();
            output.Write(Wav(seconds));
        }
        Pack("a.pk3", 0.1);
        Pack("z.pk3", 0.3);
        string saber = Path.Combine(_dir, "a.sab");
        File.WriteAllText(saber, "hilt\n{\n soundOn sound/on.mp3\n soundLoop sound/gone.wav\n soundOff sound/bad.wav\n}\n");
        Directory.CreateDirectory(Path.Combine(_dir, "sound"));
        File.WriteAllBytes(Path.Combine(_dir, "sound", "bad.wav"), new byte[2000]);
        var profile = TestApp.LoadLoose(saber, Path.Combine(_dir, "sound", "bad.wav"));
        foreach (string pk3 in new[] { "a.pk3", "z.pk3" }) new FileService().LoadPk3(profile, Path.Combine(_dir, pk3));
        var file = profile.Files.Single(f => f.Extension == ".sab");
        var form = TestApp.CreateForm(profile, file, file.Document.Tokens.OfType<Models.Fa.FaBlockToken>().Single());
        var sound = new FieldSoundViewModel(profile, new SoundOptions
        {
            Output = () =>
            {
                var output = new FakeOutput();
                _outputs.Add(output);
                return output;
            }
        }, _clock);
        return (form, sound, key => form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key));
    }

    [Fact]
    public async Task FieldPlaysTheWinnerNamesItAndStaysUnchanged()
    {
        var (form, sound, field) = OpenSaber();
        var on = field("soundOn");
        Assert.True(on.IsSound);
        Assert.False(field("name").IsSound);
        await sound.ToggleAsync(on, Assert.Single(form.ReferencesIn(on)));
        Assert.Equal("sound/on.wav · z.pk3", on.SoundNote);
        Assert.Equal("Stop", on.PlayLabel);
        await Until(() => _outputs.Count == 1);
        Assert.Equal(0.3, await PlayedSeconds(), 2);
        await sound.ToggleAsync(on, Assert.Single(form.ReferencesIn(on)));
        Assert.False(sound.IsActive);
        Assert.Equal("Play", on.PlayLabel);
        Assert.Equal("sound/on.wav · z.pk3", on.SoundNote);
        Assert.False(on.IsDirty);
        Assert.Equal("sound/on.mp3", on.Value);

        // The sound belongs to the text it was started with.
        await sound.ToggleAsync(on, Assert.Single(form.ReferencesIn(on)));
        on.Value = "sound/other";
        Assert.False(sound.IsActive);
        Assert.Equal("", on.SoundNote);
    }

    private async Task<double> PlayedSeconds()
    {
        for (int i = 0; ; i++)
        {
            try { return Output.Pump(1).Count(s => s != 0) / 2.0 / SoundClip.Rate; }
            catch (NullReferenceException) when (i < 100) { await Task.Delay(10, Token); }
        }
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); i++) await Task.Delay(10, Token);
        Assert.True(done());
    }

    [Fact]
    public async Task FieldReportsMissingAndBrokenSoundsAndClearsTheLastNote()
    {
        var (form, sound, field) = OpenSaber();
        await sound.ToggleAsync(field("soundLoop"), Assert.Single(form.ReferencesIn(field("soundLoop"))));
        Assert.Contains("'sound/gone.wav' was not found", field("soundLoop").SoundNote);
        Assert.False(sound.IsActive);
        await sound.ToggleAsync(field("soundOff"), Assert.Single(form.ReferencesIn(field("soundOff"))));
        Assert.Contains("Cannot play this sound", field("soundOff").SoundNote);
        Assert.Equal("", field("soundLoop").SoundNote);
        Assert.Empty(_outputs);
        Assert.False(field("soundOff").IsSoundActive);
    }

    [Fact]
    public async Task SwitchingFieldsWhileLoadingPlaysOnlyTheLastOne()
    {
        var (form, sound, field) = OpenSaber();
        var on = field("soundOn");
        var reference = Assert.Single(form.ReferencesIn(on));
        var stale = new[] { "soundLoop", "soundOff" }.Select(key => sound.ToggleAsync(field(key), reference)).ToArray();
        await sound.ToggleAsync(on, reference);
        await Task.WhenAll(stale);
        Assert.True(on.IsSoundActive);
        Assert.Equal("", field("soundLoop").SoundNote + field("soundOff").SoundNote);
        await Until(() => _outputs.Count == 1);
        sound.Stop();
        Assert.False(on.IsSoundActive);
    }

    [Fact]
    public async Task InspectorReadsTheSelectedCopyTheExactMemberAndTheStagedReplacement()
    {
        string Pack(string name, params byte[][] members)
        {
            string path = Path.Combine(_dir, name);
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var member in members)
            {
                using var output = zip.CreateEntry("sound/a.wav").Open();
                output.Write(member);
            }
            return path;
        }
        var profile = new GameProfile(new ProfileSettings());
        string low = Pack("a.pk3", Wav(0.1), Wav(0.2));
        string high = Pack("z.pk3", Wav(0.3));
        foreach (var path in new[] { low, high }) new FileService().LoadPk3(profile, path);
        var browser = new AssetBrowserViewModel(profile);
        await browser.LoadAsync(Token);
        async Task<double> Length(AssetRow row)
        {
            browser.Selected = row;
            using var asset = browser.Inspect();
            Assert.True(asset.SupportsSound);
            using var sounds = new SoundComparisonViewModel(asset.SoundCopies, asset.Sounds, _clock);
            await sounds.Loading;
            return sounds.Player.Duration;
        }
        var rows = browser.Rows.ToArray();
        Assert.Equal(0.1, await Length(rows.Single(r => r.Member.Source == low && r.Member.Index == 0)), 3);
        Assert.Equal(0.2, await Length(rows.Single(r => r.Member.Source == low && r.Member.Index == 1)), 3);
        var winner = rows.Single(r => r.Member.Source == high);
        Assert.Equal(0.3, await Length(winner), 3);
        string replacement = Path.Combine(_dir, "new.wav");
        File.WriteAllBytes(replacement, Wav(0.4));
        browser.Selected = winner;
        await browser.ReplaceAsync(replacement, Token);
        Assert.Equal(0.4, await Length(winner), 3);

        string[] Labels()
        {
            using var asset = browser.Inspect();
            return asset.SoundCopies.Select(c => c.Label).ToArray();
        }
        Assert.Equal(["Winner, staged · z.pk3 · #1", "Winner, original · z.pk3 · #1", "Ambiguous · a.pk3 · #2",
            "Ambiguous · a.pk3 · #1"], Labels());
        // From a shadowed copy the staged winner is still a choice, but cannot be discarded there.
        browser.Selected = rows.Single(r => r.Member.Source == low && r.Member.Index == 0);
        using var shadowed = browser.Inspect();
        Assert.Equal("Ambiguous · a.pk3 · #1", shadowed.SoundCopies[0].Label);
        Assert.Contains(shadowed.SoundCopies, c => c.Label.StartsWith("Winner, staged"));
        Assert.DoesNotContain(shadowed.SoundCopies, c => c.Discardable);

        // Discarding keeps a staged rename.
        browser.Selected = winner;
        browser.RenameOrMove("sound/b.wav");
        Assert.Equal(["Staged · z.pk3 · #1", "Original · z.pk3 · #1"], Labels());
        using var renamed = browser.Inspect();
        renamed.DiscardReplacement();
        Assert.Equal("sound/b.wav", winner.GamePath);
        Assert.Null(winner.Change!.Payload);
        Assert.Equal(0.3, await Length(winner), 3);
        Assert.Throws<InvalidOperationException>(renamed.DiscardReplacement);
        browser.UndoAsset();
        Assert.Equal(0.4, await Length(winner), 3);
    }

    private SoundComparisonViewModel Compare(params (string Label, Func<byte[]> Read)[] copies) =>
        new(copies.Select(c => new SoundCopy(c.Label, "", _ => c.Read())).ToArray(), new SoundOptions
        {
            Volume = 1,
            Output = () =>
            {
                var output = new FakeOutput();
                _outputs.Add(output);
                return output;
            }
        }, _clock);

    [Fact]
    public async Task SwitchingCopiesKeepsTheTimeVolumeAndDevice()
    {
        int reads = 0;
        // Each tenth of a second has its own level, so the samples tell the time.
        byte[] Steps(int sign)
        {
            reads++;
            var data = Wav(1);
            for (int i = 0; i < 48_000; i++)
                BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(44 + i * 2), (short)(sign * 3000 * (1 + i / 4800)));
            return data;
        }
        using var sounds = Compare(("a", () => Steps(1)), ("b", () => Steps(-1)));
        await sounds.Loading;
        var player = sounds.Player;
        player.Volume = 0.5;
        player.Toggle();
        await player.Opening;
        Output.Pump(0.35);
        foreach (int sign in new[] { -1, 1, -1 })
        {
            sounds.Selected = sounds.Copies[sign < 0 ? 1 : 0];
            await sounds.Loading;
            double time = player.Position;
            int step = 1 + (int)(time * 10);
            Assert.Equal(sign * step * 3000 / 32768f * 0.5f, Output.Pump(0.1)[0], 0.001f);
            player.Tick();
            Assert.Equal(time + 0.1, player.Position, 3);
        }
        Assert.True(player.IsPlaying);
        Assert.Single(_outputs);
        // Switching back uses the copy that is still decoded.
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task ShorterCopyStopsAtItsEndAndSwitchingWorksAfterTheEnd()
    {
        using var sounds = Compare(("long", () => Wav(1)), ("short", () => Wav(0.3)));
        await sounds.Loading;
        var player = sounds.Player;
        player.Toggle();
        await player.Opening;
        Output.Pump(0.5);
        sounds.Selected = sounds.Copies[1];
        await sounds.Loading;
        Assert.False(player.IsPlaying);
        Assert.Contains("ends at 0:00.3", player.Message);
        Assert.Equal(0.3, player.Position, 3);
        player.Toggle();
        await player.Opening;
        Assert.Equal("", player.Message);
        // The short copy runs out and the long one goes on from there.
        Output.Pump(0.3);
        Output.Pump(0.01);
        player.Tick();
        Assert.True(player.IsPlaying);
        sounds.Selected = sounds.Copies[0];
        await sounds.Loading;
        _clock.Advance(0.3);
        Assert.Equal(0.7, Output.Pump(1).Count(s => s != 0) / 2.0 / SoundClip.Rate, 2);
        player.Tick();
        Assert.True(player.IsPlaying);
        // While stopped, only the choice changes.
        player.Toggle();
        sounds.Selected = sounds.Copies[1];
        await sounds.Loading;
        Assert.False(player.IsPlaying);
        Assert.Equal(0.3, player.Duration, 3);
    }

    [Fact]
    public async Task BrokenCopyExplainsItselfAndRapidSwitchingEndsOnTheLastChoice()
    {
        using var sounds = Compare(("good", () => Wav(1)), ("broken", () => new byte[500]), ("other", () => Wav(0.5)));
        await sounds.Loading;
        sounds.Player.Toggle();
        sounds.Selected = sounds.Copies[1];
        await sounds.Loading;
        Assert.Contains("Cannot play broken", sounds.Player.Message);
        Assert.False(sounds.Player.CanPlay || sounds.Player.IsPlaying);
        var loads = new List<Task>();
        for (int i = 0; i < 20; i++)
        {
            sounds.Selected = sounds.Copies[i % 3];
            loads.Add(sounds.Loading);
        }
        sounds.Selected = sounds.Copies[2];
        await Task.WhenAll(loads.Append(sounds.Loading));
        Assert.Equal(0.5, sounds.Player.Duration, 3);
        Assert.Equal("", sounds.Player.Message);
        sounds.Remove(sounds.Copies[2], sounds.Copies[0]);
        await sounds.Loading;
        Assert.Equal(1, sounds.Player.Duration, 3);
        Assert.Equal(["good", "broken"], sounds.Copies.Select(c => c.Label));
    }
}
