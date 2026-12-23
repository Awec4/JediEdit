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

public class JkbEditorTests : IDisposable
{
    private readonly string _dir;

    public JkbEditorTests()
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

    private string WriteJkb(string name, string body)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, body);
        return path;
    }

    private const string SampleJkb =
        "// header comment\r\n" +
        "GeneralBotInfo\r\n" +
        "{\r\n" +
        "\treflex\t\t500\r\n" +
        "\taccuracy\t10\r\n" +
        "\tturnspeed\t0.01\r\n" +
        "\tturnspeed_combat\t0.05\r\n" +
        "\tmaxturn\t360\r\n" +
        "\tperfectaim\t0\r\n" +
        "\tchatability\t1\r\n" +
        "\tchatfrequency\t3\r\n" +
        "\thatelevel\t3\r\n" +
        "\tcamper\t1\r\n" +
        "\tsaberspecialist\t1\r\n" +
        "\tforceinfo\t7-1-332212000220001333\r\n" +
        "}\r\n" +
        "\r\n" +
        "BotWeaponWeights\r\n" +
        "{\r\n" +
        "\tWP_STUN_BATON\t1\r\n" +
        "\tWP_SABER\t16\r\n" +
        "\tWP_BRYAR_PISTOL\t10\r\n" +
        "\tWP_BLASTER\t11\r\n" +
        "\tWP_DISRUPTOR\t12\r\n" +
        "\tWP_BOWCASTER\t13\r\n" +
        "\tWP_REPEATER\t14\r\n" +
        "\tWP_DEMP2\t15\r\n" +
        "\tWP_FLECHETTE\t17\r\n" +
        "\tWP_ROCKET_LAUNCHER\t18\r\n" +
        "\tWP_THERMAL\t9\r\n" +
        "\tWP_TRIP_MINE\t0\r\n" +
        "\tWP_DET_PACK\t0\r\n" +
        "}\r\n" +
        "\r\n" +
        "EmotionalAttachment\r\n" +
        "{\r\n" +
        "\tJedi\t2\r\n" +
        "}\r\n" +
        "\r\n" +
        "BEGIN_CHAT_GROUPS\r\n" +
        "\r\n" +
        "Died\r\n" +
        "{\r\n" +
        "\tThe Force is strong in you, %s.\r\n" +
        "}\r\n" +
        "\r\n" +
        "Beloved Killed\r\n" +
        "{\r\n" +
        "\tI sense a great disturbance in the Force.\r\n" +
        "}\r\n";

    [Fact]
    public void Template_IsFileEntryWithGeneralBotInfoAndBlocks()
    {
        var template = Templates().FindForExtension(".jkb");

        Assert.NotNull(template);
        Assert.Equal("file", template!.EntryType);
        Assert.False(template.IsBlockEntries);
        Assert.Equal("GeneralBotInfo", template.HeaderBlock);
        Assert.Contains(template.Fields, f => f.Field == "reflex" && f.Type == "int" && f.Min == 0);
        Assert.Contains(template.Fields, f => f.Field == "accuracy" && f.Type == "float");
        Assert.Contains(template.Fields, f => f.Field == "perfectaim" && f.Type == "bool");
        Assert.Contains(template.Fields, f =>
            f.Field == "camper" && f.Type == "enum" && f.EnumRef == "jkb_campers");
        Assert.Contains(template.Fields, f => f.Field == "chatfrequency" && f.Min == 0 && f.Max == 10);
        Assert.Contains(template.Fields, f =>
            f.Field == "forceinfo" && f.Type == "forceInfo" && f.Default == ForceInfo.Default);
        var weights = template.Fields.Single(f => f.Field == "BotWeaponWeights");
        Assert.Equal("block", weights.Type);
        Assert.Contains(weights.Fields, f => f.Field == "WP_SABER" && f.Type == "int");
        Assert.Contains(template.Fields, f =>
            f.Field == "EmotionalAttachment" && f.Type == "rawBlockList" &&
            f.BlockName == "EmotionalAttachment");
        Assert.Contains(template.Fields, f =>
            f.Field == "ChatGroups" && f.Type == "rawBlockList" && f.Marker == "BEGIN_CHAT_GROUPS");
        Assert.Contains(template.Sections, s => s.Title == "General");
        Assert.Contains(template.Sections, s => s.Title == "Personality");
        Assert.Contains(template.Sections, s => s.Title == "Force");
    }

    [Fact]
    public async Task MainViewModel_ShowsOneRowWithGridValues()
    {
        string path = WriteJkb("test.jkb", SampleJkb);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);

        await vm.RebuildRowsAsync();

        var row = Assert.Single(vm.Rows);
        Assert.Equal("test.jkb", row.DisplayName);
        Assert.Equal("500", row.GridValues["reflex"]);
        Assert.Equal("10", row.GridValues["accuracy"]);
        Assert.Equal("0.01", row.GridValues["turnspeed"]);
        Assert.Equal("0.05", row.GridValues["turnspeed_combat"]);
        Assert.Equal("Tactical", row.GridValues["camper"]);
        Assert.Equal("1", row.GridValues["saberspecialist"]);
    }

    [Fact]
    public async Task Form_EditsGeneralFieldsAndForceInfoOnly()
    {
        string path = WriteJkb("test.jkb", SampleJkb);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var fields = vm.Form!.Sections.SelectMany(s => s.Fields)
            .ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
        fields["reflex"].Value = "750";

        var camper = Assert.IsType<EnumFieldViewModel>(fields["camper"]);
        camper.Selected = camper.Options.Single(o => o.Value == "2");

        var force = Assert.IsType<ForceInfoFieldViewModel>(fields["forceinfo"]);
        Assert.Equal("7", force.SelectedRank.Value);
        Assert.Equal("1", force.SelectedSide.Value);
        Assert.Equal(18, force.Powers.Count);
        Assert.Equal("3", force.Powers[0].SelectedLevel.Value);
        Assert.Equal(100, force.UsedPoints);
        Assert.Equal(100, force.AllowedPoints);
        Assert.False(force.HasBudgetWarning);
        Assert.False(force.HasMismatchWarning);
        Assert.False(force.HasFormatError);

        force.SelectedRank = force.RankOptions.Single(o => o.Value == "6");
        force.SelectedSide = force.SideOptions.Single(o => o.Value == "2");
        force.Powers[0].SelectedLevel = force.LevelOptions[0];
        force.Powers[6].SelectedLevel = force.LevelOptions[2];
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\treflex\t\t750\r\n", serialized);
        Assert.Contains("\tcamper\t2\r\n", serialized);
        Assert.Contains("\tforceinfo\t6-2-032212200220001333\r\n", serialized);
        Assert.Contains("\taccuracy\t10\r\n", serialized);
        Assert.Contains("\tWP_SABER\t16\r\n", serialized);
        Assert.Contains("\tJedi\t2\r\n", serialized);
        Assert.StartsWith("// header comment\r\n", serialized);
    }

    [Fact]
    public async Task Form_MissingForceInfoUsesOpenJkDefaultAndCleanCommitDoesNotWrite()
    {
        string body = SampleJkb.Replace("\tforceinfo\t7-1-332212000220001333\r\n", string.Empty);
        string path = WriteJkb("no-force.jkb", body);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var force = Assert.IsType<ForceInfoFieldViewModel>(
            vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "forceinfo"));
        Assert.Equal("5", force.SelectedRank.Value);
        Assert.Equal("1", force.SelectedSide.Value);
        Assert.All(force.Powers, p => Assert.Equal("0", p.SelectedLevel.Value));
        Assert.Equal(ForceInfo.Default, force.Value);

        vm.Form.Commit();
        Assert.Equal(body, profile.Files.Single().Document.Serialize());
        Assert.False(profile.Files.Single().HasPendingEdits);
    }

    [Fact]
    public async Task Form_ForceInfoShowsBudgetAndSideWarnings()
    {
        string path = WriteJkb("warn.jkb",
            SampleJkb.Replace("\tforceinfo\t7-1-332212000220001333\r\n",
                "\tforceinfo\t7-1-332212200220001333\r\n"));
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var force = Assert.IsType<ForceInfoFieldViewModel>(
            vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "forceinfo"));

        Assert.Equal(104, force.UsedPoints);
        Assert.Equal(100, force.AllowedPoints);
        Assert.True(force.HasBudgetWarning);
        Assert.Contains("104 points", force.BudgetWarning);
        Assert.True(force.HasMismatchWarning);
        Assert.Contains("Light-side", force.MismatchWarning);
        Assert.Contains("Grip", force.MismatchWarning);
        Assert.False(force.Powers[0].IsMismatched);
        Assert.True(force.Powers[6].IsMismatched);
    }

    [Fact]
    public async Task Form_ForceInfoMalformedValueIsReportedAndCanBeCanonicalized()
    {
        string malformed = SampleJkb.Replace("\tforceinfo\t7-1-332212000220001333\r\n",
            "\tforceinfo\t7-1-123\r\n");
        string path = WriteJkb("bad.jkb", malformed);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var force = Assert.IsType<ForceInfoFieldViewModel>(
            vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "forceinfo"));
        Assert.True(force.HasFormatError);
        Assert.Contains("22 characters", force.FormatError);
        Assert.Equal("1", force.Powers[0].SelectedLevel.Value);
        Assert.Equal("2", force.Powers[1].SelectedLevel.Value);
        Assert.Equal("3", force.Powers[2].SelectedLevel.Value);
        Assert.Equal("0", force.Powers[3].SelectedLevel.Value);

        vm.Form.Commit();
        Assert.Equal(malformed, profile.Files.Single().Document.Serialize());
        Assert.False(profile.Files.Single().HasPendingEdits);

        force.SelectedRank = force.RankOptions.Single(o => o.Value == "7");
        force.Powers[0].SelectedLevel = force.LevelOptions[2];
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tforceinfo\t7-1-223000000000000000\r\n", serialized);
    }

    [Fact]
    public void ForceInfoValidator_ReportsFormatErrorsAndWarnings()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".jkb")!;
        var force = template.Fields.Single(f => f.Field == "forceinfo");

        Assert.Null(MbchValidator.ValidateValue("forceinfo", "7-1-332212000220001333", force, templates.Enums));

        var shortIssue = MbchValidator.ValidateValue("forceinfo", "7-1-123", force, templates.Enums);
        Assert.NotNull(shortIssue);
        Assert.True(shortIssue!.IsError);

        var badSide = MbchValidator.ValidateValue("forceinfo", "7-3-000000000000000000", force, templates.Enums);
        Assert.NotNull(badSide);
        Assert.True(badSide!.IsError);

        var overBudget = MbchValidator.ValidateValue("forceinfo", "7-1-332212000220001333", force, templates.Enums);
        Assert.Null(overBudget);
        var overIssues = ForceInfo.Validate("7-1-332212200220001333");
        Assert.Contains(overIssues, i => !i.IsError && i.Message.Contains("104 points"));
        Assert.Contains(overIssues, i => !i.IsError && i.Message.Contains("Grip"));
    }

    [Fact]
    public async Task Form_EditsBotWeaponWeightBlock()
    {
        string path = WriteJkb("test.jkb", SampleJkb);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var weights = vm.Form!.Blocks.Single(b => b.Title == "Weapon Weights");
        var saber = weights.Fields.Single(f => f.Key == "WP_SABER");
        Assert.Equal("16", saber.Value);
        saber.Value = "20";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("\tWP_SABER\t20\r\n", serialized);
        Assert.Contains("\tWP_STUN_BATON\t1\r\n", serialized);
        Assert.Contains("\treflex\t\t500\r\n", serialized);
    }

    [Fact]
    public async Task Form_EditsEmotionalAttachmentRawBlock()
    {
        string path = WriteJkb("test.jkb", SampleJkb);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var attachments = vm.Form!.RawBlockLists.Single(r => r.Title == "Emotional Attachments");
        var block = Assert.Single(attachments.Blocks);
        Assert.Equal("EmotionalAttachment", block.Title);
        Assert.Equal("\tJedi\t2\r\n", block.Value);

        block.Value = "\tJedi\t2\r\n\tTavion\t1\r\n";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("EmotionalAttachment\r\n{\r\n\tJedi\t2\r\n\tTavion\t1\r\n}\r\n", serialized);
        Assert.Contains("\tWP_SABER\t16\r\n", serialized);
    }

    [Fact]
    public async Task Form_EditsChatGroupRawBlockAndKeepsSpacedHeader()
    {
        string path = WriteJkb("test.jkb", SampleJkb);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var chat = vm.Form!.RawBlockLists.Single(r => r.Title == "Chat");
        Assert.Equal(["Died", "Beloved Killed"], chat.Blocks.Select(b => b.Title).ToArray());

        var died = chat.Blocks.Single(b => b.Title == "Died");
        died.Value = "\tThe Force is strong in you, %s.\r\n\tJoin me.\r\n";
        vm.Form.Commit();

        string serialized = profile.Files.Single().Document.Serialize();
        Assert.Contains("Died\r\n{\r\n\tThe Force is strong in you, %s.\r\n\tJoin me.\r\n}\r\n", serialized);
        Assert.Contains("Beloved Killed\r\n{\r\n\tI sense a great disturbance in the Force.\r\n}\r\n", serialized);
    }

    [Fact]
    public async Task Form_CleanCommit_DoesNotRewriteFile()
    {
        string path = WriteJkb("test.jkb", SampleJkb);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [path]);
        await vm.RebuildRowsAsync();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.Form!.Commit();

        Assert.Equal(SampleJkb, profile.Files.Single().Document.Serialize());
        Assert.False(profile.Files.Single().HasPendingEdits);
    }

    [Fact]
    public void Template_ValidatesGeneralFieldTypesAndBounds()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".jkb")!;

        var reflex = template.Fields.Single(f => f.Field == "reflex");
        Assert.Null(MbchValidator.ValidateValue("reflex", "500", reflex, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("reflex", "-1", reflex, templates.Enums));

        var accuracy = template.Fields.Single(f => f.Field == "accuracy");
        Assert.Null(MbchValidator.ValidateValue("accuracy", "12.5", accuracy, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("accuracy", "high", accuracy, templates.Enums));

        var chatFrequency = template.Fields.Single(f => f.Field == "chatfrequency");
        Assert.Null(MbchValidator.ValidateValue("chatfrequency", "10", chatFrequency, templates.Enums));
        Assert.NotNull(MbchValidator.ValidateValue("chatfrequency", "11", chatFrequency, templates.Enums));
    }

    [CorpusFact]
    public void CorpusJkbFiles_HaveNoErrorDiagnosticsAndRoundTrip()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".jkb")!;
        string botDir = Path.Combine(TestPaths.ExampleFiles, "botfiles");
        Assert.True(Directory.Exists(botDir));

        var errors = new List<string>();
        foreach (string path in Directory.EnumerateFiles(botDir, "*.jkb"))
        {
            string original = File.ReadAllText(path);
            var document = FaParser.Parse(original);
            Assert.Equal(original, document.Serialize());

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

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors.Take(80)));
    }

    [CorpusFact]
    public async Task CorpusJkbFiles_OpenInFormAndCleanCommitIsByteExact()
    {
        string botDir = Path.Combine(TestPaths.ExampleFiles, "botfiles");
        Assert.True(Directory.Exists(botDir));

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, Directory.EnumerateFiles(botDir, "*.jkb").ToArray());
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        await vm.RebuildRowsAsync();

        foreach (var row in vm.Rows)
        {
            await vm.TrySelectRowAsync(row);
            Assert.NotNull(vm.Form);
            string original = row.Entry.File.CurrentText;
            vm.Form!.Commit();
            Assert.Equal(original, row.Entry.File.Document.Serialize());
        }
    }
}
