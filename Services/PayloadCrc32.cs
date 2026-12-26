using System;

namespace JediEdit.Services;

// ZIP and PNG both use the reflected IEEE CRC-32 polynomial.
internal static class PayloadCrc32
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
            table[i] = value;
        }
        return table;
    }

    public static uint Append(uint checksum, ReadOnlySpan<byte> bytes)
    {
        uint crc = ~checksum;
        foreach (byte b in bytes) crc = Table[(crc ^ b) & 255] ^ (crc >> 8);
        return ~crc;
    }
}
