using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

/// <summary>Files whose line layout the game reads as intended get a warning. Those where it loses or
/// changes a value get an error. The loaders differ, so each group of formats has its own cases.</summary>
public sealed class LineLayoutTests
{
    private static readonly TemplateService Templates = TestApp.Templates();

    private static GameFile Open(string extension, string text) =>
        new(Encoding.ASCII.GetBytes(text), "test" + extension, null, null, 0);

    private static List<DiagnosticIssue> Scan(GameFile file) =>
        FileDiagnosticsService.Scan(file.Document, Templates.FindForFile(file.EntryPath)!, Templates.Enums)
            .Where(i => i.FixKind is DiagnosticFixKind.SplitLines or DiagnosticFixKind.SeparateComment ||
                        i.Message.Contains("reads only") || i.Message.Contains("second quote")).ToList();

    private static string Summary(string extension, string text) => string.Join(",",
        Scan(Open(extension, text)).Select(i => $"{(i.IsMajor ? "Major" : i.Severity)}:{i.Key}"));

    [Theory]
    // Class and siege files: only the first key on a line is found.
    [InlineData(".scl", "ClassInfo { maxhealth 100 }", "")]
    [InlineData(".scl", "ClassInfo { name \"a\" maxhealth 100 }", "Error:maxhealth")]
    [InlineData(".scl", "ClassInfo { MAXHEALTH 100 maxarmor 50 }", "Error:maxarmor")]
    [InlineData(".scl", "ClassInfo { maxhealth 100}", "Major:maxhealth")]
    [InlineData(".scl", "ClassInfo { name \"a\"}", "")]
    // Saber and NPC files: read word by word.
    [InlineData(".sab", "a\n{\nsaberLength 32 saberRadius 3\n}\n", "Warning:saberRadius")]
    [InlineData(".sab", "a { saberLength 32 }", "")]
    [InlineData(".sab", "a { saberLength 32}", "Error:saberLength")]
    // Vehicle files: the rest of the line is skipped after "{" and after each value.
    [InlineData(".veh", "a\n{\nname a\nnumHands 1\n}\n", "")]
    [InlineData(".veh", "a\n{\nname a numHands 1\n}\n", "Error:numHands")]
    [InlineData(".veh", "a { name a\nnumHands 1\n}\n", "Error:name")]
    [InlineData(".veh", "a\n{\nname a\nnumHands 1 }\n", "Error:numHands")]
    public void KeysAndBracesThatShareALine_AreReportedAsTheGameReadsThem(string extension, string text, string expected) =>
        Assert.Equal(expected, Summary(extension, text));

    [Theory]
    [InlineData(".scl", "ClassInfo\n{\nmaxhealth 100//200\n}\n", "maxhealth", "100", "Warning:maxhealth")]
    [InlineData(".scl", "ClassInfo\n{\nsaber1 one//two\n}\n", "saber1", "one", "Warning:saber1")]
    [InlineData(".scl", "ClassInfo\n{\nmaxhealth 100 //200\n}\n", "maxhealth", "100", "")]
    [InlineData(".sab", "a\n{\nsaberLength\t32//40 // old\n}\n", "saberLength", "32", "Warning:saberLength")]
    [InlineData(".shader", "a\n{\nqer_editorimage textures/a//b\n}\n", "qer_editorimage", "textures/a", "Warning:qer_editorimage")]
    // The vehicle loader does not remove comments, but reads a number up to the first other character.
    [InlineData(".veh", "a\n{\nnumHands 1//2\n}\n", "numHands", "1//2", "Warning:numHands")]
    [InlineData(".veh", "a\n{\nmodel x//y\n}\n", "model", "x//y", "Error:model")]
    public void CommentTouchingAValue_IsReadAsTheGameReadsIt(
        string extension, string text, string key, string value, string expected)
    {
        var file = Open(extension, text);
        Assert.Equal(text, file.Document.Serialize());
        Assert.Equal(value, file.Document.Descendants().OfType<FaKeyValueToken>().Single(t => t.Key == key).Value);
        Assert.Equal(expected, Summary(extension, text));
    }

