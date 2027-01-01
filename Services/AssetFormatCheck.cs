using System;
using System.IO;
using System.Numerics;
using JediEdit.Models.Game;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Services;

/// <summary>OpenJK loader checks from the header alone. No decoding or format selection by content.</summary>
internal static class AssetFormatCheck
{
    internal const int Limit = 64 * 1024;

    private const int WaveHeader = 44;
    private const int Id3Header = 10;

    internal static int HeaderSize(string path) => EntryPaths.Extension(path).ToLowerInvariant() switch
    {
        ".tga" => 18,
        ".png" => 26,
        ".roq" or ".bik" => 16,
        ".jpg" => 3,
        ".jpeg" or ".bmp" or ".pcx" => 0,
        ".wav" => WaveHeader,
        ".mp3" => Id3Header,
        _ => -1
    };

    // Most files need only a fixed header. Extra RIFF chunks or an ID3 tag can push
    // the fields we need further into the stream.
    internal static string? Read(string path, Stream input, Span<byte> buffer, int size)
    {
        int count = input.ReadAtLeast(buffer[..size], size, throwOnEndOfStream: false);
        if ((count == WaveHeader && !IsMusic(path) && buffer.StartsWith("RIFF"u8) &&
             (!buffer[12..16].SequenceEqual("fmt "u8) || ReadUInt32LittleEndian(buffer[16..]) != 16 ||
              !buffer[36..40].SequenceEqual("data"u8))) ||
            (count == Id3Header && buffer.StartsWith("ID3"u8)))
            count += input.ReadAtLeast(buffer[count..Limit], Limit - count, throwOnEndOfStream: false);
        return Check(path, buffer[..count], input.CanSeek ? input.Length : null);
    }

    internal static string? Check(string path, ReadOnlySpan<byte> data, long? length = null)
    {
        ReadOnlySpan<byte> jpeg = [0xff, 0xd8, 0xff];
        if (data.Length > Limit) data = data[..Limit];
        return EntryPaths.Extension(path).ToLowerInvariant() switch
        {
            ".tga" => Tga(data),
            ".png" => Png(data),
            ".roq" or ".bik" => ProbeMovie(path, data, length, null).Message,
            ".jpeg" => "OpenJK registers .jpg for JPEG images. The .jpeg extension has no loader.",
            ".jpg" => data.StartsWith(jpeg) ? null :
                "OpenJK expects JPEG data. The JPEG signature is missing or incomplete.",
            ".bmp" or ".pcx" => "OpenJK has no BMP or PCX image loader.",
            ".wav" => Wav(data, IsMusic(path)),
            ".mp3" => Mp3(data, IsMusic(path)),
            _ => null
        };
    }

    internal static bool IsCinematic(string path) => EntryPaths.Extension(path).ToLowerInvariant() is ".roq" or ".bik";

    internal static (bool Observed, string Message) ProbeMovie(string path, ReadOnlySpan<byte> data,
        long? length, GameKind? game)
    {
        if (data.Length < 16) return (false, "Truncated cinematic header.");
        if (ReadUInt16LittleEndian(data) != 0x1084)
            return (false, "Unknown cinematic codec. Profile compatibility is unverified.");
        uint size = ReadUInt32LittleEndian(data[10..]);
        int chunk = ReadUInt16LittleEndian(data[8..]);
        if (size > 65536 || chunk == 0x1084 || chunk == 0x1001 && size != 8)
            return (false, "Malformed RoQ chunk header.");
        if (length < 16L + size) return (false, "Truncated first RoQ chunk.");
        // The data may be only a prefix, so a short buffer alone does not prove truncation.
        if (length == null && data.Length < 16L + size)
            return (false, "RoQ header recognized. The first chunk was not checked for truncation.");
        string target = game?.DisplayName() ?? "unknown profile";
        bool observed = game != null && path.EndsWith(".roq", StringComparison.OrdinalIgnoreCase) &&
            ReadUInt32LittleEndian(data[2..]) == uint.MaxValue && ReadUInt16LittleEndian(data[6..]) == 30 &&
            (chunk == 0x1001 || chunk == 0x1021 && size == 11776 && game is GameKind.JA or GameKind.MB2);
        return (observed, observed
            ? $"RoQ 30 fps header matches samples for {target}. Playback unverified."
            : $"RoQ header recognized. Compatibility unknown for {target}.");
    }

