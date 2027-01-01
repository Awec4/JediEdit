using JediEdit.Models.Game;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class PositionalTests
{
    [Fact]
    public void MapNamesArePathScopedAndRetainLineNumbers()
    {
        Assert.False(KnownFormats.IsTextFormat("other/maps.info"));
        Assert.True(KnownFormats.IsTextFormat("EXT_DATA/MB2/maps.info"));
        var fields = AnimationRange.Maps("a\r\n\n A", new GameProfile(new ProfileSettings { Kind = GameKind.MB2 }), []);
        Assert.Equal("Line 3 / A (repeated)", fields[1].Name);
        Assert.Contains("Missing BSP", fields[0].Hint);
        Assert.Equal(5, fields[1].Offset);
    }

    [Fact]
    public void SoundFieldsPreserveMixedTerminators()
    {
        const string source = "  hero \r\n\n f\r";
        var assets = new AssetIndex();
        var fields = AnimationRange.Sounds(source, assets);
        Assert.Contains("Missing", fields[0].Hint);
        Assert.Equal(2, fields[0].Offset);
        Assert.Equal(source.IndexOf('f'), fields[1].Offset);
        Assert.Empty(AnimationRange.Sounds("hero", assets));
        Assert.Empty(AnimationRange.Sounds(source + "extra", assets));
    }

    [Fact]
    public void RepeatedGroupsUseIndependentOffsets()
    {
        const string group = "all_sabers\r\nnone\n0\nlost\n1\nnone\n  20";
        string source = group + "\n" + group;
        var fields = AnimationRange.Sabers(source, new AssetIndex());
        Assert.Equal(12, fields.Count);
        Assert.Equal(source.Length - 2, fields[^1].Offset);
        Assert.Contains("missing lost", fields[2].Name);
        Assert.True(fields[^1].Accepts("-999"));
        Assert.Empty(AnimationRange.Sabers(source[..^2], new AssetIndex()));
    }
}
