using System.Buffers.Binary;
using JediEdit.Services.Audio;

namespace JediEdit.Tests;

public sealed class SoundSamplesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // 11,025 stereo frames encoded for this test with LAME at a variable bitrate. The left channel
    // holds a tone with noise in its second half and the right one is silent. RMS before encoding 0.1979.
    internal static readonly byte[] VariableMp3 = Convert.FromBase64String(
        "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" +
        "CN0ReIGEVk4xUUXou0xPUwYyCeub9ZQrNk5ogQaMaXolWJlM0Xju7/dhnOEss+vZ0zVug6FQg/AHM4YJHCD5oJLUFM34b6EaGRGaeDvrUM612y" +
        "P0N3gpGWZJ8bufikIv53zc36mSZs9//k2s+z93ILl3Ny11kaJRaDfOcSeGJ2G7sZZKCwIIOo/DmRDIuQQcYBtwCoVG9ScUqmsPNceaMEGIIgVh" +
        "0LkedNI0cufHm49mlN0T6f+YhKqI2+pbmKqUNugjvisGCpygt5mNV5ouFAgY5rtHFv/4FBvFzqb/BfKDcwMrlEInApB5BlBY//tgRPeA89NAWf" +
        "sMG0IAAA0gAAABD5DVZ+yYcYgAADSAAAAEBFCYJiEIAgABfZggCZhsQZjYDn+DAEQ1NfYuNw7U/zCsBDCIHTWE9zFRrv8DBAXAWBA5ABwKwbPh" +
        "0we6BlxjgZwXoGPiJw+YQGGuLMBoORXRJQBQd5cHeMiOaLOAwmKACQOASOgAQcFv/zYmSYJ8vigRaBCo6gFgSFgRKH5ADIaozBaFBD5IGLOKYc" +
        "UI6IOQz+YmBbL13LpHEBODOjklwjUUCa/6nI4uk0WXQNy8iOUZiehyifIqMqUBPI5Jc/+ZKc4ilMWLJeXSTPkCLIrw5RNlAmSaEIRZpOFMvGP/" +
        "/MC6//twROyA88tI2vnmHMIAAA0gAAABDujZcfT0ACgAADSCgAAE3///8V4covkpTEFNRTMuMTAwVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVf/7YET+gAeHdlb+dqGA" +
        "AAANIMAAAAAAAaQcAAAgAAA0g4AABFVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVQ" +
        "==");

    /// <summary>A WAV file with the given sample data. <paramref name="extra"/> goes before the data chunk.</summary>
    internal static byte[] Wav(int rate, int channels, int bits, byte[] data, int tag = 1, byte[]? extra = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + data.Length + (extra?.Length ?? 0));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)tag);
        writer.Write((short)channels);
        writer.Write(rate);
        writer.Write(rate * channels * bits / 8);
        writer.Write((short)(channels * bits / 8));
        writer.Write((short)bits);
        writer.Write(extra ?? []);
        writer.Write("data"u8);
        writer.Write(data.Length);
        writer.Write(data);
        return stream.ToArray();
    }

    internal static byte[] Pcm16(params short[] samples)
    {
        var data = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), samples[i]);
        return data;
    }

    private static float[] ReadAll(SoundSamples samples, int block)
    {
        var all = new List<float>();
        var buffer = new float[block];
        for (int count; (count = samples.Read(buffer, Token)) > 0;) all.AddRange(buffer.AsSpan(0, count));
        return all.ToArray();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(4096)]
    public void KeepsTheFormatAndExactSamplesForAnyBlockSize(int frames)
    {
        short[] source = [16384, -8192, 0, 1, -32768, 32767, 100, -100, 5, 6];
        // An odd chunk before the data is padded to an even size.
        using var samples = SoundSamples.Open(Wav(22_050, 2, 16, Pcm16(source), extra: [.. "note"u8, 3, 0, 0, 0, 1, 2, 3, 0]), Token);
        Assert.Equal((22_050, 2), (samples.Rate, samples.Channels));
        // The odd sample at the end of the buffer stays unused.
        Assert.Equal(source.Select(s => s / 32768f), ReadAll(samples, frames * 2 + 1));
        Assert.Equal(5, samples.Frames);
        Assert.Equal(0, samples.Read(new float[2], Token));
        Assert.Throws<ArgumentException>(() => samples.Read(new float[1], Token));
    }

    [Fact]
    public void MeasuresKnownLevelsAndSilence()
    {
        var square = SoundMeasurement.Read(Wav(44_100, 1, 16, Pcm16(Enumerable.Range(0, 44_100)
            .Select(i => (short)(i % 2 == 0 ? 16384 : -16384)).ToArray())), Token);
        Assert.Equal(new SoundMeasurement(44_100, 1, 44_100, 0.5, 0.5), square);
        Assert.Equal(TimeSpan.FromSeconds(1), square.Duration);
        Assert.Equal(-6.02, SoundLevels.Decibels(square.Peak)!.Value, 2);

        // One full-scale sample in four, which only the negative side reaches.
        var peak = SoundMeasurement.Read(Wav(11_025, 2, 16, Pcm16(-32768, 0, 0, 0)), Token);
        Assert.Equal((1.0, 0.5, 2L), (peak.Peak, peak.Rms, peak.Frames));
        Assert.Equal(0, SoundLevels.Decibels(peak.Peak));

        var silence = SoundMeasurement.Read(Wav(44_100, 1, 16, new byte[2000]), Token);
        Assert.Equal((0.0, 0.0, 1000L), (silence.Peak, silence.Rms, silence.Frames));
        Assert.Null(SoundLevels.Decibels(silence.Rms));
        Assert.Equal(0, new SoundLevels().Rms);
    }

    [Fact]
    public void DecodesOtherSampleTypes()
    {
        // The decoder centers 8-bit samples on 127.5 instead of 128.
        Assert.Equal(0.5, SoundMeasurement.Read(Wav(11_025, 1, 8, [192, 64, 192]), Token).Rms, 0.005);
        Assert.Equal(0.5, SoundMeasurement.Read(Wav(48_000, 1, 24, [0, 0, 0x40, 0, 0, 0xc0]), Token).Rms, 5);
        byte[] Floats(params float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
        Assert.Equal(1.5, SoundMeasurement.Read(Wav(48_000, 1, 32, Floats(1.5f, 0), tag: 3), Token).Peak);
        Assert.Contains("not numbers", Assert.Throws<InvalidDataException>(() =>
            SoundMeasurement.Read(Wav(48_000, 1, 32, Floats(0, float.NaN), tag: 3), Token)).Message);
    }

    [Fact]
    public void MeasuresVariableBitrateMp3()
    {
        var found = SoundMeasurement.Read(VariableMp3, Token);
        Assert.Equal((44_100, 2, 11_025L), (found.Rate, found.Channels, found.Frames));
        Assert.Equal(0.1979, found.Rms, 0.005);
        Assert.InRange(found.Peak, 0.45, 0.6);

        // A tag in front of the audio, with bytes that look like a frame header.
        byte[] tag = [.. "ID3"u8, 3, 0, 0, 0, 0, 0, 20, .. new byte[8], 0xff, 0xfb, 0x90, 0x00, .. new byte[8]];
        Assert.Equal(found, SoundMeasurement.Read([.. tag, .. VariableMp3], Token));
        // The same bytes without a tag are skipped, because no frame follows them.
        Assert.Equal((44_100, 2), SoundSamples.ReadFormat([.. tag[10..], .. VariableMp3]));
        var mono = SoundMeasurement.Read(SoundPlayerTests.Mp3, Token);
        Assert.Equal((44_100, 1), (mono.Rate, mono.Channels));
    }

    [Fact]
    public void DecodesShortMp3WithATagAtTheEnd()
    {
        var plain = SoundMeasurement.Read(SoundPlayerTests.Mp3, Token);
        byte[] tagged = [.. SoundPlayerTests.Mp3, .. "TAG"u8, .. new byte[125]];
        Assert.Equal(plain, SoundMeasurement.Read(tagged, Token));
        using var clip = SoundClip.Open(tagged, Token);
        Assert.Equal(plain.Duration.TotalSeconds, (double)clip.Frames / SoundClip.Rate, 3);
    }

    [Fact]
    public void CountsOnlyWhatDamagedFilesDecode()
    {
        int whole = (int)SoundMeasurement.Read(VariableMp3, Token).Frames;
        var cut = SoundMeasurement.Read(VariableMp3[..(VariableMp3.Length / 2)], Token);
        Assert.InRange(cut.Frames, 1152, whole - 1152);
        var damaged = VariableMp3.ToArray();
        damaged.AsSpan(damaged.Length / 2, 300).Fill(0x55);
        Assert.InRange(SoundMeasurement.Read(damaged, Token).Frames, 1152, whole);

        byte[] wav = Wav(44_100, 1, 16, Pcm16(1, 2, 3, 4));
        foreach (uint declared in new uint[] { 800, 0x7ffffff0, uint.MaxValue })
        {
            BinaryPrimitives.WriteUInt32LittleEndian(wav.AsSpan(40), declared);
            Assert.Equal(4, SoundMeasurement.Read(wav, Token).Frames);
        }
    }

    [Fact]
    public void RejectsWhatIsNotASound()
    {
        var random = new byte[5000];
        new Random(1).NextBytes(random);
        byte[] wav = Wav(44_100, 1, 16, Pcm16(1, 2));
        foreach (byte[] bytes in new[] { [], new byte[3], random, wav[..30], [.. "ID3"u8, 3, 0, 0, 0x7f, 0x7f, 0x7f, 0x7f],
            [.. "ID3"u8, 3, 0, 0, 0xff, 0xff, 0xff, 0xff, 0, 0, 0, 0],
            Wav(0, 1, 16, Pcm16(1)), Wav(-5, 1, 16, Pcm16(1)), Wav(44_100, 0, 16, Pcm16(1)), Wav(44_100, 500, 16, Pcm16(1)) })
            Assert.Throws<InvalidDataException>(() => SoundMeasurement.Read(bytes, Token));
    }

    private sealed class FailingStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            Position >= 100 ? throw new IOException("Disk error.") : base.Read(buffer, offset, Math.Min(count, 100));
        public override bool CanSeek => false;
    }

    [Fact]
    public void SourceFailuresLimitsAndCancellationAreReported()
    {
        Assert.Equal("Disk error.", Assert.Throws<IOException>(() =>
            SoundSamples.Open(new FailingStream(VariableMp3), int.MaxValue, Token)).Message);
        Assert.Throws<InvalidDataException>(() =>
            SoundSamples.Open(new MemoryStream(VariableMp3), VariableMp3.Length - 1, Token));
        using var samples = SoundSamples.Open(new MemoryStream(VariableMp3), VariableMp3.Length, Token);
        using var cancel = new CancellationTokenSource();
        Assert.True(samples.Read(new float[2000], cancel.Token) > 0);
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => samples.Read(new float[2000], cancel.Token));
        Assert.Throws<OperationCanceledException>(() => SoundMeasurement.Read(VariableMp3, cancel.Token));
    }
}
