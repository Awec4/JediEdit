using System;
using System.IO;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class RoffTests
{
    [Fact]
    public void TwoStepsRetainAxesAndTiming()
    {
        var motion = new RoffPath(50, [new(new(1, 2, 3), new(10, 20, 30)), new(new(-2, 3, 1), new(0, -90, 5))]);
        var bytes = motion.Write();
        var reopened = RoffPath.Read(bytes);
        Assert.Equal(motion.Steps, reopened.Steps);
        Assert.Equal(100, reopened.Duration);
        Assert.Throws<InvalidDataException>(() => RoffPath.Read(bytes[..^1]));
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(20), float.NaN);
        Assert.Throws<InvalidDataException>(() => RoffPath.Read(bytes));
    }
}
