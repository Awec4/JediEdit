using System.Runtime.InteropServices;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class SoundConversionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static float[] Sine(double hertz, int rate, int frames) =>
        [.. Enumerable.Range(0, frames).Select(i => (float)(0.5 * Math.Sin(2 * Math.PI * hertz * i / rate)))];

    private static byte[] Tone(int rate, int channels, double seconds = 1, double hertz = 1_000)
    {
        var tone = Sine(hertz, rate, (int)(rate * seconds));
        return SoundSamplesTests.Wav(rate, channels, 16,
            SoundSamplesTests.Pcm16([.. tone.SelectMany(s => Enumerable.Repeat((short)(s * 32_768), channels))]));
    }

    private static List<float> Resample(float[] input, int from, int to, int block)
    {
        var resampler = new SoundResampler(from, to, 1);
        var output = new List<float>();
        foreach (var part in input.Chunk(block)) resampler.Add(part, output);
        resampler.Finish(output);
        return output;
    }

    [Theory]
    [InlineData(48_000, 44_100)]
    [InlineData(44_100, 22_050)]
    [InlineData(11_025, 44_100)]
    [InlineData(22_050, 44_100)]
    public void ResamplingKeepsToneLengthAndPhase(int from, int to)
    {
        var output = Resample(Sine(1_000, from, from * 3), from, to, 5_000);
        Assert.Equal(to * 3, output.Count);
        var expected = Sine(1_000, to, to * 3);
        // The edges differ, because the sound starts and ends there.
        for (int i = 500; i < output.Count - 500; i++) Assert.Equal(expected[i], output[i], 0.001f);
        Assert.Equal(output, Resample(Sine(1_000, from, from * 3), from, to, 777));
    }

    [Fact]
    public void ResamplingRemovesWhatTheNewRateCannotHold()
    {
        var output = Resample(Sine(15_000, 44_100, 44_100), 44_100, 22_050, 4_096);
        Assert.InRange(output.Skip(200).SkipLast(200).Max(Math.Abs), 0, 0.0005f);
    }

    [Theory]
    [InlineData("sound/a.wav", 48_000, 2, 44_100, 1)]
    [InlineData("sound/a.wav", 22_050, 1, 22_050, 1)]
    [InlineData("sound/a.wav", 8_000, 1, 22_050, 1)]
    [InlineData("music/a.wav", 44_100, 1, 22_050, 2)]
    public void WavFollowsThePresetOfItsDestination(string path, int rate, int channels, int newRate, int newChannels)
    {
        var result = SoundConversion.Convert(Tone(rate, channels), path, 0, Token);
        Assert.Equal((newRate, newChannels), SoundSamples.ReadFormat(result.Bytes));
        Assert.Null(AssetFormatCheck.Check(path, result.Bytes));
        Assert.Equal(44 + newRate * newChannels * 2, result.Bytes.Length);
        Assert.Equal(1, result.After.Duration.TotalSeconds, 3);
        Assert.InRange(result.After.Rms / result.Before.Rms, 0.995, 1.005);
        Assert.Equal(rate != newRate, result.Changes.Any(c => c.StartsWith("Resampled")));
        Assert.Equal(channels > newChannels, result.Changes.Any(c => c.Contains("mixed down")));
        Assert.Equal(channels < newChannels, result.Changes.Any(c => c.Contains("both stereo")));
    }

    [Fact]
    public void UnchangedWavSamplesStayExact()
    {
        var source = SoundSamplesTests.Wav(22_050, 1, 16, SoundSamplesTests.Pcm16(0, 1, -1, 32_767, -32_768, 12_345));
        var result = SoundConversion.Convert(source, "sound/a.wav", 0, Token);
        Assert.Equal(source[^12..], result.Bytes[^12..]);
        Assert.Empty(result.Changes);
    }

    [Fact]
    public void Mp3ToWavReportsThatNothingIsRestored()
    {
        var result = SoundConversion.Convert(SoundSamplesTests.VariableMp3, "sound/a.wav", 0, Token);
        Assert.Equal(11_025, result.After.Frames);
        Assert.Contains(result.Changes, c => c.Contains("does not restore"));
        Assert.Contains(result.Changes, c => c.Contains("mixed down"));
    }

    [Theory]
    [InlineData("sound/a.mp3", 48_000, 1, 128, 1)]
    [InlineData("sound/a.mp3", 11_025, 2, 192, 2)]
    [InlineData("music/a.mp3", 22_050, 1, 320, 2)]
    public void Mp3KeepsLengthAndLevel(string path, int rate, int channels, int kilobits, int newChannels)
    {
        if (!OperatingSystem.IsWindows() && !NativeLibrary.TryLoad("libmp3lame.so.0", out _)) Assert.Skip("LAME is not installed.");
        var result = SoundConversion.Convert(Tone(rate, channels, 2), path, kilobits, Token);
        Assert.Equal((44_100, newChannels), SoundSamples.ReadFormat(result.Bytes));
        Assert.Equal(88_200, result.After.Frames);
        Assert.InRange(result.After.Rms / result.Before.Rms, 0.99, 1.01);
        Assert.Contains($"{kilobits} kbit/s", SoundSamples.Describe(result.Bytes));
        Assert.Null(AssetFormatCheck.Check(path, result.Bytes));
    }

    [Fact]
    public void UnusableInputIsRejected()
    {
        foreach (var bytes in new byte[][] { [], [1, 2, 3], new byte[5_000], Tone(22_050, 1, 0), Tone(22_050, 6, 0.1) })
            Assert.Throws<InvalidDataException>(() => SoundConversion.Convert(bytes, "sound/a.wav", 0, Token));
        // An encoder that stops early gives a file with the wrong length.
        Assert.ThrowsAny<Exception>(() => SoundConversion.Convert(Tone(22_050, 1), "sound/a.mp3", 128, Token, (_, _) => new MemoryStream()));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => SoundConversion.Convert(Tone(22_050, 1), "sound/a.wav", 0, canceled.Token));
    }

    [Fact]
    public async Task MissingEncoderLeavesWavUsable()
    {
        using var review = new SoundConversionViewModel("sound/a.wav", true, _ => Tone(44_100, 2), path => path,
            (_, _) => throw new InvalidOperationException("The MP3 encoder LAME is not available."));
        await review.Running;
        Assert.Equal("sound/a.mp3", review.Destination);
        Assert.False(review.CanStage);
        Assert.Contains("LAME", review.Status);
        review.FormatIndex = 0;
        await review.Running;
        Assert.True(review.CanStage);
        Assert.Equal("sound/a.wav", review.Destination);
    }

    [Fact]
    public async Task OnlyTheLatestChoiceIsShown()
    {
        var gate = new ManualResetEventSlim();
        int reads = 0;
        using var review = new SoundConversionViewModel("sound/a.mp3", true, token =>
        {
            if (Interlocked.Increment(ref reads) == 1) gate.Wait(token);
            return Tone(44_100, 1);
        }, path => path == "sound/a.mp3" ? throw new InvalidDataException("taken") : path);
        var first = review.Running;
        review.FormatIndex = 1;
        await review.Running;
        gate.Set();
        await first;
        Assert.Equal("taken", review.Status);
        Assert.False(review.CanStage);
    }
}
