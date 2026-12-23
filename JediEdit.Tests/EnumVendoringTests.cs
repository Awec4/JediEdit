using System.Text.Json;
using JediEdit.Services;
using JediEdit.Models.Game;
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
        Assert.DoesNotContain(enums.GetEnum("force_powers")!.Values, v => v.Value == "FP_ALL");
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
        var soldier = enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_SOLDIER");
        Assert.Contains("Soldier", soldier.Description);
        Assert.Equal("Imperial Medic", enums.GetEnum("classes")!.Values.First(v => v.Value == "MB_CLASS_IMPMEDIC").Label);
    }

    [Fact]
    public void GameLists_ResolveIndependentlyAndKeepModeHints()
    {
        var enums = new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
        var ja = enums.ForGame(GameKind.JA);
        var mb = enums.ForGame(GameKind.MB2);
        var swgl = enums.ForGame(GameKind.SWGL);
        Assert.DoesNotContain(ja.GetEnum("weapons")!.Values, v => v.Value is "WP_CLONERIFLE" or "WP_MIRV");
        Assert.Contains(ja.GetEnum("weapons")!.Values, v => v.Value == "WP_BRYAR_OLD" && v.Mode == "mp");
        Assert.Contains(swgl.GetEnum("weapons")!.Values, v => v.Value == "WP_CLONERANDOM" && v.Mode == "sp");
        Assert.DoesNotContain(mb.GetEnum("weapons")!.Values, v => v.Value is "WP_NUM_WEAPONS" or "WP_ATST_MAIN");
        Assert.Contains(mb.GetEnum("weapons")!.Values, v => v.Value == "WP_FA3_FLECHETTE");
        Assert.Contains(mb.GetEnum("attributes")!.Values, v => v.Value == "MB_ATT_TEMP_PSHIELD");
        Assert.Contains(mb.GetEnum("classes")!.Values, v => v.Value == "MB_CLASS_OPERATIVE" && v.Description == "Operative class.");
        Assert.Contains(mb.GetEnum("force_powers")!.Values, v => v.Value == "FP_SUMMON");
        Assert.Contains(mb.GetEnum("npc_classes")!.Values, v => v.Value == "CLASS_ADEPT");
        Assert.Contains(mb.GetEnum("npc_classes")!.Values, v => v.Value == "CLASS_ALORA" && v.Mode == null);
        Assert.Contains(mb.GetEnum("npc_teams")!.Values, v => v.Value == "TEAM_PLAYER");
        Assert.DoesNotContain(mb.GetEnum("npc_teams")!.Values, v => v.Value is "player" or "NPCTEAM_PLAYER");
        Assert.Contains(ja.GetEnum("npc_teams")!.Values, v => v.Value == "player" && v.Mode == "sp");
        Assert.Contains(swgl.GetEnum("force_powers")!.Values, v => v.Value == "FP_FEAR" && v.Mode == "sp");
        Assert.DoesNotContain(ja.GetEnum("force_powers")!.Values, v => v.Value is "FP_FEAR" or "FP_ALL");
        Assert.DoesNotContain(ja.GetEnum("veh_types")!.Values, v => v.Value == "VH_DEKA");
        Assert.Contains(swgl.GetEnum("sab_saber_types")!.Values, v => v.Value == "SABER_INQUISITOR");
        Assert.Equal(["SABER_SINGLE", "SABER_STAFF"], mb.GetEnum("sab_saber_types")!.Values.Select(v => v.Value));
        Assert.Contains(ja.GetEnum("npc_saber_styles")!.Values, v => v.Value == "4" && v.Label == "Desann Style");
    }

    [Fact]
    public void Regeneration_IsIdempotent()
    {
        string vendor = TestPaths.VendorDirectory;

        string outputDir = Path.Combine(Path.GetTempPath(), "jediedit-tests", "vendor-" + Guid.NewGuid().ToString("N"));
        try
        {
            EnumVendor.VendorAll(vendor, outputDir);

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
        EnumVendor.VendorAll(vendor, Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
    }

    private static string Normalized(string json) =>
        JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(json));
}
