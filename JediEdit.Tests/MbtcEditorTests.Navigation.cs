using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class MbtcEditorTests
{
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
        var vm = TestApp.CreateViewModel();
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

        var vm = TestApp.CreateViewModel();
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

        var vm = TestApp.CreateViewModel();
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

        var vm = TestApp.CreateViewModel();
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
    public async Task MapLinks_FollowEditsAndReverts()
    {
        string siege = Write("edited_map.siege", "@T\r\n{\r\n\tUseTeam \"old_team\"\r\n}\r\n");
        string mbtc = Write("new_team.mbtc", "name \"new_team\"\r\nClasses\r\n{\r\n\tclass1 \"other\"\r\n}\r\n");
        string mbch = Write("hero.mbch", "ClassInfo\r\n{\r\n\tname \"hero\"\r\n}\r\n");
        var vm = TestApp.CreateViewModel();
        var profile = LoadInto(vm, siege, mbtc, mbch);
        Assert.Same(profile.MapLinks, profile.MapLinks);
        var heroRow = vm.Rows.Single(r => r.Extension == ".mbch");
        await vm.TrySelectRowAsync(heroRow);
        Assert.False(vm.Form!.HasUsedByMaps);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".siege"));
        vm.ApplyEditorText(vm.Editor.Text!.Replace("old_team", "new_team"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbtc"));
        Assert.Equal("edited_map", vm.Form!.UsedByMaps);
        vm.ApplyEditorText(vm.Editor.Text!.Replace("\"other\"", "\"hero\""));

        await vm.TrySelectRowAsync(heroRow);
        Assert.Equal("edited_map", vm.Form!.UsedByMaps);
        var identity = vm.Form.Sections.Single(s => s.Title == "Identity");
        Assert.Equal("edited_map.siege", Assert.Single(identity.RelatedSiegeFiles).Title);

        vm.RevertAllUnsavedChanges();
        Assert.False(vm.Form!.HasUsedByMaps);
    }

    [Fact]
    public async Task RenamingAClass_UpdatesTheLinksInItsOpenForm()
    {
        string siege = Write("map.siege", "@T\r\n{\r\n\tUseTeam \"team\"\r\n}\r\n");
        string mbtc = Write("team.mbtc", "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"renamed\"\r\n}\r\n");
        string mbch = Write("file.mbch", "ClassInfo\r\n{\r\n\tname \"before\"\r\n}\r\n");
        var vm = TestApp.CreateViewModel();
        LoadInto(vm, siege, mbtc, mbch);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbch"));
        var form = vm.Form!;
        var identity = form.Sections.Single(s => s.Title == "Identity");
        Assert.False(identity.HasRelatedFiles);

        form.Field("name").Value = "renamed";
        form.Commit();

        Assert.Same(form, vm.Form);
        Assert.Equal("map", form.UsedByMaps);
        Assert.Equal("team.mbtc", Assert.Single(identity.RelatedFiles).Title);
        Assert.Equal("map.siege", Assert.Single(identity.RelatedSiegeFiles).Title);
    }

    [Fact]
    public void MapLinks_AreKeptUntilALinkedFileChanges()
    {
        string siege = Write("one.siege", "@T\r\n{\r\n\tUseTeam \"team\"\r\n}\r\n");
        string mbtc = Write("team.mbtc", "name \"team\"\r\n");
        string mbch = Write("hero.mbch", "ClassInfo\r\n{\r\n\tname \"hero\"\r\n}\r\n");
        var profile = TestApp.LoadLoose(siege, mbtc, mbch);
        GameFile File(string extension) => profile.Files.Single(f => f.Extension == extension);
        var links = profile.MapLinks;

        File(".mbch").MarkEdited();
        Assert.Same(links, profile.MapLinks);

        // A form built on a worker keeps to the links it was given while the user edits.
        File(".siege").ReplaceDocument(File(".siege").ParseText("@T\r\n{\r\n\tUseTeam \"gone\"\r\n}\r\n"));
        var templates = TestApp.Templates();
        var form = new EntryFormViewModel(File(".mbtc"), templates.FindForExtension(".mbtc")!, templates.Enums,
            profile.Assets, () => { }, links, profile);
        Assert.Equal("one", form.UsedByMaps);
        Assert.Single(form.Sections.Single(s => s.Title == "Team").RelatedSiegeFiles);
        Assert.Empty(profile.MapLinks.MapsForTeam("team"));

        File(".siege").RevertToOriginal();
        Assert.Equal(["one"], profile.MapLinks.MapsForTeam("team"));

        string second = Write("two.siege", "@T\r\n{\r\n\tUseTeam \"team\"\r\n}\r\n");
        new FileService().LoadLooseFiles(profile, [second]);
        Assert.Equal(["one", "two"], profile.MapLinks.MapsForTeam("team"));

        System.IO.File.WriteAllText(second, "");
        new FileService().LoadLooseFiles(profile, [second]);
        Assert.Equal(["one"], profile.MapLinks.MapsForTeam("team"));
    }

    [Fact]
    public void RelatedFiles_ComeFromTheGivenLinksAndNotFromEditedDocuments()
    {
        string siege = Write("map.siege", "@T\r\n{\r\n\tUseTeam \"team\"\r\n}\r\n");
        string mbtc = Write("team.mbtc", "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"HERO\"\r\n}\r\n");
        string mbch = Write("hero.mbch", "ClassInfo\r\n{\r\n\tname \"hero\"\r\n}\r\n");
        var profile = TestApp.LoadLoose(siege, mbtc, mbch);
        GameFile File(string extension) => profile.Files.Single(f => f.Extension == extension);
        var templates = TestApp.Templates();
        FormSectionViewModel Identity(MapLink links) => new EntryFormViewModel(File(".mbch"),
                templates.FindForExtension(".mbch")!, templates.Enums, profile.Assets, () => { }, links, profile)
            .Sections.Single(s => s.Title == "Identity");
        var links = profile.MapLinks;

        // A half-finished edit: serializing or searching this document fails.
        File(".mbtc").Document.Tokens.Add(null!);
        File(".siege").Document.Tokens.Add(null!);
        File(".mbtc").MarkEdited();
        File(".siege").MarkEdited();
        Assert.Equal(["team.mbtc"], Identity(links).RelatedFiles.Select(r => r.Title));
        Assert.Equal(["map.siege"], Identity(links).RelatedSiegeFiles.Select(r => r.Title));

        File(".siege").RevertToOriginal();
        File(".mbtc").ReplaceDocument(File(".mbtc").ParseText("name \"team\"\r\n"));
        Assert.Empty(Identity(profile.MapLinks).RelatedFiles);
        Assert.Empty(Identity(profile.MapLinks).RelatedSiegeFiles);
    }

    [Fact]
    public void RelatedFiles_ListTheWinningCopyOfEachPath()
    {
        const string team = "name \"team\"\r\nClasses\r\n{\r\n\tclass1 \"hero\"\r\n}\r\n";
        const string siege = "@T\r\n{\r\n\tUseTeam \"team\"\r\n}\r\n";
        GameFile Copy(string path, string pk3, string text) =>
            new(System.Text.Encoding.ASCII.GetBytes(text), path, pk3, null, 0);
        var winner = Copy("ext_data/mb2/teamconfig/team.mbtc", "C:/game/MBII/z.pk3", team);
        var winningMap = Copy("maps/map.siege", "C:/game/MBII/z.pk3", siege);
        var links = MapLink.From([
            winner, winningMap,
            Copy("ext_data/MB2/teamconfig/TEAM.mbtc", "C:/game/MBII/a.pk3", team),
            Copy("maps/map.siege", "C:/game/MBII/a.pk3", siege),
            Copy("other/team.team", "C:/game/MBII/a.pk3", team)]);

        Assert.Same(winner, Assert.Single(links.TeamFilesUsing(["unknown", "Hero"], ".mbtc")));
        Assert.Same(winningMap, Assert.Single(links.SiegeFilesFor(["MAP"])));
        Assert.Empty(links.TeamFilesUsing(["unknown"], ".mbtc"));
    }
}
