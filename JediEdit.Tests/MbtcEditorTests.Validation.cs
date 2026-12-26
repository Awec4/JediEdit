using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class MbtcEditorTests
{
    [Fact]
    public void MbtcDiagnostics_FlagsUnknownKeysAndInvalidValues()
    {
        string text =
            "name \"team\"\r\n" +
            "TimePeriod 99\r\n" +
            "Classes\r\n{\r\n\tclass1 \"a\"\r\n\tclassx \"b\"\r\n}\r\n";
        var document = FaParser.Parse(text);
        var template = TestApp.Templates().FindForExtension(".mbtc")!;
        var issues = FileDiagnosticsService.Scan(document, template, TestApp.Enums());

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
            document, TestApp.Templates().FindForExtension(".mbtc")!, TestApp.Enums());

        Assert.DoesNotContain(issues, i => i.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(issues, i => i.Key != null);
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
}