    [Theory]
    [InlineData(".siege", "Teams\n{\nteam1 \"a\"\n}\na\n{\nRequiredObjectives 1  the round?\n}\n", "Warning:RequiredObjectives")]
    [InlineData(".veh", "a\n{\nnumHands ` 1\n}\n", "Error:numHands")]
    [InlineData(".scl", "ClassInfo\n{\nweapons WP_SABER | WP_MELEE\n}\n", "Error:weapons")]
    [InlineData(".sab", "a\n{\nname Trusty Stick\n}\n", "Error:name")]
    [InlineData(".sab", "a\n{\nname \"Trusty Stick\"\n}\n", "")]
    [InlineData(".sab", "a\n{\nname \"The \"Best\" Stick\"\nsaberLength 32\n}\n", "Error:name")]
    [InlineData(".mbch", "description \"The \"Best\" name around\"\nClassInfo\n{\nname \"a\"\n}\n", "Error:description")]
    // The description is outside the header block, where header names are ordinary text.
    [InlineData(".mbch", "ClassInfo\n{\nname \"a\"\n}\ndescription Two words\n", "Error:description")]
    [InlineData(".scl", "ClassInfo\n{\nname \"a\"\n}\ndescription one//two\n", "Warning:description")]
    [InlineData(".scl", "ClassInfo\n{\nname \"a\"\n}\nother \"x\" description \"y\"\n", "Error:description")]
    [InlineData(".mbch", "ClassInfo\n{\nname \"a\"\n}\nname two words\n", "")]
    [InlineData(".mbch", "ClassInfo\n{\nname \"a\"\n}\ndescription \"Two words\"\n", "")]
    public void TextTheGameIgnores_IsReported(string extension, string text, string expected) =>
        Assert.Equal(expected, Summary(extension, text));

    [Fact]
    public void DescriptionRepeatedAfterItsClosingQuote_IsOnlyAWarning()
    {
        var file = Open(".mbch", "ClassInfo\n{\nname \"a\"\n}\ndescription\t\"b\"description\t\"b\"\n");
        var template = Templates.FindForFile(file.EntryPath)!;
        var issue = Assert.Single(FileDiagnosticsService.Scan(file.Document, template, Templates.Enums),
            i => i.Key == "description");
        Assert.Equal(DiagnosticSeverity.Warning, issue.Severity);

        Assert.True(FileDiagnosticsService.ApplyFix(file.Document, issue, null));
        Assert.Equal("ClassInfo\n{\nname \"a\"\n}\ndescription\t\"b\"\n", file.Document.Serialize());
    }

    [Fact]
    public void BraceTouchingAValue_DoesNotHideOtherLoadErrors()
    {
        var file = Open(".scl", "classinfo\n{\nmaxhealth 100}\n");
        var template = Templates.FindForFile(file.EntryPath)!;
        Assert.Equal(LoadErrorCheck.Find(file.Document, template).Count,
            FileDiagnosticsService.Scan(file.Document, template, Templates.Enums).Count(i => i.IsMajor));
    }

