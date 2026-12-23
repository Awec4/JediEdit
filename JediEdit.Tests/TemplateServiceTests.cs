using System.IO;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class TemplateServiceTests : IDisposable
{
    private readonly string _root;

    public TemplateServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "formats"));
        Directory.CreateDirectory(Path.Combine(_root, "enums"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void LoadsFormatTemplate_AndResolvesEnumRef()
    {
        File.WriteAllText(Path.Combine(_root, "enums", "force_powers.json"), """
            {
              "Id": "force_powers",
              "Source": "mbii-foundry schemas/enums/force_powers.json",
              "Values": [
                { "Value": "FP_LEVITATION", "Label": "Force Jump", "MaxRank": 3 },
                { "Value": "FP_PUSH", "Label": "Force Push", "MaxRank": 3 }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(_root, "formats", "mbch.json"), """
            {
              "format": "mbch",
              "games": ["mb2"],
              "extensions": [".mbch"],
              "entryType": "file",
              "entryNameField": "name",
              "fields": [
                { "field": "forcepowers", "label": "Force Powers", "type": "enumLevels",
                  "enumRef": "force_powers", "maxLevel": 3, "multi": true }
              ],
              "grid": { "columns": [ { "field": "name", "header": "Name", "format": "plain" } ] },
              "sections": [ { "title": "Identity", "fields": ["name"] } ]
            }
            """);

        var enums = new EnumDataService(Path.Combine(_root, "enums"));
        var service = new TemplateService(Path.Combine(_root, "formats"), enums);

        var template = service.FindForExtension(".mbch");
        Assert.NotNull(template);
        Assert.Equal("mbch", template.Format);

        var field = template.Fields.Single();
        var options = service.GetFieldOptions(field);
        Assert.Equal(2, options.Values.Count);
        Assert.Equal("FP_PUSH", options.Values[1]);
        Assert.Equal("Force Push", options.Labels[1]);
        Assert.Equal(3, options.MaxRanks[0]);
        Assert.Equal(3, options.MaxLevel);
        Assert.NotNull(service.ResolveEnum("force_powers"));
    }

    [Fact]
    public void EmptyDirectories_ProduceNoTemplates()
    {
        var service = new TemplateService(Path.Combine(_root, "formats"), new EnumDataService(Path.Combine(_root, "enums")));
        Assert.Empty(service.Templates);
        Assert.Null(service.FindForExtension(".mbch"));
        Assert.Null(service.ResolveEnum("force_powers"));
    }

    private void WriteTemplate(string path, string json)
    {
        string file = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, json);
    }

    private TemplateService LoadTemplates() =>
        new(Path.Combine(_root, "formats"), new EnumDataService(Path.Combine(_root, "enums")));

    [Fact]
    public void ComposesSectionsAndNestedBlocks_AndIndexesOnlyResolvedScalars()
    {
        WriteTemplate("formats/example.json", """
            {
              "Extensions":[".example"],
              "Fields":[
                {"SectionPart":"sample#first"},
                {"Field":"Details","Type":"block","FieldsRef":"shared/details"},
                {"SectionPart":"sample#last"}
              ],
              "Sections":[{"FieldsRef":"sample"},{"FieldsRef":"extra"}]
            }
            """);
        WriteTemplate("sections/sample.json", """
            {"Groups":{
              "first":[{"Field":"item_{i}","Label":"Item {i}","Description":"Slot {i}",
                        "Repeat":{"From":0,"To":1},"Quoted":true,"VisibleWhen":{"Field":"enabled"}}],
              "last":[{"Field":"enabled","Type":"bool"}]
            }}
            """);
        WriteTemplate("sections/extra.json", """{"Fields":[{"Field":"tail"}]}""");
        WriteTemplate("blocks/shared/details.json", """
            {"Fields":[{"Field":"child","Type":"blockList","FieldsRef":"shared/child"}]}
            """);
        WriteTemplate("blocks/shared/child.json", """
            {"Fields":[{"Field":"value{i}","Repeat":{"From":3,"To":3}}]}
            """);

        var template = LoadTemplates().FindForExtension(".example")!;
        Assert.Equal(["item_0", "item_1", "Details", "enabled", "tail"], template.Fields.Select(f => f.Field));
        Assert.Equal(["item_0", "item_1", "enabled"], template.Sections[0].Fields);
        Assert.Equal(["tail"], template.Sections[1].Fields);
        Assert.Equal("value3", template.Fields[2].Fields.Single().Fields.Single().Field);
        Assert.Same(template.Fields[1], template.ScalarFieldsByName["ITEM_1"]);
        Assert.False(template.ScalarFieldsByName.ContainsKey("Details"));
        Assert.Equal("Item 1", template.Fields[1].Label);
        Assert.Equal("Slot 0", template.Fields[0].Description);
        Assert.True(template.Fields[0].Quoted);
        Assert.NotSame(template.Fields[0].VisibleWhen, template.Fields[1].VisibleWhen);
    }

    [Fact]
    public void SectionParameters_AreIndependentAndPreserveBothOrders()
    {
        WriteTemplate("formats/example.json", """
            {
              "Fields":[{"SectionPart":"bank#b2"},{"SectionPart":"bank#b1"}],
              "Sections":[
                {"FieldsRef":"bank","Parameters":{"slot":"1"}},
                {"FieldsRef":"bank","Parameters":{"slot":"2"}}
              ]
            }
            """);
        WriteTemplate("sections/bank.json", """
            {"Groups":{"b{slot}":[
              {"Field":"bank{slot}Item{i}","Label":"Bank {slot}","Description":"Item {i} in {slot}",
               "Repeat":{"From":2,"To":3},
               "VisibleWhen":{"Field":"count","OneOfRange":{"From":"{i}","To":3}}}
            ]}}
            """);

        var template = Assert.Single(LoadTemplates().Templates);
        Assert.Equal(["bank2Item2", "bank2Item3", "bank1Item2", "bank1Item3"],
            template.Fields.Select(f => f.Field));
        Assert.Equal(["bank1Item2", "bank1Item3"], template.Sections[0].Fields);
        Assert.Equal(["bank2Item2", "bank2Item3"], template.Sections[1].Fields);
        Assert.Equal("Bank 2", template.Fields[0].Label);
        Assert.Equal("Item 3 in 1", template.Fields[3].Description);
        Assert.Equal(["2", "3"], template.Fields[0].VisibleWhen!.OneOf!);
        Assert.Equal(["3"], template.Fields[1].VisibleWhen!.OneOf!);
        Assert.NotSame(template.Fields[0].VisibleWhen, template.Fields[2].VisibleWhen);
    }

    [Theory]
    [InlineData("""{"FieldsRef":"bank"}""")]
    [InlineData("""{"FieldsRef":"bank","Parameters":{"slot":1}}""")]
    [InlineData("""{"FieldsRef":"bank","Parameters":{"slot":"{missing}"}}""")]
    [InlineData("""{"FieldsRef":"bank","Parameters":{"slot":"1","i":"2"}}""")]
    [InlineData("""{"FieldsRef":"bank","Parameters":{"slot":"A"}},{"FieldsRef":"bank","Parameters":{"slot":"a"}}""")]
    public void InvalidParametersOrDuplicateExpandedFields_RejectFormat(string sections)
    {
        WriteTemplate("formats/example.json", $$"""{"Sections":[{{sections}}]}""");
        WriteTemplate("sections/bank.json", """{"Fields":[{"Field":"bank{slot}"}]}""");
        Assert.Empty(LoadTemplates().Templates);
    }

    [Theory]
    [InlineData("""{"From":"{i}","To":2}""")]
    [InlineData("""{"From":1,"To":3}""")]
    [InlineData("""{"From":"{i}","To":"3"}""")]
    [InlineData("""{"From":"{i}","To":10000}""")]
    public void InvalidVisibilityRange_RejectsFormat(string range)
    {
        WriteTemplate("formats/example.json", $$$"""
            {"Fields":[{"Field":"x{i}","Repeat":{"From":2,"To":3},
                        "VisibleWhen":{"Field":"count","OneOfRange":{{{range}}} }}]}
            """);
        Assert.Empty(LoadTemplates().Templates);
    }

    [Fact]
    public void MissingGroupPlacement_DoesNotPublishPartialTemplate()
    {
        WriteTemplate("sections/tab.json", """
            {"Groups":{"first":[{"Field":"a"}],"last":[{"Field":"b"}]}}
            """);
        WriteTemplate("formats/example.json", """
            {"Fields":[{"SectionPart":"tab#first"}],"Sections":[{"FieldsRef":"tab"}]}
            """);
        Assert.Empty(LoadTemplates().Templates);
    }

    [Theory]
    [InlineData("""{"Field":"bad","FieldsRef":"missing"}""")]
    [InlineData("""{"Field":"bad","FieldsRef":"../sections/valid"}""")]
    [InlineData("""{"Field":"bad","FieldsRef":"loop"}""")]
    [InlineData("""{"Field":"bad","FieldsRef":42}""")]
    [InlineData("""{"Field":"x","VisibleWhen":{"OneOfRange":{"From":"{i}","To":3}}}""")]
    [InlineData("""{"Field":"x{i}","Repeat":{"From":1,"To":2},"VisibleWhen":{"OneOf":[],"OneOfRange":{"From":"{i}","To":2}}}""")]
    [InlineData("""{"Field":"a","field":"b"}""")]
    [InlineData("""{"Field":"bad{i}","Type":"blockList","Repeat":{"From":0,"To":1}}""")]
    [InlineData("""{"SectionPart":"missing#group"}""")]
    [InlineData("""{"Field":"bad","Repeat":{"From":1,"To":2}}""")]
    [InlineData("""{"Field":"x{i}","Repeat":{"From":2,"To":1}}""")]
    [InlineData("""{"Field":"x{i}","Repeat":{"From":-1,"To":1}}""")]
    [InlineData("""{"Field":"x{i}","Repeat":{"From":0,"To":10000}}""")]
    [InlineData("""{"Field":"x{i}","Repeat":{"From":0,"To":2}},{"Field":"X1"}""")]
    public void InvalidComposition_SkipsOnlyAffectedFormat(string fields)
    {
        WriteTemplate("formats/bad.json", $$"""{"Format":"bad","Fields":[{{fields}}]}""");
        WriteTemplate("formats/good.json", """{"Format":"good","Fields":[{"Field":"a"}]}""");
        WriteTemplate("sections/valid.json", """{"Fields":[{"Field":"b"}]}""");
        WriteTemplate("blocks/loop.json", """{"Fields":[{"Field":"child","FieldsRef":"loop"}]}""");
        Assert.Equal("good", Assert.Single(LoadTemplates().Templates).Format);
    }
}
