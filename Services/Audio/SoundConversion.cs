using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using JediEdit.Services.Preview;
using NAudio.Lame;
using NAudio.Wave;

namespace JediEdit.Services.Audio;

/// <summary>The format a destination needs. <paramref name="Kilobits"/> is 0 for WAV.</summary>
internal sealed record SoundTarget(int Rate, int Channels, int Kilobits)
{
    internal bool IsMp3 => Kilobits > 0;

    /// <summary>The OpenJK preset for a game path. Sound effects keep their channels in MP3 and a common rate in WAV.</summary>
    internal static SoundTarget For(string path, int kilobits, int rate, int channels)
    {
        bool music = AssetFormatCheck.IsMusic(path);
        if (kilobits > 0) return new(44_100, music ? 2 : channels, kilobits);
        return music ? new(22_050, 2, 0) : new(rate is 11_025 or 22_050 or 44_100 ? rate : rate < 22_050 ? 22_050 : 44_100, 1, 0);
    }
}

/// <summary>Starts an MP3 that takes 16-bit samples and ends when it is disposed.</summary>
internal delegate Stream Mp3Encoder(SoundTarget target, Stream output);

/// <summary>Converted bytes that were already read back and compared.</summary>
internal sealed record SoundConversion(byte[] Bytes, SoundTarget Target, SoundMeasurement Before, SoundMeasurement After,
    IReadOnlyList<string> Changes)
{
    private const int BlockSamples = 16_384;
    private const int WaveHeader = 44;
    internal static readonly int[] Bitrates = [128, 192, 320];

    /// <summary>Converts a whole sound for <paramref name="path"/>, which already has the new extension.</summary>
    internal static SoundConversion Convert(byte[] bytes, string path, int kilobits, CancellationToken token, Mp3Encoder? encoder = null)
    {
        var (rate, channels) = SoundSamples.ReadFormat(bytes);
        if (channels > 2) throw new InvalidDataException($"Sounds with {channels} channels cannot be converted. Mix them down to stereo first.");
        var target = SoundTarget.For(path, kilobits, rate, channels);
        using var output = new MemoryStream();
        var levels = new SoundLevels();
        long frames = 0, clipped = 0;
        using (var samples = SoundSamples.Open(bytes, token))
        {
            if (!target.IsMp3) output.Write(new byte[WaveHeader]);
            var writer = target.IsMp3 ? (encoder ?? Lame.Open)(target, output) : output;
            try
            {
                var resampler = rate == target.Rate ? null : new SoundResampler(rate, target.Rate, target.Channels);
                var block = new float[BlockSamples];
                var ready = new List<float>();
                for (int count; (count = samples.Read(block, token)) > 0;)
                {
                    levels.Add(block.AsSpan(0, count));
                    var mixed = Mix(block.AsSpan(0, count), channels, target.Channels);
                    if (resampler == null) Write(mixed);
                    else
                    {
                        resampler.Add(mixed, ready);
                        Flush();
                    }
                }
                if (samples.Frames == 0) throw new InvalidDataException("This sound has no decodable audio.");
                resampler?.Finish(ready);
                Flush();

                void Flush()
                {
                    Write(CollectionsMarshal.AsSpan(ready));
                    ready.Clear();
                }
            }
            finally { if (writer != output) writer.Dispose(); }

            void Write(ReadOnlySpan<float> mixed)
            {
                var pcm = new byte[mixed.Length * 2];
                for (int i = 0; i < mixed.Length; i++)
                {
                    float value = MathF.Round(mixed[i] * 32_768);
                    if (value is > 32_767 or < -32_768) clipped++;
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), (short)Math.Clamp(value, -32_768, 32_767));
                }
                writer.Write(pcm);
                frames += mixed.Length / target.Channels;
                if (output.Length > AssetResolver.MaxAssetBytes) throw new InvalidDataException("The converted sound exceeds the 64 MiB limit.");
            }
        }
        var result = output.ToArray();
        if (!target.IsMp3) WriteWaveHeader(result, target);

        var before = new SoundMeasurement(rate, channels, levels.Samples / channels, levels.Peak, levels.Rms);
        var after = SoundMeasurement.Read(result, token);
        // A frame of an MP3 has 1,152 samples. The encoder can add at most one of them to very short sounds.
        if ((after.Rate, after.Channels) != (target.Rate, target.Channels) || Math.Abs(after.Frames - frames) > (target.IsMp3 ? 1152 : 0))
            throw new InvalidDataException("The converted sound does not have the expected format or length. Nothing was changed.");
        if (AssetFormatCheck.Check(path, result) is { } problem) throw new InvalidDataException(problem);
        return new(result, target, before, after, [.. Describe(bytes, target, before, clipped)]);
    }

    private static IEnumerable<string> Describe(byte[] source, SoundTarget target, SoundMeasurement before, long clipped)
    {
        bool lossy = !source.AsSpan().StartsWith("RIFF"u8);
        if (target.IsMp3)
            yield return lossy ? "The sound is compressed a second time and loses more quality."
                : "MP3 compression loses quality. Converting back does not restore it.";
        else if (lossy) yield return "A WAV file is larger and does not restore what the MP3 lost.";
        if (before.Rate != target.Rate)
            yield return $"Resampled from {before.Rate:N0} to {target.Rate:N0} Hz." +
                (target.Rate < before.Rate ? $" Frequencies above about {target.Rate * 47 / 100:N0} Hz are lost." : "");
        if (before.Channels > target.Channels) yield return "Stereo is mixed down to mono.";
        else if (before.Channels < target.Channels) yield return "Mono is copied to both stereo channels.";
        if (clipped > 0) yield return $"{clipped:N0} samples exceed full scale and are clipped.";
    }

    private static float[] Mix(ReadOnlySpan<float> samples, int from, int to)
    {
        if (from == to) return samples.ToArray();
        var mixed = new float[samples.Length / from * to];
        for (int i = 0; i < samples.Length / from; i++)
            if (to == 1) mixed[i] = (samples[i * 2] + samples[i * 2 + 1]) / 2;
            else mixed[i * 2] = mixed[i * 2 + 1] = samples[i];
        return mixed;
    }

    private static void WriteWaveHeader(Span<byte> file, SoundTarget target)
    {
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file[4..], file.Length - 8);
        "WAVEfmt "u8.CopyTo(file[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(file[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(file[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(file[22..], (short)target.Channels);
        BinaryPrimitives.WriteInt32LittleEndian(file[24..], target.Rate);
        BinaryPrimitives.WriteInt32LittleEndian(file[28..], target.Rate * target.Channels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(file[32..], (short)(target.Channels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(file[34..], 16);
        "data"u8.CopyTo(file[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(file[40..], file.Length - WaveHeader);
    }

    /// <summary>Keeps the encoder library out of <see cref="SoundConversion"/>, so that WAV works without it.</summary>
    private static class Lame
    {
        static Lame()
        {
            // The package only knows the file names of Windows, in an assembly that it loads when it needs the
            // encoder. Linux has LAME in its own packages.
            if (!OperatingSystem.IsWindows())
                AppDomain.CurrentDomain.AssemblyLoad += (_, e) =>
                {
                    if (e.LoadedAssembly.GetName().Name == "LameDLLWrap")
                        NativeLibrary.SetDllImportResolver(e.LoadedAssembly, (_, _, _) =>
                            NativeLibrary.TryLoad("libmp3lame.so.0", out nint library) ||
                            NativeLibrary.TryLoad("libmp3lame.dylib", out library) ? library : 0);
                };
        }

        internal static Stream Open(SoundTarget target, Stream output)
        {
            try
            {
                return new LameMP3FileWriter(output, new WaveFormat(target.Rate, 16, target.Channels), new LameConfig
                {
                    BitRate = target.Kilobits, OutputSampleRate = target.Rate,
                    Mode = target.Channels == 1 ? MPEGMode.Mono : MPEGMode.JointStereo,
                    // LAME lowers the level of these bitrates by this much.
                    Scale = target.Kilobits switch { 128 => 1 / 0.95f, 192 => 1 / 0.97f, _ => 1 }
                });
            }
            catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or BadImageFormatException or EntryPointNotFoundException)
            {
                throw new InvalidOperationException("The MP3 encoder LAME is not available. " + (OperatingSystem.IsWindows()
                    ? "Restore the libmp3lame files beside JediEdit." : "Install the libmp3lame package of your system.") + " WAV works without it.", ex);
            }
        }
    }
}
