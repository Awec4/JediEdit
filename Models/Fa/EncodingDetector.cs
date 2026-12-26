using System;
using System.Text;

namespace JediEdit.Models.Fa;

public sealed record DetectedEncoding(Encoding Encoding, int BomLength);

/// <summary>
/// Detects UTF-8 (with or without BOM) and UTF-16. Everything else, including plain
/// ASCII, is Windows-1252: the game shows one character per byte, so text added to an
/// ASCII file must not become multi-byte UTF-8.
/// </summary>
public static class EncodingDetector
{
    static EncodingDetector()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    public static readonly Encoding Windows1252 = CreateWindows1252();

    private static Encoding CreateWindows1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }

    public static DetectedEncoding Detect(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return new DetectedEncoding(Utf8NoBom, 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return new DetectedEncoding(new UnicodeEncoding(bigEndian: false, byteOrderMark: false), 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return new DetectedEncoding(new UnicodeEncoding(bigEndian: true, byteOrderMark: false), 2);
        }

        if (!Ascii.IsValid(bytes) && IsValidUtf8(bytes))
        {
            return new DetectedEncoding(Utf8NoBom, 0);
        }

        return new DetectedEncoding(Windows1252, 0);
    }

    /// <summary>Heuristic text check: rejects NUL bytes and control characters
    /// other than tab/newline/carriage return. Used to keep binary data (for
    /// example non-text .dat files) out of the text parser and raw editor.</summary>
    public static bool IsTextContent(Encoding encoding, int bomLength, byte[] bytes) =>
        IsTextContent(encoding.GetString(bytes, bomLength, bytes.Length - bomLength));

    internal static bool IsTextContent(string text)
    {
        foreach (char c in text)
        {
            if (c == '\0')
            {
                return false;
            }

            if (char.IsControl(c) && c != '\t' && c != '\r' && c != '\n')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidUtf8(byte[] bytes)
    {
        try
        {
            var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            strict.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
