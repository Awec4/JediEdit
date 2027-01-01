using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class SoundWaveformTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static byte[] Mono(params short[] samples) => SoundSamplesTests.Wav(1_000, 1, 16, SoundSamplesTests.Pcm16(samples));
    private static SoundCopy Copy(byte[] bytes) => new("a.wav", "a.wav", _ => bytes);

    private static async Task<(SoundComparisonViewModel Sounds, SoundWaveformViewModel Waveform)> Open(params SoundCopy[] copies)
    {
        var sounds = new SoundComparisonViewModel(copies, new()
        {
            Output = () => throw new InvalidOperationException("Analysis must not open a device.")
        });
        var waveform = new SoundWaveformViewModel(sounds);
        await waveform.Loading;
        await sounds.Loading;
        return (sounds, waveform);
    }

    [Fact]
    public void OutlineKeepsKnownPeaksOfEveryChannel()
    {
        var waveform = SoundWaveform.Read(SoundSamplesTests.Wav(8_000, 2, 16,
            SoundSamplesTests.Pcm16(0, 0, 16384, -8192, 0, 0, -32768, 100)), Token);
        Assert.Equal((4, 1), (waveform.Frames, waveform.FramesPerBucket));
        Assert.Equal((-0.25f, 0.5f), waveform.Range(1, 2));
        Assert.Equal((0f, 0f), waveform.Range(2, 3));
        Assert.Equal((-1f, 0.5f), waveform.Range(0, 4));
        Assert.Equal((-1f, 100 / 32768f), waveform.Range(3, 99));
        Assert.Equal(1, waveform.Measurement.Peak);
    }

    [Fact]
    public void LongSoundMergesBucketsWithoutLosingPeaks()
    {
        const int frames = SoundWaveform.MaxBuckets * 3 + 5;
        var samples = new short[frames];
        samples[300_001] = 16384;
        samples[^1] = -32768;
        var waveform = SoundWaveform.Read(Mono(samples), Token);
        Assert.Equal((frames, 4), (waveform.Frames, waveform.FramesPerBucket));
        Assert.Equal((0f, 0.5f), waveform.Range(300_001, 300_002));
        Assert.Equal((0f, 0f), waveform.Range(300_004, 300_008));
        Assert.Equal((-1f, -1f), waveform.Range(frames - 1, frames));
    }

    [Theory]
    [InlineData(0, 4, 4, 1)]
    [InlineData(1, 3, 2, 0.5)]
    [InlineData(2, 3, 1, 0.25)]
    [InlineData(3, 99, 1, 1)]
    [InlineData(2, 2, 0, 0)]
    public void RangeMeasurementExcludesItsEnd(long start, long end, long frames, double peak)
    {
        var found = SoundMeasurement.Read(Mono(0, 16384, 8192, -32768), Token, start, end);
        Assert.Equal((frames, peak), (found.Frames, found.Peak));
    }

    [Fact]
    public void RangeMeasurementCrossesDecoderBlocks()
    {
        var samples = new short[50_000];
        samples[16_383] = 8192;
        samples[40_000] = 16384;
        byte[] wav = Mono(samples);
        Assert.Equal(0.25, SoundMeasurement.Read(wav, Token, 16_383, 40_000).Peak);
        Assert.Equal(0.5, SoundMeasurement.Read(wav, Token, 16_384, 40_001).Peak);
        Assert.Equal(0, SoundMeasurement.Read(wav, Token, 16_384, 40_000).Peak);
    }

    [Fact]
    public void DescribesEncodingAndBitrate()
    {
        Assert.Equal("16-bit PCM WAV · 1,411.2 kbit/s", SoundSamples.Describe(SoundSamplesTests.Wav(44_100, 2, 16, [])));
        Assert.Equal("MP3 · 32 kbit/s", SoundSamples.Describe(SoundPlayerTests.Mp3));
        Assert.Matches(@"^MP3 · about \d+ kbit/s, variable$", SoundSamples.Describe(SoundSamplesTests.VariableMp3));
    }

    [Fact]
    public async Task ShowsFormatAndMeasuresTheSelectionWithoutADevice()
    {
        var (sounds, waveform) = await Open(Copy(Mono(0, 16384, 8192, -32768)));
        using (sounds)
        using (waveform)
        {
            Assert.Equal("0:00.004 · Mono · 1,000 Hz · 16-bit PCM WAV · 16 kbit/s · Peak 0.0 dBFS · RMS -4.8 dBFS", waveform.Summary);
            waveform.Select(3, 1);
            Assert.Equal("Selection 0:00.001 to 0:00.003 · 0:00.002", waveform.SelectionText);
            await waveform.Measuring;
            Assert.Equal(0.5, waveform.Selection!.Peak);
            Assert.EndsWith("Peak -6.0 dBFS · RMS -8.1 dBFS", waveform.SelectionText);
            waveform.Select(-5, 99);
            Assert.Equal((0, 4), (waveform.SelectionStart, waveform.SelectionEnd));
            waveform.Select(0, 1);
            await waveform.Measuring;
            Assert.EndsWith("Silent", waveform.SelectionText);
            waveform.Select(2, 2);
            Assert.False(waveform.HasSelection);
            Assert.Equal("Cursor 0:00.002", waveform.SelectionText);
        }
    }

    [Fact]
    public async Task ZoomStaysInsideTheSoundAndKeepsItsCenter()
    {
        var (sounds, waveform) = await Open(Copy(Mono(new short[10_000])));
        using (sounds)
        using (waveform)
        {
            Assert.Equal((0, 10_000), (waveform.ViewStart, waveform.ViewFrames));
            Assert.False(waveform.CanZoomOut);
            waveform.Zoom(0.5, 2_500);
            Assert.Equal((1_250, 5_000), (waveform.ViewStart, waveform.ViewFrames));
            waveform.ViewStart = 9_999;
            Assert.Equal(5_000, waveform.ViewStart);
            waveform.MoveCursor(100, false);
            Assert.Equal(100, waveform.ViewStart);
            waveform.MoveCursor(6_000, true);
            Assert.Equal((100, 6_000, 1_000), (waveform.SelectionStart, waveform.SelectionEnd, waveform.ViewStart));
            waveform.ShowSelection();
            Assert.Equal((100, 5_900), (waveform.ViewStart, waveform.ViewFrames));
            for (int i = 0; i < 20; i++) waveform.ZoomIn();
            Assert.False(waveform.CanZoomIn);
            Assert.Equal(64, waveform.ViewFrames);
            for (int i = 0; i < 20; i++) waveform.ZoomOut();
            Assert.Equal((0, 10_000), (waveform.ViewStart, waveform.ViewFrames));
        }
    }

    [Fact]
    public async Task FollowsTheChosenCopyAndKeepsOnlyTheLastResult()
    {
        using var gate = new ManualResetEventSlim();
        var slow = new SoundCopy("slow", "slow", token => { gate.Wait(token); return Mono(1); });
        var (sounds, waveform) = await Open(Copy(Mono(new short[2_000])), slow, Copy(new byte[500]), Copy(Mono(5, 5, 5)));
        using (sounds)
        using (waveform)
        {
            waveform.Select(0, 1_000);
            sounds.Selected = slow;
            var replaced = waveform.Loading;
            Assert.False(waveform.HasWaveform);
            Assert.False(waveform.HasSelection);
            sounds.Selected = sounds.Copies[3];
            await waveform.Loading;
            gate.Set();
            await replaced;
            await waveform.Measuring;
            Assert.Equal(3, waveform.Frames);
            Assert.Null(waveform.Selection);
            sounds.Selected = sounds.Copies[2];
            await waveform.Loading;
            Assert.StartsWith("No waveform. ", waveform.Summary);
            Assert.Equal(0, waveform.Frames);
        }
    }
}
