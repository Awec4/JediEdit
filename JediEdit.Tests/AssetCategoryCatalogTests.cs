using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetCategoryCatalogTests : TempFolderTests
{
    private TemplateService Load() => new(Path.Combine(_dir, "formats"), new EnumDataService(Path.Combine(_dir, "enums")));

    private const string Models = """
        {
          "Version":1, "Id":"model", "Label":"Meshes", "Order":1,
          "RefKinds":["modelPath"], "EntryExtensions":[], "PathExtensions":[".md3"],
          "MatchMode":"First", "Fallback":"unknown",
          "Categories":[{"Id":"droid","Label":"Droids"},{"Id":"unknown","Label":"Other"}],
          "Rules":[{"Include":"shared/folders"},{"Category":"unknown","When":{"PathPrefix":"models/"}}]
        }
        """;

    [Fact]
    public void CustomCategoriesDriveBrowserAndPickerInDeclarationOrder()
    {
        WriteText("asset-categories/models.json", Models);
        WriteText("asset-categories/shared/folders.json", """
            {"Rules":[{"Category":"droid","When":{"PathPrefix":"models/bots/"},"Unless":{"NameSuffix":"_part.md3"}}]}
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var browser = new AssetBrowserViewModel(null, templates: templates);
        Assert.Equal(["All assets", "Meshes"], browser.AssetTypes);
        browser.AssetType = "Meshes";
        Assert.Equal(["All categories", "Droids", "Other"], browser.Categories.Select(c => c.Label));
        var index = new AssetIndex { Catalog = templates.Categories };
        var picker = AssetCategorySource.For(index, "modelPath")!;
        Assert.Same(browser.Categories, picker.Options);
        Assert.Null(picker.Filter(AssetCategory.Any));
        var filter = picker.Filter(picker.Options[1])!;
        Assert.True(filter(@"MODELS\Bots\walker.md3"));
        Assert.False(filter("models/bots/walker_part.md3"));
        Assert.Equal(picker.Options[2].Tag, index.Categories.Model("other.md3"));
        Assert.Null(AssetCategorySource.For(index, "effect"));
    }

    [Theory]
    [InlineData("First")]
    [InlineData("Accumulate")]
    public void ShaderDirectoryReuseRespectsEarlierRulesExclusionsAndAccumulation(string mode)
    {
        WriteText("asset-categories/shaders.json", $$$"""
            {
              "Version":1, "Id":"shader", "Label":"Shaders", "Order":1,
              "RefKinds":["shader"], "EntryExtensions":[".shader"], "PathExtensions":[".png"], "MatchMode":"{{{mode}}}",
              "Fallback":"other", "Categories":[{"Id":"a","Label":"A"},{"Id":"b","Label":"B"},{"Id":"other","Label":"Other"}],
              "Rules":[
                {"Category":"a","When":{"PathPrefix":["maps/special","textures/"]}},
                {"Category":"b","When":{"PathPrefix":"maps/"}},
                {"Category":"b","When":{"PathPrefix":"textures/"},"Unless":{"NameSuffix":"_mask.png"}},
                {"Category":"a","When":{"PathPrefix":"icons/"},"Unless":{"NameSuffix":"_mask.png"}},
                {"Category":"b","When":{"PathPrefix":"icons/"}}
              ]
            }
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var index = new AssetIndex { Catalog = templates.Categories };
        var type = index.Catalog.Find("shader")!;
        var a = type.Require("a");
        var b = type.Require("b");
        var both = mode == "First" ? a : a | b;
        var tags = index.Categories;
        Assert.Equal(b, tags.Shader("maps/ordinary.png"));
        Assert.Equal(both, tags.Shader("maps/special1.png"));
        Assert.Equal(both, tags.Shader("textures/one.png"));
        Assert.Equal(a, tags.Shader(@"Textures\one_mask.png"));
        Assert.Equal(both, tags.Shader("icons/two.png"));
        Assert.Equal(b, tags.Shader("icons/two_mask.png"));
    }

    [Fact]
    public void UnrestrictedContentRulesStillInspectCustomFields()
    {
        WriteText("asset-categories/effects.json", """
            {
              "Version":1, "Id":"effect", "Label":"FX", "Order":1,
              "RefKinds":["effect"], "EntryExtensions":[".efx"], "MatchMode":"Accumulate",
              "Fallback":"other", "Categories":[{"Id":"hit","Label":"Hit"},{"Id":"other","Label":"Other"}],
              "Rules":[], "ContentRules":[{"Category":"hit","When":{"ValueEquals":"plasma"}}]
            }
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var file = new GameFile("line\n{\n custom plasma\n}\n"u8.ToArray(), "effects/test.efx", null, null, 0);
        var index = new AssetIndex([file]) { Catalog = templates.Categories };
        Assert.Equal(index.Catalog.Find("effect")!.Require("hit"), index.Categories.Effect("test"));
    }

    [Fact]
    public void EditedSaberReferencesRefreshCustomMuzzleAndShaderFacts()
    {
        WriteText("asset-categories/effects.json", """
            {
              "Version":1,"Id":"effect","Label":"FX","Order":1,"RefKinds":["effect"],
              "EntryExtensions":[".efx"],"MatchMode":"Accumulate","Fallback":"other",
              "Categories":[{"Id":"muzzle","Label":"Muzzle"},{"Id":"saber","Label":"Saber"},
                            {"Id":"shot","Label":"Shot"},{"Id":"other","Label":"Other"}],
              "Rules":[{"Category":"muzzle","When":{"Fact":"hasSaberSibling"}},
                       {"Category":"shot","When":{"Fact":"hasMuzzleSibling"}}]
            }
            """);
        WriteText("asset-categories/shaders.json", """
            {
              "Version":1,"Id":"shader","Label":"Shaders","Order":2,"RefKinds":["shader"],
              "EntryExtensions":[".shader"],"MatchMode":"First","Fallback":"other",
              "Categories":[{"Id":"blade","Label":"Blade"},{"Id":"other","Label":"Other"}],
              "Rules":[{"Category":"blade","When":{"Fact":"hasMuzzleSibling"}}]
            }
            """);
        WriteText("formats/custom.json", """
            {"Format":"custom","Extensions":[".custom"],
             "Fields":[{"Field":"blade","Type":"effectRef","AssetRoles":["saber"]}]}
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var file = new GameFile("blade a/start\n"u8.ToArray(), "test.custom", null, null, 0);
        var index = new AssetIndex([file]) { Catalog = templates.Categories };
        index.Add(AssetKind.Effect, "a/flash");
        var blade = index.Catalog.Find("shader")!.Require("blade");
        var shot = index.Catalog.Find("effect")!.Require("shot");
        Assert.Equal(blade, index.Categories.Shader("a/glow"));
        Assert.False((index.Categories.Effect("a/rings") & shot).IsZero);
        file.ReplaceDocument(file.ParseText("blade b/start\n"));
        Assert.NotEqual(blade, index.Categories.Shader("a/glow"));
        Assert.True((index.Categories.Effect("a/rings") & shot).IsZero);
    }

    [Fact]
    public void IndependentRolesBeyondOneMachineWordCombineWithCustomContentAndReferences()
    {
        var items = Enumerable.Range(0, 70).Select(i => new { Id = $"id{i}", Label = $"Role {i}" });
        WriteText("asset-categories/effects.json", $$$"""
            {
              "Version":1, "Id":"effect", "Label":"FX", "Order":1,
              "RefKinds":["effect"], "EntryExtensions":[".efx"], "MatchMode":"Accumulate",
              "Fallback":"id0", "Categories":{{{JsonSerializer.Serialize(items)}}},
              "Rules":[{"Category":"id1","When":{"NamePrefix":"bolt"}}],
              "ContentRules":[{"Category":"id69","When":{"Primitive":"line","Field":"style","ValueEquals":"plasma"}}],
              "SupplementalRoles":["id69"]
            }
            """);
        WriteText("formats/custom.json", """
            {"Format":"custom","Extensions":[".custom"],
             "Fields":[{"Field":"shot","Type":"effectRef","AssetRoles":["id65"]}]}
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var index = new AssetIndex([
            new GameFile("shot bolt\n"u8.ToArray(), "gun.custom", null, null, 0),
            new GameFile("line\n{\n style plasma\n}\n"u8.ToArray(), "effects/bolt.efx", null, null, 0)
        ]) { Catalog = templates.Categories };
        var type = templates.Categories.ForExtension(".efx")!;
        var tags = index.Categories.Effect("bolt");
        Assert.Equal(["id1", "id65", "id69"], type.Options.Skip(1).Where(c => c.Matches(tags)).Select(c => c.Id));
    }

    [Theory]
    [InlineData("""{"Category":"missing","When":{"PathPrefix":"test"}}""", "Unknown model category")]
    [InlineData("""{"Category":"droid","When":{"Fact":"missing"}}""", "Unknown fact")]
    [InlineData("""{"Category":"droid","When":{"PathRegex":"["}}""", "pattern")]
    [InlineData("""{"Category":"droid","When":{"Typo":"test"}}""", "Unknown condition")]
    [InlineData("""{"Category":"droid","When":{"Fact":"mapProp"}}""", "FallbackRules")]
    [InlineData("""{"Include":"shared/folders"}""", "circular")]
    public void InvalidRulesDisableOnlyTheirType(string rule, string message)
    {
        WriteText("asset-categories/models.json", Models);
        WriteText("asset-categories/shared/folders.json", "{\"Rules\":[" + rule + "]}");
        WriteText("asset-categories/shaders.json", Models.Replace("modelPath", "shader").Replace("\"model\"", "\"shader\"")
            .Replace("Meshes", "Materials").Replace("""{"Include":"shared/folders"},""", ""));
        var templates = Load();
        Assert.Contains(message, Assert.Single(templates.LoadProblems), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("shader", Assert.Single(templates.Categories.Types).Id);
    }

    [Fact]
    public void CustomEvidenceAndContentWorkWithoutBuiltInEffectIds()
    {
        WriteText("asset-categories/effects.json", """
            {
              "Version":1, "Id":"effect", "Label":"FX", "Order":1,
              "RefKinds":["effect"], "EntryExtensions":[".efx"], "MatchMode":"Accumulate",
              "Fallback":"other", "Categories":[{"Id":"other","Label":"Other"},
                {"Id":"pulse","Label":"Pulse"},{"Id":"combo","Label":"Combo"}],
              "Rules":[], "ContentRules":[{"Category":"pulse","When":{"Primitive":"flash"}}],
              "EvidenceRules":[{"Id":"spark","When":{"Field":"shader","ResourceSuffix":"fizz"}}],
              "Combinations":[{"Category":"combo","All":["spark"],"Hints":["pulse"]}]
            }
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var index = new AssetIndex([
            new GameFile("Flash\n{\n}\n"u8.ToArray(), "effects/plain.efx", null, null, 0),
            new GameFile("Flash\n{\n shader gfx/bluefizz.tga\n}\n"u8.ToArray(), "effects/test.efx", null, null, 0)
        ]) { Catalog = templates.Categories };
        var type = index.Catalog.Find("effect")!;
        Assert.Equal(type.Require("pulse"), index.Categories.Effect("plain"));
        Assert.Equal(type.Require("combo") | type.Require("pulse"), index.Categories.Effect("test"));
    }

    [Fact]
    public void MapAndStageSettingsOverrideTheShippedConventions()
    {
        WriteText("asset-categories/models.json", Models.Replace("\"Rules\"", "\"Maps\":{\"FolderMinimum\":2},\"Rules\""));
        WriteText("asset-categories/shared/folders.json", """
            {"Rules":[{"Category":"droid","When":{"Fact":"mapFolder"}}]}
            """);
        WriteText("asset-categories/shaders.json", """
            {
              "Version":1, "Id":"shader", "Label":"Materials", "Order":2,
              "RefKinds":["shader"], "EntryExtensions":[".shader"], "MatchMode":"First",
              "Fallback":"other", "Categories":[{"Id":"other","Label":"Other"},{"Id":"glow","Label":"Glow"}],
              "Rules":[], "StageDefaults":{"$custom":"glow"}, "TerrainShader":"land/{name}",
              "FallbackRules":[{"Category":"glow","When":{"PathSuffix":".png","Fact":"terrainMask"}}]
            }
            """);
        var templates = Load();
        Assert.Empty(templates.LoadProblems);
        var profile = new GameProfile(new ProfileSettings());
        profile.Assets.Catalog = templates.Categories;
        profile.Assets.Add(AssetKind.Map, "mp_xy");
        profile.AddFile(new GameFile("plain\n{\n {\n map $custom\n }\n}\nland/hill\n{\n}\n"u8.ToArray(),
            "scripts/test.shader", null, null, 0));
        var categories = profile.Assets.Categories;
        Assert.Equal(templates.Categories.Find("model")!.Require("droid"), categories.Model("models/xy/test.md3"));
        var glow = templates.Categories.Find("shader")!.Require("glow");
        Assert.Equal(glow, categories.Shader("plain"));
        Assert.Equal(glow, categories.Shader("hill.png"));
    }

    [Fact]
    public void RejectsDuplicateLabelsOverlappingPathsAndUnsupportedSections()
    {
        WriteText("asset-categories/shared/folders.json", """{"Rules":[]}""");
        WriteText("asset-categories/models.json", Models.Replace("Droids", "Other"));
        Assert.Contains("duplicate category", Assert.Single(Load().LoadProblems));
        WriteText("asset-categories/models.json", Models.Replace("\"Rules\"", "\"ContentRules\":[{}],\"Rules\""));
        Assert.Contains("Unsupported", Assert.Single(Load().LoadProblems));
        WriteText("asset-categories/models.json", Models);
        WriteText("asset-categories/shaders.json", Models.Replace("modelPath", "shader")
            .Replace("\"model\"", "\"shader\"").Replace("Meshes", "Materials"));
        Assert.Contains("extension", Assert.Single(Load().LoadProblems));
    }

    [Fact]
    public void DuplicateIdsAndInvalidFieldRolesProduceDiagnostics()
    {
        WriteText("asset-categories/models.json", Models.Replace("\"unknown\"", "\"droid\""));
        WriteText("formats/custom.json", """
            {"Format":"custom","Extensions":[".custom"],
             "Fields":[{"Field":"shot","Type":"effectRef","AssetRoles":["bogus"]}]}
            """);
        var templates = Load();
        Assert.Contains(templates.LoadProblems, p => p.Contains("duplicate category"));
        Assert.Contains(templates.LoadProblems, p => p.Contains("shot") && p.Contains("bogus"));
    }

    [Fact]
    public void LocalMeaningsAndSharedUnlistedKeysSurviveTemplateComposition()
    {
        var categories = new AssetCategories([
            new GameFile("ship\n{\n impactFX a\n muzzleEffect b\n}\n"u8.ToArray(), "ship.veh", null, null, 0),
            new GameFile("gun\n{\n impactFX c\n}\n"u8.ToArray(), "gun.vwp", null, null, 0),
            new GameFile("hilt\n{\n hitPersonEffect d\n blade2Effect e\n}\n"u8.ToArray(), "hilt.sab", null, null, 0),
            new GameFile("shotFX f\n"u8.ToArray(), "items.dat", null, null, 0),
            new GameFile("shotFX g\n"u8.ToArray(), "weapons.dat", null, null, 0)
        ]);
        var type = TemplateService.Default.Value.Categories.Find("effect")!;
        Assert.Equal(type.Require("vehicle"), categories.Effect("a"));
        Assert.Equal(type.Require("muzzle"), categories.Effect("b"));
        Assert.Equal(type.Require("impact"), categories.Effect("c"));
        Assert.Equal(type.Require("impact") | type.Require("saber"), categories.Effect("d"));
        Assert.Equal(type.Require("saber"), categories.Effect("e"));
        Assert.Equal(type.Fallback, categories.Effect("f"));
        Assert.Equal(type.Require("shot"), categories.Effect("g"));
    }
}
