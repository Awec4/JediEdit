using System;
using System.IO;
using System.Threading;

namespace JediEdit.Services.Audio;

/// <summary>The outline, levels and format of a whole sound from one decoding pass. The outline keeps a limited
/// number of buckets, so a long sound takes no more memory than a short one.</summary>
internal sealed class SoundWaveform
{
    internal const int MaxBuckets = 1 << 18;
    private float[] _low = new float[4096], _high = new float[4096];
    private int _buckets;

    private SoundWaveform() { }

    internal SoundMeasurement Measurement { get; private set; } = null!;
    internal string Encoding { get; private set; } = "";
    internal long Frames => Measurement.Frames;
    /// <summary>A power of two. The outline has no finer detail.</summary>
    internal long FramesPerBucket { get; private set; } = 1;

    internal static SoundWaveform Read(byte[] bytes, CancellationToken token)
    {
        using var samples = SoundSamples.Open(bytes, token);
        int channels = samples.Channels;
        var levels = new SoundLevels();
        var outline = new SoundWaveform();
        var block = new float[16_384];
        float low = 0, high = 0;
        long filled = 0;
        for (int count; (count = samples.Read(block, token)) > 0;)
        {
            levels.Add(block.AsSpan(0, count));
            for (int at = 0; at < count; at += channels)
            {
                // All channels share one outline.
                for (int i = at; i < at + channels; i++)
                {
                    float value = block[i];
                    if (filled == 0 && i == at) low = high = value;
                    else if (value < low) low = value;
                    else if (value > high) high = value;
                }
                if (++filled < outline.FramesPerBucket) continue;
                outline.Append(low, high);
                filled = 0;
            }
        }
        if (filled > 0) outline.Append(low, high);
        if (samples.Frames == 0) throw new InvalidDataException("This sound has no decodable audio.");
        outline.Measurement = new(samples.Rate, channels, samples.Frames, levels.Peak, levels.Rms);
        outline.Encoding = SoundSamples.Describe(bytes);
        return outline;
    }

    private void Append(float low, float high)
    {
        if (_buckets == _low.Length)
        {
            Array.Resize(ref _low, _buckets * 2);
            Array.Resize(ref _high, _buckets * 2);
        }
        (_low[_buckets], _high[_buckets]) = (low, high);
        // Merging a full outline keeps every peak. The caller starts the next bucket empty.
        if (++_buckets < MaxBuckets) return;
        _buckets /= 2;
        for (int i = 0; i < _buckets; i++)
        {
            _low[i] = Math.Min(_low[2 * i], _low[2 * i + 1]);
            _high[i] = Math.Max(_high[2 * i], _high[2 * i + 1]);
        }
        FramesPerBucket *= 2;
    }

    /// <summary>The lowest and highest sample of the buckets that touch frames from <paramref name="start"/> up to,
    /// but not including, <paramref name="end"/>.</summary>
    internal (float Low, float High) Range(long start, long end)
    {
        int first = (int)Math.Clamp(start / FramesPerBucket, 0, _buckets - 1);
        int last = (int)Math.Clamp((end - 1) / FramesPerBucket, first, _buckets - 1);
        float low = _low[first], high = _high[first];
        for (int i = first + 1; i <= last; i++)
        {
            low = Math.Min(low, _low[i]);
            high = Math.Max(high, _high[i]);
        }
        return (low, high);
    }
}