    internal static void CheckReplacement(string path, string input, GameKind? game, AssetReplacement payload,
        System.Threading.CancellationToken token)
    {
        using var stream = File.OpenRead(input);
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        void Read(int length)
        {
            token.ThrowIfCancellationRequested();
            if (length > stream.Length - stream.Position) throw new InvalidDataException("Truncated RoQ chunk.");
            stream.ReadExactly(buffer, 0, length);
            hash.AppendData(buffer, 0, length);
        }

        Read(16);
        var probe = ProbeMovie(path, buffer, stream.Length, game);
        if (!probe.Observed) throw new InvalidDataException(probe.Message);
        bool dimensions = false, frame = false;
        int header = 8;
        while (true)
        {
            int id = ReadUInt16LittleEndian(buffer.AsSpan(header));
            uint size = ReadUInt32LittleEndian(buffer.AsSpan(header + 2));
            if (size > buffer.Length || id is not (0x1001 or 0x1002 or 0x1011 or 0x1020 or 0x1021))
                throw new InvalidDataException("Unsupported RoQ chunk.");
            Read((int)size);
            if (id == 0x1001)
            {
                int width = ReadUInt16LittleEndian(buffer), height = ReadUInt16LittleEndian(buffer.AsSpan(2));
                if (size != 8 || width == 0 || height == 0 || width % 16 != 0 || height % 16 != 0)
                    throw new InvalidDataException("Invalid RoQ dimensions.");
                dimensions = true;
            }
            if (id == 0x1011)
            {
                if (!dimensions || size < 2) throw new InvalidDataException("Invalid RoQ frame.");
                frame = true;
            }
            if (stream.Position == stream.Length) break;
            Read(8);
            header = 0;
        }
        if (!frame || Convert.ToHexString(hash.GetHashAndReset()) != payload.Sha256)
            throw new InvalidDataException("RoQ has no frames or changed during validation.");
    }

