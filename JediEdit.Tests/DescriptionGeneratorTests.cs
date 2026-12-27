using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed class DescriptionGeneratorTests : TempFolderTests
{
    private static string Generate(string classInfo, string description = "", string newline = "\n") =>
        DescriptionGenerator.Generate(FaParser.Parse(
                $"ClassInfo\n{{\n{classInfo}\n}}\ndescription \"{description}\"\n".ReplaceLineEndings(newline)),
            TestApp.Enums().ForGame(GameKind.MB2));

    [Fact]
    public void Generate_ListsTheSettingsOfTheClass()
    {
        string text = Generate("""
            name "Tide Guard"
            maxhealth 120
            maxarmor 40
            maxhealth 999
            forcepool 80
            weapons "WP_MELEE|wp_melee|WP_REEF_HOOK"
            holdables 0
            forcepowers "FP_PUSH,2|FP_HEAL"
            attributes "MB_ATT_WAVE9_RIDER,3"
            """);
        Assert.Equal("""
            Tide Guard
            120 health, 40 armor, 80 Force points

            Weapons:
            - Melee
            - Reef Hook

            Force Powers:
            - Push (2)
            - Heal

            Attributes:
            - WAVE9 Rider (3)
            """.ReplaceLineEndings("\n"), text);
    }

    [Fact]
    public void Generate_NamesCustomSkillsInSlotOrder()
    {
        const string skills = """
            name "Smith"
            forcepowers FP_ALL
            c_att_2 "MB_ATT_PISTOL|^2Forge|-1,4|Hot"
            c_att_names_2 "Hidden by the line above"
            c_att_skill_0 MB_ATT_BLASTER
            c_att_names_0 "Anvil"
            c_att_skill_1 MB_ATT_INVALID
            c_att_names_1 "Not for sale"
            """;
        string text = Generate(skills + "\nisCustomBuild 1");
        Assert.Contains("- All Force Powers", text);
        Assert.EndsWith("Skills:\n- Anvil\n- ^2Forge", text);
        Assert.DoesNotContain("Skills:", Generate(skills));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Generate_UsesTheLineEndingsOfTheFileAndNoDoubleQuotes(string newline)
    {
        var document = FaParser.Parse("ClassInfo\n{\n}\n".ReplaceLineEndings(newline));
        document.SetValue("ClassInfo", "name", "Ace \"Pilot\"", quoted: true);
        Assert.Equal($"Ace 'Pilot'{newline}100 health, 0 armor", DescriptionGenerator.Generate(document));
    }

    [Theory]
    [InlineData("Meet at dawn.")]
    [InlineData("^5Weapons:\n- My old rifle\n\n^3Details:\nStay low.")]
    [InlineData("North\n\nWeapons:\n- Hand written, not generated")]
    [InlineData("Line one.\n\n\n  Indented line.\nWeapons:\nLast line.")]
    [InlineData("Details of the plan:\n- wait\n- run")]
    public void Generate_KeepsTheAuthorsTextOnceHoweverOftenItRuns(string authored)
    {
        string first = Generate("name \"North\"\nweapons WP_BLASTER", authored);
        Assert.EndsWith("\n\nDetails:\n" + authored, first);
        Assert.Equal(first, Generate("name \"North\"\nweapons WP_BLASTER", first));

        // Settings changed in between. The old summary goes, the text stays.
        string later = Generate("name \"South\"\nweapons WP_MELEE\nforcepowers FP_PUSH", first);
        Assert.StartsWith("South\n", later);
        Assert.DoesNotContain(first.Split('\n').Last(l => l.StartsWith("- ", StringComparison.Ordinal) && !authored.Contains(l)), later);
        Assert.EndsWith("\n\nDetails:\n" + authored, later);
    }

    [Fact]
    public void Generate_KeepsTextWrittenIntoAGeneratedDescription()
    {
        const string settings = "name \"North\"\nweapons WP_BLASTER\nattributes MB_ATT_PISTOL";
        string edited = Generate(settings, "Old lore.")
            .Replace("North\n", "Read this first.\nNorth\n")
            .Replace("Weapons:\n", "Weapons:\nAim high.\n")
            .Replace("Details:", "Tips:\n- Jump\n\nDetails:");
        string lore = DescriptionGenerator.ExtractExistingLore(edited);
        Assert.Equal("Read this first.\n\nAim high.\n\nTips:\n- Jump\n\nOld lore.", lore);
        Assert.EndsWith("Details:\n" + lore, Generate(settings, edited));
    }

    [Theory]
    [InlineData("Guard the door.\n50 health, 0 armor\nWait for backup.")]
    [InlineData("Guard the door.\n50 health, 0 armor")]
    [InlineData("Guard the door.\n50 health, 0 armor\n\nWait for backup.")]
    [InlineData("Guard the door.\n\n50 health, 0 armor\n\nWait for backup.")]
    [InlineData("50 health, 0 armor\nWait for backup.")]
    [InlineData("50 health, 0 armor\n\nWait for backup.")]
    [InlineData("50 health, 0 armor\n\nWeapons:\nBring a rifle.")]
    [InlineData("Guard the door.\n50 health, 0 armor\n\nWeapons:\nBring a rifle.")]
    [InlineData("Guard the door.\n50 health, 0 armor\n\nWeapons:\n\n- Bring a rifle.")]
    public void Generate_KeepsAHandwrittenHealthLineAndTheTextAroundIt(string authored)
    {
        string first = Generate("name Scout", authored);
        Assert.Equal("Scout\n100 health, 0 armor\n\nDetails:\n" + authored, first);
        Assert.Equal(first, Generate("name Scout", first));
        Assert.Equal(first.Replace("Scout", "Ranger"), Generate("name Ranger", first));
    }

    [Fact]
    public void Generate_KeepsAHeadingWithoutAListBelowAGeneratedSummary()
    {
        string first = Generate("name Scout", "Scout\n50 health, 0 armor\n\nWeapons:\nBring a rifle.");
        Assert.Equal("Scout\n100 health, 0 armor\n\nDetails:\nWeapons:\nBring a rifle.", first);
        Assert.Equal(first, Generate("name Scout", first));
    }

    [Fact]
    public void Generate_ReplacesTheSummaryOfAClassWithoutAName()
    {
        string first = Generate("weapons WP_BLASTER", "Stay low.");
        Assert.StartsWith("100 health, 0 armor\n\nWeapons:\n- ", first);
        Assert.Equal(first, Generate("weapons WP_BLASTER", first));
        Assert.Equal("70 health, 0 armor\n\nDetails:\nStay low.", Generate("maxhealth 70", first));
    }

    [Fact]
    public void Generate_ReplacesASummaryWithoutListsWhenTheNameStillMatches()
    {
        string first = Generate("name Scout");
        Assert.Equal("Scout\n70 health, 0 armor", Generate("name Scout\nmaxhealth 70", first));
        Assert.EndsWith("\n\nDetails:\nStay low.", Generate("name Scout\nmaxhealth 70", first + "\nStay low."));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  \r\n ", "")]
    [InlineData("details:\r\nFirst.\r\nDetails:\r\nSecond.", "First.\nDetails:\nSecond.")]
    [InlineData("50 health, 0 armor", "")]
    [InlineData("50 health, 0 armor and a rope", "50 health, 0 armor and a rope")]
    public void ExtractExistingLore_FindsTheAuthorsPart(string? description, string expected) =>
        Assert.Equal(expected, DescriptionGenerator.ExtractExistingLore(description));

    [Fact]
    public async Task RegenerateDescription_ChangesNothingElseAndFollowsRawEdits()
    {
        const string input = "// top\r\nClassInfo\r\n{\r\n\tname\t\"North\"  // keep\r\n\tLOCAL 1\r\n}\r\ndescription\t\"Meet at dawn.\"\r\n// end\r\n";
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("north.mbch", input));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.Form!.Commit();
        Assert.Equal(input, vm.Editor.Text);

        vm.Form.RegenerateDescription();
        Assert.Equal(input.Replace("Meet", "North\r\n100 health, 0 armor\r\n\r\nDetails:\r\nMeet"), vm.Editor.Text);

        vm.ApplyEditorText(vm.Editor.Text!.Replace("LOCAL 1", "maxhealth 70"));
        Assert.Equal("70", vm.Rows.Single()!.MaxHealth);
        vm.Form!.RegenerateDescription();
        Assert.Contains("North\r\n70 health, 0 armor\r\n\r\nDetails:\r\nMeet at dawn.\"", vm.Editor.Text);
    }
}
