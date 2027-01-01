using System;
using System.IO;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;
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
        if (profile == null) return "Missing active profile for OpenJK atlas lookup.";
        string name = $"fonts/{EntryPaths.Stem(path)}";
        try
        {
            token.ThrowIfCancellationRequested();
            string image = name;
            if (profile.Shaders.Resolve(name)?.ResolveBlock() is { } material)
            {
                // Animated and multi-stage materials have no single verifiable rectangle.
                var stages = material.Children.OfType<FaBlockToken>().Where(b => b.IsAnonymous).ToArray();
                if (stages.Length != 1) return $"Unsupported atlas shader layout for {name}.";
                var maps = stages[0].Children.OfType<FaKeyValueToken>().Where(t =>
                    t.Key.Equals("map", StringComparison.OrdinalIgnoreCase) ||
                    t.Key.Equals("clampmap", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (maps.Length != 1 || maps[0].Value.StartsWith('$')) return $"Unsupported atlas source for {name}.";
                image = maps[0].Value;
            }
            if (profile.Textures.Resolve(image) is not { } source) return $"Missing atlas {image}.";
            byte[] data = AssetResolver.ReadSource(source, GameImageDecoder.MaxTextureBytes, token);
            if (!GameImageDecoder.DecodeTexture(data, EntryPaths.Extension(source.EntryName), out int width,
                    out int height, out _)) return $"Unreadable atlas {source.EntryName}.";
            return $"{source.EntryName} / {width} x {height}\n" + Check(bytes, width, height);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return $"Cannot inspect {name}. {ex.Message}";
        }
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
                w > 0 && h > 0 && (s == u || t == v ||
                    (u - s) * width + 1 < w || (v - t) * height + 1 < h))
                report.AppendLine($"Invalid bounds at slot {i}.");
            else if (i >= 192 && (w == 0 || h == 0)) report.AppendLine($"Missing Latin-1 slot {i}.");
        }
        return report.ToString();
    }
}
