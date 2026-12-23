using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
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
        Assert.Equal("bitmask", classesAllowed.Type);
        Assert.Equal("classes_allowed", classesAllowed.EnumRef);
        Assert.Equal(0, classesAllowed.Min);
        Assert.Equal(255, classesAllowed.Max);
        var allowedEnum = Assert.IsType<EnumData>(Templates().Enums.GetEnum("classes_allowed"));
        Assert.Equal(["1", "2", "4", "8", "16", "32", "64"], allowedEnum.Values.Select(v => v.Value));

        var timePeriod = template.Fields.Single(f => f.Field == "TimePeriod");
        Assert.Equal("enum", timePeriod.Type);
        Assert.Equal("time_periods", timePeriod.EnumRef);
        Assert.NotNull(Templates().Enums.GetEnum("time_periods"));

        var friendlyShader = template.Fields.Single(f => f.Field == "FriendlyShader");
        Assert.Equal("shaderRef", friendlyShader.Type);
        Assert.Equal("shader", friendlyShader.RefKind);
        Assert.True(friendlyShader.Quoted);

        var classes = template.Fields.Single(f => f.Field == "Classes");
        Assert.Equal("classList", classes.Type);
        Assert.Equal("Classes", classes.BlockName);
        Assert.Equal("SubclassesForClass", classes.SubclassesField);
        Assert.Equal(6, classes.Fields.Count);
        var class1 = classes.Fields.Single(f => f.Field == "class1");
        Assert.Equal("fileRef", class1.Type);
        Assert.Equal("mbch", class1.RefKind);
        Assert.True(class1.Quoted);

        var subclasses = template.Fields.Single(f => f.Field == "SubclassesForClass");
        Assert.Equal("blockList", subclasses.Type);
        Assert.Equal("SubclassesForClass", subclasses.BlockName);
        Assert.True(subclasses.HideInForm);
        Assert.Equal(41, subclasses.Fields.Count);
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
        var bitmask = Assert.IsType<BitmaskFieldViewModel>(teamFields.Single(f => f.Key == "ClassesAllowed"));
        Assert.Equal("3", bitmask.Value);
        Assert.Equal(7, bitmask.Bits.Count);
        Assert.Equal(["1", "2", "4", "8", "16", "32", "64"], bitmask.Bits.Select(b => b.Value));
        Assert.True(bitmask.Bits[0].IsChecked);
        Assert.True(bitmask.Bits[1].IsChecked);
        Assert.False(bitmask.Bits[2].IsChecked);
        Assert.Equal("4", teamFields.Single(f => f.Key == "TimePeriod").Value);
        Assert.Equal("0", teamFields.Single(f => f.Key == "EUAllowed").Value);

        Assert.Empty(form.Blocks);
        Assert.Empty(form.BlockLists);
        var classList = Assert.IsType<FormClassListViewModel>(form.ClassList);
        Assert.Equal("Classes", classList.Title);
        Assert.Equal([1, 2], classList.Classes.Select(c => c.Slot));
        Assert.Equal("_c1", classList.Classes[0].Value);
        Assert.Equal("_c2", classList.Classes[1].Value);
        Assert.Empty(classList.Classes[0].Subclasses);
        var subclass = Assert.Single(classList.Classes[1].Subclasses);
        Assert.Equal("subclass1", subclass.Key);
        Assert.Equal("_sub1", subclass.Value);
        Assert.Equal("SubclassesForClass2", subclass.Block.Key);

        Assert.Equal(["Team", "Classes", "Preview"], form.AllTabs.Select(t =>
            t switch
            {
                FormSectionViewModel s => s.Title,
                FormClassListViewModel c => c.Title,
                FormPreviewViewModel p => p.Title,
                _ => t.GetType().Name
            }));
        Assert.Equal(3, form.Preview!.Items.Count);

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

        var class2 = form.ClassList!.Classes.Single(c => c.Slot == 2);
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
        var class1 = Assert.Single(form.ClassList!.Classes);

        Assert.Contains("mbch_internal_name", class1.Suggestions);
        Assert.Contains("my_class", class1.Suggestions);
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

    private static byte[] TinyTga(byte r, byte g, byte b)
    {
        byte[] data = new byte[21];
        data[2] = 2; // uncompressed true-color
        data[12] = 1; // width
        data[14] = 1; // height
        data[16] = 24; // BGR
        data[17] = 0x20; // top-left origin
        data[18] = b;
        data[19] = g;
        data[20] = r;
        return data;
    }

    [Fact]
    public void MbtcForm_ClassesAllowed_BitmaskCheckboxesCommitNonCanonicalToken()
    {
        string text =
            "name \"team\"\r\n" +
            "classesallowed 5 //bits\r\n" +
            "Classes\r\n{\r\n\tclass1 \"c\"\r\n}\r\n";
        string path = Write("bits.mbtc", text);
        var original = FaParser.Parse(text);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();

        var form = BuildForm(profile, file);
        var bitmask = Assert.IsType<BitmaskFieldViewModel>(
            form.Sections.Single().Fields.Single(f => f.Key == "ClassesAllowed"));
        Assert.True(bitmask.Bits.Single(b => b.Value == "1").IsChecked);
        Assert.False(bitmask.Bits.Single(b => b.Value == "2").IsChecked);
        Assert.True(bitmask.Bits.Single(b => b.Value == "4").IsChecked);

        form.Commit();
        Assert.False(file.HasPendingEdits);
        Assert.Equal(text, file.CurrentText);

        bitmask.Bits.Single(b => b.Value == "2").IsChecked = true;
        Assert.Equal("7", bitmask.Value);
        form.Commit();

        Assert.True(file.HasPendingEdits);
        Assert.Contains("classesallowed 7 //bits\r\n", file.CurrentText);
        int differing = original.Tokens
            .Zip(file.Document.Tokens, FaDocument.DeepEquals)
            .Count(equal => !equal);
        Assert.Equal(1, differing);
    }

    [Fact]
    public void MbtcForm_ClassesAllowed_PreservesUnknownHighBits()
    {
        string path = Write("unknown_bits.mbtc",
            "name \"team\"\r\n" +
            "ClassesAllowed 131\r\n" +
            "Classes\r\n{\r\n\tclass1 \"c\"\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var bitmask = Assert.IsType<BitmaskFieldViewModel>(
            form.Sections.Single().Fields.Single(f => f.Key == "ClassesAllowed"));

        Assert.True(bitmask.Bits.Single(b => b.Value == "1").IsChecked);
        Assert.True(bitmask.Bits.Single(b => b.Value == "2").IsChecked);
        bitmask.Bits.Single(b => b.Value == "1").IsChecked = false;
        Assert.Equal("130", bitmask.Value);
        form.Commit();
        Assert.Contains("ClassesAllowed 130\r\n", file.CurrentText);
    }

    [Fact]
    public void MbtcForm_ClassList_OnlyShowsExistingClassesAndSubclasses()
    {
        string path = Write("existing.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n" +
            "\tclass1 \"_c1\"\r\n" +
            "\tclass3 \"_c3\"\r\n" +
            "}\r\n" +
            "SubclassesForClass3\r\n{\r\n" +
            "\tsubclass1 \"_s1\"\r\n" +
            "\tsubclass3 \"_s3\"\r\n" +
            "}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var form = BuildForm(profile, profile.Files.Single());
        var classList = form.ClassList!;

        Assert.Equal([1, 3], classList.Classes.Select(c => c.Slot));
        Assert.Equal(["Class 1", "Class 3"], classList.Classes.Select(c => c.Title));
        Assert.Empty(classList.Classes[0].Subclasses);
        Assert.Equal([1, 3], classList.Classes[1].Subclasses.Select(s => s.Slot));
        Assert.Equal(["Subclass 1", "Subclass 3"], classList.Classes[1].Subclasses.Select(s => s.Title));
        Assert.DoesNotContain(form.AllTabs, t => t is FormBlockListViewModel);
        Assert.DoesNotContain(form.AllTabs, t => t is FormBlockListViewModel { Title: "Subclasses" });
    }

    [Fact]
    public void MbtcForm_AddClassAndSubclass_FillsMissingSlots()
    {
        string path = Write("add.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"_c1\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tSubclass1 \"_s1\"\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var classList = form.ClassList!;

        var class2 = classList.AddClass();
        Assert.NotNull(class2);
        Assert.Equal(2, class2!.Slot);
        Assert.Equal("class2", class2.Key);
        Assert.Equal([1, 2], classList.Classes.Select(c => c.Slot));
        Assert.Contains("class2 \"\"", file.CurrentText);

        var class1 = classList.Classes[0];
        var subclass2 = classList.AddSubclass(class1);
        Assert.NotNull(subclass2);
        Assert.Equal(2, subclass2!.Slot);
        Assert.Equal("Subclass2", subclass2.Key);
        Assert.Equal("SubclassesForClass1", subclass2.Block.Key);
        Assert.Contains("Subclass2 \"\"", file.CurrentText);

        var class2Subclass = classList.AddSubclass(class2);
        Assert.NotNull(class2Subclass);
        Assert.Equal("SubclassesForClass2", class2Subclass!.Block.Key);
        Assert.Equal("Subclass1", class2Subclass.Key);
        Assert.Contains("SubclassesForClass2", file.CurrentText);
        Assert.Contains("Subclass1 \"\"", file.CurrentText);
    }

    [Fact]
    public void MbtcForm_AdditionsRespectParserLimitsAndRetainLegacySlots()
    {
        string source = "Classes\r\n{\r\n" +
            string.Concat(Enumerable.Range(1, 7).Select(i => $"\tclass{i} \"c{i}\"\r\n")) +
            "}\r\nSubclassesForClass1\r\n{\r\n" +
            string.Concat(Enumerable.Range(1, 41).Select(i => $"\tSubclass{i} \"s{i}\"\r\n")) +
            "}\r\n";
        var profile = new GameProfile(new ProfileSettings { Name = "test", Kind = GameKind.MB2 });
        new FileService().LoadLooseFiles(profile, [Write("full.mbtc", source)]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var list = form.ClassList!;

        Assert.False(list.CanAddClass);
        Assert.Null(list.AddClass());
        Assert.Null(list.AddSubclass(list.Classes.Single(c => c.Slot == 1)));
        Assert.False(list.CanAddSubclass(list.Classes.Single(c => c.Slot == 7)));
        form.Commit();
        Assert.Equal(source, file.Document.Serialize());
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public void MbtcForm_AddClass_CreatesMissingClassesBlock()
    {
        string path = Write("no_classes.mbtc", "name \"team\"\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        Assert.Empty(form.ClassList!.Classes);

        var added = form.ClassList.AddClass();
        Assert.NotNull(added);
        Assert.Equal(1, added!.Slot);
        Assert.Contains("Classes\r\n{\r\n\tclass1 \"\"\r\n}\r\n", file.CurrentText);
    }

    [Fact]
    public void MbtcForm_MoveSubclass_MovesBetweenClassBlocksAndCleansEmptySource()
    {
        string path = Write("move.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n" +
            "\tclass1 \"_c1\"\r\n" +
            "\tclass2 \"_c2\"\r\n" +
            "}\r\n" +
            "SubclassesForClass1\r\n{\r\n" +
            "\tsubclass1 \"_sub_a\"\r\n" +
            "\tsubclass2 \"_sub_b\"\r\n" +
            "}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var classList = form.ClassList!;
        var class1 = classList.Classes[0];
        var class2 = classList.Classes[1];
        var subA = class1.Subclasses[0];
        var subB = class1.Subclasses[1];

        Assert.True(classList.MoveSubclass(subA, class2));
        Assert.Same(class2, subA.ParentClass);
        Assert.Equal("subclass1", subA.Key);
        Assert.Equal("SubclassesForClass2", subA.Block.Key);
        Assert.Equal("_sub_a", subA.Value);
        Assert.Equal(["subclass2"], class1.Subclasses.Select(s => s.Key));
        Assert.Equal(["subclass1"], class2.Subclasses.Select(s => s.Key));
        Assert.Contains("SubclassesForClass2", file.CurrentText);
        Assert.Contains("subclass1 \"_sub_a\"", file.CurrentText);

        Assert.True(classList.MoveSubclass(subB, class2));
        Assert.Equal("subclass2", subB.Key);
        Assert.Equal("_sub_b", subB.Value);
        Assert.Equal(["subclass1", "subclass2"], class2.Subclasses.Select(s => s.Key));
        Assert.Empty(class1.Subclasses);
        Assert.DoesNotContain("SubclassesForClass1", file.CurrentText);
        Assert.True(file.HasPendingEdits);
    }

    [Fact]
    public void MbtcForm_MoveSubclass_CarriesPendingEditedValue()
    {
        string path = Write("move_edit.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"_c1\"\r\n\tclass2 \"_c2\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tSubclass1 \"_old\"\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var classList = form.ClassList!;
        var subclass = classList.Classes[0].Subclasses.Single();

        subclass.Value = "_edited";
        Assert.True(classList.MoveSubclass(subclass, classList.Classes[1]));
        Assert.Equal("_edited", subclass.Value);
        Assert.Equal("_edited", subclass.Token.Value);
        Assert.False(subclass.IsDirty);
        form.Commit();
        Assert.Contains("Subclass1 \"_edited\"", file.CurrentText);
        Assert.DoesNotContain("_old", file.CurrentText);
    }

    [Fact]
    public void MbtcForm_MoveSubclass_RejectsInvalidPendingValueAndUpdatesSlotLabel()
    {
        string path = Write("move_guard.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"_c1\"\r\n\tclass2 \"_c2\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tsubclass2 _sub_x\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var classList = form.ClassList!;
        var class1 = classList.Classes[0];
        var class2 = classList.Classes[1];
        var subclass = class1.Subclasses.Single();
        Assert.Equal("Subclass 2", subclass.Title);

        subclass.Value = "bad\"value";
        Assert.False(classList.MoveSubclass(subclass, class2));
        Assert.Same(class1, subclass.ParentClass);
        Assert.True(subclass.IsDirty);
        Assert.True(subclass.HasError);
        Assert.Contains("subclass2 _sub_x", file.CurrentText);

        subclass.Value = "_edited";
        Assert.True(classList.MoveSubclass(subclass, class2));
        Assert.Same(class2, subclass.ParentClass);
        Assert.Equal("Subclass 1", subclass.Title);
        Assert.Equal("subclass1", subclass.Key);
        Assert.Equal("_edited", subclass.Token.Value);
        Assert.False(subclass.HasError);
        Assert.Contains("subclass1 \"_edited\"", file.CurrentText);
        Assert.Contains("SubclassesForClass2", file.CurrentText);
        Assert.DoesNotContain("SubclassesForClass1", file.CurrentText);
    }

    [Fact]
    public void MbtcForm_MoveSubclass_PreservesAuthoredUnquotedToken()
    {
        string path = Write("move_unquoted.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"_c1\"\r\n\tclass2 \"_c2\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tsubclass2 _sub_raw\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var classList = form.ClassList!;
        var subclass = classList.Classes[0].Subclasses.Single();

        Assert.True(classList.MoveSubclass(subclass, classList.Classes[1]));
        Assert.False(subclass.Token.IsValueQuoted);
        Assert.Equal("subclass1", subclass.Key);
        Assert.Equal("Subclass 1", subclass.Title);
        Assert.Contains("subclass1 _sub_raw", file.CurrentText);
        Assert.DoesNotContain("subclass1 \"_sub_raw\"", file.CurrentText);
    }

    [Fact]
    public void MbtcPreview_RejectsRootedUishaderPath()
    {
        string gameRoot = Path.Combine(_dir, "game");
        Directory.CreateDirectory(gameRoot);
        string outsideIcon = Path.Combine(_dir, "outside.tga");
        File.WriteAllBytes(outsideIcon, TinyTga(1, 2, 3));
        string mbch = Path.Combine(gameRoot, "outside_class.mbch");
        File.WriteAllText(mbch,
            $"ClassInfo\r\n{{\r\n\tname \"OutsideClass\"\r\n\tuishader \"{outsideIcon}\"\r\n}}\r\n");
        string mbtc = Path.Combine(gameRoot, "outside_team.mbtc");
        File.WriteAllText(mbtc,
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"OutsideClass\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t", GameDirectory = gameRoot });
        new FileService().LoadLooseFiles(profile, [mbtc, mbch]);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        var item = Assert.Single(form.Preview!.Items);

        Assert.False(item.HasIcon);
        Assert.Equal(string.Empty, item.ResolvedPath);
        Assert.True(item.HasNoIcon);
    }

    [Fact]
    public void MbtcPreview_UnsupportedPcxShowsDistinctPlaceholder()
    {
        string pk3 = Path.Combine(_dir, "pcx.pk3");
        using (var archive = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            void Add(string name, byte[] bytes)
            {
                var entry = archive.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(bytes, 0, bytes.Length);
            }

            Add("character/class_pcx.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"PcxClass\"\r\n\tuishader \"gfx/icon_pcx\"\r\n}\r\n"));
            Add("gfx/icon_pcx.pcx", [1, 2, 3, 4]);
            Add("team/team.mbtc",
                System.Text.Encoding.UTF8.GetBytes(
                    "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"PcxClass\"\r\n}\r\n"));
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, pk3);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        var item = Assert.Single(form.Preview!.Items);

        Assert.False(item.HasIcon);
        Assert.Equal("gfx/icon_pcx", item.IconPath);
        Assert.Equal("gfx/icon_pcx.pcx", item.ResolvedPath);
        Assert.Equal("Unsupported image format", item.PlaceholderText);
    }

    [Fact]
    public void MbtcForm_RemoveSubclassAndClass_UpdatesDocument()
    {
        string path = Write("remove.mbtc",
            "name \"team\"\r\n" +
            "Classes\r\n{\r\n\tclass1 \"_c1\"\r\n\tclass2 \"_c2\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tSubclass1 \"_s1\"\r\n}\r\n" +
            "SubclassesForClass2\r\n{\r\n\tSubclass1 \"_s2\"\r\n}\r\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);
        var file = profile.Files.Single();
        var form = BuildForm(profile, file);
        var classList = form.ClassList!;

        Assert.True(classList.RemoveSubclass(classList.Classes[0].Subclasses.Single()));
        Assert.DoesNotContain("SubclassesForClass1", file.CurrentText);
        Assert.True(classList.RemoveClass(classList.Classes[0]));
        Assert.DoesNotContain(
            file.Document.FindBlock("Classes")!.Children.OfType<FaKeyValueToken>(),
            t => t.Key.Equals("class1", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("class2 \"_c2\"", file.CurrentText);
        Assert.Equal([2], classList.Classes.Select(c => c.Slot));
        Assert.Contains("SubclassesForClass2", file.CurrentText);
    }

    [Fact]
    public void MbtcPreview_ResolvesClassAndSubclassIconsFromPk3()
    {
        string pk3 = Path.Combine(_dir, "classes.pk3");
        using (var archive = ZipFile.Open(pk3, ZipArchiveMode.Create))
        {
            void Add(string name, byte[] bytes)
            {
                var entry = archive.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(bytes, 0, bytes.Length);
            }

            Add("character/class_a.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"ClassA\"\r\n\tuishader \"gfx/icon_a\"\r\n}\r\n"));
            Add("character/class_sub.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"SubA\"\r\n\tuishader \"gfx/icon_sub\"\r\n}\r\n"));
            Add("character/class_variant.mbch",
                System.Text.Encoding.UTF8.GetBytes(
                    "ClassInfo\r\n{\r\n\tname \"ClassC\"\r\n\tuishader_10 \"gfx/icon_c\"\r\n}\r\n"));
            Add("gfx/icon_a.tga", TinyTga(255, 0, 0));
            Add("gfx/icon_sub.tga", TinyTga(0, 255, 0));
            Add("gfx/icon_c.tga", TinyTga(0, 0, 255));
            Add("team/team.mbtc",
                System.Text.Encoding.UTF8.GetBytes(
                    "name \"team\"\r\n" +
                    "Classes\r\n{\r\n\tclass1 \"ClassA\"\r\n\tclass2 \"MissingClass\"\r\n\tclass3 \"ClassC\"\r\n}\r\n" +
                    "SubclassesForClass1\r\n{\r\n\tSubclass1 \"SubA\"\r\n}\r\n"));
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadPk3(profile, pk3);
        var mbtcFile = profile.Files.Single(f => f.Extension == ".mbtc");
        var form = BuildForm(profile, mbtcFile);
        var preview = form.Preview!;
        Assert.Equal(4, preview.Items.Count);

        var classItem = preview.Items.Single(i => i.Title == "ClassA");
        Assert.Equal("Class", classItem.TypeLabel);
        Assert.Equal("gfx/icon_a", classItem.IconPath);
        Assert.Equal("gfx/icon_a.tga", classItem.ResolvedPath);
        Assert.True(classItem.HasIcon);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], classItem.IconBytes![..4]);

        var subclassItem = preview.Items.Single(i => i.Title == "SubA");
        Assert.Equal("Subclass", subclassItem.TypeLabel);
        Assert.Equal("ClassA", subclassItem.ParentTitle);
        Assert.True(subclassItem.HasIcon);
        Assert.Equal("gfx/icon_sub.tga", subclassItem.ResolvedPath);

        var missing = preview.Items.Single(i => i.Title == "MissingClass");
        Assert.False(missing.HasIcon);
        Assert.True(missing.HasNoIcon);
        Assert.Equal("No icon data", missing.PlaceholderText);

        var variant = preview.Items.Single(i => i.Title == "ClassC");
        Assert.Equal("gfx/icon_c", variant.IconPath);
        Assert.True(variant.HasIcon);
        Assert.Equal("gfx/icon_c.tga", variant.ResolvedPath);
    }

    [Fact]
    public void MbtcPreview_ResolvesLooseIconFromGameDirectory()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "gfx"));
        File.WriteAllBytes(Path.Combine(_dir, "gfx", "loose_icon.tga"), TinyTga(10, 20, 30));
        string mbch = Write("loose_class.mbch",
            "ClassInfo\r\n{\r\n\tname \"LooseClass\"\r\n\tuishader \"gfx/loose_icon\"\r\n}\r\n");
        string mbtc = Write("loose_team.mbtc",
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"LooseClass\"\r\n}\r\n");

        var profile = new GameProfile(new ProfileSettings { Name = "t", GameDirectory = _dir });
        new FileService().LoadLooseFiles(profile, [mbtc, mbch]);
        var form = BuildForm(profile, profile.Files.Single(f => f.Extension == ".mbtc"));
        var item = Assert.Single(form.Preview!.Items);

        Assert.True(item.HasIcon);
        Assert.Equal("gfx/loose_icon", item.IconPath);
        Assert.EndsWith("loose_icon.tga", item.ResolvedPath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], item.IconBytes![..4]);
    }

    [Fact]
    public async Task MbtcPreviewItem_OpensMatchingMbchInFormView()
    {
        string mbtc = Write("team_preview.mbtc",
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"ClassA\"\r\n}\r\n");
        string mbch = Write("alpha.mbch",
            "ClassInfo\r\n{\r\n\tname \"ClassA\"\r\n}\r\n");
        var vm = new MainViewModel(TestPaths.RepoRoot);
        LoadInto(vm, mbtc, mbch);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbtc"));
        vm.FilterText = "team";
        Assert.DoesNotContain(vm.Rows, r => r.Extension == ".mbch");

        EntryRowViewModel? scrolled = null;
        vm.ScrollToRowRequested += row => scrolled = row;
        var item = Assert.Single(vm.Form!.Preview!.Items);
        await item.OpenAsync();

        Assert.Equal(".mbch", vm.SelectedRow!.Extension);
        Assert.Equal("alpha.mbch", vm.Form!.FileName);
        Assert.Empty(vm.FilterText);
        Assert.Contains(vm.Rows, r => r.Extension == ".mbch");
        Assert.Equal("all", vm.SelectedFileTypeTab!.Id);
        Assert.Same(vm.SelectedRow, scrolled);
    }

    [Fact]
    public async Task MbtcClassListOpenButtons_OpenClassAndSubclassMbch()
    {
        string mbtc = Write("team_open.mbtc",
            "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"ClassA\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tSubclass1 \"SubA\"\r\n}\r\n");
        string classFile = Write("class_a.mbch",
            "ClassInfo\r\n{\r\n\tname \"ClassA\"\r\n}\r\n");
        string subFile = Write("class_sub.mbch",
            "ClassInfo\r\n{\r\n\tname \"SubA\"\r\n}\r\n");
        var vm = new MainViewModel(TestPaths.RepoRoot);
        LoadInto(vm, mbtc, classFile, subFile);
        var mbtcRow = vm.Rows.Single(r => r.Extension == ".mbtc");
        await vm.TrySelectRowAsync(mbtcRow);

        var classItem = vm.Form!.ClassList!.Classes.Single();
        await classItem.OpenAsync();
        Assert.Equal("class_a.mbch", vm.SelectedRow!.Entry.File.FileName);

        await vm.TrySelectRowAsync(mbtcRow);
        var subclass = vm.Form!.ClassList!.Classes.Single().Subclasses.Single();
        await subclass.OpenAsync();
        Assert.Equal("class_sub.mbch", vm.SelectedRow!.Entry.File.FileName);
    }

    [Fact]
    public async Task SiegeReferenceLists_ShowAndOpenSiegeFilesForMbtcAndMbch()
    {
        string siege = Write("ref_map.siege",
            "@Rebels\r\n{\r\n\tUseTeam \"ref_team\"\r\n}\r\n");
        string mbtc = Write("ref_team.mbtc",
            "name \"ref_team\"\r\nClasses\r\n{\r\n\tclass1 \"RefClass\"\r\n}\r\n");
        string mbch = Write("ref_class.mbch",
            "ClassInfo\r\n{\r\n\tname \"RefClass\"\r\n}\r\n");

        var vm = new MainViewModel(TestPaths.RepoRoot);
        LoadInto(vm, siege, mbtc, mbch);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "ref_team.mbtc"));
        var teamSection = vm.Form!.Sections.Single(s => s.Title == "Team");
        Assert.True(teamSection.HasRelatedSiegeFiles);
        Assert.Equal(["ref_map.siege"], teamSection.RelatedSiegeFiles.Select(r => r.Title));
        Assert.False(teamSection.HasRelatedFiles);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "ref_class.mbch"));
        var identity = vm.Form!.Sections.Single(s => s.Title == "Identity");
        Assert.True(identity.HasRelatedSiegeFiles);
        Assert.Equal(["ref_map.siege"], identity.RelatedSiegeFiles.Select(r => r.Title));
        Assert.Equal(["ref_team.mbtc"], identity.RelatedFiles.Select(r => r.Title));

        await identity.RelatedSiegeFiles.Single().OpenAsync();
        Assert.Equal("ref_map.siege", vm.SelectedRow!.Entry.File.FileName);
    }

    [Fact]
    public async Task NavigationChangesFileTypeTabToTargetWhenNotAll()
    {
        string mbch = Write("tab_class.mbch",
            "ClassInfo\r\n{\r\n\tname \"TabClass\"\r\n}\r\n");
        string mbtc = Write("tab_team.mbtc",
            "name \"tab_team\"\r\nClasses\r\n{\r\n\tclass1 \"TabClass\"\r\n}\r\n");

        var vm = new MainViewModel(TestPaths.RepoRoot);
        LoadInto(vm, mbch, mbtc);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "tab_class.mbch"));
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".mbch");

        var identity = vm.Form!.Sections.Single(s => s.Title == "Identity");
        await identity.RelatedFiles.Single(r => r.Title == "tab_team.mbtc").OpenAsync();

        Assert.Equal("tab_team.mbtc", vm.SelectedRow!.Entry.File.FileName);
        Assert.Equal(".mbtc", vm.SelectedFileTypeTab!.Id);
        Assert.Contains(vm.Rows, r => r.Entry.File.FileName == "tab_team.mbtc");
    }

    [Fact]
    public async Task MbchIdentityTab_ListsReferencingMbtcFilesAndOpensThem()
    {
        string mbch = Write("class_ref.mbch",
            "ClassInfo\r\n{\r\n\tname \"RefClass\"\r\n}\r\n");
        string otherMbch = Write("class_unused.mbch",
            "ClassInfo\r\n{\r\n\tname \"UnusedClass\"\r\n}\r\n");
        string teamA = Write("team_a.mbtc",
            "name \"teamA\"\r\nClasses\r\n{\r\n\tclass1 \"RefClass\"\r\n}\r\n");
        string teamB = Write("team_b.mbtc",
            "name \"teamB\"\r\nClasses\r\n{\r\n\tclass1 \"RefClass\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tSubclass1 \"RefClass\"\r\n}\r\n");
        string teamOther = Write("team_other.mbtc",
            "name \"teamOther\"\r\nClasses\r\n{\r\n\tclass1 \"SomeOtherClass\"\r\n}\r\n");

        var vm = new MainViewModel(TestPaths.RepoRoot);
        LoadInto(vm, mbch, otherMbch, teamA, teamB, teamOther);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "class_ref.mbch"));

        var identity = vm.Form!.Sections.Single(s => s.Title == "Identity");
        Assert.True(identity.HasRelatedFiles);
        Assert.Equal(["team_a.mbtc", "team_b.mbtc"],
            identity.RelatedFiles.Select(r => r.Title).OrderBy(t => t));

        await identity.RelatedFiles.Single(r => r.Title == "team_b.mbtc").OpenAsync();
        Assert.Equal("team_b.mbtc", vm.SelectedRow!.Entry.File.FileName);
        Assert.NotNull(vm.Form!.ClassList);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "class_unused.mbch"));
        var unusedIdentity = vm.Form!.Sections.Single(s => s.Title == "Identity");
        Assert.False(unusedIdentity.HasRelatedFiles);
        Assert.Empty(unusedIdentity.RelatedFiles);
    }

    [Fact]
    public void GameImageDecoder_DecodesTgaAndRleToPng()
    {
        byte[] tga = TinyTga(11, 22, 33);
        byte[] png = Assert.IsType<byte[]>(GameImageDecoder.ToDisplayBytes(tga, ".tga"));
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);

        // Same 1x1 pixel encoded as an RLE packet: header 0x80 | (count-1) then BGR.
        byte[] rle = new byte[22];
        Array.Copy(tga, rle, 18);
        rle[2] = 10; // RLE true-color
        rle[18] = 0x80;
        rle[19] = 33;
        rle[20] = 22;
        rle[21] = 11;
        byte[] rlePng = Assert.IsType<byte[]>(GameImageDecoder.ToDisplayBytes(rle, ".tga"));
        Assert.Equal(png, rlePng);

        byte[] oversized = new byte[18];
        oversized[2] = 2;
        oversized[12] = 0x00;
        oversized[13] = 0x10; // width 4096
        oversized[14] = 0x00;
        oversized[15] = 0x10; // height 4096
        oversized[16] = 24;
        oversized[17] = 0x20;
        Assert.Null(GameImageDecoder.ToDisplayBytes(oversized, ".tga"));
        Assert.Null(GameImageDecoder.ToDisplayBytes([1, 2, 3], ".pcx"));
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
            // A shipped file has class7, but the MB2 team parser only reads
            // class1..class6 (MAX_SIEGE_CLASSES_PER_TEAM=6).
            bool IsUnparsedKey(string key) =>
                key.Equals("Arena_Fisto", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("class7", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("class8", StringComparison.OrdinalIgnoreCase);
            Assert.True(
                !issues.Any(i => i.Severity == DiagnosticSeverity.Error &&
                                 !(i.Key != null && IsUnparsedKey(i.Key))),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Severity == DiagnosticSeverity.Error).Select(i => i.Message))}");

            // Every real key in the corpus must be covered by the template.
            Assert.True(
                !issues.Any(i => i.Key != null && i.Message.StartsWith("Unknown key", StringComparison.Ordinal) &&
                                 !IsUnparsedKey(i.Key)),
                $"{Path.GetFileName(path)}: {string.Join("; ", issues.Where(i => i.Key != null).Select(i => $"{i.Key}: {i.Message}"))}");
        }
    }
}
