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

public class SabEditorTests : IDisposable
{
    private readonly string _dir;

    public SabEditorTests()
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

    private string WriteSab(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private const string TwoSabers =
        "// header comment\r\n" +
        "test_saber\r\n" +
        "{\r\n" +
        "\tname\t\t\"Test Saber\"\r\n" +
        "\tsaberType\tSABER_SINGLE\r\n" +
        "\tsaberModel\t\"models/weapons2/test/saber.test.glm\"\r\n" +
        "\tsoundOn\t\t\"sound/weapons/saber/saberon.wav\"\r\n" +
        "\tsoundLoop\t\"sound/weapons/saber/saberhum4.wav\"\r\n" +
        "\tsoundOff\t\"sound/weapons/saber/saberoff.wav\"\r\n" +
        "\tsaberLength\t40\r\n" +
        "\tsaberRadius\t3.5\r\n" +
        "\tsaberColor\tblue\r\n" +
        "\tnumBlades\t1\r\n" +
        "\tDamageScale\t1.5\r\n" +
        "\tthrowable\t1\r\n" +
        "\tbrokenSaber1\tbrokenstaff\r\n" +
        "\thitPersonEffect\t\"melee_weap/attack\"\r\n" +
        "\tg2MarksShader\t\"gfx/damage/bloodcutmark\"\r\n" +
        "\treadyAnim\t\tBOTH_SABER_STANCE\r\n" +
        "\tforceRestrict\tFP_LEVITATION\r\n" +
        "}\r\n" +
        "\r\n" +
        "second_saber\r\n" +
        "{\r\n" +
        "\tname\tsecond\r\n" +
        "\tsaberType\tSABER_DAGGER\r\n" +
        "\tsaberColor\tred\r\n" +
        "\tnumBlades\t2\r\n" +
        "\tsaberLength\t32\r\n" +
        "\tsaberLength2\t28\r\n" +
        "\tsaberColor2\tgreen\r\n" +
        "}\r\n";

    [Fact]
    public void Template_IsBlockEntryWithSaberFields()
    {
        var template = Templates().FindForExtension(".sab");

        Assert.NotNull(template);
        Assert.Equal("block", template!.EntryType);
        Assert.True(template.IsBlockEntries);
        Assert.True(template.IsTopLevel);
        Assert.Contains(template.Fields, f => f.Field == "saberType" && f.EnumRef == "sab_saber_types");
        Assert.Contains(template.Fields, f => f.Field == "saberModel" && f.RefKind == "model");
        Assert.Contains(template.Fields, f => f.Field == "saberColor" && f.EnumRef == "sab_saber_colors");
        Assert.Contains(template.Fields, f => f.Field == "saberStyle" && f.EnumRef == "sab_saber_styles");
        Assert.Contains(template.Fields, f => f.Field == "forceRestrict" && f.Repeated && f.EnumRef == "force_powers");
        Assert.Contains(template.Fields, f => f.Field == "saberStyleLearned" && f.Repeated);
        Assert.Contains(template.Fields, f => f.Field == "throwable" && f.Type == "bool");
        Assert.Contains(template.Fields, f => f.Field == "saberLength" && f.Type == "float");
        Assert.Contains(template.Fields, f => f.Field == "numBlades" && f.Min == 1 && f.Max == 8);
        Assert.Contains(template.Fields, f => f.Field == "soundOn" && f.RefKind == "sound");
        Assert.Contains(template.Fields, f => f.Field == "hitPersonEffect" && f.RefKind == "effect");
        Assert.Contains(template.Fields, f => f.Field == "g2MarksShader" && f.RefKind == "shader");
        Assert.Contains(template.Fields, f => f.Field == "brokenSaber1" && f.RefKind == "saber");
        Assert.Contains(template.Fields, f => f.Field == "bladeEffect2" && f.RefKind == "effect");
        Assert.DoesNotContain(template.Fields, f => f.Field == "blade2Effect");
        Assert.Contains(template.Fields, f => f.Field == "saberColorRGB7" && f.Games!.Contains("swgl") && f.VisibleWhen != null);
        Assert.Contains(template.Fields, f => f.Field == "noDeflect" && f.Games!.Contains("swgl") && f.Type == "bool");
        Assert.Contains(template.Fields, f => f.Field == "darksaber" && f.Games!.Contains("mb2"));
        Assert.Contains(template.Fields, f => f.Field == "alwaysBlock2" && f.Type == "bool");
        Assert.Contains(template.Sections, s => s.Title == "Blades & Colors");
        Assert.Contains(template.Sections, s => s.Title == "Combat");
        Assert.Contains(template.Sections, s => s.Title == "Sounds");
    }

    [Fact]
    public void BuildEntries_ExpandsEachTopLevelBlock()
    {
        string path = WriteSab("test.sab", TwoSabers);
        var templates = Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entries = profile.BuildEntries(templates).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Equal("test_saber", entries[0].BlockPath);
        Assert.Equal("second_saber", entries[1].BlockPath);
        Assert.Equal("test_saber", entries[0].DisplayName);
        Assert.Equal("second_saber", entries[1].DisplayName);
    }

    [Fact]
    public async Task MainViewModel_ShowsSaberRowsAndGridValues()
    {
        string path = WriteSab("test.sab", TwoSabers);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);

        await vm.RebuildRowsAsync();

        Assert.Equal(2, vm.Rows.Count);
        var first = vm.Rows.Single(r => r.DisplayName == "test_saber");
        var second = vm.Rows.Single(r => r.DisplayName == "second_saber");
        Assert.Equal("Single", first.GridValues["saberType"]);
        Assert.Equal("Dagger", second.GridValues["saberType"]);
        Assert.Equal("Blue", first.GridValues["saberColor"]);
        Assert.Equal("Red", second.GridValues["saberColor"]);
        Assert.Equal("40", first.GridValues["saberLength"]);
        Assert.Equal("32", second.GridValues["saberLength"]);
        Assert.Equal("1", first.GridValues["numBlades"]);
        Assert.Equal("2", second.GridValues["numBlades"]);
        Assert.Equal("1.5", first.GridValues["DamageScale"]);
    }

