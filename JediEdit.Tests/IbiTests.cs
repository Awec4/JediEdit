using System;
using System.IO;
using JediEdit.Services;
using Xunit;
using static System.Buffers.Binary.BinaryPrimitives;

namespace JediEdit.Tests;

public sealed class IbiTests
{
    [Fact]
    public void OnlyBoundedCompleteRecordsAreAccepted()
    {
        var data = new byte[26];
        "IBI\0"u8.CopyTo(data);
        WriteSingleLittleEndian(data.AsSpan(4), 1.57f);
        WriteInt32LittleEndian(data.AsSpan(12), 1);
        WriteInt32LittleEndian(data.AsSpan(21), 1);
        Assert.Contains("1 blocks", IbiReader.Inspect(data));
        Assert.Throws<InvalidDataException>(() => IbiReader.Inspect(data[..^1]));
        WriteInt32LittleEndian(data.AsSpan(21), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => IbiReader.Inspect(data));
        WriteInt32LittleEndian(data.AsSpan(12), -1);
        Assert.Throws<InvalidDataException>(() => IbiReader.Inspect(data));
        WriteSingleLittleEndian(data.AsSpan(4), 2);
        Assert.Throws<InvalidDataException>(() => IbiReader.Inspect(data[..8]));
        data[3] = 32;
        Assert.Throws<InvalidDataException>(() => IbiReader.Inspect(data[..8]));
    }
}
