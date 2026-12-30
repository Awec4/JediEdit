using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class MbtcEditorTests
{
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
    public void RemovingLastEntries_KeepsBlocksWithComments()
    {
        string path = Write("remove_commented.mbtc",
            "name \"team\"\n" +
            "Classes { class1 \"_c1\"\n// classes note\n}\n" +
            "SubclassesForClass1 { subclass1 \"_s1\"\n// subclasses note\n}\n");
        var profile = TestApp.LoadLoose(path);
        var file = Assert.Single(profile.Files);
        var list = BuildForm(profile, file).ClassList!;

        Assert.True(list.RemoveSubclass(list.Classes[0].Subclasses.Single()));
        Assert.Contains("SubclassesForClass1 { // subclasses note\n}", file.CurrentText);
        Assert.True(list.RemoveClass(list.Classes[0]));
        Assert.Contains("Classes { // classes note\n}", file.CurrentText);
    }

    [Fact]
    public void AddedSubclassBlock_DoesNotCopyTheSiblingComment()
    {
        string path = Write("sibling_comment.mbtc",
            "name \"team\"\nClasses\n{\n\tclass1 \"_c1\"\n\tclass2 \"_c2\"\n}\n" +
            "SubclassesForClass1\n{ // note\n\tsubclass1 \"_s1\"\n}\n");
        var profile = TestApp.LoadLoose(path);
        var file = Assert.Single(profile.Files);
        string original = file.CurrentText;
        var list = BuildForm(profile, file).ClassList!;

        var added = list.AddSubclass(list.Classes[1]);
        Assert.NotNull(added);
        Assert.Equal(2, file.CurrentText.Split("// note").Length);
        Assert.True(list.RemoveSubclass(added));
        Assert.Equal(original, file.CurrentText);
    }

    [Fact]
    public void RemovalNotificationsSeeCurrentClassAndSubclassOffsets()
    {
        var path = Write("remove.mbtc", "Classes\n{\n class1 a\n class2 b\n}\n" +
            "SubclassesForClass2\n{\n subclass1 x\n subclass2 y\n}\n");
        var profile = TestApp.LoadLoose(path);
        var file = Assert.Single(profile.Files);
        var list = BuildForm(profile, file).ClassList!;
        var second = list.Classes[1];
        var sub = second.Subclasses[1];
        int before = file.Document.OffsetOf(second.Token);
        int during = -1;
        list.Classes.CollectionChanged += (_, _) => during = file.Document.OffsetOf(second.Token);
        Assert.True(list.RemoveClass(list.Classes[0]));
        Assert.True(during < before);
        Assert.Equal(file.Document.OffsetOf(second.Token), during);

        before = file.Document.OffsetOf(sub.Token);
        second.Subclasses.CollectionChanged += (_, _) => during = file.Document.OffsetOf(sub.Token);
        Assert.True(list.RemoveSubclass(second.Subclasses[0]));
        Assert.True(during < before);
        Assert.Equal(file.Document.OffsetOf(sub.Token), during);
    }
}
