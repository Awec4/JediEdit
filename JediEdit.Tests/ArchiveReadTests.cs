using System.Buffers.Binary;
using System.IO.Compression;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed class ArchiveReadTests
{
    [Fact]
    public void SmallStoredMembersAllocateCloseToTheirContents()
    {
        using var bytes = new MemoryStream();
        var data = new byte[1024];
        data[^1] = 42;
        using (var writer = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (int i = 0; i < 5000; i++)
            {
                using var stream = writer.CreateEntry($"{i}", CompressionLevel.NoCompression).Open();
                stream.Write(data);
            }
        }

        using var archive = new ZipArchive(bytes);
        var entries = archive.Entries;
        long start = GC.GetAllocatedBytesForCurrentThread();
        int total = 0;
        foreach (var entry in entries) total += FileService.ReadEntryBytes(entry, data.Length, TestContext.Current.CancellationToken)[^1];
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(42 * entries.Count, total);
        Assert.True(allocated < entries.Count * 1500L, $"{allocated} bytes");
        Assert.Throws<InvalidDataException>(() => FileService.ReadEntryBytes(entries[0], data.Length - 1, TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => FileService.ReadEntryBytes(entries[0], data.Length, new(true)));
    }

    [Theory]
    [InlineData(2, CompressionLevel.NoCompression)]
    [InlineData(4, CompressionLevel.NoCompression)]
    [InlineData(2, CompressionLevel.Optimal)]
    [InlineData(4, CompressionLevel.Optimal)]
    public void RejectsIncorrectSizeInCentralDirectory(int declared, CompressionLevel compression)
    {
        using var bytes = new MemoryStream();
        using (var writer = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var stream = writer.CreateEntry("bad", compression).Open();
            stream.Write([1, 2, 3]);
        }
        var data = bytes.ToArray();
        int directory = data.AsSpan().IndexOf("PK\u0001\u0002"u8);
        Assert.True(directory > 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(directory + 24), declared);
        using var archive = new ZipArchive(new MemoryStream(data));
        Assert.Throws<InvalidDataException>(() => FileService.ReadEntryBytes(archive.Entries[0], 4, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void BoundsUnknownStreams()
    {
        static Stream Open() => new MemoryStream([1, 2, 3]);
        Assert.Equal(new byte[] { 1, 2, 3 }, FileService.ReadBounded(Open(), "ok", 3, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => FileService.ReadBounded(Open(), "bad", 2, TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => FileService.ReadBounded(Open(), "bad", 2, new(true)));
    }

    private sealed class CancelOnEnd(CancellationTokenSource source) : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            source.Cancel();
            return 0;
        }
    }

    [Fact]
    public void CancellationDuringTheFinalReadDoesNotReturnAPayload()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new CancelOnEnd(cancellation);
        Assert.Throws<OperationCanceledException>(() => FileService.ReadBounded(stream, "asset", 10, cancellation.Token));
    }
}
