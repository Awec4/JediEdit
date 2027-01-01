using System;
using System.IO;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Services;

internal static class IbiReader
{
    internal const int Limit = 8 * 1024 * 1024;

    internal static string Inspect(ReadOnlySpan<byte> data)
    {
        if (data.Length is < 8 or > Limit || !data.StartsWith("IBI\0"u8))
            throw new InvalidDataException("Invalid IBI header or size.");
        if (ReadSingleLittleEndian(data[4..]) != 1.57f)
            throw new InvalidDataException("Unsupported IBI version.");
        var report = new StringBuilder("IBI 1.57 / Camera, actor, sound and effect commands are not simulated.\n");
        int blocks = 0, members = 0, offset = 8;
        while (offset < data.Length)
        {
            if (++blocks > 65536 || data.Length - offset < 9)
                throw new InvalidDataException("Invalid IBI block.");
            int id = ReadInt32LittleEndian(data[offset..]);
            int count = ReadInt32LittleEndian(data[(offset + 4)..]);
            if (count is < 0 or > 4096 || (members += count) > 131072)
                throw new InvalidDataException("Invalid IBI member count.");
            if (report.Length < 32768)
                report.AppendLine($"{offset:X8} block {id}, flags {data[offset + 8]:X2}, {count} members");
            offset += 9;
            for (int i = 0; i < count; i++)
            {
                if (data.Length - offset < 8) throw new InvalidDataException("Truncated IBI member.");
                int member = ReadInt32LittleEndian(data[offset..]);
                int size = ReadInt32LittleEndian(data[(offset + 4)..]);
                if ((uint)size > data.Length - offset - 8) throw new InvalidDataException("Invalid IBI member size.");
                if (report.Length < 32768)
                    report.AppendLine($"  {offset:X8} member {member}, {size} bytes / {Convert.ToHexString(data.Slice(offset + 8, Math.Min(size, 16)))}");
                offset += 8 + size;
            }
        }
        if (report.Length >= 32768) report.AppendLine("Preview limited to 32 KiB of text.");
        return report.AppendLine($"{blocks} blocks / {members} members").ToString();
    }
}
