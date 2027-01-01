using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public sealed class FontAtlasTests
{
    [Fact]
    public void UnknownLayoutsAndMissingSlotsStayDistinct()
    {
        byte[] bytes = new byte[FontAtlas.Size];
        Assert.Contains("truncated", FontAtlas.Check(bytes[..^1], 32, 32));
        Assert.Contains("Missing Latin-1 slot 233", FontAtlas.Check(bytes, 32, 32));
        Assert.Contains("Missing", FontAtlas.Inspect(bytes, "a.fontdat", null, TestContext.Current.CancellationToken));
        bytes[28] = 33;
        Assert.Contains("Invalid bounds at slot 1.", FontAtlas.Check(bytes, 32, 32));
    }
}
