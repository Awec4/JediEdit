using System;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M3: .mbtc team editor (top-level template, Classes block, SubclassesForClass
/// block list, .mbch class suggestions, and map/team/class linkage).
/// </summary>
public class MbtcEditorTests : IDisposable
{
    private readonly string _dir;

    public MbtcEditorTests()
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
            profile.MapLinks);
    }

    [Fact]
    public void MbtcTemplate_LoadsAsTopLevelWithClassesAndSubclasses()
    {
        var template = Templates().FindForExtension(".mbtc");

        Assert.NotNull(template);
        Assert.Equal("mbtc", template!.Format);
        Assert.True(template.IsTopLevel);
        Assert.Null(template.HeaderBlock);
        Assert.Equal("name", template.EntryNameField);

        var classesAllowed = template.Fields.Single(f => f.Field == "ClassesAllowed");
        Assert.Equal("int", classesAllowed.Type);
        Assert.Equal(0, classesAllowed.Min);
        Assert.Equal(255, classesAllowed.Max);

        var timePeriod = template.Fields.Single(f => f.Field == "TimePeriod");
        Assert.Equal("enum", timePeriod.Type);
        Assert.Equal("time_periods", timePeriod.EnumRef);
        Assert.NotNull(Templates().Enums.GetEnum("time_periods"));

        var classes = template.Fields.Single(f => f.Field == "Classes");
        Assert.Equal("block", classes.Type);
        Assert.Equal("Classes", classes.BlockName);
        var class1 = classes.Fields.Single(f => f.Field == "class1");
        Assert.Equal("fileRef", class1.Type);
        Assert.Equal("mbch", class1.RefKind);
        Assert.True(class1.Quoted);

        var subclasses = template.Fields.Single(f => f.Field == "SubclassesForClass");
        Assert.Equal("blockList", subclasses.Type);
        Assert.Equal("SubclassesForClass", subclasses.BlockName);
        Assert.Equal("fileRef", subclasses.Fields.Single(f => f.Field == "Subclass1").Type);
        Assert.Equal("mbch", subclasses.Fields.Single(f => f.Field == "Subclass1").RefKind);
    }

    [Fact]
    public void MbtcGridAndEntryName_ResolveFromTopLevel()
    {
        string text =
            "//Siege team definition file.\r\n" +
            "name \"top_level_team\"\r\n" +
            "ClassesAllowed 7\r\n" +
            "TimePeriod 5\r\n" +
            "EUAllowed 1\r\n" +
            "Classes\r\n{\r\n\tclass1 \"a\"\r\n}\r\n";
        var document = FaParser.Parse(text);
        var template = Templates().FindForExtension(".mbtc")!;
        var enums = new EnumDataService(EnumsDir);

        var values = GridValueResolver.Resolve(document, template, enums);

        Assert.Equal("top_level_team", values["name"]);
        Assert.Equal("7", values["ClassesAllowed"]);
        Assert.Equal("Revenge Of The Sith (EP.III)", values["TimePeriod"]);
        Assert.Equal("1", values["EUAllowed"]);
        Assert.Equal("top_level_team", GridValueResolver.ResolveEntryName(document, template));
    }

    [Fact]
    public void MbtcForm_BuildsTopLevelFieldsClassesBlockAndSubclassInstances()
    {
        string mbtc = Write("team.mbtc",
            "//custom\r\n" +
            "name \"my_team\"\r\n" +
            "classesallowed 3\r\n" +
            "timeperiod 4\r\n" +
            "euallowed 0\r\n" +
            "Classes\r\n" +
            "{\r\n" +
            "\tclass1 \"_c1\"\r\n" +
            "  class2 \"_c2\"\r\n" +
            "}\r\n" +
            "SubclassesForClass2\r\n" +
            "{\r\n" +
            "  subclass1 \"_sub1\"\r\n" +
            "}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [mbtc]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);

        var teamFields = form.Sections.Single(s => s.Title == "Team").Fields;
        Assert.Equal("my_team", teamFields.Single(f => f.Key == "name").Value);
        Assert.Equal("3", teamFields.Single(f => f.Key == "ClassesAllowed").Value);
        Assert.Equal("4", teamFields.Single(f => f.Key == "TimePeriod").Value);
        Assert.Equal("0", teamFields.Single(f => f.Key == "EUAllowed").Value);

        var classBlock = form.Blocks.Single();
        Assert.Equal("Classes", classBlock.Title);
        Assert.Equal("_c1", classBlock.Fields.Single(f => f.Key == "class1").Value);
        Assert.Equal("_c2", classBlock.Fields.Single(f => f.Key == "class2").Value);

        var subclasses = form.BlockLists.Single();
        Assert.Equal("SubclassesForClass", subclasses.BlockName);
        var instance = Assert.Single(subclasses.Instances);
        Assert.Equal("SubclassesForClass2", instance.Title);
        Assert.Equal("_sub1", instance.Fields.Single(f => f.Key == "Subclass1").Value);

        // Clean form commit never writes.
        form.Commit();
        Assert.False(file.HasPendingEdits);
        Assert.Equal(File.ReadAllText(mbtc), file.CurrentText);
    }

    [Fact]
    public void MbtcForm_EditClassSlot_ChangesOnlyThatToken()
    {
        string text =
            "//custom\r\n" +
            "name \"team_x\"\r\n" +
            "ClassesAllowed 3\r\n" +
            "TimePeriod 4\r\n" +
            "EUAllowed 0\r\n" +
            "Classes\r\n" +
            "{\r\n" +
            "\tclass1 \"_one\"\r\n" +
            "\tclass2 \"_two\"\r\n" +
            "}\r\n" +
            "SubclassesForClass1\r\n" +
            "{\r\n" +
            "\tsubclass1 \"_sub\"\r\n" +
            "}\r\n";
        string path = Write("edit.mbtc", text);
        var original = FaParser.Parse(text);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);

        var class2 = form.Blocks.Single().Fields.Single(f => f.Key == "class2");
        class2.Value = "_changed";
        form.Commit();

        Assert.True(file.HasPendingEdits);
        Assert.Contains("class2 \"_changed\"", file.CurrentText);
        Assert.Contains("\tclass1 \"_one\"\r\n", file.CurrentText);

        var edited = file.Document;
        int differing = original.Tokens
            .Zip(edited.Tokens, FaDocument.DeepEquals)
            .Count(equal => !equal);
        Assert.Equal(1, differing);
    }

    [Fact]
    public void MbtcForm_EditTopLevelField_ChangesOnlyThatToken()
    {
        string text =
            "//team\r\n" +
            "name \"old_team\"\r\n" +
            "classesallowed 7 //bits\r\n" +
            "timeperiod 5\r\n" +
            "euallowed 0\r\n" +
            "Classes\r\n{\r\n\tclass1 \"_one\"\r\n}\r\n";
        string path = Write("top_edit.mbtc", text);
        var original = FaParser.Parse(text);

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);

        var name = form.Sections.Single().Fields.Single(f => f.Key == "name");
        name.Value = "new_team";
        form.Commit();

        Assert.True(file.HasPendingEdits);
        Assert.Contains("name \"new_team\"\r\n", file.CurrentText);
        Assert.Contains("classesallowed 7 //bits\r\n", file.CurrentText);
        int differing = original.Tokens
            .Zip(file.Document.Tokens, FaDocument.DeepEquals)
            .Count(equal => !equal);
        Assert.Equal(1, differing);
    }

    [Fact]
    public void MbtcClassFileRef_SuggestsLoadedMbchNames()
    {
        string mbch = Write("my_class.mbch",
            "ClassInfo\r\n{\r\n\tname\t\t\"mbch_internal_name\"\r\n}\r\n");
        string mbtc = Write("team.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [mbtc, mbch]);

        var mbtcFile = profile.Files.Single(f => f.Extension == ".mbtc");
        var form = BuildForm(profile, mbtcFile);
        var class1 = form.Blocks.Single().Fields.Single(f => f.Key == "class1");

        var refField = Assert.IsType<RefFieldViewModel>(class1);
        Assert.Contains("mbch_internal_name", refField.Suggestions);
        Assert.Contains("my_class", refField.Suggestions);
    }

    [Fact]
    public void MbtcDiagnostics_FlagsUnknownKeysAndInvalidValues()
    {
        string text =
            "name \"team\"\r\n" +
            "TimePeriod 99\r\n" +
            "Classes\r\n{\r\n\tclass1 \"a\"\r\n\tclassx \"b\"\r\n}\r\n";
        var document = FaParser.Parse(text);
        var template = Templates().FindForExtension(".mbtc")!;
        var issues = FileDiagnosticsService.Scan(document, template, new EnumDataService(EnumsDir));

        Assert.Contains(issues, i => i.Key == "TimePeriod" && i.Severity == DiagnosticSeverity.Error);
        Assert.Contains(issues, i => i.Key == "classx" &&
                                     i.FixKind is DiagnosticFixKind.RemoveKey or DiagnosticFixKind.RenameKey);
    }

    [Fact]
    public void MbtcDiagnostics_CleanFileHasNoIssues()
    {
        string text =
            "//Siege team definition file.\r\n\r\n" +
            "name \"clean\"\r\n\r\n" +
            "ClassesAllowed 47\r\n" +
            "TimePeriod 6\r\n" +
            "EUAllowed 1\r\n\r\n" +
            "Classes\r\n{\r\n\tclass1\t\t\"_class1\"\r\n\tclass2\t\t\"_class2\"\r\n}\r\n\r\n" +
            "SubclassesForClass2\r\n{\r\n\tSubclass1\t\"_sub1\"\r\n}\r\n";
        var document = FaParser.Parse(text);
        var issues = FileDiagnosticsService.Scan(
            document, Templates().FindForExtension(".mbtc")!, new EnumDataService(EnumsDir));

        Assert.DoesNotContain(issues, i => i.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(issues, i => i.Key != null);
    }

    [Fact]
    public void MapLinks_ResolveSiegeToMbtcTeamToMbchAndTeamToScl()
    {
        string siegeMbtc = Write("map_mbtc.siege",
            "Teams\r\n{\r\n\tteam1 @SYM\r\n}\r\n" +
            "@SYM\r\n{\r\n\tUseTeam \"Summer_Evil\"\r\n}\r\n");
        string mbtc = Write("Summer_Evil.mbtc",
            "name \"LEG_Evil\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"class_one\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tSubclass1 \"class_two\"\r\n}\r\n");
        string mbchOne = Write("class_one.mbch", "ClassInfo\r\n{\r\n\tname \"class_one\"\r\n}\r\n");
        string mbchTwo = Write("class_two.mbch", "ClassInfo\r\n{\r\n\tname \"class_two\"\r\n}\r\n");

        string siegeTeam = Write("map_team.siege",
            "@T\r\n{\r\n\tUseTeam \"Siege2_Rebels\"\r\n}\r\n");
        string team = Write("Siege2_Rebel.team",
            "name \"Siege2_Rebels\"\r\nClasses\r\n{\r\n\tclass1 \"Imperial Demolitionist\"\r\n}\r\n");
        string scl = Write("imperialdemo.scl",
            "ClassInfo\r\n{\r\n\tname \"Imperial Demolitionist\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [siegeMbtc, mbtc, mbchOne, mbchTwo, siegeTeam, team, scl]);

        // .siege UseTeam matches the mbtc filename stem even when the internal name differs.
        var mbtcFile = profile.Files.Single(f => f.LoosePath == mbtc);
        Assert.Equal(["map_mbtc"], profile.MapLinks.MapsUsingFile(mbtcFile, mbtcFile.Document));

        // .mbch is reached through the mbtc Classes / Subclasses blocks.
        var mbchFile = profile.Files.Single(f => f.LoosePath == mbchOne);
        Assert.Equal(["map_mbtc"], profile.MapLinks.MapsUsingFile(mbchFile, mbchFile.Document));
        Assert.Equal(["map_mbtc"], profile.MapLinks.MapsForClass("class_two"));

        // JA .team -> .scl chain uses the internal class name.
        var sclFile = profile.Files.Single(f => f.LoosePath == scl);
        Assert.Equal(["map_team"], profile.MapLinks.MapsUsingFile(sclFile, sclFile.Document));
        var teamFile = profile.Files.Single(f => f.LoosePath == team);
        Assert.Equal(["map_team"], profile.MapLinks.MapsUsingFile(teamFile, teamFile.Document));

        // TeamsForMap only reports real UseTeam targets, not @ symbol labels.
        Assert.Equal(["Siege2_Rebels"], profile.MapLinks.TeamsForMap("map_team").ToList());
    }

    [Fact]
    public void MbtcForm_ShowsUsedByMaps()
    {
        string siege = Write("linked_map.siege",
            "@T\r\n{\r\n\tUseTeam \"linked_team\"\r\n}\r\n");
        string mbtc = Write("linked_team.mbtc",
            "name \"linked_team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"linked_class\"\r\n}\r\n");
        string mbch = Write("linked_class.mbch",
            "ClassInfo\r\n{\r\n\tname \"linked_class\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [siege, mbtc, mbch]);

        var mbtcForm = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        Assert.Contains("linked_map", mbtcForm.UsedByMaps);
        Assert.Contains("Used by maps: linked_map", mbtcForm.UsedByMapsText);
        Assert.True(mbtcForm.HasUsedByMaps);

        var mbchForm = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbch"));
        Assert.Contains("linked_map", mbchForm.UsedByMaps);
    }

    [CorpusFact]
    public void CorpusMbtcFiles_HaveNoErrorDiagnosticsAndKnownKeys()
    {
        var templates = Templates();
        var template = templates.FindForExtension(".mbtc")!;
        var files = Directory.EnumerateFiles(TestPaths.ExampleFiles, "*.mbtc", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);

        foreach (string path in files)
        {
            var document = FaParser.Parse(File.ReadAllText(path));
            var issues = FileDiagnosticsService.Scan(document, template, templates.Enums);
            Assert.True(
                !issues.Any(i => i.Severity == DiagnosticSeverity.Error),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Severity == DiagnosticSeverity.Error).Select(i => i.Message))}");

            // Every real key in the corpus must be covered by the template.
            Assert.True(
                !issues.Any(i => i.Key != null && i.Message.StartsWith("Unknown key", StringComparison.Ordinal) &&
                                 !i.Key.Equals("Arena_Fisto", StringComparison.OrdinalIgnoreCase)),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Key != null).Select(i => $"{i.Key}: {i.Message}"))}");
        }
    }
}
