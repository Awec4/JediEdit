using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace JediEdit.Services.Audio;

/// <summary>Converts the rate of interleaved samples with a windowed sinc filter, which also removes what the new
/// rate cannot hold. Streams, so memory does not grow with the length.</summary>
internal sealed class SoundResampler
{
    /// <summary>Zero crossings of the filter on each side.</summary>
    private const int Crossings = 32;
    private readonly int _channels, _up, _down, _half;
    private readonly float[]?[] _phases;
    private readonly double _cutoff;
    private readonly List<float>[] _input;
    private long _base, _frames, _next;

    internal SoundResampler(int from, int to, int channels)
    {
        int shared = (int)BigInteger.GreatestCommonDivisor(from, to);
        (_up, _down, _channels) = (to / shared, from / shared, channels);
        // Slightly below the limit of the lower rate, where the filter starts to fall.
        _cutoff = Math.Min(1, (double)to / from) * 0.94;
        _half = (int)Math.Ceiling(Crossings / _cutoff);
        _phases = new float[_up][];
        _input = new List<float>[channels];
        // Silence before the start, so that the filter is centered on the first sample.
        for (int c = 0; c < channels; c++) _input[c] = [.. new float[_half]];
        _base = -_half;
    }

    /// <summary>Takes whole frames and appends what they complete to <paramref name="output"/>.</summary>
    internal void Add(ReadOnlySpan<float> samples, List<float> output)
    {
        for (int c = 0; c < _channels; c++)
            for (int i = c; i < samples.Length; i += _channels) _input[c].Add(samples[i]);
        _frames += samples.Length / _channels;
        Produce(output, _frames - _half - 1);
    }

    internal void Finish(List<float> output)
    {
        foreach (var channel in _input) channel.AddRange(new float[_half + 1]);
        Produce(output, _frames - 1);
    }

    /// <summary>Output frames up to the input frame <paramref name="last"/>.</summary>
    private void Produce(List<float> output, long last)
    {
        for (; _next * _down / _up <= last; _next++)
        {
            long position = _next * _down;
            int first = (int)(position / _up - _half + 1 - _base);
            var weights = _phases[position % _up] ??= Weights((double)(position % _up) / _up);
            foreach (var channel in _input)
                output.Add(Dot(weights, CollectionsMarshal.AsSpan(channel).Slice(first, weights.Length)));
        }
        int done = (int)(_next * _down / _up - _half + 1 - _base);
        if (done < 65_536) return;
        foreach (var channel in _input) channel.RemoveRange(0, done);
        _base += done;
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var sum = Vector<float>.Zero;
        int i = 0;
        for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count)
            sum += new Vector<float>(a[i..]) * new Vector<float>(b[i..]);
        float total = Vector.Sum(sum);
        for (; i < a.Length; i++) total += a[i] * b[i];
        return total;
    }

    private float[] Weights(double fraction)
    {
        var weights = new double[_half * 2];
        double sum = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            double x = i - _half + 1 - fraction, angle = Math.PI * x * _cutoff, at = Math.PI * x / _half;
            double window = Math.Abs(x) >= _half ? 0 : 0.42 + 0.5 * Math.Cos(at) + 0.08 * Math.Cos(2 * at);
            sum += weights[i] = window * (Math.Abs(angle) < 1e-9 ? 1 : Math.Sin(angle) / angle);
        }
        // Every phase passes a constant level unchanged.
        return Array.ConvertAll(weights, w => (float)(w / sum));
    }
}
