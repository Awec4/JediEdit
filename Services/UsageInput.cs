using System;
using System.IO;
using System.Threading;

namespace JediEdit.Services;

// The scanner consumes each input once, including non-seekable compressed members.
internal sealed class UsageInput(Stream source, long length, uint? checksum,
    Action<long>? progress, CancellationToken token) : Stream
{
    private uint _crc;
    private long _read;

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        token.ThrowIfCancellationRequested();
        int count = source.Read(buffer);
        _read += count;
        if (_read > length) throw new InvalidDataException("Input exceeds its declared size.");
        if (checksum.HasValue) _crc = PayloadCrc32.Append(_crc, buffer[..count]);
        if (count > 0) progress?.Invoke(_read);
        return count;
    }

    internal void Verify()
    {
        if (length != _read) throw new EndOfStreamException("Incomplete input.");
        if (checksum.HasValue && _crc != checksum) throw new InvalidDataException("Archive checksum mismatch.");
    }

    public override long Length => length;
    public override long Position { get => _read; set => throw new NotSupportedException(); }
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
