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

public class VehEditorTests : IDisposable
{
    private readonly string _dir;

    public VehEditorTests()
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

    private string WriteVeh(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private const string TwoVehicles =
        "// header comment\r\n" +
        "test_veh\r\n" +
        "{\r\n" +
        "\tname\t\t\"test_veh\"\r\n" +
        "\ttype\t\tVH_FIGHTER\r\n" +
        "\tmodel\t\ttest_model\r\n" +
        "\tskin\t\tdefault\r\n" +
        "\tcenterOfGravity\t\t\"-0.222 0 0\"\r\n" +
        "\tarmor\t\t500\r\n" +
        "\tshields\t\t200\r\n" +
        "\tmaxPassengers\t2\r\n" +
        "\tspeedMax\t2750\r\n" +
        "\tweap1\t\trebel_laser\r\n" +
        "\tturret1Weap\trebel_laser\r\n" +
        "\triderAnim\tBOTH_VS_IDLE\r\n" +
        "}\r\n" +
        "\r\n" +
        "second_veh\r\n" +
        "{\r\n" +
        "\tname\tsecond_veh\r\n" +
        "\ttype\tVH_SPEEDER\r\n" +
        "\tarmor\t200\r\n" +
        "\tcenterOfGravity\t\"0 0 0\"\r\n" +
        "\tweap1\tswoop_laser\r\n" +
        "}\r\n";

    [Fact]
    public void Template_IsBlockEntryWithVehicleFields()
    {
        var template = Templates().FindForExtension(".veh");

        Assert.NotNull(template);
        Assert.Equal("block", template!.EntryType);
        Assert.True(template.IsBlockEntries);
        Assert.True(template.IsTopLevel);
        Assert.Contains(template.Fields, f => f.Field == "centerOfGravity" && f.Type == "vector3");
        Assert.Contains(template.Fields, f => f.Field == "type" && f.EnumRef == "veh_types");
        Assert.Contains(template.Fields, f => f.Field == "weap1" && f.RefKind == "vwp");
        Assert.Contains(template.Fields, f => f.Field == "turret1Weap" && f.RefKind == "vwp");
        Assert.Contains(template.Fields, f => f.Field == "soundOn" && f.RefKind == "sound");
        Assert.Contains(template.Fields, f => f.Field == "model" && f.RefKind == "model");
        Assert.Contains(template.Fields, f => f.Field == "gunswivelBone" && f.Type == "string");
        Assert.Contains(template.Fields, f => f.Field == "firstPersonCameraHorzOffset" && f.Games!.Contains("mb2"));
        Assert.Contains(template.Fields, f => f.Field == "MBFstopprimaryfiring" && f.Type == "int" && f.Games!.Contains("mb2"));
        Assert.DoesNotContain(template.Fields, f => f.Field == "modelscale");
        Assert.Contains(template.Sections, s => s.Title == "Weapon 1");
        Assert.Contains(template.Sections, s => s.Title == "Turret 1");
        Assert.Contains(template.Sections, s => s.Title == "Turret 2");
    }

    [Fact]
    public void BuildEntries_ExpandsEachTopLevelBlock()
    {
        string path = WriteVeh("test.veh", TwoVehicles);
        var templates = Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entries = profile.BuildEntries(templates).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Equal("test_veh", entries[0].BlockPath);
        Assert.Equal("second_veh", entries[1].BlockPath);
        Assert.Equal("test_veh", entries[0].DisplayName);
        Assert.Equal("test_veh", entries[0].ResolveBlock()!.Key);
        Assert.Equal("second_veh", entries[1].ResolveBlock()!.Key);
    }

    [Fact]
    public async Task MainViewModel_ShowsVehicleRowsAndGridValues()
    {
        string path = WriteVeh("test.veh", TwoVehicles);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);

        await vm.RebuildRowsAsync();

        Assert.Equal(2, vm.Rows.Count);
        var first = vm.Rows.Single(r => r.DisplayName == "test_veh");
        var second = vm.Rows.Single(r => r.DisplayName == "second_veh");
        Assert.Equal("Fighter", first.GridValues["type"]);
        Assert.Equal("Speeder", second.GridValues["type"]);
        Assert.Equal("test_model", first.GridValues["model"]);
        Assert.Equal("500", first.GridValues["armor"]);
        Assert.Equal("200", second.GridValues["armor"]);
        Assert.Equal("200", first.GridValues["shields"]);
        Assert.Equal("2", first.GridValues["maxPassengers"]);
        Assert.Equal("2750", first.GridValues["speedMax"]);
        Assert.Equal("rebel_laser", first.GridValues["weap1"]);
    }

