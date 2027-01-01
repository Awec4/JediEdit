using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using JediEdit.Models.Game;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Services;

internal sealed record ModuleBuild(Guid ProfileId, string Game, string Module, string SourceSha256, string OutputSha256)
{
    internal static bool Known(GameKind game, string path) => Architecture(game, path) != 0;

    private static int Architecture(GameKind game, string path) => (game, path.ToLowerInvariant()) switch
    {
        (GameKind.JA or GameKind.MB2, "cgamex86.dll" or "jampgamex86.dll" or "uix86.dll" or
            "cgamei386.so" or "jampgamei386.so" or "uii386.so") => 32,
        (GameKind.MB2, "jampgamei386.nopp.so") => 32,
        (GameKind.SWGL, "swglcgamex86.dll" or "swglmpgamex86.dll" or "swgluix86.dll") => 32,
        (GameKind.SWGL, "swglcgamex86_64.dll" or "swglmpgamex86_64.dll" or "swgluix86_64.dll") => 64,
        _ => 0
    };

    // Inspect only the container and machine identifiers. Never load a native library.
    private static void CheckMachine(GameKind kind, string path, ReadOnlySpan<byte> bytes)
    {
        int bits = Architecture(kind, path);
        if (bits == 0) throw new InvalidDataException("Unknown module for this game.");
        if (path.EndsWith(".so", StringComparison.OrdinalIgnoreCase))
        {
            if (bytes.Length >= 52 && bytes.StartsWith("\u007fELF"u8) && bytes[4] == 1 && bytes[5] == 1 &&
                ReadUInt16LittleEndian(bytes[16..]) == 3 && ReadUInt16LittleEndian(bytes[18..]) == 3) return;
        }
        else if (bytes.Length >= 64 && bytes.StartsWith("MZ"u8))
        {
            int offset = ReadInt32LittleEndian(bytes[60..]);
            if (offset >= 64 && offset <= bytes.Length - 26 && bytes[offset..].StartsWith("PE\0\0"u8) &&
                ReadUInt16LittleEndian(bytes[(offset + 4)..]) == (bits == 32 ? 0x14c : 0x8664) &&
                (ReadUInt16LittleEndian(bytes[(offset + 22)..]) & 0x2000) != 0 &&
                ReadUInt16LittleEndian(bytes[(offset + 24)..]) == (bits == 32 ? 0x10b : 0x20b)) return;
        }
        throw new InvalidDataException($"Expected a {bits}-bit x86 module matching {path}.");
    }

    internal static ModuleBuild Create(Guid id, GameKind kind, string path, byte[] original)
    {
        CheckMachine(kind, path, original);
        return new(id, kind.ToString(), path, Convert.ToHexString(SHA256.HashData(original)), "");
    }

    internal byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this, new JsonSerializerOptions { WriteIndented = true });

    internal ModuleBuild Verify(GameKind kind, byte[] record, byte[] output)
    {
        CheckMachine(kind, Module, output);
        var actual = JsonSerializer.Deserialize<ModuleBuild>(record);
        var expected = this with { OutputSha256 = Convert.ToHexString(SHA256.HashData(output)) };
        if (actual != expected)
            throw new InvalidDataException("Module build record does not match the profile, game, module or revisions.");
        return expected;
    }
}