    [Fact]
    public void ReadableNumberBeforeComment_IsNotAlsoAnInvalidNumber()
    {
        var file = Open(".veh", "a\n{\nname a\nnumHands 1//2\n}\n");
        Assert.DoesNotContain(FileDiagnosticsService.Scan(
            file.Document, Templates.FindForFile(file.EntryPath)!, Templates.Enums), i => i.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData(".scl", "ClassInfo { name \"a\" maxhealth 100 maxarmor 50 } // x\r\n",
        "ClassInfo {\r\n\tname \"a\"\r\n\tmaxhealth 100\r\n\tmaxarmor 50\r\n} // x\r\n")]
    [InlineData(".scl", "ClassInfo\n{\n  name \"a\"\n  maxhealth 100}\n", "ClassInfo\n{\n  name \"a\"\n  maxhealth 100\n}\n")]
    [InlineData(".sab", "a\n{\n\tsaberLength 32 saberRadius 3 // x\n}\n", "a\n{\n\tsaberLength 32\n\tsaberRadius 3 // x\n}\n")]
    [InlineData(".veh", "a { name \"b\" numHands 1 }\n", "a {\n\tname \"b\"\n\tnumHands 1\n}\n")]
    [InlineData(".scl", "ClassInfo\n{\nmaxhealth 100//200\n}\n", "ClassInfo\n{\nmaxhealth 100 //200\n}\n")]
    [InlineData(".veh", "a\n{\nnumHands 1//2 // x\n}\n", "a\n{\nnumHands 1 //2 // x\n}\n")]
    public void Fixes_RewriteOnlyTheLayout(string extension, string text, string expected)
    {
        var file = Open(extension, text);
        while (Scan(file).FirstOrDefault() is { } issue)
        {
            string before = file.Document.Serialize();
            Assert.True(FileDiagnosticsService.ApplyFix(file.Document, issue, null));
            Assert.NotEqual(before, file.Document.Serialize());
            file.ReplaceDocument(file.ParseText(file.Document.Serialize()));
        }

        Assert.Equal(expected, file.Document.Serialize());
    }

    [Theory]
    [InlineData(".scl", "description\t\r\n\"x y\"\r\n", "x y")]
    [InlineData(".scl", "description\n\n  \"x\ny\" // c\n", "x\ny")]
    [InlineData(".scl", "description // c\n\"x y\"\n", "")]
    [InlineData(".scl", "description\n// c\n\"x y\"\n", "")]
    // Two quoted texts are a pair of their own, and saber files end a value at the line break.
    [InlineData(".scl", "description\n\"name\" \"y\"\n", "")]
    [InlineData(".sab", "description\n\"x y\"\n", "")]
    public void QuotedTextBelowAKey_IsItsValueWhereTheGameReadsIt(string extension, string text, string expected)
    {
        var file = Open(extension, text);
        Assert.Equal(text, file.Document.Serialize());
        Assert.Equal(expected, file.Document.Tokens.OfType<FaKeyValueToken>().First().Value);
    }

    [Fact]
    public void QuotedTextBelowABlockName_StaysOutsideThePair()
    {
        const string text = "name\n\"Teams\"\n{\nteam1 \"a\"\n}\n";
        var file = Open(".siege", text);
        Assert.Equal(text, file.Document.Serialize());
        Assert.Equal("a", file.Document.FindBlock("Teams")!.Children.OfType<FaKeyValueToken>().Single().Value);
    }

    [Fact]
    public void DescriptionBelowItsKey_CanBeEditedInTheForm()
    {
        const string text = "ClassInfo\n{\nname \"a\"\n}\ndescription\t\n\"@OLD\"\n";
        var file = Open(".scl", text);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        profile.AddFile(file);
        var form = TestApp.CreateForm(profile, file);
        var description = form.Field("description");
        Assert.Equal("@OLD", description.Value);

        form.Commit();
        Assert.False(file.HasPendingEdits);

        description.Value = "New text";
        form.Commit();
        Assert.Equal(text.Replace("@OLD", "New text"), file.Document.Serialize());
    }

    [Theory]
    [InlineData("WeaponInfo0 // note\n{\n}\n", true)]
    [InlineData("WeaponInfo0\n// note\n{\n}\n", true)]
    [InlineData("// note\nWeaponInfo0\n\n{ // note\n}\n", false)]
    public void CommentBeforeTheOpeningBrace_HidesTheBlockFromTheGame(string block, bool hidden)
    {
        var file = Open(".mbch", "ClassInfo\n{\nname \"a\"\n}\n" + block);
        Assert.Equal(hidden, FileDiagnosticsService.Scan(
                file.Document, Templates.FindForFile(file.EntryPath)!, Templates.Enums)
            .Any(i => i.Severity == DiagnosticSeverity.Error && i.Message.Contains("ignores this block")));
    }

    [Theory]
    [InlineData(".mbch", "ClassInfo\n{\nname \"a\"\n}\ndescription \"b\n", "description")]
    [InlineData(".mbch", "ClassInfo\n{\nname \"a\"\n}\ndescription \"b // c\n", "")]
    [InlineData(".siege", "Teams\n{\nteam1 \"a\"\n}\na\n{\nbriefing \"b\n}\n", "a:briefing")]
    public void MissingClosingQuote_StopsTheGame(string extension, string text, string expected)
    {
        var file = Open(extension, text);
        Assert.Equal(expected, string.Join(",", LoadErrorCheck.Find(
            file.Document, Templates.FindForFile(file.EntryPath)!).Select(i => i.Field)));
    }

    [Fact]
    public void BraceTouchingAValue_StopsClassFilesFromBeingSaved()
    {
        var file = Open(".scl", "ClassInfo\n{\nname \"a\"\nweapons 0\nuishader \"u\"\nmaxhealth 100}\n");
        var template = Templates.FindForFile(file.EntryPath)!;
        Assert.Equal("ClassInfo:maxhealth", Assert.Single(LoadErrorCheck.Find(file.Document, template)).Field);
        var issue = Assert.Single(FileDiagnosticsService.Scan(file.Document, template, Templates.Enums), i => i.IsMajor);
        Assert.Equal(DiagnosticFixKind.SplitLines, issue.FixKind);
    }
}