    [Fact]
    public async Task Form_EditsOnlySelectedBlockAndPreservesOtherBlockBytes()
    {
        string path = WriteSab("test.sab", TwoSabers);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "second_saber"));
        Assert.NotNull(vm.Form);
        Assert.Equal("second_saber", vm.Form!.BlockPath);

        var length = vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "saberLength");
        Assert.Equal("32", length.Value);
        length.Value = "44";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tsaberLength\t40\r\n", serialized);
        Assert.Contains("\tsaberLength\t44\r\n", serialized);
        Assert.Contains("\tsaberColor\tblue\r\n", serialized);
        Assert.StartsWith("// header comment\r\n", serialized);
    }

    [Fact]
    public async Task Form_CleanCommit_DoesNotRewriteFile()
    {
        string path = WriteSab("test.sab", TwoSabers);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_saber"));
        vm.Form!.Commit();

        Assert.Equal(TwoSabers, profile.Files.Single().Document.Serialize());
    }

    [Fact]
    public async Task Form_EditsQuotedSoundAndKeepsQuoting()
    {
        string path = WriteSab("test.sab", TwoSabers);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_saber"));
        var sound = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "soundOn");
        sound.Value = "sound/weapons/saber/other.wav";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tsoundOn\t\t\"sound/weapons/saber/other.wav\"\r\n", serialized);
        Assert.Contains("\tsoundLoop\t\"sound/weapons/saber/saberhum4.wav\"\r\n", serialized);
    }

    [Fact]
    public async Task Form_HidesExtraBladeFieldsBeyondNumBlades()
    {
        string path = WriteSab("test.sab", TwoSabers);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_saber"));
        var single = vm.Form!.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        Assert.True(single["saberLength"].IsVisible);
        Assert.False(single["saberLength2"].IsVisible);
        Assert.False(single["saberRadius2"].IsVisible);
        Assert.False(single["saberColor2"].IsVisible);
        Assert.False(single["damageScale2"].IsVisible);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "second_saber"));
        var dual = vm.Form!.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        Assert.True(dual["saberLength2"].IsVisible);
        Assert.True(dual["saberRadius2"].IsVisible);
        Assert.True(dual["saberColor2"].IsVisible);
        Assert.True(dual["damageScale2"].IsVisible);
        Assert.False(dual["saberLength3"].IsVisible);
        Assert.False(dual["saberRadius3"].IsVisible);
        Assert.False(dual["saberColor3"].IsVisible);
        Assert.DoesNotContain("damageScale3", dual.Keys);

        dual["numBlades"].Value = "3";
        Assert.True(dual["saberLength3"].IsVisible);
        Assert.True(dual["saberRadius3"].IsVisible);
        Assert.True(dual["saberColor3"].IsVisible);
        Assert.True(dual["damageScale2"].IsVisible);
        Assert.False(dual["saberLength4"].IsVisible);
        Assert.DoesNotContain("damageScale4", dual.Keys);

        dual["numBlades"].Value = "1";
        Assert.False(dual["saberLength2"].IsVisible);
        Assert.False(dual["saberRadius2"].IsVisible);
        Assert.False(dual["saberColor2"].IsVisible);
        Assert.False(dual["damageScale2"].IsVisible);
    }

    [Fact]
    public void Template_BladeSlotFields_AreGatedByNumBlades()
    {
        var template = Templates().FindForExtension(".sab")!;

        foreach (var (baseField, prefix) in new[]
                 {
                     ("saberLength", "saberLength"),
                     ("saberRadius", "saberRadius"),
                     ("saberColor", "saberColor"),
                 })
        {
            Assert.Null(template.Fields.Single(f => f.Field == baseField).VisibleWhen);
            for (int i = 2; i <= 8; i++)
            {
                var field = template.Fields.Single(f => f.Field == $"{prefix}{i}");
                Assert.NotNull(field.VisibleWhen);
                Assert.Equal("numBlades", field.VisibleWhen!.Field);
                Assert.Equal(Enumerable.Range(i, 9 - i).Select(n => n.ToString()), field.VisibleWhen.OneOf);
            }
        }

        Assert.Null(template.Fields.Single(f => f.Field == "DamageScale").VisibleWhen);
        var damageScale2 = template.Fields.Single(f => f.Field == "damageScale2");
        Assert.NotNull(damageScale2.VisibleWhen);
        Assert.Equal("numBlades", damageScale2.VisibleWhen!.Field);
        Assert.Equal(Enumerable.Range(2, 7).Select(n => n.ToString()), damageScale2.VisibleWhen.OneOf);
        for (int i = 3; i <= 8; i++)
        {
            Assert.DoesNotContain(template.Fields, f => f.Field.Equals($"damageScale{i}", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void NumericValidation_AcceptsFractionalLengthAndBoundsBladeCount()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".sab")!;

        var lengthField = template.Fields.Single(f => f.Field == "saberLength");
        Assert.Null(MbchValidator.ValidateValue("saberLength", "9.5", lengthField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("saberLength", "-1", lengthField, templates.Enums));

        var bladesField = template.Fields.Single(f => f.Field == "numBlades");
        Assert.Null(MbchValidator.ValidateValue("numBlades", "8", bladesField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("numBlades", "9", bladesField, templates.Enums));

        var typeField = template.Fields.Single(f => f.Field == "saberType");
        Assert.Null(MbchValidator.ValidateValue("saberType", "SABER_DAGGER", typeField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("saberType", "SABER_DUAL", typeField, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("saberType", "SABER_TWICE", typeField, templates.Enums));
    }

    [Fact]
    public void RefFields_SuggestLoadedAssetNames()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".sab")!;
        var assets = new AssetIndex();
        assets.Add(AssetKind.PlayerModel, "models/weapons2/test/saber.test.glm");
        assets.Add(AssetKind.Skin, "models/weapons2/test/saber.skin");
        assets.Add(AssetKind.Image, "gfx/damage/bloodcutmark");
        assets.Add(AssetKind.Effect, "melee_weap/attack");
        assets.Add(AssetKind.Sound, "sound/weapons/saber/saberon.wav");
        assets.Add(AssetKind.Saber, "brokenstaff");

        RefFieldViewModel Create(string field) => Assert.IsType<RefFieldViewModel>(
            FieldViewModelFactory.Create(template.Fields.Single(f => f.Field == field), "", templates.Enums,
                assets, false, () => { }));

        Assert.Contains("models/weapons2/test/saber.test.glm", Create("saberModel").Suggestions);
        Assert.Contains("models/weapons2/test/saber.skin", Create("customSkin").Suggestions);
        Assert.Contains("gfx/damage/bloodcutmark", Create("g2MarksShader").Suggestions);
        Assert.Contains("melee_weap/attack", Create("hitPersonEffect").Suggestions);
        Assert.Contains("sound/weapons/saber/saberon.wav", Create("soundOn").Suggestions);
        Assert.Contains("brokenstaff", Create("brokenSaber1").Suggestions);
    }

    [CorpusFact]
    public void CorpusSabFiles_HaveNoErrorDiagnosticsAndKnownKeys()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".sab")!;
        string sabersDir = Path.Combine(TestPaths.ExampleFiles, "ext_data", "sabers");
        Assert.True(Directory.Exists(sabersDir));

        var errors = new List<string>();
        foreach (string path in Directory.EnumerateFiles(sabersDir, "*.sab"))
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            foreach (var issue in FileDiagnosticsService.Scan(document, template, templates.Enums))
            {
                // Modded corpus files carry keys neither OpenJK nor MBII parses
                // (damageScale3..8, legends-only flags, and the blade2Effect typo);
                // they are intentionally not template fields.
                if (issue.Key != null &&
                    System.Text.RegularExpressions.Regex.IsMatch(
                        issue.Key,
                        @"^(damageScale[3-8]|idleInBack|hitDeflect2?|noWallRun|saberWidth|trailStyle3|hitSound4|swingSound4|walkForward|jumpAnim|saberStanceAnim|blade2Effect|notInOpen)$",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                    (issue.Key != null && issue.Key.Equals("saberType", System.StringComparison.OrdinalIgnoreCase) &&
                     issue.Message.Contains("'SABER_DUAL'")))
                {
                    continue;
                }

                if (issue.Severity == DiagnosticSeverity.Error ||
                    issue.FixKind == DiagnosticFixKind.RenameKey ||
                    (issue.FixKind == DiagnosticFixKind.RemoveKey && issue.Message.Contains("Unknown key")))
                {
                    errors.Add($"{Path.GetFileName(path)}: {issue.Location} [{issue.Severity}] {issue.Message}");
                }
            }
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors.Take(80)));
    }
}
