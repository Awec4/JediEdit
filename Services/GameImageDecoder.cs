using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using SkiaSharp;

namespace JediEdit.Services;

/// <summary>
/// Converts game icon formats to bytes Avalonia can decode. PNG/JPG/BMP pass
/// through; TGA (uncompressed/RLE true-color or grayscale) is decoded and
/// re-encoded as PNG in memory.
/// </summary>
public static class GameImageDecoder
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private const int MaxDimension = 2048;
    private const long MaxPixelCount = 2L * 1024 * 1024;
    public const int MaxTextureDimension = 4096;
    public const int MaxTextureBytes = 64 * 1024 * 1024;

    /// <summary>Raw, straight-alpha RGBA8 in top-left scanline order. Colour interpretation is deferred to sampling.</summary>
    public static bool DecodeTexture(byte[] raw, string extension, out int width, out int height, out byte[] rgba)
        => DecodeImage(raw, extension, out width, out height, out rgba, allowBmp: false);

    internal static bool DecodeImage(byte[] raw, string extension, out int width, out int height, out byte[] rgba,
        bool allowBmp) => DecodeImage(raw, extension, out width, out height, out rgba, allowBmp, out _);

    internal static bool DecodeImage(byte[] raw, string extension, out int width, out int height, out byte[] rgba,
        bool allowBmp, out string reason)
    {
        width = height = 0;
        rgba = [];
        reason = raw.Length == 0 ? "Empty image." : "Image exceeds the 64 MiB decoder limit.";
        if (raw.Length is 0 or > MaxTextureBytes) return false;

        string ext = extension.ToLowerInvariant();
        if (ext == ".tga")
        {
            bool success = DecodeTga(raw, MaxTextureDimension, MaxTextureBytes / 4, out width, out height, out rgba);
            reason = success ? "" : width > MaxTextureDimension || height > MaxTextureDimension
                ? "TGA exceeds the 4096 pixel dimension limit." : "Invalid, truncated or unsupported TGA data.";
            return success;
        }

        SKEncodedImageFormat? expected = ext switch
        {
            ".png" => SKEncodedImageFormat.Png,
            ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg,
            ".bmp" when allowBmp => SKEncodedImageFormat.Bmp,
            _ => null
        };
        reason = "Unsupported image format.";
        if (expected == null) return false;
        using var stream = new MemoryStream(raw, writable: false);
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.EncodedFormat != expected)
        {
            reason = codec == null ? "Invalid or incomplete image header."
                : $"Image contains {codec.EncodedFormat} data but the extension is {extension}.";
            return false;
        }

        var info = codec.Info;
        if (info.Width is <= 0 or > MaxTextureDimension || info.Height is <= 0 or > MaxTextureDimension)
        {
            reason = $"Image dimensions {info.Width} × {info.Height} are outside the 1–4096 pixel range.";
            return false;
        }

        var output = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var result = codec.GetPixels(output, out byte[] pixels);
        if (result != SKCodecResult.Success)
        {
            reason = $"Image decoding failed ({result}).";
            return false;
        }
        reason = "";
        width = info.Width;
        height = info.Height;
        rgba = pixels;
        return true;
    }

    public static bool IsSupportedExtension(string? extension) =>
        extension?.ToLowerInvariant() is ".tga" or ".png" or ".jpg" or ".jpeg" or ".bmp";

    public static byte[]? ToDisplayBytes(byte[] raw, string extension)
    {
        if (raw.Length == 0 || !IsSupportedExtension(extension))
        {
            return null;
        }

        switch (extension.ToLowerInvariant())
        {
            case ".png":
            case ".jpg":
            case ".jpeg":
            case ".bmp":
                return raw;
            case ".tga":
                return DecodeTga(raw, out int width, out int height, out byte[] rgba)
                    ? EncodePng(width, height, rgba)
                    : null;
            default:
                return null;
        }
    }

    /// <summary>Decodes a TGA image into top-left-origin RGBA bytes.</summary>
    public static bool DecodeTga(byte[] data, out int width, out int height, out byte[] rgba) =>
        DecodeTga(data, MaxDimension, MaxPixelCount, out width, out height, out rgba);

    private static bool DecodeTga(byte[] data, int maxDimension, long maxPixels,
        out int width, out int height, out byte[] rgba)
    {
        width = 0;
        height = 0;
        rgba = [];

        if (data.Length < 18)
        {
            return false;
        }

        int idLength = data[0];
        int colorMapType = data[1];
        int imageType = data[2];
        int colorMapLength = data[5] | (data[6] << 8);
        int colorMapDepth = data[7];
        width = data[12] | (data[13] << 8);
        height = data[14] | (data[15] << 8);
        int pixelDepth = data[16];
        int descriptor = data[17];

        if (width <= 0 || height <= 0 || width > maxDimension || height > maxDimension)
        {
            return false;
        }

        bool grayscale = imageType is 3 or 11;
        bool trueColor = imageType is 2 or 10;
        bool rle = imageType is 10 or 11;
        if (colorMapType != 0 || (!grayscale && !trueColor))
        {
            return false;
        }

        if (grayscale && pixelDepth != 8)
        {
            return false;
        }

        if (trueColor && pixelDepth is not (24 or 32))
        {
            return false;
        }

        int bytesPerPixel = pixelDepth is 24 ? 3 : pixelDepth is 32 ? 4 : 1;
        int offset = 18 + idLength + colorMapLength * ((colorMapDepth + 7) / 8);
        if (offset < 18 || offset > data.Length)
        {
            return false;
        }

        long pixelCountLong = (long)width * height;
        if (pixelCountLong > maxPixels)
        {
            return false;
        }

        int pixelCount = (int)pixelCountLong;
        byte[] pixels = new byte[pixelCount * bytesPerPixel];
        int written = 0;

        if (!rle)
        {
            if (data.Length - offset < pixels.Length)
            {
                return false;
            }

            Buffer.BlockCopy(data, offset, pixels, 0, pixels.Length);
        }
        else
        {
            int cursor = offset;
            while (written < pixelCount)
            {
                if (cursor >= data.Length)
                {
                    return false;
                }

                byte header = data[cursor++];
                int count = (header & 0x7F) + 1;
                if (count > pixelCount - written)
                {
                    return false;
                }

                if ((header & 0x80) != 0)
                {
                    if (cursor + bytesPerPixel > data.Length)
                    {
                        return false;
                    }

                    for (int i = 0; i < count; i++)
                    {
                        Buffer.BlockCopy(data, cursor, pixels, (written + i) * bytesPerPixel, bytesPerPixel);
                    }

                    cursor += bytesPerPixel;
                }
                else
                {
                    int copy = count * bytesPerPixel;
                    if (cursor + copy > data.Length)
                    {
                        return false;
                    }

                    Buffer.BlockCopy(data, cursor, pixels, written * bytesPerPixel, copy);
                    cursor += copy;
                }

                written += count;
            }
        }

        bool topOrigin = (descriptor & 0x20) != 0;
        bool rightOrigin = (descriptor & 0x10) != 0;
        rgba = new byte[pixelCount * 4];

        for (int y = 0; y < height; y++)
        {
            int sourceY = topOrigin ? y : height - 1 - y;
            for (int x = 0; x < width; x++)
            {
                int sourceX = rightOrigin ? width - 1 - x : x;
                int source = (sourceY * width + sourceX) * bytesPerPixel;
                int target = (y * width + x) * 4;
                if (grayscale)
                {
                    byte g = pixels[source];
                    rgba[target] = g;
                    rgba[target + 1] = g;
                    rgba[target + 2] = g;
                    rgba[target + 3] = 255;
                }
                else
                {
                    byte b = pixels[source];
                    byte g = pixels[source + 1];
                    byte r = pixels[source + 2];
                    byte a = bytesPerPixel == 4 ? pixels[source + 3] : (byte)255;
                    rgba[target] = r;
                    rgba[target + 1] = g;
                    rgba[target + 2] = b;
                    rgba[target + 3] = a;
                }
            }
        }

        return true;
    }

    public static byte[] EncodePng(int width, int height, byte[] rgba)
    {
        using var output = new MemoryStream();
        output.Write(PngSignature);

        byte[] ihdr = new byte[13];
        WriteBigEndian(ihdr, 0, width);
        WriteBigEndian(ihdr, 4, height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // RGBA
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;
        WriteChunk(output, "IHDR", ihdr);

        using var raw = new MemoryStream();
        int stride = width * 4;
        for (int y = 0; y < height; y++)
        {
            raw.WriteByte(0); // filter: None
            raw.Write(rgba, y * stride, stride);
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(zlib);
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        byte[] length = new byte[4];
        WriteBigEndian(length, 0, data.Length);
        stream.Write(length);

        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);

        uint crc = Crc32(typeBytes, data);
        byte[] crcBytes = new byte[4];
        WriteBigEndian(crcBytes, 0, unchecked((int)crc));
        stream.Write(crcBytes);
    }

    private static void WriteBigEndian(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint Crc32(byte[] first, byte[] second)
    {
        return PayloadCrc32.Append(PayloadCrc32.Append(0, first), second);
    }
}
