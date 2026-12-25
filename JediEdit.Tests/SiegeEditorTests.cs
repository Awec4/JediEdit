using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Jedi Academy .siege map forms: top-level map fields, named Team blocks with
/// nested Objective lists, block lists for AutoMap/HelpIcons/LevelshotDesc,
/// validation, and corpus diagnostics.
/// </summary>
public class SiegeEditorTests : IDisposable
{
    private readonly string _dir;

    public SiegeEditorTests()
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

    private static TemplateService Templates() => new(FormatsDir, new EnumDataService(EnumsDir));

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

    private static GameProfile LoadText(string path, GameKind kind = GameKind.JA)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test", Kind = kind });
        new FileService().LoadLooseFiles(profile, [path]);
        return profile;
    }

    private const string SampleSiege =
        "//Siege map definition.\r\n" +
        "Teams\r\n" +
        "{\r\n" +
        "\tteam1\t\t\"Rebels\"\r\n" +
        "\tteam2\t\t\"Imperials\"\r\n" +
        "}\r\n" +
        "missionname\t\t\"Test Siege\"\r\n" +
        "mapgraphic\t\t\"gfx/maps/test\"\r\n" +
        "radartopleft\t\t\"-100, -100\"\r\n" +
        "radarbottomright\t\"100, 100\"\r\n" +
        "roundbegin_target\t\"round_start\"\r\n" +
        "countin_time\t\t5\r\n" +
        "\r\n" +
        "AutoMap\r\n" +
        "{\r\n" +
        "\tAutoMap0\r\n" +
        "\t{\r\n" +
        "\t\tradargraphic\t\t\"gfx/automap/test\"\r\n" +
        "\t\tradargraphicfull\t\"gfx/automap/test_full\"\r\n" +
        "\t\theight\t\t\t-400\r\n" +
        "\t}\r\n" +
        "}\r\n" +
        "\r\n" +
        "HelpIcons\r\n" +
        "{\r\n" +
        "\tHelpIcon0\r\n" +
        "\t{\r\n" +
        "\t\torigin\t\t\t\"100 200 0\"\r\n" +
        "\t\tradius\t\t\t200\r\n" +
        "\t\tend0\t\t\t\"done0\"\r\n" +
        "\t\tredicon\t\t\tHLP_DESTROY\r\n" +
        "\t\tblueicon\t\tHLP_DEFEND\r\n" +
        "\t\tspecicon\t\tHLP_NONE\r\n" +
        "\t\tsideobjective\t0\r\n" +
        "\t\tneedvisible\t\t1\r\n" +
        "\t}\r\n" +
        "}\r\n" +
        "\r\n" +
        "LevelshotDesc\r\n" +
        "{\r\n" +
        "\tdesc1\r\n" +
        "\t{\r\n" +
        "\t\ttext\t\t\"Line one\\nLine two\"\r\n" +
        "\t\trect\t\t\"10 20 100 50\"\r\n" +
        "\t\tscale\t\t0.125\r\n" +
        "\t}\r\n" +
        "}\r\n" +
        "\r\n" +
        "Rebels\r\n" +
        "{\r\n" +
        "\tRequiredObjectives\t1\r\n" +
        "\tTimed\t\t\t\t300\r\n" +
        "\tUseTeam\t\t\t\"test_team\"\r\n" +
        "\tTeamIcon\t\t\t\"gfx/2d/team\"\r\n" +
        "\tTeamColorOn\t\t\"1 0 0 1\"\r\n" +
        "\tTeamColorOff\t\t\"0.5 0.5 0.5 1\"\r\n" +
        "\tattackers\t\t\t1\r\n" +
        "\tbriefing\t\t\t\"Defend the base\"\r\n" +
        "\twonround\t\t\t\"Victory\"\r\n" +
        "\tlostround\t\t\t\"Defeat\"\r\n" +
        "\troundover_sound_wewon\t\"sound/won.wav\"\r\n" +
        "\troundover_sound_welost\t\"sound/lost.wav\"\r\n" +
        "\troundover_target\t\"round_end\"\r\n" +
        "\tObjective1\r\n" +
        "\t{\r\n" +
        "\t\tgoalname\t\t\"Destroy the reactor\"\r\n" +
        "\t\tfinal\t\t\t1\r\n" +
        "\t\tmessage_team1\t\"Reactor down\"\r\n" +
        "\t\tmessage_team2\t\"Reactor lost\"\r\n" +
        "\t\ttarget\t\t\t\"reactor_done\"\r\n" +
        "\t\tsound_team1\t\t\"sound/obj.wav\"\r\n" +
        "\t\tsound_team2\t\t\"sound/obj.wav\"\r\n" +
        "\t\tobjdesc\t\t\t\"Blow up the reactor.\"\r\n" +
        "\t\tobjgfx\t\t\t\"gfx/obj/reactor\"\r\n" +
        "\t\tmapicon\t\t\t\"gfx/obj/map_off\"\r\n" +
        "\t\tlitmapicon\t\t\"gfx/obj/map_on\"\r\n" +
        "\t\tdonemapicon\t\t\"gfx/obj/map_done\"\r\n" +
        "\t\tmappos\t\t\t\"10 20 30 30\"\r\n" +
        "\t}\r\n" +
        "}\r\n" +
        "\r\n" +
        "Imperials\r\n" +
        "{\r\n" +
        "\tRequiredObjectives\t1\r\n" +
        "\tTimed\t\t\t\t300\r\n" +
        "\tUseTeam\t\t\t\"test_team\"\r\n" +
        "\tTeamIcon\t\t\t\"gfx/2d/team\"\r\n" +
        "\tTeamColorOn\t\t\"0 0 1 1\"\r\n" +
        "\tTeamColorOff\t\t\"0.5 0.5 0.5 1\"\r\n" +
        "\tattackers\t\t\t0\r\n" +
        "\tbriefing\t\t\t\"Attack the base\"\r\n" +
        "\twonround\t\t\t\"Victory\"\r\n" +
        "\tlostround\t\t\t\"Defeat\"\r\n" +
        "\troundover_sound_wewon\t\"sound/won.wav\"\r\n" +
        "\troundover_sound_welost\t\"sound/lost.wav\"\r\n" +
        "\troundover_target\t\"round_end\"\r\n" +
        "\tObjective1\r\n" +
        "\t{\r\n" +
        "\t\tgoalname\t\t\"Defend the reactor\"\r\n" +
        "\t\tfinal\t\t\t1\r\n" +
        "\t\tmessage_team1\t\"Reactor safe\"\r\n" +
        "\t\tmessage_team2\t\"Reactor lost\"\r\n" +
        "\t\ttarget\t\t\t\"reactor_safe\"\r\n" +
        "\t\tsound_team1\t\t\"sound/obj.wav\"\r\n" +
        "\t\tsound_team2\t\t\"sound/obj.wav\"\r\n" +
        "\t\tobjdesc\t\t\t\"Defend the reactor.\"\r\n" +
        "\t\tobjgfx\t\t\t\"gfx/obj/reactor\"\r\n" +
        "\t\tmapicon\t\t\t\"gfx/obj/map_off\"\r\n" +
        "\t\tlitmapicon\t\t\"gfx/obj/map_on\"\r\n" +
        "\t\tdonemapicon\t\t\"gfx/obj/map_done\"\r\n" +
        "\t\tmappos\t\t\t\"10 20 30 30\"\r\n" +
        "\t}\r\n" +
        "}\r\n";

    [Fact]
    public void SiegeTemplate_HasMapTeamsObjectivesAndNestedLists()
    {
        var template = Templates().FindForExtension(".siege");

        Assert.NotNull(template);
        Assert.Equal("siege", template!.Format);
        Assert.True(template.IsTopLevel);
        Assert.Equal("missionname", template.EntryNameField);
        Assert.Contains("ja", template.Games!);
        Assert.Equal(["missionname", "mapgraphic"], template.Grid.Columns.Select(c => c.Field));
        Assert.Contains(template.Sections, s => s.Title == "Map");
        Assert.Contains(template.Fields, f => f.Field == "missionname" && f.Type == "string");

        var teams = template.Fields.Single(f => f.Field == "Teams");
        Assert.Equal("block", teams.Type);
        Assert.Equal(["team1", "team2"], teams.Fields.Select(f => f.Field));

        var teamBlocks = template.Fields.Single(f => f.Field == "TeamBlocks");
        Assert.Equal("blockList", teamBlocks.Type);
        Assert.Equal("Teams", teamBlocks.BlockNamesFrom);
        var objectives = teamBlocks.Fields.Single(f => f.Field == "Objectives");
        Assert.Equal("blockList", objectives.Type);
        Assert.Equal("Objective", objectives.BlockName);
        Assert.Contains(objectives.Fields, f => f.Field == "objdesc" && f.Type == "multilineString");

        var autoMap = template.Fields.Single(f => f.Field == "AutoMap");
        Assert.Equal("blockList", autoMap.Fields.Single().Type);
        var helpIcons = template.Fields.Single(f => f.Field == "HelpIcons");
        var icon = helpIcons.Fields.Single();
        Assert.Contains(icon.Fields, f => f.Field == "redicon" && f.EnumRef == "siege_help_icons");
        Assert.Contains(icon.Fields, f => f.Field == "end0" && f.Repeated);
    }

    [Fact]
    public void CleanSiegeForm_DoesNotWrite()
    {
        string path = Write("clean.siege", SampleSiege);
        var profile = LoadText(path);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        string before = file.Document.Serialize();

        form.Commit();

        Assert.Equal(before, file.Document.Serialize());
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public void SiegeForm_EditsMapTeamAndObjectiveFields()
    {
        string path = Write("edit.siege", SampleSiege);
        var profile = LoadText(path);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);

        var mission = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "missionname");
        mission.Value = "Renamed Siege";

        var teamsTab = form.Blocks.Single(b => b.Title == "Team Names");
        teamsTab.Fields.Single(f => f.Key == "team1").Value = "Alliance";

        var teamList = form.BlockLists.Single(b => b.BlockName == "Team");
        Assert.False(teamList.CanModify);
        Assert.Equal(["Rebels", "Imperials"], teamList.Instances.Select(i => i.Title));
        var rebels = teamList.Instances[0];
        rebels.Fields.Single(f => f.Key == "Timed").Value = "450";
        var objective = Assert.Single(rebels.BlockLists.Single(b => b.BlockName == "Objective").Instances);
        objective.Fields.Single(f => f.Key == "target").Value = "reactor_destroyed";

        form.Commit();

        Assert.Equal("Renamed Siege", file.Document.Tokens.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "missionname").Value);
        Assert.Equal("Alliance", file.Document.FindBlock("Teams")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "team1").Value);
        Assert.Equal("450", file.Document.FindBlock("Rebels")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "Timed").Value);
        Assert.Equal("reactor_destroyed", file.Document.FindBlock("Rebels")!.Children
            .OfType<FaBlockToken>().Single(b => b.Key == "Objective1").Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "target").Value);
        Assert.Equal("reactor_safe", file.Document.FindBlock("Imperials")!.Children
            .OfType<FaBlockToken>().Single(b => b.Key == "Objective1").Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "target").Value);
    }

    [Fact]
    public void SiegeForm_AddsAndRemovesNestedObjectives()
    {
        string path = Write("objective.siege", SampleSiege);
        var profile = LoadText(path);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var teamList = form.BlockLists.Single(b => b.BlockName == "Team");
        var objectives = teamList.Instances[0].BlockLists.Single(b => b.BlockName == "Objective");
        Assert.True(objectives.CanModify);
        Assert.Single(objectives.Instances);

        objectives.AddInstance();

        Assert.Equal(2, objectives.Instances.Count);
        var added = objectives.Instances[1];
        Assert.Equal("Objective2", added.Title);
        Assert.Contains(file.Document.FindBlock("Rebels")!.Children.OfType<FaBlockToken>(),
            b => b.Key == "Objective2");

        added.Fields.Single(f => f.Key == "goalname").Value = "Escape";
        form.Commit();
        var reparsed = FaParser.Parse(file.Document.Serialize());
        Assert.Equal("Escape", reparsed.FindBlock("Rebels")!.Children.OfType<FaBlockToken>()
            .Single(b => b.Key == "Objective2").Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key == "goalname").Value);

        objectives.RemoveInstance(added);
        Assert.Single(objectives.Instances);
        Assert.DoesNotContain(file.Document.FindBlock("Rebels")!.Children.OfType<FaBlockToken>(),
            b => b.Key == "Objective2");
    }

    [Fact]
    public void SiegeBlocks_ExposeAutoMapHelpIconAndLevelshotLists()
    {
        string path = Write("blocks.siege", SampleSiege);
        var profile = LoadText(path, GameKind.MB2);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);

        var autoMap = form.Blocks.Single(b => b.Title == "AutoMap");
        var layers = Assert.Single(autoMap.BlockLists);
        Assert.Equal("AutoMap0", Assert.Single(layers.Instances).Title);
        Assert.Equal("-400", layers.Instances[0].Fields.Single(f => f.Key == "height").Value);

        var icons = form.Blocks.Single(b => b.Title == "Help Icons").BlockLists.Single();
        var icon = Assert.Single(icons.Instances);
        Assert.Equal(["done0"], icon.Fields.Single(f => f.Key == "end0").Value.Split('|'));
        Assert.Equal("HLP_DESTROY", icon.Fields.Single(f => f.Key == "redicon").Value);

        var descriptions = form.Blocks.Single(b => b.Title == "Levelshot Descriptions").BlockLists.Single();
        Assert.Equal("desc1", Assert.Single(descriptions.Instances).Title);
    }

    [Theory]
    [InlineData(GameKind.JA, false)]
    [InlineData(GameKind.SWGL, false)]
    [InlineData(GameKind.MB2, true)]
    public void Mb2SiegeAdditions_OnlyShowInMb2Profiles(GameKind kind, bool shown)
    {
        var profile = LoadText(Write("additions.siege", SampleSiege), kind);
        var file = profile.Files.Single();
        string before = file.Document.Serialize();
        var form = BuildForm(profile, file);

        foreach (string title in new[] { "AutoMap", "Help Icons", "Levelshot Descriptions" })
            Assert.Equal(shown, form.Blocks.Any(b => b.Title == title));
        var map = form.Sections.Single(s => s.Title == "Map").Fields;
        Assert.Equal(shown, map.Single(f => f.Key == "radartopleft").IsVisible);
        Assert.Equal(shown, map.Single(f => f.Key == "radarbottomright").IsVisible);
        Assert.True(map.Single(f => f.Key == "preround_state").IsVisible);
        Assert.Contains(form.Blocks, b => b.Title == "Team Names");
        Assert.Contains(form.BlockLists, b => b.BlockName == "Team");
        Assert.Equal(shown, Templates().Enums.ForGame(kind).GetEnum("siege_help_icons") != null);

        form.Commit();
        Assert.Equal(before, file.Document.Serialize());
        Assert.DoesNotContain(FileDiagnosticsService.Scan(file.Document,
            Templates().FindForExtension(".siege")!, Templates().Enums.ForGame(kind)),
            i => i.Severity == DiagnosticSeverity.Error || i.Message.StartsWith("Unknown key", StringComparison.Ordinal));
    }

    [Fact]
    public void SiegeValidator_ReportsByteLimit()
    {
        var templates = Templates();
        var doc = FaParser.Parse(
            "missionname \"" + new string('a', MbchValidator.SiegeCharacterLimit) + "\"\r\n");
        Assert.Contains(
            MbchValidator.Validate(doc, templates.FindForExtension(".siege")!, templates.Enums, doc.Serialize()),
            i => i.IsError && i.Message.Contains("16384"));
    }

    [Theory]
    [InlineData(GameKind.JA, 16383, false)]
    [InlineData(GameKind.JA, 16384, true)]
    [InlineData(GameKind.MB2, 32767, false)]
    [InlineData(GameKind.MB2, 32768, true)]
    public void SiegeByteLimit_DependsOnGame(GameKind game, int bytes, bool error)
    {
        var templates = Templates();
        const string start = "missionname \"", end = "\"\r\n";
        var doc = FaParser.Parse(start + new string('a', bytes - start.Length - end.Length) + end);
        var issues = MbchValidator.Validate(doc, templates.FindForExtension(".siege")!,
            templates.Enums.ForGame(game), doc.Serialize());
        Assert.Equal(error, issues.Any(i => i.IsError && i.Field == "(file)"));
    }

    [Fact]
    public void Mb2HelpIconKeysAndTypes_AreKnown()
    {
        var templates = Templates();
        var doc = FaParser.Parse("HelpIcons\r\n{\r\nHelpIcon0\r\n{\r\nstart0 \"a\"\r\nEnd3 \"b\"\r\n" +
            "redicon hlp_custom\r\nredcustomicon \"gfx/x\"\r\nblueicon HLP_PAYLOAD\r\nspecicon HLP_FLAG_DROP\r\n" +
            "dynamic 1\r\nparent 2\r\nchildradius 300\r\nicontint 5\r\n}\r\n}\r\n");
        Assert.DoesNotContain(FileDiagnosticsService.Scan(doc, templates.FindForExtension(".siege")!,
            templates.Enums.ForGame(GameKind.MB2)), i => i.Severity != DiagnosticSeverity.Information);
        Assert.Equal(24, templates.Enums.GetEnum("siege_help_icons")!.Values.Count);
    }

    [Fact]
    public void SiegeTeamNames_AreIndexedForUseTeamSuggestions()
    {
        string teamPath = Write("test_team.team",
            "name \"Test Team\"\r\nClasses\r\n{\r\n\tclass1\t\"Test Class\"\r\n}\r\n");
        string classPath = Write("Test Class.scl",
            "ClassInfo\r\n{\r\n\tname \"Test Class\"\r\n}\r\n");
        string siegePath = Write("map.siege", SampleSiege);

        var profile = new GameProfile(new ProfileSettings { Name = "ja" });
        new FileService().LoadLooseFiles(profile, [classPath, teamPath, siegePath]);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".siege"));
        var suggestions = Assert.IsType<RefFieldViewModel>(
                form.BlockLists.Single(b => b.BlockName == "Team").Instances[0]
                    .Fields.Single(f => f.Key == "UseTeam"))
            .Suggestions;

        Assert.Contains("test_team", suggestions);
        Assert.Contains("Test Team", suggestions);
    }

    [Fact]
    public async Task SiegeComparison_MatchesTeamAndObjectiveFields()
    {
        string edited = SampleSiege
            .Replace("\"Test Siege\"", "\"Renamed Siege\"")
            .Replace("\"reactor_done\"", "\"reactor_destroyed\"");
        var file = new GameFile(Encoding.UTF8.GetBytes(SampleSiege), "test.siege", "assets.pk3", null, 0);
        file.ReplaceDocument(file.ParseText(edited));
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(file);
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var diff = vm.CompareChanges(file);

        Assert.Contains(diff.Fields!, f => f.Before == "Test Siege" && f.After == "Renamed Siege");
        Assert.Contains(diff.Fields!, f =>
            f.Before == "reactor_done" && f.After == "reactor_destroyed" && f.Scope == "Rebels / Objective1");
    }

    [CorpusFact]
    public void SiegeCorpus_TemplateBuildsFormsAndDiagnosticsHaveNoUnknownKeys()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".siege")!;
        var siegeFiles = TestPaths.CleanExampleFiles("*.siege")
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(siegeFiles);

        var problems = new System.Collections.Generic.List<string>();
        // Two shipped files contain unterminated quotes / stray comment text;
        // they still round-trip and build a form, but the malformed text shifts
        // keys under the wrong block, so skip their diagnostics assertions.
        var knownMalformed = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "mb2_veh_hoth.siege",
            "siege_hoth.siege"
        };
        foreach (string path in siegeFiles)
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            var issues = FileDiagnosticsService.Scan(document, template, templates.Enums);
            string name = Path.GetFileName(path);
            if (!knownMalformed.Contains(name))
            {
                foreach (var issue in issues.Where(i =>
                             i.IsMajor || i.Severity == DiagnosticSeverity.Error ||
                             i.Message.StartsWith("Unknown key", StringComparison.Ordinal) ||
                             i.Message.StartsWith("Unrecognized", StringComparison.Ordinal)))
                {
                    problems.Add($"{name} [{issue.Severity}] {issue.Location}: {issue.Message}");
                }
            }

            var profile = LoadText(path);
            var file = profile.Files.Single();
            string before = file.Document.Serialize();
            var form = BuildForm(profile, file);
            Assert.Contains(form.BlockLists, b => b.BlockName == "Team");
            form.Commit();
            Assert.Equal(before, file.Document.Serialize());
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
