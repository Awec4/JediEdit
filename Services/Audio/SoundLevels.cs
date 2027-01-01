using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace JediEdit.Services.Audio;

/// <summary>Collects the peak and RMS level of samples in one pass. Full scale is 1.</summary>
internal sealed class SoundLevels
{
    private double _squares;

    public long Samples { get; private set; }
    /// <summary>Lossy files can exceed full scale.</summary>
    public double Peak { get; private set; }
    public double Rms => Samples == 0 ? 0 : Math.Sqrt(_squares / Samples);

    internal void Add(ReadOnlySpan<float> samples)
    {
        double peak = Peak, squares = _squares;
        foreach (float sample in samples)
        {
            double value = Math.Abs((double)sample);
            if (value > peak) peak = value;
            squares += value * value;
        }
        (Peak, _squares) = (peak, squares);
        Samples += samples.Length;
    }

    /// <summary>The level in dBFS, or null for silence, which has none.</summary>
    internal static double? Decibels(double level) => level > 0 ? 20 * Math.Log10(level) : null;
}

/// <summary>What one pass over a whole sound finds. <paramref name="Frames"/> counts decoded frames.</summary>
internal sealed record SoundMeasurement(int Rate, int Channels, long Frames, double Peak, double Rms)
{
    private const int BlockSamples = 16_384;

    public TimeSpan Duration => TimeSpan.FromSeconds((double)Frames / Rate);

    /// <summary>Measures frames from <paramref name="start"/> up to, but not including, <paramref name="end"/>.
    /// Adds the decoded samples to <paramref name="hash"/> if there is one.</summary>
    internal static SoundMeasurement Read(byte[] bytes, CancellationToken token, long start = 0, long end = long.MaxValue,
        IncrementalHash? hash = null)
    {
        using var samples = SoundSamples.Open(bytes, token);
        var levels = new SoundLevels();
        var block = new float[BlockSamples];
        // Decoding up to the range gives exact boundaries. Seeking in an MP3 does not promise them.
        while (samples.Frames < end)
        {
            long at = samples.Frames;
            int count = samples.Read(block, token);
            if (count == 0) break;
            int first = (int)Math.Clamp(start - at, 0, count / samples.Channels);
            int last = (int)Math.Clamp(end - at, first, count / samples.Channels);
            var range = block.AsSpan(first * samples.Channels, (last - first) * samples.Channels);
            levels.Add(range);
            hash?.AppendData(MemoryMarshal.AsBytes(range));
        }
        return new(samples.Rate, samples.Channels, levels.Samples / samples.Channels, levels.Peak, levels.Rms);
    }
}
