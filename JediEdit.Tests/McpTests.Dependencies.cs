using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed partial class McpTests
{
    private static McpAsset Effect(string name, string lines) =>
        new($"effects/{name}.efx", $"FxRunner\n{{\n{lines}\n}}\n");

    private static McpAsset Shader(string name, string material, string image) =>
        new($"shaders/{name}.shader", $"{material}\n{{\n {{\n  map {image}\n }}\n}}\n");

    private void LoadArchive(params (string Name, byte[] Bytes)[] entries)
    {
        string path = Path.Combine(_dir, "zz_profile.pk3");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, bytes) in entries)
        {
            using var stream = archive.CreateEntry(name).Open();
            stream.Write(bytes);
        }
        _profile.Pk3Paths.Add(path);
    }

    private static string[] Messages(string response, string kind = "Warnings")
    {
        using var result = JsonDocument.Parse(response);
        return result.RootElement.GetProperty(kind).EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    [Fact]
    public void EffectsFollowProfileAndProposedFilesInEitherOrderWithoutLeakingBetweenCalls()
    {
        var saved = Effect("middle", "playfx child");
        var old = Effect("child", "sound sound/old.wav");
        LoadArchive((saved.Path, Encoding.UTF8.GetBytes(saved.Text)), (old.Path, Encoding.UTF8.GetBytes(old.Text)),
            ("textures/pixel.tga", [1]));
        var root = Effect("root", "playfx middle");
        var child = Effect("child", "shader gfx/glow");
        var shader = Shader("glow", "gfx/glow", "textures/pixel");
        var tools = Tools();
        Assert.Contains(Messages(tools.Validate([root])), m => m.Contains("root → middle → child → sound/old.wav"));
        Assert.Empty(Messages(tools.Validate([root, child, shader])));
        Assert.Empty(Messages(tools.Validate([shader, child, root])));
        Assert.Contains(Messages(tools.Validate([root, child])), m => m.Contains("Missing shader 'gfx/glow'"));
        Assert.Contains(Messages(tools.Validate([root])), m => m.Contains("sound/old.wav"));
        Assert.DoesNotContain("glow.shader", tools.Search("glow"));

        string response = tools.Save("effects.pk3", [root, child, shader]);
        Assert.Empty(Messages(response, "Errors"));
        Assert.Empty(Messages(response));
        using var output = ZipFile.OpenRead(Path.Combine(_dir, "effects.pk3"));
        Assert.Equal(3, output.Entries.Count);
        Assert.Null(output.GetEntry(saved.Path));
    }

    [Fact]
    public void EffectDependencyScanUsesLastDuplicateEffectInOneArchive()
    {
        var shadowed = Effect("child", "sound sound/shadowed.wav");
        var winner = Effect("child", "sound sound/winner.wav");
        LoadArchive((shadowed.Path, Encoding.UTF8.GetBytes(shadowed.Text)),
            (winner.Path, Encoding.UTF8.GetBytes(winner.Text)));
        var warnings = Messages(Tools().Validate([Effect("root", "playfx child")]));
        Assert.Contains(warnings, w => w.Contains("root → child → sound/winner.wav"));
        Assert.DoesNotContain(warnings, w => w.Contains("shadowed.wav"));
    }

    [Fact]
    public void CyclesAndMissingDependenciesRemainWarningsDuringExport()
    {
        var tools = Tools();
        McpAsset[] package = [Effect("a", "playfx b"), Effect("b", "playfx a\nmodel models/absent.md3")];
        var warnings = Messages(tools.Validate(package));
        Assert.Contains(warnings, m => m.Contains("a → b → a"));
        Assert.Contains(warnings, m => m.Contains("Missing model 'models/absent.md3'"));
        Assert.Equal(warnings, Messages(tools.Save("cycle.pk3", package)));
        Assert.True(File.Exists(Path.Combine(_dir, "cycle.pk3")));
    }

    [Fact]
    public void ShaderReplacementMasksOldDefinitionsAndResolvesRendererCompanions()
    {
        var old = Shader("original", "gfx/old", "$whiteimage");
        LoadArchive((old.Path, Encoding.UTF8.GetBytes(old.Text)));
        var tools = Tools();
        var root = Effect("root", "shader gfx/old");
        var replacement = Shader("ORIGINAL", "gfx/new", "textures/missing");
        var material = replacement with { Path = "shaders/original.mtr" };
        var warnings = Messages(tools.Validate([root, replacement, material]));
        Assert.Contains(warnings, m => m.Contains("Missing shader 'gfx/old'"));
        Assert.Contains(warnings, m => m.Contains("Missing image 'textures/missing'"));
        Assert.DoesNotContain(warnings, m => m.Contains("Rend2 does not load"));
        Assert.Empty(Messages(tools.Validate([root])));
        Assert.Contains(Messages(tools.Validate([material with { Path = "shaders/alone.mtr" }])),
            m => m.Contains("Rend2 does not load"));
    }

    [Fact]
    public void SwglWeaponsUseItemsOnlyFromGameRecognizedLocations()
    {
        _profile.Kind = GameKind.SWGL;
        var weapon = new McpAsset("ext_data/new.wpn", "{\n weaponclass weapon_X\n}\n");
        var item = new McpAsset("ext_data/new.itm",
            "{\n itemname ITM_NEW\n classname x\n type IT_WEAPON\n tag weapon_x\n}\n");
        var tools = Tools();
        bool Missing(params McpAsset[] files) => Messages(tools.Validate(files)).Any(m => m.Contains("No loaded .itm"));
        Assert.True(Missing(weapon));
        Assert.False(Missing(weapon, item));
        Assert.False(Missing(item, weapon));
        Assert.True(Missing(weapon, item with { Path = "new.itm" }));
        Assert.True(Missing(weapon, item with { Path = "ext_data/sub/new.itm" }));
        Assert.True(Missing(weapon));
    }

    [Fact]
    public void DryRunUsesPlannedArchiveNameForCompetingShaderDefinitionsWithoutWriting()
    {
        var saved = Shader("saved", "gfx/shared", "$whiteimage");
        LoadArchive((saved.Path, Encoding.UTF8.GetBytes(saved.Text)));
        var tools = Tools();
        McpAsset[] package = [Shader("new", "gfx/shared", "$whiteimage")];
        const string name = "a.pk3";
        var warnings = Messages(tools.Validate(package, name));
        Assert.Contains(warnings, m => m.Contains("shadowed by"));
        Assert.DoesNotContain(Messages(tools.Validate(package, "zz_z.pk3")), m => m.Contains("shadowed by"));
        Assert.False(File.Exists(Path.Combine(_dir, name)));
        Assert.Equal(warnings, Messages(tools.Save(name, package)));
    }

    [Fact]
    public void PartialProfileReportsLoadFailuresAndStillChecksThePackage()
    {
        _profile.Pk3Paths.Add(Path.Combine(_dir, "missing.pk3"));
        var tools = Tools();
        var warnings = Messages(tools.Validate([Effect("a", "playfx b"), Effect("b", "playfx a")]));
        Assert.Contains(warnings, m => m.Contains("Incomplete dependency check") && m.Contains("missing.pk3"));
        Assert.Contains(warnings, m => m.Contains("a → b → a"));
    }

    [Fact]
    public void VehicleModelTagErrorsBlockTheWholePackageOnSave()
    {
        var model = ModelFixtures.Glm("test", ModelFixtures.Mesh("body", Vector3.Zero));
        LoadArchive(("models/players/test/model.glm", model));
        var tools = Tools();
        var vehicle = new McpAsset("ext_data/vehicles/test.veh", "test\n{\n model test\n exhaustFX smoke\n}\n");
        McpAsset[] files = [new("a.sab", Saber), vehicle];
        var errors = Messages(tools.Validate(files), "Errors");
        Assert.Contains(errors, m => m.Contains("Requires missing model tag *exhaust1"));
        Assert.Equal(errors, Messages(tools.Save("vehicle.pk3", files), "Errors"));
        Assert.False(File.Exists(Path.Combine(_dir, "vehicle.pk3")));
    }
}
