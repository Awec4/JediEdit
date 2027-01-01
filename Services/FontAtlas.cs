using System;
using System.Text;
using System.Threading;
using JediEdit.Models.Game;
using JediEdit.Services.Preview;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Services;

internal static class FontAtlas
{
    internal const int Size = 256 * 28 + 12;

    internal static string Inspect(ReadOnlySpan<byte> bytes, string path, GameProfile? profile, CancellationToken token)
    {
        if (bytes.Length != Size) return "Unsupported or truncated .fontdat layout.";
        if (profile != null)
        {
            var resolver = new AssetResolver(profile);
            foreach (string ext in new[] { ".tga", ".jpg", ".png" })
            {
                string image = $"fonts/{EntryPaths.Stem(path)}{ext}";
                if (resolver.Resolve(image) is not { } source) continue;
                byte[] data = AssetResolver.ReadSource(source, GameImageDecoder.MaxTextureBytes, token);
                if (GameImageDecoder.DecodeTexture(data, ext, out int width, out int height, out _))
                    return $"{image} / {width} x {height}\n" + Check(bytes, width, height);
            }
        }
        return "OpenJK font metrics. Missing or unreadable atlas in the active profile.";
    }

    internal static string Check(ReadOnlySpan<byte> bytes, int width, int height)
    {
        if (bytes.Length != Size) return "Unsupported or truncated .fontdat layout.";
        var report = new StringBuilder("OpenJK / 256 glyph slots\n");
        for (int i = 0; i < 256; i++)
        {
            var glyph = bytes[(28 * i)..];
            int w = ReadInt16LittleEndian(glyph), h = ReadInt16LittleEndian(glyph[2..]);
            float s = ReadSingleLittleEndian(glyph[12..]), t = ReadSingleLittleEndian(glyph[16..]);
            float u = ReadSingleLittleEndian(glyph[20..]), v = ReadSingleLittleEndian(glyph[24..]);
            if (w < 0 || h < 0 || w > width || h > height ||
                !(s >= 0 && t >= 0 && u >= s && v >= t && u <= 1 && v <= 1) ||
                w > 0 && h > 0 && (s == u || t == v))
                report.AppendLine($"Invalid bounds at slot {i}.");
            else if (i >= 192 && (w == 0 || h == 0)) report.AppendLine($"Missing Latin-1 slot {i}.");
        }
        return report.ToString();
    }
}
