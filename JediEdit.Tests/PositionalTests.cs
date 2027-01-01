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
    public void EventRangesMatchReopenedEffects()
    {
        const string source = "include hero\nUPPEREVENTS\n{\nRUN AEV_EFFECT 1 old none 90 // keep\nRUN AEV_FOOTSTEP 1 left 100\nRUN AEV_UNKNOWN 2 xyz\nRUN AEV_SOUND 2 a.wav 0 0 100\n}";
        var fields = AnimationRange.Events(source);
        Assert.Equal(12, fields.Count);
        string changed = source.Remove(fields[1].Offset, 3).Insert(fields[1].Offset, "new");
        Assert.Equal(source.Replace("old", "new"), changed);
        var events = Services.Preview.AnimationEvents.Parse(changed, [new("RUN", 5, 2, 0, -10)], []).Effects;
        Assert.Equal("new", Assert.Single(events).Effect);
        Assert.Empty(Services.Preview.AnimationEvents.Parse(changed, [new("RUN", 5, 1, 0, -10)], []).Effects);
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
