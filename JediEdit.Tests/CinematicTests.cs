using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class CinematicTests
{
    [Fact]
    public void DistinguishUnknownFromMalformedAndRecognized()
    {
        byte[] header = [0x84, 0x10, 255, 255, 255, 255, 30, 0, 1, 16, 8, 0, 0, 0, 0, 0];
        Assert.Contains("recognized", AssetFormatCheck.Check("a.roq", header));
        Assert.Contains("Truncated", AssetFormatCheck.Check("a.roq", header[..8]));
        header[12] = 2;
        Assert.Contains("Malformed", AssetFormatCheck.Check("a.roq", header));
        header[0] = 0;
        Assert.Contains("Unknown", AssetFormatCheck.Check("a.roq", header));
    }
}
