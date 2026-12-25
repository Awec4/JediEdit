using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Edits and fixes must act on the values and blocks the game reads:
/// duplicate keys, cleared fields and numbered blocks.</summary>
public class EffectiveValueTests
{
    private static readonly EnumDataService Enums = new(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"));
    private static readonly TemplateService Templates =
        new(Path.Combine(TestPaths.RepoRoot, "Templates", "formats"), Enums);

    private static (EntryFormViewModel Form, GameFile File, FormatTemplate Template) Open(string name, string text)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.MB2 });
        var file = new GameFile(System.Text.Encoding.UTF8.GetBytes(text), name, null, name, 0);
        profile.AddFile(file);
        var template = Templates.FindForExtension(Path.GetExtension(name))!;
        var form = new EntryFormViewModel(file, template, Enums, profile.Assets, () => { }, profile: profile);
        return (form, file, template);
    }

    private static FieldViewModel Field(EntryFormViewModel form, string key) =>
        form.Sections.SelectMany(s => s.Fields).First(f => f.Key == key);

    private static IReadOnlyList<DiagnosticIssue> Scan(GameFile file, FormatTemplate template) =>
        FileDiagnosticsService.Scan(file.Document, template, Enums);

    private static string Mbch(string lines) => "ClassInfo\r\n{\r\n\tname\t\"A\"\r\n" + lines + "}\r\n";

    private static string Weapons(params int[] numbers) =>
        Mbch("") + string.Concat(numbers.Select(n => $"weaponinfo{n}\r\n{{\r\n\tWeaponName\t\"w{n}\"\r\n}}\r\n"));

    // ---- Duplicate keys ----

    [Theory]
    [InlineData("a.mbch", "ClassInfo\r\n{\r\n\tname\t\"A\"\r\n\tMaxHealth  100\r\n\tmaxhealth 500 // new\r\n}\r\n",
        "maxhealth", "100", "first")]
    [InlineData("a.npc", "guard\r\n{\r\n\tHealth  100\r\n\thealth 500\r\n}\r\n", "health", "500", "last")]
    public void DuplicateKey_FormGridAndFixUseTheGamesValue(
        string name, string text, string key, string expected, string wording)
    {
        var (form, file, template) = Open(name, text);
        Assert.Equal(expected, Field(form, key).Value);
        Assert.Equal(expected, GridValueResolver.Resolve(file.Document, template, Enums)[key]);

        var issue = Scan(file, template).Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateKey);
        Assert.Contains($"uses the {wording} occurrence", issue.Message);
        Assert.True(FileDiagnosticsService.ApplyFix(file.Document, issue, null));
        var left = file.Document.Descendants().OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(expected, left.Value);
    }

    [Theory]
    [InlineData("a.mbch", "ClassInfo\r\n{\r\n\tname\t\"A\"\r\n\tmaxhealth  100\r\n\tmaxhealth 500\r\n}\r\n",
        "maxhealth", "\tmaxhealth  250\r\n\tmaxhealth 500\r\n")]
    [InlineData("a.npc", "guard\r\n{\r\n\thealth  100\r\n\thealth 500\r\n}\r\n",
        "health", "\thealth  100\r\n\thealth 250\r\n")]
    public void DuplicateKey_EditChangesTheGamesValue(string name, string text, string key, string expected)
    {
        var (form, file, _) = Open(name, text);
        Field(form, key).Value = "250";
        form.Commit();
        Assert.Contains(expected, file.Document.Serialize());
    }

    [Fact]
    public void ApplyValueFix_ChangesTheReportedOccurrenceOnly()
    {
        var (_, file, template) = Open("a.mbch",
            Mbch("\tMBClass MB_CLASS_JEDI\r\n\tMBClass MB_CLASS_SODIER\r\n"));
        var issue = Scan(file, template).Single(i => i.FixKind == DiagnosticFixKind.ApplyCanonicalValue);
        Assert.True(FileDiagnosticsService.ApplyFix(file.Document, issue, null));
        Assert.Contains("\tMBClass MB_CLASS_JEDI\r\n\tMBClass MB_CLASS_SOLDIER\r\n", file.Document.Serialize());
    }

    // ---- Clearing a field ----

    [Theory]
    [InlineData("\tmaxhealth  100\r\n", "")]
    [InlineData("\tmaxhealth \"100\"\r\n", "")]
    [InlineData("\tMaxHealth 100\r\n\tmaxhealth 500\r\n", "")]
    [InlineData("\tmaxhealth 100 // tuned\r\n", "\t// tuned\r\n")]
    public void ClearingANumber_RemovesTheKey(string lines, string left)
    {
        var (form, file, _) = Open("a.mbch", Mbch(lines + "\tmaxarmor 50\r\n"));
        Field(form, "maxhealth").Value = "";
        form.Commit();
        form.Commit();
        Assert.Equal(Mbch(left + "\tmaxarmor 50\r\n"), file.Document.Serialize());

        Field(form, "maxhealth").Value = "75";
        form.Commit();
        Assert.Equal("75", FaParser.Parse(file.Document.Serialize()).FindBlock("ClassInfo")!.Children
            .OfType<FaKeyValueToken>().Single(t => t.Key == "maxhealth").Value);
    }

    [Fact]
    public void ClearingAPairThatSharesALine_KeepsTheLineBreak()
    {
        var document = FaParser.Parse("name \"A\" health 5\r\narmor 6\r\n");
        Assert.Equal(1, document.RemoveValueAll(null, "health"));
        Assert.Equal("name \"A\" \r\narmor 6\r\n", document.Serialize());
    }

    [Theory]
    [InlineData("\tmaxhealth \"100\" maxarmor 50\r\n", "\tmaxarmor 50\r\n")]
    [InlineData("\tskin \"a\" maxhealth \"100\" maxarmor 50\r\n", "\tskin \"a\" maxarmor 50\r\n")]
    [InlineData("\tskin \"a\" maxhealth 100 // keep\r\n", "\tskin \"a\" // keep\r\n")]
    public void ClearingAPairThatSharesALine_KeepsTheRestOfTheLine(string lines, string left)
    {
        var (form, file, _) = Open("a.mbch", Mbch(lines));
        Field(form, "maxhealth").Value = "";
        form.Commit();
        Assert.Equal(Mbch(left), file.Document.Serialize());
    }

    [Fact]
    public void RemovingARepeatedValue_KeepsItsCommentAndLineBreak()
    {
        var (form, file, _) = Open("a.npc",
            "guard\r\n{\r\n\tweapon WP_BLASTER\r\n\tweapon WP_SABER // spare\r\n" +
            "\trank \"crewman\" weapon WP_MELEE\r\n\thealth 5\r\n}\r\n");
        Field(form, "weapon").Value = "WP_BLASTER";
        form.Commit();
        Assert.Equal("guard\r\n{\r\n\tweapon WP_BLASTER\r\n\t// spare\r\n\trank \"crewman\" \r\n\thealth 5\r\n}\r\n",
            file.Document.Serialize());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ClassInfo")]
    public void FieldWithoutABlockName_ReadsWritesAndClearsTheSameBlock(string? blockKey)
    {
        var document = FaParser.Parse("ClassInfo\r\n{\r\n\tspeed 1\r\n}\r\n");
        var template = new FieldTemplate { Field = "speed", Type = "int" };
        var field = FieldViewModelFactory.Create(template, "1", Enums, new AssetIndex(), false, () => { });
        field.Value = "2";
        Assert.True(field.Commit(document, blockKey, Enums));
        Assert.Equal("ClassInfo\r\n{\r\n\tspeed 2\r\n}\r\n", document.Serialize());
        field.Value = "";
        Assert.True(field.Commit(document, blockKey, Enums));
        Assert.Equal("ClassInfo\r\n{\r\n}\r\n", document.Serialize());
    }

    [Fact]
    public void UntickingEveryAttribute_RemovesTheKey()
    {
        var (form, file, _) = Open("a.mbch", Mbch("\tattributes mb_att_jump,2\r\n\tmaxarmor 50\r\n"));
        Assert.IsType<LevelsFieldViewModel>(Field(form, "attributes")).Rows.Single(r => r.Enabled).Enabled = false;
        form.Commit();
        Assert.Equal(Mbch("\tmaxarmor 50\r\n"), file.Document.Serialize());
    }

    [Fact]
    public void ClearingText_KeepsAQuotedBlank()
    {
        var (form, file, _) = Open("a.mbch", Mbch("\tmodel \"kyle\"\r\n"));
        Field(form, "model").Value = "";
        form.Commit();
        Assert.Contains("\tmodel \"\"\r\n", file.Document.Serialize());
    }

    [Fact]
    public void BareKey_IsReportedAndFixRemovesOnlyThatLine()
    {
        var (_, file, template) = Open("a.mbch",
            Mbch("\tmaxhealth\r\n\tmaxhealth 500\r\n\tskin \"\"\r\n\tmaxarmor 50\r\n"));
        var issue = Scan(file, template).Single(i => i.Message.Contains("has no value"));
        Assert.Equal("maxhealth", issue.Key);
        Assert.True(FileDiagnosticsService.ApplyFix(file.Document, issue, null));
        Assert.Equal(Mbch("\tmaxhealth 500\r\n\tskin \"\"\r\n\tmaxarmor 50\r\n"), file.Document.Serialize());
    }

    [Theory]
    [InlineData("\tmaxhealth // keep\r\n", "\t// keep\r\n")]
    [InlineData("\tskin \"a\" maxhealth\r\n", "\tskin \"a\" \r\n")]
    [InlineData("\tzzz_unknown 1 // keep\r\n", "\t// keep\r\n")]
    [InlineData("\tskin \"a\" zzz_unknown 1\r\n", "\tskin \"a\" \r\n")]
    public void RemoveKeyFix_KeepsCommentsAndLineBreaks(string lines, string left)
    {
        var (_, file, template) = Open("a.mbch", Mbch(lines + "\tmaxarmor 50\r\n"));
        var issue = Scan(file, template).Single(i => i.FixKind == DiagnosticFixKind.RemoveKey);
        Assert.True(FileDiagnosticsService.ApplyFix(file.Document, issue, null));
        Assert.Equal(Mbch(left + "\tmaxarmor 50\r\n"), file.Document.Serialize());
    }

    [Fact]
    public void BareKeyAtTheEndOfABlock_IsReportedOnce()
    {
        var (_, file, template) = Open("a.mbch", Mbch("\tmaxhealth\r\n"));
        Assert.True(Assert.Single(Scan(file, template), i => i.Message.Contains("has no value")).IsMajor);
    }

    // ---- Numbered blocks ----

    [Fact]
    public void RemovingABlock_RenumbersLaterBlocksAndKeepsPendingEdits()
    {
        var (form, file, template) = Open("a.mbch", Weapons(0, 1, 2));
        var list = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var last = list.Instances[2];
        last.Fields.Single(f => f.Key == "WeaponName").Value = "edited";

        list.RemoveInstance(list.Instances[0]);

        Assert.Equal(["weaponinfo0", "weaponinfo1"], list.Instances.Select(i => i.Title));
        form.Commit();
        string expected = Weapons(0, 1).Replace("w1", "edited").Replace("w0", "w1");
        Assert.Equal(expected, file.Document.Serialize());
        Assert.DoesNotContain(Scan(file, template), i => i.Message.Contains("missing number"));
    }

    [Fact]
    public void RemovingADuplicateBlock_DoesNotRenumber()
    {
        var (form, file, _) = Open("a.mbch", Weapons(0, 0, 1));
        var list = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        list.RemoveInstance(list.Instances[1]);
        Assert.Equal(Weapons(0, 1), file.Document.Serialize());
    }

    [Fact]
    public void NumberingGap_IsReportedAndAddFillsIt()
    {
        var (form, file, template) = Open("a.mbch", Weapons(1, 2, 10));
        var issue = Scan(file, template).Single(i => i.Message.Contains("missing number"));
        Assert.Contains("'WeaponInfo0' is missing", issue.Message);
        Assert.Contains("'weaponinfo1', 'weaponinfo2', 'weaponinfo10'", issue.Message);

        var list = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        list.AddInstance();
        list.AddInstance();
        Assert.Equal(["WeaponInfo0", "WeaponInfo3"], list.Instances.Skip(3).Select(i => i.Title));
    }

    [Fact]
    public void SiegeObjectives_StartAtOneAndKeepTheirNumbers()
    {
        var (form, file, template) = Open("a.siege",
            "Teams\r\n{\r\n\tteam1 \"Rebels\"\r\n}\r\nRebels\r\n{\r\n\tRequiredObjectives 1\r\n}\r\n");
        var list = form.BlockLists.Single(b => b.BlockName == "Team").Instances.Single()
            .BlockLists.Single(b => b.BlockName == "Objective");
        list.AddInstance();
        list.AddInstance();
        list.AddInstance();
        Assert.Equal(["Objective1", "Objective2", "Objective3"], list.Instances.Select(i => i.Title));

        // Map entities refer to objectives by number.
        list.RemoveInstance(list.Instances[1]);
        Assert.Equal(["Objective1", "Objective3"], list.Instances.Select(i => i.Title));
        Assert.Contains(Scan(file, template), i => i.Message.Contains("'Objective2' is missing"));
        list.AddInstance();
        Assert.DoesNotContain(Scan(file, template), i => i.Message.Contains("missing number"));
    }

    [Fact]
    public void RequiredFields_AreCheckedFromTheListsFirstNumber()
    {
        var template = new FormatTemplate
        {
            Header = new TemplateHeaderRef { TopLevel = true },
            Fields =
            [
                new FieldTemplate
                {
                    Field = "Part", Type = "blockList", StartIndex = 1,
                    Fields = [new FieldTemplate { Field = "icon", Required = true }]
                }
            ]
        };
        var document = FaParser.Parse("Part1\r\n{\r\n\ticon x\r\n}\r\nPart2\r\n{\r\n\tother 1\r\n}\r\n");
        Assert.Equal("Part2:icon", Assert.Single(LoadErrorCheck.Find(document, template)).Field);
    }

    // ---- Specializations ----

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("2", true)]
    [InlineData("3", true)]
    public void SpecializationFields_ShowForEveryLayout(string layout, bool visible)
    {
        var (form, _, _) = Open("a.mbch", Mbch($"\tisCustomBuild 1\r\n\thasCustomSpec {layout}\r\n"));
        foreach (string key in new[] { "isOnlyOneSpec", "defaultSpec", "customSpecName_1", "customSpecIcon_2", "customSpecDesc_3" })
            Assert.Equal(visible, Field(form, key).IsVisible);
    }
}
