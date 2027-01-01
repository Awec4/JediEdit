using System;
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

    internal static SoundMeasurement Read(byte[] bytes, CancellationToken token)
    {
        using var samples = SoundSamples.Open(bytes, token);
        var levels = new SoundLevels();
        var block = new float[BlockSamples];
        for (int count; (count = samples.Read(block, token)) > 0;) levels.Add(block.AsSpan(0, count));
        return new(samples.Rate, samples.Channels, samples.Frames, levels.Peak, levels.Rms);
    }
}
