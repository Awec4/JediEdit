using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>
/// M3: .mbtc team editor (top-level template, Classes block, SubclassesForClass
/// block list, .mbch class suggestions, and map/team/class linkage).
/// </summary>
public partial class MbtcEditorTests : TempFolderTests
{
    private string Write(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static EntryFormViewModel BuildForm(GameProfile profile, GameFile file)
    {
        var templates = TestApp.Templates();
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
        var template = TestApp.Templates().FindForExtension(".mbtc");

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
        var allowedEnum = Assert.IsType<EnumData>(TestApp.Templates().Enums.GetEnum("classes_allowed"));
        Assert.Equal(["1", "2", "4", "8", "16", "32", "64"], allowedEnum.Values.Select(v => v.Value));

        var timePeriod = template.Fields.Single(f => f.Field == "TimePeriod");
        Assert.Equal("enum", timePeriod.Type);
        Assert.Equal("time_periods", timePeriod.EnumRef);
        Assert.NotNull(TestApp.Templates().Enums.GetEnum("time_periods"));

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
        var template = TestApp.Templates().FindForExtension(".mbtc")!;
        var enums = TestApp.Enums();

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
}
