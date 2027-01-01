using System;
using System.IO;
using System.Numerics;
using System.Threading;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Services;

internal static class NavigationOutput
{
    // OpenJK CNavigator::Save writes little-endian INT_ID values and 32 failed edges.
    internal static void Validate(ReadOnlySpan<byte> map, ReadOnlySpan<byte> data, CancellationToken token)
    {
        if (map.Length < 152 || !map.StartsWith("RBSP"u8) || ReadInt32LittleEndian(map[4..]) != 1 ||
            data.Length < 12 || !data.StartsWith("5VNJ"u8))
            throw new InvalidDataException("Expected an RBSP v1 map and JNV5 navigation.");
        if (ReadUInt32LittleEndian(data[4..]) != Checksum(map, token))
            throw new InvalidDataException("Navigation was built for a different BSP revision.");
        int count = ReadInt32LittleEndian(data[8..]);
        data = data[12..];
        if (count < 0 || count > 4096) throw new InvalidDataException("Invalid navigation node count.");
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (data.Length < 36 || !data.StartsWith("EDON"u8) || ReadInt32LittleEndian(data[20..]) != i)
                throw new InvalidDataException("Invalid navigation node.");
            int edges = ReadInt32LittleEndian(data[28..]);
            data = data[32..];
            if (edges < 0 || edges > (data.Length - 4) / 12)
                throw new InvalidDataException("Invalid edge count.");
            for (int j = 0; j < edges; j++, data = data[12..])
                if ((uint)ReadInt32LittleEndian(data) >= count) throw new InvalidDataException("Invalid edge target.");
            if (ReadInt32LittleEndian(data) != count || data.Length < 4 + count * 4)
                throw new InvalidDataException("Invalid node ranks.");
            data = data[(4 + count * 4)..];
        }
        if (data.Length != 32 * 16) throw new InvalidDataException("Unexpected navigation trailer.");
    }

    // Legacy Com_BlockChecksum folds the four MD4 words. Only used for file compatibility.
    internal static uint Checksum(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        uint a = 0x67452301, b = 0xefcdab89, c = 0x98badcfe, d = 0x10325476;
        Span<byte> tail = stackalloc byte[128];
        tail.Clear();
        int length = bytes.Length, remainder = length % 64;
        bytes[(length - remainder)..].CopyTo(tail);
        tail[remainder] = 0x80;
        if (remainder < 56) tail = tail[..64];
        WriteUInt64LittleEndian(tail[^8..], (ulong)length * 8);
        ReadOnlySpan<int> shifts = [3,7,11,19, 3,5,9,13, 3,9,11,15];
        ReadOnlySpan<int> order = [0,8,4,12,2,10,6,14,1,9,5,13,3,11,7,15];
        for (int offset = 0; offset < length - remainder + tail.Length; offset += 64)
        {
            token.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> block = offset < length - remainder ? bytes.Slice(offset, 64) : tail[(offset - length + remainder)..];
            uint x = a, y = b, z = c, w = d;
            for (int j = 0; j < 48; j++)
            {
                int k = j < 16 ? j : j < 32 ? (j % 4) * 4 + (j - 16) / 4 : order[j - 32];
                uint f = j < 16 ? (y & z) | (~y & w) :
                    j < 32 ? ((y & z) | (y & w) | (z & w)) + 0x5a827999 : (y ^ z ^ w) + 0x6ed9eba1;
                uint next = BitOperations.RotateLeft(x + f + ReadUInt32LittleEndian(block[(4 * k)..]), shifts[j / 16 * 4 + j % 4]);
                (x, y, z, w) = (w, next, y, z);
            }
            a += x;
            b += y;
            c += z;
            d += w;
        }
        return a ^ b ^ c ^ d;
    }
}
