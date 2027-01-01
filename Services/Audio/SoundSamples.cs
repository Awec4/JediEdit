using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Threading;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Enums;
using SoundFlow.Exceptions;
using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace JediEdit.Services.Audio;

/// <summary>Decoded samples at the rate and channel count of the file, without resampling or an audio device.
/// Full scale is 1. Not thread-safe.</summary>
internal sealed class SoundSamples : IDisposable
{
    private readonly ISoundDecoder _decoder;

    private SoundSamples(ISoundDecoder decoder, int rate, int channels) =>
        (_decoder, Rate, Channels) = (decoder, rate, channels);

    public int Rate { get; }
    public int Channels { get; }
    /// <summary>Frames read so far. Headers can declare any length, so the total is known only at the end.</summary>
    public long Frames { get; private set; }

    /// <summary>Reads the whole source first. The decoder would report a failing source as a normal end.</summary>
    internal static SoundSamples Open(Stream source, int limit, CancellationToken token)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[81_920];
        for (int count; (count = source.Read(buffer)) > 0;)
        {
            token.ThrowIfCancellationRequested();
            if (memory.Length + count > limit) throw new InvalidDataException($"Sound exceeds the {limit} byte limit.");
            memory.Write(buffer, 0, count);
        }
        return Open(memory.ToArray(), token);
    }

    internal static SoundSamples Open(byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (rate, channels) = ReadFormat(bytes);
        return new(CreateDecoder(bytes, new AudioFormat
        {
            Format = SampleFormat.F32, SampleRate = rate, Channels = channels,
            Layout = AudioFormat.GetLayoutFromChannels(channels)
        }), rate, channels);
    }

    /// <summary>The decoder converts to <paramref name="format"/> and cannot tell the format of the file.</summary>
    internal static ISoundDecoder CreateDecoder(byte[] bytes, AudioFormat format)
    {
        // The decoder wants about ten frames in a row. In a shorter MP3 it takes an ID3v1 tag at the end for a bad one.
        int length = bytes.Length;
        if (length > 128 && !IsWave(bytes) && bytes.AsSpan(length - 128).StartsWith("TAG"u8)) length -= 128;
        try
        {
            // The native decoder crashes the process on a stream that cannot seek, so it always gets memory.
            return new MiniAudioCodecFactory().CreateDecoder(new MemoryStream(bytes, 0, length, false), IsWave(bytes) ? "wav" : "mp3", format)
                ?? throw new InvalidDataException("This sound cannot be decoded.");
        }
        catch (BackendException ex)
        {
            throw new InvalidDataException("This sound cannot be decoded.", ex);
        }
    }

    /// <summary>Fills the buffer with interleaved samples of whole frames. Returns 0 at the end.</summary>
    internal int Read(Span<float> buffer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        buffer = buffer[..(buffer.Length - buffer.Length % Channels)];
        if (buffer.IsEmpty) throw new ArgumentException("The buffer must hold at least one frame.", nameof(buffer));
        int total = 0;
        while (total < buffer.Length && _decoder.Decode(buffer[total..]) is > 0 and int count) total += count;
        total -= total % Channels;
        foreach (float sample in buffer[..total])
            if (!float.IsFinite(sample)) throw new InvalidDataException("This sound contains samples that are not numbers.");
        Frames += total / Channels;
        return total;
    }

    public void Dispose() => _decoder.Dispose();

    private static bool IsWave(ReadOnlySpan<byte> bytes) => bytes.StartsWith("RIFF"u8);

    internal static (int Rate, int Channels) ReadFormat(ReadOnlySpan<byte> bytes)
    {
        var (rate, channels) = IsWave(bytes) ? WaveFormat(bytes) : Mp3Format(bytes);
        return rate is >= 1_000 and <= 384_000 && channels is >= 1 and <= 8 ? (rate, channels)
            : throw new InvalidDataException($"Unsupported sound format with {channels} channels at {rate} Hz.");
    }

    private static (int, int) WaveFormat(ReadOnlySpan<byte> bytes)
    {
        var format = WaveChunk(bytes);
        return (BinaryPrimitives.ReadInt32LittleEndian(format[4..]), BinaryPrimitives.ReadUInt16LittleEndian(format[2..]));
    }

    /// <summary>The content of the format chunk, at least 16 bytes.</summary>
    private static ReadOnlySpan<byte> WaveChunk(ReadOnlySpan<byte> bytes)
    {
        for (long at = 12; at + 8 <= bytes.Length;)
        {
            var chunk = bytes[(int)at..];
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (chunk.StartsWith("fmt "u8) && size >= 16 && chunk.Length >= 24)
                return chunk.Slice(8, (int)Math.Min(size, (uint)chunk.Length - 8));
            at += 8L + size + (size & 1);
        }
        throw new InvalidDataException("This WAV file has no complete format header.");
    }

    /// <summary>Names the encoding and its bitrate for display, as far as the headers tell.</summary>
    internal static string Describe(ReadOnlySpan<byte> bytes)
    {
        if (IsWave(bytes))
        {
            var format = WaveChunk(bytes);
            int tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
            // The extensible format starts its identifier with the real tag.
            if (tag == 0xfffe && format.Length >= 26) tag = BinaryPrimitives.ReadUInt16LittleEndian(format[24..]);
            string name = tag switch { 1 => "PCM", 2 => "ADPCM", 3 => "float", 6 => "A-law", 7 => "µ-law", 17 => "IMA ADPCM", _ => $"format {tag}" };
            double rate = BinaryPrimitives.ReadUInt32LittleEndian(format[8..]) / 125.0;
            return string.Create(CultureInfo.InvariantCulture,
                $"{BinaryPrimitives.ReadUInt16LittleEndian(format[14..])}-bit {name} WAV · {rate:#,0.#} kbit/s");
        }
        long total = 0, frames = 0;
        int lowest = int.MaxValue, highest = 0;
        for (int at = FirstMp3Frame(bytes); at >= 0 && at <= bytes.Length - 4;)
        {
            if (Mp3Frame(bytes[at..]) is not { } frame) { at++; continue; }
            total += frame.Kilobits;
            frames++;
            // An encoder can store its settings in a first frame with another bitrate.
            if (frames > 1)
            {
                lowest = Math.Min(lowest, frame.Kilobits);
                highest = Math.Max(highest, frame.Kilobits);
            }
            at += frame.Length;
        }
        return frames == 0 ? "MP3" : lowest >= highest ? $"MP3 · {(frames > 1 ? highest : total)} kbit/s"
            : $"MP3 · about {Math.Round((double)total / frames)} kbit/s, variable";
    }

    private static (int, int) Mp3Format(ReadOnlySpan<byte> bytes)
    {
        int at = FirstMp3Frame(bytes);
        if (at < 0) throw new InvalidDataException("This file has no MP3 or WAV audio.");
        var frame = Mp3Frame(bytes[at..])!.Value;
        return (frame.Rate, frame.Channels);
    }

    private static int FirstMp3Frame(ReadOnlySpan<byte> bytes)
    {
        int start = 0;
        if (bytes.Length >= 10 && bytes.StartsWith("ID3"u8))
            start = 10 + (bytes[6] << 21 | bytes[7] << 14 | bytes[8] << 7 | bytes[9]);
        for (int at = start; at >= 0 && at <= bytes.Length - 4; at++)
        {
            if (Mp3Frame(bytes[at..]) is not { } frame) continue;
            // Other data can look like a header. The next frame has to agree, unless this one ends the file.
            long next = (long)at + frame.Length;
            if (next > bytes.Length - 4 || Mp3Frame(bytes[(int)next..]) is { } second && second.Rate == frame.Rate)
                return at;
        }
        return -1;
    }

    private static (int Rate, int Channels, int Length, int Kilobits)? Mp3Frame(ReadOnlySpan<byte> header)
    {
        int version = header[1] >> 3 & 3, layer = header[1] >> 1 & 3, bitrate = header[2] >> 4, rate = header[2] >> 2 & 3;
        if (header[0] != 0xff || (header[1] & 0xe0) != 0xe0 || version == 1 || layer != 1 ||
            bitrate is 0 or 15 || rate == 3) return null;
        // MPEG 2 halves the rates of MPEG 1, and MPEG 2.5 halves them again.
        int hertz = (rate switch { 0 => 44_100, 1 => 48_000, _ => 32_000 }) >> (version switch { 3 => 0, 2 => 1, _ => 2 });
        ReadOnlySpan<short> first = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
        ReadOnlySpan<short> later = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
        int kilobits = version == 3 ? first[bitrate] : later[bitrate];
        int length = (version == 3 ? 144_000 : 72_000) * kilobits / hertz + (header[2] >> 1 & 1);
        return (hertz, header[3] >> 6 == 3 ? 1 : 2, length, kilobits);
    }
}
