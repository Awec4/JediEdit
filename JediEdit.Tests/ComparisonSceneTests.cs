using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Xunit;

namespace JediEdit.Tests;

public sealed class ComparisonSceneTests
{
    [Fact]
    public void RepeatedSceneWritesLocalMeasurements()
    {
        var first = ComparisonScene.Synthetic();
        var second = ComparisonScene.Synthetic();
        var result = first.Compare(second);
        var folder = Directory.CreateDirectory(Path.Combine(TestPaths.RepoRoot, "obj", "agent"));
        File.WriteAllText(Path.Combine(folder.FullName, "comparison.json"), JsonSerializer.Serialize(new
        {
            First = first.Sheet, Second = second.Sheet, Bind = ComparisonScene.Synthetic(0).Sheet,
            result, GameReference = "missing", ModViewReference = "missing", Platform = Environment.OSVersion.ToString()
        }, new JsonSerializerOptions { WriteIndented = true }));
        Assert.Equal(JsonSerializer.Serialize(first.Sheet), JsonSerializer.Serialize(second.Sheet));
        Assert.False(result.StageMismatch || result.MaskMismatch || result.PoseDrift);
        Assert.All(result.PatchDelta.Concat(result.FogDelta), d => Assert.Equal(0, d));
        Assert.NotEqual(ComparisonScene.Synthetic(0).Grip, first.Grip);
    }

    [Fact]
    public void RejectsDifferentFrameBeforeMeasuringAndDetectsPerturbations()
    {
        var scene = ComparisonScene.Synthetic();
        Assert.Throws<InvalidDataException>(() => scene.Compare(ComparisonScene.Synthetic(0)));
        Assert.Throws<InvalidDataException>(() => scene.Compare(scene with { Backend = "GL" }));
        Assert.Throws<InvalidDataException>(() => scene.Compare(scene with { Build = "fixture v2" }));
        Assert.False(scene.Compare(scene with { Joint = scene.Joint + Vector2.UnitX }).PoseDrift);
        var changed = scene with { Stages = scene.Stages.Reverse().ToArray(), Masks = [],
            Grip = scene.Grip + 2 * Vector2.UnitX, Patch = [224, 119, 64, 255], Fog = [.. scene.Fog] };
        changed.Fog[6]++;
        var result = scene.Compare(changed);
        Assert.True(result.StageMismatch && result.MaskMismatch && result.PoseDrift);
        Assert.Equal(-1, result.PatchDelta[1]);
        Assert.Equal(1, result.FogDelta[6]);
    }
}