    internal static bool IsMusic(string path) =>
        path.StartsWith("music/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("music\\", StringComparison.OrdinalIgnoreCase);

    private static string? Tga(ReadOnlySpan<byte> data)
    {
        const string risk = " Loading this TGA can end the game session.";
        if (data.Length < 18) return "OpenJK needs a complete TGA header." + risk;
        if (data[1] != 0) return "OpenJK does not support TGA palettes." + risk;
        if (ReadUInt16LittleEndian(data[3..]) != 0)
            return "OpenJK requires the first TGA color map index to be zero." + risk;
        if (ReadUInt16LittleEndian(data[5..]) is not (0 or 256))
            return "OpenJK requires a TGA color map length of 0 or 256." + risk;
        if (data[7] is not (0 or 24))
            return "OpenJK requires a TGA color map entry size of 0 or 24 bits." + risk;
        return data[2] switch
        {
            10 when (data[17] & 0x30) != 0 =>
                "OpenJK requires left-to-right, bottom-to-top storage for type 10 TGA." + risk,
            10 when data[16] is not (24 or 32) => "OpenJK requires 24 or 32 bits for type 10 TGA." + risk,
            2 or 3 when data[16] is not (8 or 24 or 32) =>
                "OpenJK requires 8, 24 or 32 bits for uncompressed TGA." + risk,
            2 or 3 or 10 => null,
            _ => "OpenJK supports only TGA types 2, 3 and 10." + risk
        };
    }

    private static string? Png(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (data.Length < 26 || !data.StartsWith(signature) || ReadUInt32BigEndian(data[8..]) != 13 ||
            !data[12..16].SequenceEqual("IHDR"u8))
            return "OpenJK expects PNG data. The image header is invalid or incomplete.";
        // libpng permits 8 or 16 bits per channel for both color types.
        if (data[25] is not (2 or 6) || data[24] is not (8 or 16))
            return "OpenJK expects an RGB or RGBA PNG with a valid channel depth.";
        if (!BitOperations.IsPow2(ReadUInt32BigEndian(data[16..])) ||
            !BitOperations.IsPow2(ReadUInt32BigEndian(data[20..])))
            return "OpenJK requires PNG width and height to each be a power of two.";
        return null;
    }

    private static string? Wav(ReadOnlySpan<byte> data, bool music)
    {
        const string invalid = "OpenJK expects a RIFF/WAVE file with a complete format header.";
        const string pcm = "OpenJK requires PCM audio in WAV files.";
        if (data.Length < 12 || !data.StartsWith("RIFF"u8) || !data[8..12].SequenceEqual("WAVE"u8))
            return invalid;

        // The music reader consumes exactly 16 format bytes. S_FindWavChunk only
        // tests the next chunk, unlike GetWavinfo's independent searches for effects.
        if (music)
        {
            if (data.Length < 36 || !data[12..16].SequenceEqual("fmt "u8) ||
                ReadUInt32LittleEndian(data[16..]) is 0 or > 0x0fffffff)
                return "OpenJK expects a WAV music format chunk immediately after the WAVE header.";
            if (ReadUInt16LittleEndian(data[20..]) != 1) return pcm;
            if (data.Length < WaveHeader || !data[36..40].SequenceEqual("data"u8) ||
                ReadUInt32LittleEndian(data[40..]) is 0 or > 0x0fffffff)
                return "OpenJK expects a nonempty WAV music data chunk immediately after the 16 format bytes.";
            return ReadUInt16LittleEndian(data[22..]) == 2 && ReadUInt32LittleEndian(data[24..]) == 22050
                ? null : "OpenJK warns when WAV music is not stereo at 22,050 Hz.";
        }

        bool hasFormat = false, hasData = false;
        for (long offset = 12; offset + 8 <= Limit;)
        {
            if (offset + 8 > data.Length)
                return hasFormat ? "OpenJK expects a WAV data chunk. The chunk header is missing or incomplete." : invalid;
            var chunk = data[(int)offset..];
            int size = ReadInt32LittleEndian(chunk[4..]);
            if (size < 0) return "OpenJK cannot read a WAV chunk with a negative length.";
            if (!hasFormat && chunk.StartsWith("fmt "u8))
            {
                if (size < 16) return invalid;
                if (offset + 24 > Limit) return null;
                if (chunk.Length < 24) return invalid;
                if (ReadUInt16LittleEndian(chunk[8..]) != 1) return pcm;
                if (ReadUInt16LittleEndian(chunk[10..]) != 1) return "OpenJK requires mono WAV sound effects.";
                hasFormat = true;
            }
            else if (chunk.StartsWith("data"u8)) hasData = true;
            if (hasFormat && hasData) return null;
            // RIFF pads odd-sized chunks to the next even byte.
            offset += 8L + size + (size & 1);
        }
        return null;
    }

    private static string? Mp3(ReadOnlySpan<byte> data, bool music)
    {
        const string invalid = "OpenJK expects MP3 data. The frame header is invalid or incomplete.";
        int offset = 0;
        if (data.StartsWith("ID3"u8))
        {
            if (data.Length < Id3Header) return invalid;
            // ID3v2 sizes use seven bits per byte and exclude the header and optional v2.4 footer.
            foreach (byte part in data[6..10])
            {
                if (part >= 128) return invalid;
                offset = (offset << 7) | part;
            }
            offset += data[3] == 4 && (data[5] & 0x10) != 0 ? 20 : 10;
        }
        if (offset + 4 > Limit) return null;
        if (offset + 4 > data.Length) return invalid;
        var frame = data[offset..];
        int version = (frame[1] >> 3) & 3;
        int rate = (frame[2] >> 2) & 3;
        if (frame[0] != 0xff || (frame[1] & 0xe6) != 0xe2 || version == 1 || rate == 3 || frame[2] >= 0xf0)
            return invalid;
        if (version != 3 || rate != 0) return "OpenJK requires MP3 audio at 44,100 Hz.";
        return music && (frame[3] & 0xc0) == 0xc0 ? "OpenJK requires stereo MP3 music." : null;
    }
}
