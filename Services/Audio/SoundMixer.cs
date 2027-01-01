using System;
using System.Collections.Generic;
using System.Threading;

namespace JediEdit.Services.Audio;

/// <summary>An endless clip that mixes short decoded sounds on top of each other. Silent without any.</summary>
internal sealed class SoundMixer() : SoundClip(long.MaxValue)
{
    internal const int MaxVoices = 16;
    private readonly Lock _gate = new();
    private readonly List<(float[] Samples, int At)> _voices = new(MaxVoices);

    internal int Voices { get { lock (_gate) return _voices.Count; } }

    /// <summary>Starts a sound with the next buffer. The oldest one makes room when all voices are taken.</summary>
    internal void Add(float[] samples)
    {
        lock (_gate)
        {
            if (_voices.Count == MaxVoices) _voices.RemoveAt(0);
            _voices.Add((samples, 0));
        }
    }

    internal void Clear() { lock (_gate) _voices.Clear(); }

    internal override int Read(Span<float> buffer)
    {
        buffer.Clear();
        lock (_gate)
        {
            for (int i = _voices.Count - 1; i >= 0; i--)
            {
                var (samples, at) = _voices[i];
                int count = Math.Min(buffer.Length, samples.Length - at);
                for (int s = 0; s < count; s++) buffer[s] += samples[at + s];
                if (at + count == samples.Length) _voices.RemoveAt(i);
                else _voices[i] = (samples, at + count);
            }
        }
        foreach (ref float sample in buffer) sample = Math.Clamp(sample, -1, 1);
        return buffer.Length;
    }

    internal override void Seek(long frame) { }
    public override void Dispose() => Clear();
}
