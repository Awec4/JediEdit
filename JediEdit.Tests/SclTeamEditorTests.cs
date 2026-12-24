using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Jedi Academy Siege .scl class forms and .team team forms: template schema,
/// editing, validation limits, class-list behavior, and map/team/class linkage.
/// </summary>
public class SclTeamEditorTests : IDisposable
{
    private readonly string _dir;

    public SclTeamEditorTests()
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

    private static TemplateService Templates() =>
        new(FormatsDir, new EnumDataService(EnumsDir));

    private string Write(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static EntryFormViewModel BuildForm(GameProfile profile, GameFile file)
    {
        var templates = Templates();
        return new EntryFormViewModel(
            file,
            templates.FindForExtension(file.Extension)!,
            templates.Enums,
            profile.Assets,
            () => { },
            profile.MapLinks,
            profile);
    }

    private static GameProfile LoadInto(MainViewModel vm, params string[] paths)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, paths);
        vm.RebuildRows();
        return profile;
    }

    private const string SampleScl =
        "//Siege class def file.\r\n" +
        "\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\t\"Test Class\"\r\n" +
        "\tweapons\t\t\tWP_BLASTER|WP_THERMAL\r\n" +
        "\tforcepowers\t\tFP_PUSH,2|FP_PULL,2\r\n" +
        "\tforcealignment\tlight\r\n" +
        "\tmaxhealth\t\t100\r\n" +
        "\tstarthealth\t\t100\r\n" +
        "\tmaxarmor\t\t0\r\n" +
        "\tstartarmor\t\t0\r\n" +
        "\tspeed\t\t\t1.25\r\n" +
        "\tmodel\t\t\t\"kyle\"\r\n" +
        "\tskin\t\t\t\"default\"\r\n" +
        "\tuishader\t\t\"models/players/kyle/icon_default\"\r\n" +
        "\tclass_shader\t\"gfx/mp/c_icon_infantry\"\r\n" +
        "\tholdables\t\tHI_BINOCULARS\r\n" +
        "\tclassflags\t\tCFL_SPEED_75\r\n" +
        "\tsaber1\t\t\tsingle_5\r\n" +
        "\tsabercolor\t\t5\r\n" +
        "\tsaberstyle\t\tSS_MEDIUM|SS_STRONG\r\n" +
        "}\r\n" +
        "\r\n" +
        "description\t\"@SIEGE_TEST\"\r\n";

    private const string SampleTeam =
        "//Siege team definition file.\r\n" +
        "\r\n" +
        "name \"Test Team\"\r\n" +
        "FriendlyShader \"sprites/test\" //Name of shader to display above heads\r\n" +
        "\r\n" +
        "Classes\r\n" +
        "{\r\n" +
        "\tclass1\t\t\"Test Class\"\r\n" +
        "\tclass2\t\t\"Other Class\"\r\n" +
        "}\r\n";

    [Fact]
    public void SclTemplate_HasClassFieldsAndSections()
    {
        var template = Templates().FindForExtension(".scl");

        Assert.NotNull(template);
        Assert.Equal("scl", template!.Format);
        Assert.Equal("ClassInfo", template.HeaderBlock);
        Assert.Equal("name", template.EntryNameField);
        Assert.Contains("ja", template.Games!);
        Assert.Contains(template.Fields, f => f.Field == "weapons" && f.Type == "enumFlags" && f.EnumRef == "weapons");
        Assert.Contains(template.Fields, f =>
            f.Field == "forcepowers" && f.Type == "enumLevels" && f.MaxLevel == 5 &&
            f.StandaloneValues!.Any(v => v.Value == "FP_ALL") &&
            f.StandaloneValues!.Any(v => v.Value == "0"));
        Assert.Contains(template.Fields, f =>
            f.Field == "classflags" && f.Type == "enumFlags" && f.EnumRef == "class_flags");
        Assert.Contains(template.Fields, f =>
            f.Field == "saberstyle" && f.Type == "enumFlags" && f.EnumRef == "saber_styles");
        Assert.Contains(template.Fields, f => f.Field == "saber1" && f.RefKind == "saber");
        Assert.Contains(template.Fields, f =>
            f.Field == "description" && f.Type == "multilineString" && f.Quoted);
        Assert.Contains(template.Fields, f => f.Field == "forcealignment" && f.Type == "string");
        Assert.Contains(template.Sections, s => s.Title == "Identity");
        Assert.Contains(template.Sections, s => s.Title == "Stats & Balance");
        Assert.Contains(template.Sections, s => s.Title == "Weapons");
        Assert.Contains(template.Sections, s => s.Title == "Force Powers");
        Assert.Contains(template.Sections, s => s.Title == "Saber");
        Assert.Contains(template.Sections, s => s.Title == "Class Flags");
        Assert.Contains(template.Sections, s => s.Title == "Description");
        Assert.Equal(["name", "model", "skin", "maxhealth", "maxarmor", "weapons"],
            template.Grid.Columns.Select(c => c.Field));
    }

    [Fact]
    public void TeamTemplate_HasTopLevelClassesUpTo16()
    {
        var template = Templates().FindForExtension(".team");

        Assert.NotNull(template);
        Assert.Equal("team", template!.Format);
        Assert.True(template.IsTopLevel);
        Assert.Null(template.HeaderBlock);
        Assert.Equal("name", template.EntryNameField);
        Assert.Contains("ja", template.Games!);
        Assert.Contains(template.Fields, f => f.Field == "FriendlyShader" && f.RefKind == "shader");

        var classes = template.Fields.Single(f => f.Field == "Classes");
        Assert.Equal("classList", classes.Type);
        Assert.Equal("Classes", classes.BlockName);
        Assert.Null(classes.SubclassesField);
        Assert.Equal(16, classes.Fields.Count);
        Assert.All(classes.Fields, f => Assert.Equal("scl", f.RefKind));
        Assert.Equal("class1", classes.Fields[0].Field);
        Assert.Equal("class16", classes.Fields[^1].Field);
        Assert.DoesNotContain(template.Fields, f => f.Type == "blockList");
        Assert.Single(template.Sections, s => s.Title == "Team");
    }

    [Fact]
    public void SclForm_EditsFieldsAndKeepsUntouchedTokens()
    {
        string path = Write("test_class.scl", SampleScl);
        var profile = new GameProfile(new ProfileSettings { Name = "ja" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        string original = file.Document.Serialize();
        var form = BuildForm(profile, file);

        form.Commit();
        Assert.False(file.HasPendingEdits);
        Assert.Equal(original, file.Document.Serialize());

        var fields = form.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Identity", form.Sections.Select(s => s.Title));
        Assert.Equal("@SIEGE_TEST", fields["description"].Value);
        Assert.Equal($"{MbchValidator.ByteCount(original)}/4096 bytes", form.CharacterCount);

        fields["maxhealth"].Value = "150";
        var weapons = Assert.IsType<FlagsFieldViewModel>(fields["weapons"]);
        weapons.FlagItems.Single(i => i.Value == "WP_BLASTER").IsChecked = false;
        var powers = Assert.IsType<LevelsFieldViewModel>(fields["forcepowers"]);
        Assert.Contains(powers.Rows, r => r.Token == "FP_PUSH" && r.Enabled && r.Level == "2");
        Assert.Contains(powers.Rows, r => r.Token == "0" && r.IsStandalone);
        form.Commit();

        Assert.True(file.HasPendingEdits);
        string serialized = file.Document.Serialize();
        Assert.Contains("\tmaxhealth\t\t150\r\n", serialized);
        Assert.Contains("\tweapons\t\t\tWP_THERMAL\r\n", serialized);
        Assert.Contains("\tforcepowers\t\tFP_PUSH,2|FP_PULL,2\r\n", serialized);
        Assert.Contains("description\t\"@SIEGE_TEST\"\r\n", serialized);
    }

    [Fact]
    public void SclForm_AcceptsZeroWeaponsAndNoForcePowers()
    {
        string path = Write("zero_class.scl",
            "ClassInfo\r\n{\r\n\tname\t\t\"Zero\"\r\n\tuishader\t\"u\"\r\n\tweapons\t\t0\r\n\tforcepowers\t0\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "ja" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var templates = Templates();
        var enums = templates.Enums.ForGame(GameKind.JA);
        var issues = MbchValidator.Validate(
            file.Document, templates.FindForExtension(".scl")!, enums, file.Document.Serialize());
        Assert.DoesNotContain(issues, i => i.IsError);

        var form = BuildForm(profile, file);
        var fields = form.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        var weapons = Assert.IsType<FlagsFieldViewModel>(fields["weapons"]);
        Assert.DoesNotContain(weapons.FlagItems, i => i.IsChecked);
        var powers = Assert.IsType<LevelsFieldViewModel>(fields["forcepowers"]);
        Assert.True(powers.Rows.Single(r => r.Token == "0").Enabled);
        form.Commit();
        Assert.False(file.HasPendingEdits);
        Assert.Contains("\tweapons\t\t0\r\n", file.Document.Serialize());
    }

    [Fact]
    public void SclValidation_EnforcesLevelsFlagsAndFileLimit()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".scl")!;
        var enums = templates.Enums.ForGame(GameKind.JA);
        Assert.Contains(enums.GetEnum("class_flags")!.Values, v => v.Value == "CFL_EXTRA_AMMO");
        Assert.Contains(enums.GetEnum("class_flags")!.Values, v => v.Value == "CFL_SPEED_75");
        Assert.DoesNotContain(templates.Enums.ForGame(GameKind.MB2).GetEnum("class_flags")!.Values,
            v => v.Value == "CFL_EXTRA_AMMO");

        var doc = FaParser.Parse(SampleScl);
        Assert.DoesNotContain(MbchValidator.Validate(doc, template, enums, doc.Serialize()), i => i.IsError);

        doc.SetValue("ClassInfo", "forcepowers", "FP_LEVITATION,5", quoted: false);
        Assert.DoesNotContain(MbchValidator.Validate(doc, template, enums, doc.Serialize()), i => i.IsError);
        doc.SetValue("ClassInfo", "forcepowers", "FP_LEVITATION,6", quoted: false);
        Assert.Contains(MbchValidator.Validate(doc, template, enums, doc.Serialize()),
            i => i.IsError && i.Message.Contains("exceeds maximum 5"));

        var oversized = FaParser.Parse(
            "ClassInfo\r\n{\r\n\tname\t\"" + new string('a', MbchValidator.SclCharacterLimit) + "\"\r\n}\r\n");
        string oversizedText = oversized.Serialize();
        Assert.Contains(MbchValidator.Validate(oversized, template, enums, oversizedText),
            i => i.IsError && i.Message.Contains("4096"));
    }

    [Fact]
    public void SclForm_ClearingListsWritesZeroAndRestoringIsNoOp()
    {
        string path = Write("clear_class.scl",
            "ClassInfo\r\n{\r\n\tname\t\"X\"\r\n\tuishader\t\"u\"\r\n\tweapons\t\t0\r\n\tforcepowers\tfp_push,0\r\n" +
            "\tclassflags\tcfl_statviewer\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "ja" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var fields = form.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        var enums = Templates().Enums.ForGame(GameKind.JA);
        Assert.DoesNotContain(MbchValidator.Validate(file.Document, Templates().FindForExtension(".scl")!,
            enums, file.Document.Serialize()), i => i.IsError);

        var blaster = Assert.IsType<FlagsFieldViewModel>(fields["weapons"]).FlagItems.Single(i => i.Value == "WP_BLASTER");
        blaster.IsChecked = true;
        blaster.IsChecked = false;
        var holdable = Assert.IsType<FlagsFieldViewModel>(fields["holdables"]).FlagItems[0];
        holdable.IsChecked = true;
        holdable.IsChecked = false;
        form.Commit();
        Assert.False(file.HasPendingEdits);

        Assert.IsType<FlagsFieldViewModel>(fields["classflags"]).FlagItems.Single(i => i.IsChecked).IsChecked = false;
        Assert.IsType<LevelsFieldViewModel>(fields["forcepowers"]).Rows.Single(r => r.Enabled).Enabled = false;
        form.Commit();
        string text = file.Document.Serialize();
        Assert.Contains("\tclassflags\t0\r\n", text);
        Assert.Contains("\tforcepowers\t0\r\n", text);
        Assert.Contains("\tweapons\t\t0\r\n", text);
        Assert.DoesNotContain("holdables", text);
    }

    [Fact]
    public void ClassFlags_MatchGameParserTablesAndShowHelp()
    {
        var enums = Templates().Enums;
        string[] shared = ["CFL_HEAVYMELEE", "CFL_STATVIEWER", "CFL_STRONGAGAINSTPHYSICAL"];
        string[] ja = [.. shared, "CFL_CUSTOMSKEL", "CFL_EXTRA_AMMO", "CFL_FASTFORCEREGEN", "CFL_MORESABERDMG",
            "CFL_SINGLE_ROCKET", "CFL_SPEED_75"];
        string[] mb2 = [.. shared, "CFL_ACIDBLOOD", "CFL_AKIMBOPISTOL3", "CFL_BLOODYMELEE", "CFL_BPFREEJUMPS",
            "CFL_BUBBLESHIELD", "CFL_DISMEMBERFRAGILE", "CFL_DISRUPTOR_WALLS", "CFL_FASTHACKING", "CFL_HASQ3",
            "CFL_INSTAGIB", "CFL_KILLTEAMONDEATH", "CFL_NODISMEMBER", "CFL_NOLOCATIONALDAMAGE", "CFL_NOPICKUPS",
            "CFL_NO_FUEL_USE", "CFL_NO_JETPACK_COOLDOWN", "CFL_NO_JETPACK_OVERHEAT", "CFL_REALTD",
            "CFL_RUNFASTMELEE", "CFL_SEEING_STEALTH", "CFL_THERMALROCKETS"];
        string[] Names(GameKind game) => enums.ForGame(game).GetEnum("class_flags")!.Values
            .Select(v => v.Value).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(ja.Order(StringComparer.Ordinal), Names(GameKind.JA));
        Assert.Equal(ja.Order(StringComparer.Ordinal), Names(GameKind.SWGL));
        Assert.Equal(mb2.Order(StringComparer.Ordinal), Names(GameKind.MB2));

        var field = new FieldTemplate { Field = "classflags", Type = "enumFlags", EnumRef = "class_flags" };
        var editor = new FlagsFieldViewModel(field, "cfl_realtd|custom", enums.ForGame(GameKind.MB2), false, () => { });
        Assert.EndsWith("(incomplete)", editor.FlagItems[0].Label);
        Assert.Contains("MB_ATT_THERMALS", editor.FlagItems[0].HelpText);
        Assert.Equal("custom", editor.FlagItems[1].HelpText);
        Assert.All(editor.FlagItems.Skip(2), i => Assert.Contains(Environment.NewLine, i.HelpText));
        Assert.False(editor.IsDirty);
    }

    [Fact]
    public void TeamForm_EditsClassListAndHasNoSubclasses()
    {
        string classA = Write("test_class.scl",
            "ClassInfo\r\n{\r\n\tname\t\"Test Class\"\r\n}\r\n");
        string classB = Write("other_class.scl",
            "ClassInfo\r\n{\r\n\tname\t\"Other Class\"\r\n}\r\n");
        string teamPath = Write("test_team.team", SampleTeam);
        var profile = new GameProfile(new ProfileSettings { Name = "ja" });
        new FileService().LoadLooseFiles(profile, [classA, classB, teamPath]);
        var file = profile.Files.Single(f => f.FileName == "test_team.team");
        var form = BuildForm(profile, file);

        var fields = form.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("Test Team", fields["name"].Value);
        Assert.Equal("sprites/test", fields["FriendlyShader"].Value);
        Assert.Equal($"{MbchValidator.ByteCount(file.Document.Serialize())}/2048 bytes", form.CharacterCount);

        var classList = Assert.IsType<FormClassListViewModel>(form.ClassList);
        Assert.False(classList.SupportsSubclasses);
        Assert.Equal(".scl", classList.ClassExtension);
        Assert.Equal(["Test Class", "Other Class"], classList.Classes.Select(c => c.Value));
        Assert.Contains("Test Class", classList.Classes[0].Suggestions);
        Assert.Contains("test_class", classList.Classes[0].Suggestions);
        var first = classList.Classes[0];
        Assert.Equal("Select .scl", first.ClassPlaceholder);
        Assert.Equal("Open .scl in form view", first.ClassOpenToolTip);
        Assert.False(first.ShowsSubclasses);
        Assert.False(first.CanAddSubclass);
        Assert.Null(classList.AddSubclass(first));

        fields["name"].Value = "Renamed Team";
        var added = classList.AddClass();
        Assert.NotNull(added);
        Assert.Equal("class3", added!.Key);
        added.Value = "Test Class";
        classList.Classes[1].Value = "Other Class";
        form.Commit();

        string serialized = file.Document.Serialize();
        Assert.Contains("name \"Renamed Team\"\r\n", serialized);
        Assert.Contains("FriendlyShader \"sprites/test\" //Name of shader to display above heads\r\n", serialized);
        Assert.Contains("class3", serialized);
        Assert.Contains("\"Test Class\"", serialized);
    }

    [Fact]
    public void TeamValidation_EnforcesFileLimit()
    {
        var template = Templates().FindForExtension(".team")!;
        var enums = Templates().Enums.ForGame(GameKind.JA);
        var doc = FaParser.Parse(SampleTeam);
        Assert.DoesNotContain(MbchValidator.Validate(doc, template, enums, doc.Serialize()), i => i.IsError);

        var oversized = FaParser.Parse("name \"" + new string('a', MbchValidator.TeamCharacterLimit) + "\"\r\n");
        Assert.Contains(MbchValidator.Validate(oversized, template, enums, oversized.Serialize()),
            i => i.IsError && i.Message.Contains("2048"));
    }

    [Fact]
    public async Task SclAndTeamLinkage_ListsRelatedTeamsMapsAndOpensClass()
    {
        string siege = Write("ref_map.siege",
            "@Rebels\r\n{\r\n\tUseTeam \"Test Team\"\r\n}\r\n");
        string team = Write("test_team.team", SampleTeam);
        string classFile = Write("test_class.scl",
            "ClassInfo\r\n{\r\n\tname\t\"Test Class\"\r\n}\r\n");
        string otherClass = Write("other_class.scl",
            "ClassInfo\r\n{\r\n\tname\t\"Other Class\"\r\n}\r\n");

        var vm = new MainViewModel(TestPaths.RepoRoot);
        LoadInto(vm, siege, team, classFile, otherClass);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "test_team.team"));
        var teamSection = vm.Form!.Sections.Single(s => s.Title == "Team");
        Assert.True(teamSection.HasRelatedSiegeFiles);
        Assert.Equal(["ref_map.siege"], teamSection.RelatedSiegeFiles.Select(r => r.Title));
        Assert.False(teamSection.HasRelatedFiles);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "test_class.scl"));
        var identity = vm.Form!.Sections.Single(s => s.Title == "Identity");
        Assert.True(identity.HasRelatedSiegeFiles);
        Assert.Equal(["ref_map.siege"], identity.RelatedSiegeFiles.Select(r => r.Title));
        Assert.Equal(["test_team.team"], identity.RelatedFiles.Select(r => r.Title));

        await identity.RelatedFiles.Single().OpenAsync();
        Assert.Equal("test_team.team", vm.SelectedRow!.Entry.File.FileName);

        var classItem = vm.Form!.ClassList!.Classes.Single(c => c.Value == "Other Class");
        await classItem.OpenAsync();
        Assert.Equal("other_class.scl", vm.SelectedRow!.Entry.File.FileName);
    }

    [CorpusFact]
    public void CorpusSclAndTeamFiles_HaveKnownKeysAndNoUnexpectedErrors()
    {
        var templates = Templates();
        var jaEnums = templates.Enums.ForGame(GameKind.JA);
        var sclTemplate = templates.FindForExtension(".scl")!;
        var teamTemplate = templates.FindForExtension(".team")!;

        var sclFiles = Directory.EnumerateFiles(TestPaths.ExampleFiles, "*.scl", SearchOption.AllDirectories).ToList();
        var teamFiles = Directory.EnumerateFiles(TestPaths.ExampleFiles, "*.team", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(sclFiles);
        Assert.NotEmpty(teamFiles);

        foreach (string path in sclFiles)
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            var issues = FileDiagnosticsService.Scan(document, sclTemplate, jaEnums);
            bool IsKnownShippedIssue(DiagnosticIssue issue) =>
                issue.Key != null && issue.Key.Equals("saberstyle", StringComparison.OrdinalIgnoreCase) &&
                issue.Message.Contains("appears 2 times", StringComparison.Ordinal) ||
                issue.Message.Contains("WP_CONCUSSION_RIFLE", StringComparison.Ordinal);
            Assert.True(
                !issues.Any(i => i.Severity == DiagnosticSeverity.Error && !IsKnownShippedIssue(i)),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Severity == DiagnosticSeverity.Error).Select(i => i.Message))}");
            Assert.True(
                !issues.Any(i => i.Key != null && i.Message.StartsWith("Unknown key", StringComparison.Ordinal)),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Key != null).Select(i => $"{i.Key}: {i.Message}"))}");
        }

        foreach (string path in teamFiles)
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            var issues = FileDiagnosticsService.Scan(document, teamTemplate, jaEnums);
            Assert.True(
                !issues.Any(i => i.Severity == DiagnosticSeverity.Error),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Severity == DiagnosticSeverity.Error).Select(i => i.Message))}");
            Assert.True(
                !issues.Any(i => i.Key != null && i.Message.StartsWith("Unknown key", StringComparison.Ordinal)),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Key != null).Select(i => $"{i.Key}: {i.Message}"))}");
        }
    }
}
