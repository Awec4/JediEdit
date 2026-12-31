using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed class HeuristicReviewTests
{
    private static GameEntry[] Entries() => Enumerable.Range(0, 40).Select(i =>
    {
        string weapon = i < 20 ? "WP_SABER" : "WP_DISRUPTOR";
        int health = i < 20 ? 100 : 200;
        string text = $"ClassInfo\n{{\n name c{i}\n model {(i < 20 ? "light" : "heavy")}\n" +
            $" weapons \"{weapon}{(i == 0 ? " | WP_BLASTER" : "")}\"\n maxhealth {health}\n maxarmor {health / 2}\n" +
            $" spinEnabled 1\n forcepool {(i % 2 == 0 ? 20 : 180)}\n forceregen 1\n speed {(i == 3 ? 4 : 1)}\n" +
            (i % 20 < 15 ? " skin default\n" : "") + "}\n";
        return new GameEntry(new GameFile(Encoding.UTF8.GetBytes(text), $"c{i}.mbch", null, null, i));
    }).ToArray();

    [Fact]
    public void RanksStableDifferencesAndFlagsCircularityWithoutEditingWeights()
    {
        var templates = TestApp.Templates();
        var profile = new PowerProfile();
        profile.Components["maxarmor"].Weight = 3;
        string before = JsonSerializer.Serialize(profile);
        var entries = Entries();
        var result = HeuristicReview.Create(templates, templates.Enums, [.. entries, entries[0]],
            [.. EntryTheme.Examples.Take(2), new("Everyone", "mbch", "maxhealth >= 10", [], [])], new(),
            profiles: new Dictionary<string, PowerProfile> { ["mbch"] = profile });
        ReviewField Field(string id) => result.Fields.Single(f => f.Field == "mbch." + id);
        Assert.Equal(20, result.Overlaps.Single(p => p.Key.First.Name == "Duelist" && p.Key.Second.Name == "Everyone").Value);
        Assert.Equal(.5, Field("maxhealth").Separation);
        Assert.Equal(0d, Field("forceregen").Separation);
        Assert.True(Array.IndexOf(result.Fields, Field("maxhealth")) < Array.IndexOf(result.Fields, Field("forceregen")));
        Assert.Contains(ReviewFinding.DefiningFilter, Field("weapons").Findings.Keys);
        Assert.Contains(ReviewFinding.RareCombinations, Field("weapons").Findings.Keys);
        Assert.Contains(ReviewFinding.ReviewWeight, Field("maxarmor").Findings.Keys);
        Assert.Equal(3, Field("maxarmor").Weight);
        Assert.Contains(ReviewFinding.DoubleCounting, Field("maxhealth").Findings.Keys);
        Assert.Contains(ReviewFinding.NewCategory, Field("model").Findings.Keys);
        Assert.Contains(ReviewFinding.Outliers, Field("speed").Findings.Keys);
        Assert.Contains(ReviewFinding.Defaults, Field("spinEnabled").Findings.Keys);
        Assert.Contains(ReviewFinding.Omissions, Field("attributes").Findings.Keys);
        Assert.Null(Field("forcepool").Separation);
        Assert.Null(Field("skin").Separation);
        Assert.Equal(before, JsonSerializer.Serialize(profile));
    }

    [Fact]
    public void ThresholdsAreInclusiveAndUnsafeScalesAreReported()
    {
        var templates = TestApp.Templates();
        var entries = Entries();
        foreach (var e in entries)
            e.File.ReplaceDocument(e.File.ParseText(e.File.CurrentText.Replace("forceregen 1", "forceregen 0")));
        ReviewField[] Run(ReviewThresholds limits) => HeuristicReview.Create(templates, templates.Enums, entries,
            EntryTheme.Examples.Take(2), limits).Fields;
        var fields = Run(new(15, .75));
        Assert.Equal(0d, fields.Single(f => f.Field == "mbch.skin").Separation);
        Assert.Contains(ReviewFinding.NearZero, fields.Single(f => f.Field == "mbch.forceregen").Findings.Keys);
        Assert.All(Run(new(Groups: 3)), f => Assert.Null(f.Separation));
        Assert.Throws<ArgumentException>(() => Run(new(Coverage: double.NaN)));
    }
}
