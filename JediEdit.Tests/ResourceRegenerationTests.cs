using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public class ResourceRegenerationTests
{
    private static readonly EnumDataService Enums =
        TestApp.Enums().ForGame(GameKind.MB2);

    private static ResourceRegeneration.Result? Calculate(string classInfo, int frameMs = 0,
        Dictionary<string, int>? ranks = null) =>
        ResourceRegeneration.Calculate(
            FaParser.Parse("ClassInfo\r\n{\r\n" + classInfo + "\r\n}\r\n"), Enums, ranks, frameMs);

    private static double Rate(ResourceRegeneration.Result? result, RegenState state) =>
        result!.Rates.Single(r => r.State == state).PointsPerSecond;

    [Theory]
    [InlineData("resource resource_stamina\nattributes mb_att_stamina,2", RegenState.Resting, 7)]
    [InlineData("resource RESOURCE_STAMINA\nattributes MB_ATT_STAMINA,2", RegenState.Running, 4)]
    [InlineData("resource RESOURCE_STAMINA", RegenState.Sprinting, -4)]
    [InlineData("MBClass MB_CLASS_SBD", RegenState.Resting, 1)]
    [InlineData("attributes MB_ATT_RECHARGE,1", RegenState.Running, -1)]
    [InlineData("attributes MB_ATT_RECHARGE,3", RegenState.RunningFiring, -1)]
    [InlineData("attributes MB_RES_BATTERY,3", RegenState.LowPower, 8)]
    [InlineData("resource RESOURCE_SUPPLY", RegenState.Running, 6)]
    [InlineData("resource RESOURCE_ENERGY", RegenState.Resting, 5)]
    [InlineData("resource RESOURCE_STABILITY", RegenState.Resting, 3)]
    [InlineData("resource RESOURCE_STABILITY", RegenState.Running, 2)]
    [InlineData("resource RESOURCE_STABILITY\nforceregen 2", RegenState.Running, 4)]
    // The multiplier speeds up drains too.
    [InlineData("resource RESOURCE_BATTERY\nforceregen 2", RegenState.Running, -4)]
    [InlineData("resource RESOURCE_SUPPLY\nforceregen 0", RegenState.Resting, 6)]
    public void NominalRate_UsesResourceStateRankAndMultiplier(string classInfo, RegenState state, double expected) =>
        Assert.Equal(expected, Rate(Calculate(classInfo), state), 6);

    [Theory]
    [InlineData("forceregen 1", 150)]
    [InlineData("forceregen 2", 37)] // 150 / 2 / 2, truncated
    [InlineData("forceregen 2\nrankForceRegen 1,1.5,3\nattributes MB_ATT_REGEN,1", 75)]
    [InlineData("forceregen 2\nrankForceRegen 1,1.5,3\nattributes MB_ATT_REGEN,2", 50)]
    [InlineData("forceregen 2\nrankForceRegen 1\nattributes MB_ATT_REGEN,2", 37)]
    public void Force_AppliesBaseMultiplierBeforeRankMultiplier(string fields, int intervalMs)
    {
        var result = Calculate("MBClass MB_CLASS_JEDI\n" + fields);
        Assert.Equal(1000.0 / intervalMs, Rate(result, RegenState.Resting), 6);
        Assert.Equal(3000.0 / intervalMs, Rate(result, RegenState.Meditating), 6);
    }

    [Theory]
    [InlineData("MBClass MB_CLASS_SHOCKTROOPER", "RESOURCE_NONE")]
    [InlineData("MBClass MB_CLASS_SHOCKTROOPER\nattributes MB_ATT_CYBERNETICS,1", "RESOURCE_STABILITY")]
    [InlineData("MBClass MB_CLASS_SOLDIER\nattributes MB_RES_STABILITY,1", "RESOURCE_STABILITY")]
    public void Stability_ComesFromAnAttribute(string classInfo, string expected) =>
        Assert.Equal(expected, Calculate(classInfo)!.Resource);

    [Theory]
    [InlineData("MB_ATT_FUELREGEN", "MB_RES_ENERGY", "RESOURCE_ENERGY")]
    [InlineData("MB_RES_ENERGY", "MB_ATT_CYBERNETICS", "RESOURCE_STABILITY")]
    [InlineData("MB_RES_STABILITY", "MB_ATT_STAMINA", "RESOURCE_STAMINA")]
    [InlineData("MB_RES_STAMINA", "MB_ATT_WOOKIEE_FURY", "RESOURCE_RAGE")]
    [InlineData("MB_RES_RAGE", "MB_ATT_RECHARGE", "RESOURCE_BATTERY")]
    public void AttributePriority_FollowsTheGameOrder(string lower, string higher, string expected)
    {
        // The order in the file does not matter.
        Assert.Equal(expected, Calculate($"attributes {lower},1|{higher},2")!.Resource);
        var result = Calculate($"attributes {higher},2|{lower},1")!;
        Assert.Equal(expected, result.Resource);
        Assert.Equal(2, result.Rank);
    }

    [Fact]
    public void ServerFrames_LimitTheRate()
    {
        // 200 ms is not strictly past until the ninth 25 ms frame.
        Assert.Equal(1000.0 / 225, Rate(Calculate("resource RESOURCE_ENERGY", 25), RegenState.Resting), 6);
        Assert.Equal(40, Rate(Calculate("resource RESOURCE_FORCE\nforceregen 20", 25), RegenState.Resting), 6);
    }

    [Theory]
    [InlineData("attributes \"MB_ATT_FUELREGEN,1 | MB_RES_STAMINA,2\"", "RESOURCE_STAMINA", 2)]
    [InlineData("attributes MB_ATT_STAMINA,3|MB_RES_STAMINA,1", "RESOURCE_STAMINA", 1)]
    [InlineData("attributes MB_ATT_FUELREGEN", "RESOURCE_FUEL", 3)]
    [InlineData("MBClass mb_class_mandalorian\nattributes MB_ATT_FUELREGEN,0", "RESOURCE_FUEL", 0)]
    // The resource key replaces the type and keeps the attribute's rank.
    [InlineData("resource RESOURCE_FUEL\nattributes MB_RES_ENERGY,2", "RESOURCE_FUEL", 2)]
    [InlineData("resource RESOURCE_MANA", "RESOURCE_NONE", 0)]
    [InlineData("name x", "RESOURCE_FORCE", 0)]
    public void ResourceAndRank_FollowGamePrecedence(string classInfo, string resource, int rank)
    {
        var result = Calculate(classInfo)!;
        Assert.Equal(resource, result.Resource);
        Assert.Equal(rank, result.Rank);
    }

    [Fact]
    public void ExtraRegeneration_IsSeparateFromMultiplier()
    {
        var result = Calculate("resource RESOURCE_AGILITY\nforceregen 4\nresourceRegenAmount 2\nresourceRegenRate 500\n" +
            "rankResourceRegenAmount 3,5,7\nattributes MB_ATT_RESOURCE_REGEN_AMOUNT,2")!;
        Assert.Empty(result.Rates);
        Assert.Equal(10, result.ExtraPointsPerSecond, 6);
    }

    [Fact]
    public void SuppliedRanks_ReplaceAuthoredRanks() =>
        Assert.Equal(9, Rate(Calculate("attributes MB_ATT_STAMINA,1", 0,
            new() { ["MB_ATT_STAMINA"] = 3 }), RegenState.Resting), 6);

    [Fact]
    public void Form_ShowsRatesForUnsavedEditsWithoutWriting()
    {
        const string raw = "ClassInfo\r\n{\r\n\tname x\r\n\tresource  resource_stamina\r\n\tattributes mb_att_stamina , 2 | MB_ATT_PISTOL,1\r\n}\r\n";
        string root = Path.Combine(TestPaths.RepoRoot, "Templates");
        var all = new EnumDataService(Path.Combine(root, "enums"));
        var template = new TemplateService(Path.Combine(root, "formats"), all).FindForExtension(".mbch")!;
        var file = new GameFile(System.Text.Encoding.ASCII.GetBytes(raw), "x.mbch", null, null, 0);
        var form = new EntryFormViewModel(file, template, all, new AssetIndex(), () => { });
        FieldViewModel Field(string key) => form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key);
        var resource = Field("resource");

        // The space before the comma leaves the default rank of 3, as in the game.
        Assert.StartsWith("Stamina, rank 3: points per second", resource.Note);
        form.Commit();
        Assert.False(file.HasPendingEdits);
        Assert.Equal(raw, file.Document.Serialize());

        ((EnumFieldViewModel)resource).Selected =
            ((EnumFieldViewModel)resource).Options.Single(o => o.Value == "RESOURCE_AGILITY");
        Assert.Equal("Agility: no built-in regeneration.", resource.Note);
        Assert.Equal(raw, file.Document.Serialize());

        ((EnumFieldViewModel)resource).Selected =
            ((EnumFieldViewModel)resource).Options.Single(o => o.Value == "RESOURCE_SUPPLY");
        string before = resource.Note;
        Field("forceregen").Value = "2";
        Assert.NotEqual(before, resource.Note);
        Field("isCustomBuild").Value = "1";
        Assert.Contains("Custom build", resource.Note);
        // Rank fields carry their own fallback notes (AUD-22); no other field is noted.
        Assert.All(form.Sections.SelectMany(s => s.Fields)
            .Where(f => f != resource && f.FieldTemplate.Relations?.Any(r => r.FallsBackTo != null) != true),
            f => Assert.False(f.HasNote));
    }

    [Fact]
    public void Describe_ExplainsMissingRatesAndExtraRegeneration()
    {
        Assert.Contains("unknown", ResourceRegeneration.Describe(Calculate("MBClass MB_CLASS_IMPMEDIC"), Enums, false));
        string text = ResourceRegeneration.Describe(
            Calculate("resource RESOURCE_SUPPLY\nresourceRegenAmount 2\nresourceRegenRate 500"), Enums, false);
        Assert.Contains("Resting or walking: +6", text);
        Assert.Contains("Resource Regen fields: +4", text);
    }

    [Fact]
    public void UnknownDefaultResource_HasNoResult()
    {
        Assert.Null(Calculate("MBClass MB_CLASS_IMPMEDIC"));
        Assert.Equal("RESOURCE_SUPPLY", Calculate("MBClass MB_CLASS_IMPMEDIC\nresource RESOURCE_SUPPLY")!.Resource);
        Assert.Null(ResourceRegeneration.Calculate(FaParser.Parse("name x\r\n"), Enums));
    }

    [Fact]
    public void EnumMetadata_ReferencesKnownTokens()
    {
        var resources = Enums.GetEnum("resources")!.Values;
        var attributes = Enums.GetEnum("attributes")!.Values.Select(v => v.Value).ToHashSet();
        Assert.All(resources.SelectMany(r => r.Regeneration?.RankAttributes ?? []), a => Assert.Contains(a, attributes));
        Assert.Equal(["RESOURCE_DEKASHIELD", "RESOURCE_DURABILITY", "RESOURCE_AGILITY"],
            resources.Where(r => r.IsIncomplete).Select(r => r.Value));
        var classes = Enums.GetEnum("classes")!.Values;
        Assert.All(classes.Where(c => c.DefaultResource != null),
            c => Assert.Contains(resources, r => r.Value == c.DefaultResource));
        Assert.Equal(["MB_CLASS_IMPMEDIC", "MB_CLASS_REBMEDIC"],
            classes.Where(c => c.DefaultResource == null).Select(c => c.Value));
    }
}
