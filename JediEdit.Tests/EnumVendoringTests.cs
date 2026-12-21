using System.Text.Json;
using JediEdit.Services;
using JediEdit.Tests.EnumVendoring;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Vendors mbii-foundry enum metadata into Templates/enums/*.json (plan §3.3).
/// Uses the schema and data files vendored under Vendor/mbii-foundry, so no
/// sibling repository checkout is required.
/// </summary>
public class EnumVendoringTests
{
    [Fact]
    public void VendoredSources_ExistInRepo()
    {
        Assert.True(Directory.Exists(TestPaths.VendorDirectory), "Vendor/mbii-foundry is missing");
        foreach (var source in EnumVendor.Sources)
        {
            string schemaPath = Path.Combine(TestPaths.VendorDirectory, "schemas", "enums", source.SchemaFile);
            Assert.True(File.Exists(schemaPath), $"Missing vendored enum schema: {source.SchemaFile}");
        }
    }

    [Fact]
    public void VendoredFiles_ExistInRepo()
    {
        foreach (var source in EnumVendor.Sources)
        {
            string path = Path.Combine(TestPaths.RepoRoot, "Templates", "enums", source.EnumId + ".json");
            Assert.True(File.Exists(path), $"Missing vendored enum: {source.EnumId}");
        }
    }

    [Fact]
    public void VendoredFiles_ContainExpectedTokens()
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));

        Assert.NotNull(enums.GetEnum("weapons")!.Values.FirstOrDefault(v => v.Value == "WP_BLASTER"));
        Assert.NotNull(enums.GetEnum("attributes")!.Values.FirstOrDefault(v => v.Value == "MB_ATT_PISTOL"));
        Assert.NotNull(enums.GetEnum("classes")!.Values.FirstOrDefault(v => v.Value == "MB_CLASS_JEDI"));
        Assert.NotNull(enums.GetEnum("class_flags")!.Values.FirstOrDefault(v => v.Value == "CFL_NOPICKUPS"));
        Assert.NotNull(enums.GetEnum("force_powers")!.Values.FirstOrDefault(v => v.Value == "FP_ALL"));
        Assert.NotNull(enums.GetEnum("saber_styles")!.Values.FirstOrDefault(v => v.Value == "SS_MEDIUM"));

        var pistol = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_PISTOL");
        Assert.Equal("Pistol", pistol.Label);
        Assert.NotNull(pistol.Levels);
        Assert.Equal(3, pistol.Levels!.Count);

        // v2 foundry data carries max_level only on attributes that still
        // declare one; it is no longer part of the attributes enum schema.
        var ugl = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_UGL");
        Assert.Equal(3, ugl.MaxRank);

        var heal = enums.GetEnum("attributes")!.Values.First(v => v.Value == "MB_ATT_FP_HEAL");
        Assert.Equal("Force Heal", heal.Label);
        Assert.Equal(3, heal.Levels!.Count);

        // Data-only descriptions are used when the newer overview field is empty.
        var shock = enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_SHOCKTROOPER");
        Assert.Contains("Shock Trooper", shock.Description);
    }

    [CorpusFact]
    public void Regeneration_IsIdempotent()
    {
        string vendor = TestPaths.VendorDirectory;

        string outputDir = Path.Combine(Path.GetTempPath(), "jediedit-tests", "vendor-" + Guid.NewGuid().ToString("N"));
        try
        {
            EnumVendor.VendorAll(vendor, outputDir, corpusDir: TestPaths.ExampleFiles);

            foreach (var source in EnumVendor.Sources)
            {
                string regenerated = File.ReadAllText(Path.Combine(outputDir, source.EnumId + ".json"));
                string committed = File.ReadAllText(
                    Path.Combine(TestPaths.RepoRoot, "Templates", "enums", source.EnumId + ".json"));

                Assert.True(
                    Normalized(regenerated) == Normalized(committed),
                    $"Templates/enums/{source.EnumId}.json is out of date with Vendored source metadata; run the vendor step.");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(outputDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// Regeneration entry point: run with JEDITEDIT_REGEN_ENUMS=1 to rewrite the
    /// committed Templates/enums/*.json from the vendored schema/data metadata
    /// (plan §3.3: "a small CLI/test regenerates them when the reference headers change").
    /// </summary>
    [Fact]
    public void VendorStep()
    {
        if (Environment.GetEnvironmentVariable("JEDITEDIT_REGEN_ENUMS") != "1")
        {
            return;
        }

        string vendor = TestPaths.VendorDirectory;
        EnumVendor.VendorAll(vendor, Path.Combine(TestPaths.RepoRoot, "Templates", "enums"), corpusDir: TestPaths.ExampleFiles);
    }

    private static string Normalized(string json) =>
        JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(json));
}