    [Fact]
    public async Task Form_EditsOnlySelectedBlockAndPreservesOtherBlockBytes()
    {
        string path = WriteVeh("test.veh", TwoVehicles);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "second_veh"));
        Assert.NotNull(vm.Form);
        Assert.Equal("second_veh", vm.Form!.BlockPath);

        var armor = vm.Form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "armor");
        Assert.Equal("200", armor.Value);
        armor.Value = "250";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tarmor\t\t500\r\n", serialized);
        Assert.Contains("\tarmor\t250\r\n", serialized);
        Assert.Contains("\ttype\tVH_SPEEDER\r\n", serialized);
        Assert.StartsWith("// header comment\r\n", serialized);
    }

    [Fact]
    public async Task Form_CleanCommit_DoesNotRewriteFile()
    {
        string path = WriteVeh("test.veh", TwoVehicles);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_veh"));
        vm.Form!.Commit();

        Assert.Equal(TwoVehicles, profile.Files.Single().Document.Serialize());
    }

    [Fact]
    public async Task Form_Vector3Field_EditsComponentsAndCommitsQuotedValue()
    {
        string path = WriteVeh("test.veh", TwoVehicles);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "test_veh"));
        var field = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "centerOfGravity");
        var vector = Assert.IsType<Vector3FieldViewModel>(field);
        Assert.Equal("-0.222", vector.X);
        Assert.Equal("0", vector.Y);
        Assert.Equal("0", vector.Z);

        vector.X = "0.5";
        vector.Z = "-0.5";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tcenterOfGravity\t\t\"0.5 0 -0.5\"\r\n", serialized);
        Assert.Contains("second_veh\r\n{\r\n\tname\tsecond_veh\r\n\ttype\tVH_SPEEDER\r\n\tarmor\t200\r\n\tcenterOfGravity\t\"0 0 0\"\r\n", serialized);
    }

    [Fact]
    public void Vector3Validation_RequiresThreeFiniteComponentsInRange()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".veh")!;
        var field = template.Fields.Single(f => f.Field == "centerOfGravity");

        Assert.Null(MbchValidator.ValidateValue("centerOfGravity", "-0.222 0 1", field, templates.Enums));
        Assert.Null(MbchValidator.ValidateValue("centerOfGravity", "0 0 0", field, templates.Enums));

        var missing = MbchValidator.ValidateValue("centerOfGravity", "0 0", field, templates.Enums);
        Assert.NotNull(missing);
        Assert.Contains("three", missing!.Message);

        var nonNumber = MbchValidator.ValidateValue("centerOfGravity", "0 nope 0", field, templates.Enums);
        Assert.NotNull(nonNumber);
        Assert.Contains("finite number", nonNumber!.Message);

        var outOfRange = MbchValidator.ValidateValue("centerOfGravity", "2 0 0", field, templates.Enums);
        Assert.NotNull(outOfRange);
        Assert.Contains("above maximum", outOfRange!.Message);
    }

    [Fact]
    public void NumericBoolToken_IsAccepted()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".veh")!;
        var field = template.Fields.Single(f => f.Field == "turnWhenStopped");

        Assert.Null(MbchValidator.ValidateValue("turnWhenStopped", "2", field, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("turnWhenStopped", "maybe", field, templates.Enums));
    }

    [Fact]
    public void WeaponRef_SuggestsIndexedVehicleWeaponNames()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".veh")!;
        var assets = new AssetIndex();
        assets.Add(AssetKind.VehicleWeapon, "rebel_laser");

        var fieldTemplate = template.Fields.Single(f => f.Field == "weap1");
        var field = Assert.IsType<RefFieldViewModel>(
            FieldViewModelFactory.Create(fieldTemplate, "rebel_laser", templates.Enums, assets, false, () => { }));

        Assert.Contains("rebel_laser", field.Suggestions);
    }

    [CorpusFact]
    public void CorpusVehFiles_HaveNoErrorDiagnosticsAndKnownKeys()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".veh")!;
        string vehDir = Path.Combine(TestPaths.ExampleFiles, "ext_data", "vehicles");
        Assert.True(Directory.Exists(vehDir));

        var errors = new List<string>();
        foreach (string path in Directory.EnumerateFiles(vehDir, "*.veh"))
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            foreach (var issue in FileDiagnosticsService.Scan(document, template, templates.Enums))
            {
                // Modded .veh files carry scale/model-scale/buoyancy keys that
                // the vehicle loader does not read.
                if (issue.Key != null &&
                    System.Text.RegularExpressions.Regex.IsMatch(
                        issue.Key, @"^(modelscale|scale|buoyancy)$",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase))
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

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors.Take(60)));
    }

    private async Task<MainViewModel> Analyze(string body, byte[] model)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_dir, "models", "players", "ship"));
        File.WriteAllBytes(Path.Combine(directory.FullName, "model.glm"), model);
        var path = WriteVeh("ship.veh", body);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t", GameDirectory = _dir });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        return vm;
    }

    [Fact]
    public async Task FighterYawInformationIsSearchableWithoutChangingIssueRank()
    {
        var path = WriteVeh("yaw.veh", "high\n{\n type VH_FIGHTER\n model ship\n mouseYaw .05\n}\n" +
            "normal\n{\n type VH_FIGHTER\n model ship\n mouseYaw .003\n}\n" +
            "speeder\n{\n type VH_SPEEDER\n model ship\n mouseYaw .05\n}\n");
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        new FileService().LoadLooseFiles(profile, [path]);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        var high = vm.Rows.Single(r => r.DisplayName == "high");
        var normal = vm.Rows.Single(r => r.DisplayName == "normal");
        Assert.Equal(normal.DiagnosticsBadge, high.DiagnosticsBadge);
        Assert.Equal(normal.IssueSortKey, high.IssueSortKey);
        Assert.False(high.HasMajorIssue);
        vm.SelectedRowFilter = RowFilter.Information;
        Assert.Same(high, Assert.Single(vm.Rows));
        await vm.TrySelectRowAsync(high);
        var note = Assert.Single(vm.DiagnosticRows, r => r.Issue.Severity == DiagnosticSeverity.Information);
        Assert.Equal("mouseYaw", note.Issue.Key);
        Assert.False(note.IsWarning || note.IsError || note.CanFix);
        Assert.Contains("1 informational", vm.DiagnosticsCount);
        Assert.False(high.Entry.File.HasPendingEdits);
    }

    [Fact]
    public async Task MissingTagsConstrainFormWithoutRewritingAuthoredValues()
    {
        const string body = "ship\n{\n model ship\n weapMuzzle1 Laser\n weapMuzzle2 laser\n droidNPC random\n}\n";
        var vm = await Analyze(body, GlmReaderTests.Fixture(third: "*FLASH1"));
        FieldViewModel Field(string key) => vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == key);
        Assert.True(Field("weapMuzzle1").CanEdit);
        Assert.False(Field("weapMuzzle2").CanEdit);
        Assert.False(Field("exhaustFX").CanEdit);
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*droidunit"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*muzzle2"));
        vm.Form!.Commit();
        var file = vm.Rows.Single().Entry.File;
        Assert.False(file.HasPendingEdits);
        Field("weapMuzzle2").Value = "another";
        Field("turret1Muzzle1").Value = "3";
        vm.Form.Commit();
        Assert.True(Field("turret1Muzzle1").HasError);
        Assert.Equal(body, file.Document.Serialize());
        Field("model").Value = "unavailable";
        Assert.True(Field("weapMuzzle2").CanEdit);
        Field("model").Value = "ship";
        Assert.False(Field("weapMuzzle2").CanEdit);
    }

    [Fact]
    public async Task BindPoseComparesAssignedMuzzlesAndHonorsPrimaryOverFlash()
    {
        var data = GlmReaderTests.Fixture("*muzzle1", "*muzzle2", "*flash1");
        // Rotate the first bolt so its negative Y axis is forward.
        int start = BitConverter.ToInt32(data, 148) + 16 + 52 + 12;
        BitConverter.GetBytes(0f).CopyTo(data, start + 32);
        BitConverter.GetBytes(2f).CopyTo(data, start + 36);
        BitConverter.GetBytes(1f).CopyTo(data, start + 64);
        BitConverter.GetBytes(0f).CopyTo(data, start + 68);
        var vm = await Analyze("ship\n{\n model ship\n weapMuzzle1 Laser\n weapMuzzle2 laser\n}\n", data);
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("diverge by 90"));
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Message.Contains("*muzzle1 points"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*muzzle2 points 90"));
    }

    [Fact]
    public async Task NumberedEffectsStopAtFirstGapAndGunnerTagsValidateOnCommit()
    {
        var vm = await Analyze("ship\n{\n model ship\n trailFX fx\n}\n",
            GlmReaderTests.Fixture("*trail1", "*trail3", "*view"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("Missing *trail2"));
        var gunner = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "turret1GunnerViewTag");
        gunner.Value = "*missing";
        vm.Form.Commit();
        Assert.True(gunner.HasError);
        Assert.False(vm.Rows.Single().Entry.File.HasPendingEdits);
        gunner.Value = "*view";
        vm.Form.Commit();
        Assert.False(gunner.HasError);
        Assert.True(vm.Rows.Single().Entry.File.HasPendingEdits);
    }

    [Fact]
    public async Task UnreadableModelWarnsAndLeavesFieldsAvailable()
    {
        var vm = await Analyze("ship\n{\n model ship\n}\n", [0]);
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("Cannot check tags"));
        Assert.All(vm.Form!.Sections.SelectMany(s => s.Fields), f => Assert.True(f.CanEdit));
    }

    [CorpusFact]
    public async Task BWingDamageTagsDifferFromEngineNames()
    {
        string path = Path.Combine(TestPaths.RepoRoot, "ExampleFiles", "MBII", "FAMBModels.pk3");
        if (!File.Exists(path)) return;
        using var archive = System.IO.Compression.ZipFile.OpenRead(path);
        using var stream = archive.GetEntry("models/players/b-wing/model.glm")!.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var vm = await Analyze("ship\n{\n model ship\n type VH_FIGHTER\n weapMuzzle1 laser\n lwingFX boom\n}\n", bytes.ToArray());
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("Flight pose unavailable"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("same side"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*l_wingdamage"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*r_wingdamage"));
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Key == "weapMuzzle1");
    }

    [CorpusFact]
    public async Task OriginalTrilogyBWingChecksArchiveModelAndActiveWeaponAssignments()
    {
        string path = Path.Combine(TestPaths.RepoRoot, "ExampleFiles", "MBII", "zzzzz_MOO_Original_Trilogy_v2.2.pk3");
        if (!File.Exists(path)) return;
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, path);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();
        var row = vm.Rows.First(r => r.DisplayName == "b-wing" && r.Extension == ".veh");
        await vm.TrySelectRowAsync(row);
        Assert.Contains("BOTH_GEARS_CLOSE frame 1", vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "model").Note);
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Message.Contains("same side") || i.Message.Contains("Flight pose unavailable"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("Only two pilot weapons"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*droidunit"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("atst_rocket matches neither"));
        var preview = vm.ModelPreview;
        preview.Active = true;
        await preview.Loading;
        var flight = preview.Preview!;
        Assert.Contains("BOTH_GEARS_CLOSE frame 1", flight.Summary);
        Assert.Equal(16, flight.FrameCount);
        Assert.Contains(flight.Regions, r => r.Region == Services.Preview.DamageRegion.Back && r.Names.Contains("body_wing"));
        Assert.Equal(4, flight.Markers.Count(m => m.FiringDirection?.X > .99f));
        preview.PoseIndex = 1;
        await preview.Loading;
        Assert.Contains("BOTH_VS_IDLE frame 14", preview.Status);
        Assert.NotEqual(flight.Markers.Single(m => m.Name == "*muzzle1").Origin,
            preview.Preview!.Markers.Single(m => m.Name == "*muzzle1").Origin);
        preview.PoseIndex = 3;
        preview.Frame = 7;
        await preview.Loading;
        Assert.Contains("GLA frame 7", preview.Status);
        preview.PoseIndex = 2;
        await preview.Loading;
        Assert.Contains("bind pose", preview.Status);
        for (int slot = 1; slot <= 8; slot++)
        {
            var field = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == $"weapMuzzle{slot}");
            Assert.Equal(slot <= 4, field.CanEdit);
        }
        vm.Form!.Commit();
        Assert.False(row.Entry.File.HasPendingEdits);
    }

    [Theory]
    [InlineData("weap3 rocket", true)]
    [InlineData("weapMuzzle3 rocket", true)]
    [InlineData("weapMuzzle3 LASER", false)]
    [InlineData("turret1Weap rocket\n turret2Weap ion", false)]
    public async Task TwoPilotWeaponLimitIsIndependentOfMeshAndTurrets(string extra, bool warn)
    {
        var vm = await Analyze($"ship\n{{\n model ship\n weap1 laser\n weap2 torpedo\n {extra}\n}}\n", [0]);
        Assert.Equal(warn, vm.DiagnosticIssues.Any(i => i.Severity == DiagnosticSeverity.Warning &&
            i.Message.Contains("Only two pilot weapons")));
    }

    [CorpusTheory]
    [InlineData("mini_arc", "pt_rep.veh")]
    [InlineData("trifighter", "pt_cis.veh")]
    public async Task PrequelsFighterChecksActiveBlockAndAnimatedBolts(string vehicle, string file)
    {
        string path = Path.Combine(TestPaths.RepoRoot, "ExampleFiles", "MBII", "zzzzz_MOO_Prequels_v2.2.pk3");
        if (!File.Exists(path)) return;
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, path);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();
        var row = vm.Rows.Single(r => r.DisplayName == vehicle && r.Entry.File.NormalizedPath == $"ext_data/vehicles/{file}");
        await vm.TrySelectRowAsync(row);
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Message.Contains("Flight pose unavailable") ||
            i.Message.Contains("Only two pilot weapons"));
        if (vehicle == "mini_arc")
        {
            vm.ModelPreview.Active = true;
            await vm.ModelPreview.Loading;
            Assert.Equal(4, vm.ModelPreview.Preview!.Markers.Count(m => m.FiringDirection?.X < -.5f));
            Assert.Equal(4, vm.DiagnosticIssues.Count(i => i.Message.Contains("points 122") &&
                i.Message.Contains("BOTH_WINGS_OPEN frame 19")));
            Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("*nosedamage"));
        }
        else
        {
            var muzzle = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "weapMuzzle1");
            Assert.Contains("BOTH_VS_IDLE frame 0", muzzle.Note);
            Assert.Contains("° off forward", muzzle.Note);
            Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("No mesh names match fighter hit regions"));
            vm.ModelPreview.Active = true;
            await vm.ModelPreview.Loading;
            var scene = vm.ModelPreview.Preview!;
            Assert.Equal(6, scene.Markers.Count(m => m.FiringDirection?.X > .99f));
            Assert.All(scene.Regions.Skip(1), region => Assert.Empty(region.Names));
            Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Key?.StartsWith("weapMuzzle") == true);
        }
        vm.Form!.Commit();
        Assert.False(row.Entry.File.HasPendingEdits);
    }
}
