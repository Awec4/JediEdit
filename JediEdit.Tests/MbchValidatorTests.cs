using JediEdit.Models.Fa;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class MbchValidatorTests
{
    private static (FaDocument Document, FormatTemplate Template, EnumDataService Enums) Setup()
    {
        var template = new TemplateService(
            Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")))
            .FindForExtension(".mbch")!;
        return (FaParser.Parse("ClassInfo\r\n{\r\n}\r\n"), template,
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));
    }

    [Fact]
    public void IntField_NonNumber_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "maxhealth", "abc", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "maxhealth" && i.Message.Contains("integer"));
    }

    [Fact]
    public void FloatField_NonNumber_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "speed", "fast", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "speed");
    }

    [Fact]
    public void EnumField_UnknownToken_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "MBClass", "MB_CLASS_NOT_A_CLASS", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "MBClass");
    }

    [Fact]
    public void EnumLevels_LevelAboveMax_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", "FP_LEVITATION,9", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("exceeds maximum"));
    }

    [Fact]
    public void EnumLevels_FpAll_IsAccepted()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "forcepowers", "FP_ALL", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.DoesNotContain(issues, i => i.IsError && i.Field == "forcepowers");
    }

    [Fact]
    public void EnumFlags_UnknownToken_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "classflags", "CFL_ACIDBLOOD|CFL_MADE_UP", quoted: false);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("CFL_MADE_UP"));
    }

    [Fact]
    public void QuotedValue_WithEmbeddedDoubleQuote_IsError()
    {
        var (doc, template, enums) = Setup();
        doc.SetValue("ClassInfo", "name", "Ace \"Pilot\"", quoted: true);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Field == "name" && i.Message.Contains("double quote"));
    }

    [Fact]
    public void EightKLimit_OverLimit_IsError()
    {
        var (doc, template, enums) = Setup();
        var longText = new string('a', 9000);
        doc.SetValue("ClassInfo", "name", longText, quoted: true);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("8192"));
    }

    [Fact]
    public void EightKLimit_NearLimit_IsWarning()
    {
        var (doc, template, enums) = Setup();
        var filler = new string('a', 7900);
        doc.SetValue("ClassInfo", "name", filler, quoted: true);

        var issues = MbchValidator.Validate(doc, template, enums, doc.Serialize());
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("approaching"));
    }

    [Fact]
    public void ValidFile_ProducesNoErrors()
    {
        string source = File.ReadAllText(
            Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch"));
        var (template, enums) = (new TemplateService(
                Path.Combine(TestPaths.RepoRoot, "Templates", "formats"),
                new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums"))),
            new EnumDataService(Path.Combine(TestPaths.RepoRoot, "Templates", "enums")));

        var doc = FaParser.Parse(source);
        var issues = MbchValidator.Validate(doc, template.FindForExtension(".mbch")!, enums, source);
        Assert.DoesNotContain(issues, i => i.IsError);
    }
}
