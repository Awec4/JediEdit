using System;
using System.IO;
using System.Threading;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Enums;
using SoundFlow.Exceptions;
using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace JediEdit.Services.Audio;

/// <summary>A decoded sound that streams from its encoded bytes. Needs no audio device. Not thread-safe.</summary>
internal sealed class SoundClip : IDisposable
{
    internal const int Rate = 48_000;
    internal const int Channels = 2;
    internal static readonly AudioFormat Format = new()
    {
        Format = SampleFormat.F32, SampleRate = Rate, Channels = Channels, Layout = ChannelLayout.Stereo
    };

    private readonly ISoundDecoder _decoder;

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
            // The native decoder crashes the process on a stream that cannot seek, so it always gets memory.
            decoder = new MiniAudioCodecFactory().CreateDecoder(new MemoryStream(bytes, false),
                bytes.AsSpan().StartsWith("RIFF"u8) ? "wav" : "mp3", Format)
                ?? throw new InvalidDataException("This sound cannot be decoded.");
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
        catch (BackendException ex)
        {
            throw new InvalidDataException("This sound cannot be decoded.", ex);
        }
        finally { decoder?.Dispose(); }
    }

    /// <summary>Fills interleaved stereo samples. A short count means the end.</summary>
    internal int Read(Span<float> buffer)
    {
        int total = 0;
        while (total < buffer.Length && _decoder.Decode(buffer[total..]) is > 0 and int count) total += count;
        return total;
    }

    internal void Seek(long frame) => _decoder.Seek((int)(Math.Clamp(frame, 0, Frames) * Channels));

    public void Dispose() => _decoder.Dispose();
}
