using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public class VwpEditorTests : IDisposable
{
    private readonly string _dir;

    public VwpEditorTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string FormatsDir => Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
    private static string EnumsDir => Path.Combine(TestPaths.RepoRoot, "Templates", "enums");

    private static TemplateService Templates()
    {
        var enums = new EnumDataService(EnumsDir);
        return new TemplateService(FormatsDir, enums);
    }

    private string WriteVwp(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private const string TwoWeapons =
        "// header comment\r\n" +
        "test_vwp\r\n" +
        "{\r\n" +
        "\tname\t\ttest_vwp\r\n" +
        "\tprojectile\t1\r\n" +
        "\thasGravity\t0\r\n" +
        "\tMBSpecialWeapon 0\r\n" +
        "\tmodel\t\t\"models/weapons2/test/projectile.md3\"\r\n" +
        "\tmuzzleFX\t\"ships/test_muzzle\"\r\n" +
        "\tshotFX\t\t\"ships/test_shot\"\r\n" +
        "\timpactFX\t\"ships/test_impact\"\r\n" +
        "\timpactFXEnhanced\t\"ships/test_impact_e\"\r\n" +
        "\tg2MarkShader\t\"gfx/damage/bodyburnmark1\"\r\n" +
        "\tg2MarkSize\t16\r\n" +
        "\tloopSound\t\"sound/vehicles/weapons/test/loop.wav\"\r\n" +
        "\tspeed\t\t3000\r\n" +
        "\thoming\t\t0.5\r\n" +
        "\thomingFOV\t0.25\r\n" +
        "\tlockOnTime\t1000\r\n" +
        "\tdamage\t\t42.5\r\n" +
        "\tsplashDamage\t50\r\n" +
        "\tsplashRadius\t200\r\n" +
        "\tammoPerShot\t1\r\n" +
        "\thealth\t\t10\r\n" +
        "\twidth\t\t6\r\n" +
        "\theight\t\t6\r\n" +
        "\tlifetime\t5000\r\n" +
        "\texplodeOnExpire 1\r\n" +
        "}\r\n" +
        "\r\n" +
        "second_vwp\r\n" +
        "{\r\n" +
        "\tname\tsecond_vwp\r\n" +
        "\tprojectile\t1\r\n" +
        "\tdamage\t100\r\n" +
        "}\r\n";

    [Fact]
    public void Template_IsBlockEntryWithVehicleWeaponFields()
    {
        var template = Templates().FindForExtension(".vwp");

        Assert.NotNull(template);
        Assert.Equal("block", template!.EntryType);
        Assert.True(template.IsBlockEntries);
        Assert.True(template.IsTopLevel);
        Assert.Contains(template.Fields, f => f.Field == "projectile" && f.Type == "bool");
        Assert.Contains(template.Fields, f => f.Field == "damage" && f.Type == "float");
        Assert.Contains(template.Fields, f => f.Field == "homingFOV" && f.Min == -1 && f.Max == 1);
        Assert.Contains(template.Fields, f => f.Field == "model" && f.RefKind == "modelPath");
        Assert.Contains(template.Fields, f => f.Field == "muzzleFX" && f.RefKind == "effect");
        Assert.Contains(template.Fields, f => f.Field == "g2MarkShader" && f.RefKind == "shader");
        Assert.Contains(template.Fields, f => f.Field == "loopSound" && f.RefKind == "sound");
        Assert.Contains(template.Fields, f => f.Field == "MBSpecialWeapon" && f.Type == "int");
        Assert.Contains(template.Fields, f => f.Field == "MBSpecialWeapon" && f.Games!.Contains("mb2"));
        Assert.Contains(template.Fields, f => f.Field == "impactFXEnhanced" && f.Games!.Contains("mb2"));
        Assert.Contains(template.Sections, s => s.Title == "Flight & Targeting");
        Assert.Contains(template.Sections, s => s.Title == "Visuals & Effects");
    }

    [Fact]
    public void BuildEntries_ExpandsEachTopLevelBlock()
    {
        string path = WriteVwp("test.vwp", TwoWeapons);
        var templates = Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entries = profile.BuildEntries(templates).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Equal("test_vwp", entries[0].BlockPath);
        Assert.Equal("second_vwp", entries[1].BlockPath);
        Assert.Equal("test_vwp", entries[0].DisplayName);
        Assert.Equal("second_vwp", entries[1].DisplayName);
    }

    [Fact]
    public async Task MainViewModel_ShowsVehicleWeaponRowsAndGridValues()
    {
        string path = WriteVwp("test.vwp", TwoWeapons);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);

        await vm.RebuildRowsAsync();

        Assert.Equal(2, vm.Rows.Count);
        var first = vm.Rows.Single(r => r.DisplayName == "test_vwp");
        var second = vm.Rows.Single(r => r.DisplayName == "second_vwp");
        Assert.Equal("test_vwp", first.GridValues["name"]);
        Assert.Equal("42.5", first.GridValues["damage"]);
        Assert.Equal("50", first.GridValues["splashDamage"]);
        Assert.Equal("200", first.GridValues["splashRadius"]);
        Assert.Equal("3000", first.GridValues["speed"]);
        Assert.Equal("0.5", first.GridValues["homing"]);
        Assert.Equal("5000", first.GridValues["lifetime"]);
        Assert.Equal("100", second.GridValues["damage"]);
    }

    [Fact]
    public async Task Form_EditsOnlySelectedBlockAndPreservesOtherBlockBytes()
    {
        string path = WriteVwp("test.vwp", TwoWeapons);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "second_vwp"));
        Assert.NotNull(vm.Form);
        Assert.Equal("second_vwp", vm.Form!.BlockPath);

        var damage = vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "damage");
        Assert.Equal("100", damage.Value);
        damage.Value = "250";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tdamage\t\t42.5\r\n", serialized);
        Assert.Contains("\tdamage\t250\r\n", serialized);
        Assert.Contains("\tmuzzleFX\t\"ships/test_muzzle\"\r\n", serialized);
        Assert.StartsWith("// header comment\r\n", serialized);
    }

    [Fact]
    public async Task Form_CleanCommit_DoesNotRewriteFile()
    {
        string path = WriteVwp("test.vwp", TwoWeapons);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_vwp"));
        vm.Form!.Commit();

        Assert.Equal(TwoWeapons, profile.Files.Single().Document.Serialize());
    }

    [Fact]
    public async Task Form_EditsQuotedEffectFieldAndKeepsQuoting()
    {
        string path = WriteVwp("test.vwp", TwoWeapons);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_vwp"));
        var muzzle = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "muzzleFX");
        muzzle.Value = "ships/other_muzzle";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tmuzzleFX\t\"ships/other_muzzle\"\r\n", serialized);
        Assert.Contains("\tshotFX\t\t\"ships/test_shot\"\r\n", serialized);
    }

    [Fact]
    public void NumericValidation_AcceptsFractionalDamageAndBoundsHomingFov()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".vwp")!;

        var damageField = template.Fields.Single(f => f.Field == "damage");
        Assert.Null(MbchValidator.ValidateValue("damage", "42.5", damageField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("damage", "-1", damageField, templates.Enums));

        var homingFovField = template.Fields.Single(f => f.Field == "homingFOV");
        Assert.Null(MbchValidator.ValidateValue("homingFOV", "-1", homingFovField, templates.Enums));
        Assert.Null(MbchValidator.ValidateValue("homingFOV", "1", homingFovField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("homingFOV", "1.5", homingFovField, templates.Enums));

        var projectileField = template.Fields.Single(f => f.Field == "projectile");
        Assert.Null(MbchValidator.ValidateValue("projectile", "1", projectileField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("projectile", "maybe", projectileField, templates.Enums));
    }

    [Fact]
    public void EffectShaderSoundAndModelRefs_SuggestLoadedAssetNames()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".vwp")!;
        var assets = new AssetIndex();
        assets.Add(AssetKind.Effect, "ships/test_muzzle");
        assets.Add(AssetKind.Image, "gfx/damage/bodyburnmark1");
        assets.Add(AssetKind.Sound, "sound/vehicles/weapons/test/loop.wav");
        assets.Add(AssetKind.Model, "models/map_objects/ships/projectile.md3");

        RefFieldViewModel Create(string field) => Assert.IsType<RefFieldViewModel>(
            FieldViewModelFactory.Create(template.Fields.Single(f => f.Field == field), "", templates.Enums,
                assets, false, () => { }));

        Assert.Contains("ships/test_muzzle", Create("muzzleFX").Suggestions);
        Assert.Contains("gfx/damage/bodyburnmark1", Create("g2MarkShader").Suggestions);
        Assert.Contains("sound/vehicles/weapons/test/loop.wav", Create("loopSound").Suggestions);
        Assert.Contains("models/map_objects/ships/projectile.md3", Create("model").Suggestions);
    }

    [CorpusFact]
    public void CorpusVwpFiles_HaveNoErrorDiagnosticsAndKnownKeys()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".vwp")!;
        string weaponsDir = Path.Combine(TestPaths.ExampleFiles, "ext_data", "vehicles", "weapons");
        Assert.True(Directory.Exists(weaponsDir));

        var errors = new List<string>();
        foreach (string path in Directory.EnumerateFiles(weaponsDir, "*.vwp"))
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            foreach (var issue in FileDiagnosticsService.Scan(document, template, templates.Enums))
            {
                if (issue.Severity == DiagnosticSeverity.Error ||
                    issue.FixKind == DiagnosticFixKind.RenameKey ||
                    (issue.FixKind == DiagnosticFixKind.RemoveKey && issue.Message.Contains("Unknown key")))
                {
                    errors.Add($"{Path.GetFileName(path)}: {issue.Location} [{issue.Severity}] {issue.Message}");
                }
            }
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors.Take(60)));
    }
}
