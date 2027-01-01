using System;
using System.IO;
using System.Threading;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace JediEdit.Services.Audio;

/// <summary>A sound for playback at a fixed format. <see cref="SoundSamples"/> keeps the format of the file.
/// It streams from its encoded bytes. Needs no audio device. Not thread-safe.</summary>
internal class SoundClip : IDisposable
{
    internal const int Rate = 48_000;
    internal const int Channels = 2;
    internal static readonly AudioFormat Format = new()
    {
        Format = SampleFormat.F32, SampleRate = Rate, Channels = Channels, Layout = ChannelLayout.Stereo
    };

    private readonly ISoundDecoder? _decoder;

    protected SoundClip(long frames) => Frames = frames;

    private SoundClip(ISoundDecoder decoder, long frames)
    {
        _decoder = decoder;
        Frames = frames;
    }

    public long Frames { get; }

    internal static SoundClip Open(byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ISoundDecoder? decoder = null;
        try
        {
            decoder = SoundSamples.CreateDecoder(bytes, Format);
            // Headers can declare any length. Only decoding gives the real one.
            var buffer = new float[16_384];
            long samples = 0;
            for (int count; (count = decoder.Decode(buffer)) > 0; samples += count)
                token.ThrowIfCancellationRequested();
            if (samples < Channels) throw new InvalidDataException("This sound has no decodable audio.");
            if (samples > int.MaxValue) throw new InvalidDataException("This sound is too long to play.");
            var clip = new SoundClip(decoder, samples / Channels);
            clip.Seek(0);
            decoder = null;
            return clip;
        }
        finally { decoder?.Dispose(); }
    }

    /// <summary>Fills interleaved stereo samples. A short count means the end.</summary>
    internal virtual int Read(Span<float> buffer)
    {
        int total = 0;
        while (total < buffer.Length && _decoder!.Decode(buffer[total..]) is > 0 and int count) total += count;
        return total;
    }

    internal virtual void Seek(long frame) => _decoder!.Seek((int)(Math.Clamp(frame, 0, Frames) * Channels));

    public virtual void Dispose() => _decoder?.Dispose();
}
