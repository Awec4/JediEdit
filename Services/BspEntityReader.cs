using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Threading;
using JediEdit.Models.Game;

namespace JediEdit.Services;

internal sealed record BspEntities(AssetMember Source, byte[] Bytes);

internal static class BspEntityReader
{
    private const int HeaderSize = 8 + 18 * 8;
    private const int MaxBytes = 16 * 1024 * 1024;

    internal static BspEntities Read(AssetMember member, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        member.Stamp.Verify(member.Source);
        using var archive = member.Index.HasValue ? ZipFile.OpenRead(member.Source) : null;
        if (archive != null) SaveService.CheckMember(member, archive);
        using Stream stream = member.Index is int i ? archive!.Entries[i].Open() : File.OpenRead(member.Source);
        Span<byte> header = stackalloc byte[HeaderSize];
        stream.ReadExactly(header);
        if (!header.StartsWith("RBSP"u8) || BinaryPrimitives.ReadInt32LittleEndian(header[4..]) != 1)
            throw new InvalidDataException("Expected an RBSP version 1 map.");
        int offset = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
        if (size is < 0 or > MaxBytes || (offset < HeaderSize && !(size == 0 && offset == 0)) ||
            offset > member.Size - size || offset > int.MaxValue - size)
            throw new InvalidDataException("Invalid BSP entity range or length over 16 MiB.");

        uint crc = archive == null ? 0 : PayloadCrc32.Append(0, header);
        void Drain(long left)
        {
            Span<byte> buffer = stackalloc byte[16384];
            while (left > 0)
            {
                token.ThrowIfCancellationRequested();
                var chunk = buffer[..(int)Math.Min(buffer.Length, left)];
                stream.ReadExactly(chunk);
                crc = PayloadCrc32.Append(crc, chunk);
                left -= chunk.Length;
            }
        }

        if (size != 0)
        {
            if (archive == null) stream.Seek(offset, SeekOrigin.Begin);
            else Drain(offset - HeaderSize);
        }
        byte[] bytes = new byte[size];
        for (int at = 0; at < size; at += 65536)
        {
            token.ThrowIfCancellationRequested();
            var chunk = bytes.AsSpan(at, Math.Min(size - at, 65536));
            stream.ReadExactly(chunk);
            if (archive != null) crc = PayloadCrc32.Append(crc, chunk);
        }
        if (archive != null)
        {
            Drain(member.Size - (size == 0 ? HeaderSize : offset + size));
            if (stream.ReadByte() != -1 || crc != member.Crc)
                throw new InvalidDataException($"Archive checksum mismatch for {member.Name}.");
        }
        token.ThrowIfCancellationRequested();
        member.Stamp.Verify(member.Source);
        return new(member, bytes);
    }
}
