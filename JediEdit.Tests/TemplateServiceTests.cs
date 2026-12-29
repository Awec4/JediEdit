using System.IO;
using System.Reflection;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using Xunit;

namespace JediEdit.Tests;

public class TemplateServiceTests : TempFolderTests
{
    public TemplateServiceTests()
    {
        _root.CreateSubdirectory("formats");
        _root.CreateSubdirectory("enums");
    }

    [Fact]
    public void LoadsFormatTemplate_AndResolvesEnumRef()
    {
        File.WriteAllText(Path.Combine(_dir, "enums", "force_powers.json"), """
            {
              "Id": "force_powers",
              "Source": "Example source",
              "Values": [
                { "Value": "FP_LEVITATION", "Label": "Force Jump", "MaxRank": 3 },
                { "Value": "FP_PUSH", "Label": "Force Push", "MaxRank": 3 }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(_dir, "formats", "mbch.json"), """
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

        var enums = new EnumDataService(Path.Combine(_dir, "enums"));
        var service = new TemplateService(Path.Combine(_dir, "formats"), enums);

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
        var service = new TemplateService(Path.Combine(_dir, "formats"), new EnumDataService(Path.Combine(_dir, "enums")));
        Assert.Empty(service.Templates);
        Assert.Null(service.FindForExtension(".mbch"));
        Assert.Null(service.ResolveEnum("force_powers"));
    }

    private void WriteTemplate(string path, string json)
    {
        string file = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, json);
    }

    private TemplateService LoadTemplates() =>
        new(Path.Combine(_dir, "formats"), new EnumDataService(Path.Combine(_dir, "enums")));

    [Fact]
    public void EnumFragments_ExpandInPlaceBeforeGameFilteringAndModeHandling()
    {
        WriteTemplate("enum-values/nested/list.json", """
            {"Values":[{"Value":"Exact_Token"},{"ValuesRef":"colors#extra"}]}
            """);
        WriteTemplate("enum-values/colors.json", """
            {"Groups":{"extra":[
                {"Value":"SP_DARK_BLUE","Mode":"sp","LevelEffects":["First","Second"]},
                {"Value":"SP_ONLY","Label":"Custom","Games":["swgl"]}
            ]}}
            """);
        WriteTemplate("enums/example.json", """
            {"Id":"example","LabelRules":[{"Prefix":"SP_","ReplaceWith":"Color ","Case":"title"}],
             "Values":[{"Value":"start"},{"ValuesRef":"nested/list"},{"Value":"end"}]}
            """);
        var enums = LoadTemplates().Enums;
        var values = enums.GetEnum("EXAMPLE")!.Values;
        Assert.Equal(["start","Exact_Token","SP_DARK_BLUE","SP_ONLY","end"], values.Select(v => v.Value));
        Assert.Equal("Exact_Token", values[1].Label);
        Assert.Equal("Color Dark Blue (SP only)", values[2].DisplayLabel);
        Assert.Equal(new EnumLevelDoc(2, "Level 2", "Second", 0), values[2].Levels![1]);
        Assert.Null(values[2].MaxRank);
        Assert.Equal("Custom", enums.ForGame(GameKind.SWGL).GetEnum("example")!.Values[3].Label);
        var mb = enums.ForGame(GameKind.MB2).GetEnum("example")!.Values;
        Assert.Equal("Color Dark Blue", mb[2].DisplayLabel);
        Assert.DoesNotContain(mb, v => v.Value == "SP_ONLY");
        Assert.Equal("sp", enums.ForGame(GameKind.JA).GetEnum("example")!.Values[2].Mode);
    }

    [Fact]
    public void DescribedBy_CopiesHelpUpToTheRankLimit()
    {
        WriteTemplate("enum-values/source.json", """
            {"Incomplete":true,"Groups":{"empty":null,"values":[null,
                {"Value":"short","Label":"Source","Description":"Short text","LevelEffects":["One","Two"]},
                {"Value":"full","Description":"Full text","Levels":[
                    {"Level":0,"Name":"Level 0","Effect":"None","FpCost":0},
                    {"Level":1,"Name":"Level 1","Effect":"One","FpCost":0},
                    {"Level":2,"Name":"Level 2","Effect":"Two","FpCost":0}]}]}}
            """);
        WriteTemplate("enums/example.json", """
            {"Id":"example","Values":[
                {"Value":"a","MaxRank":1,"DescribedBy":"source#short"},
                {"Value":"b","MaxRank":1,"DescribedBy":"source#full"},
                {"Value":"c","DescribedBy":"source#full"}]}
            """);
        WriteTemplate("enums/missing.json", """{"Id":"missing","Values":[{"Value":"a","DescribedBy":"source#other"}]}""");
        var enums = LoadTemplates().Enums;
        var values = enums.GetEnum("example")!.Values;
        Assert.Equal(["Short text", "Full text", "Full text"], values.Select(v => v.Description));
        Assert.Equal("a", values[0].Label);
        Assert.Equal([1], values[0].Levels!.Select(l => l.Level));
        Assert.Equal([0, 1], values[1].Levels!.Select(l => l.Level));
        Assert.Equal(3, values[2].Levels!.Count);
        Assert.All(values, v => Assert.True(v.IsIncomplete));
        Assert.Null(enums.GetEnum("missing"));
    }

    [Fact]
    public void SharedEnumLists_AreReadOnlyAndUnscopedUnionDoesNotMutateProfiles()
    {
        WriteTemplate("enums/base.json", """
            {"Id":"items","Values":[{"Value":"item","Label":"Default"}]}
            """);
        WriteTemplate("enums/mb.json", """
            {"Id":"items","Games":["mb2"],"Values":[{"Value":"ITEM","Label":"MB"},{"Value":"extra"}]}
            """);
        var enums = LoadTemplates().Enums;
        var ja = enums.ForGame(GameKind.JA).GetEnum("items")!.Values;
        Assert.Same(ja, enums.ForGame(GameKind.SWGL).GetEnum("items")!.Values);
        Assert.True(Assert.IsAssignableFrom<ICollection<EnumValue>>(ja).IsReadOnly);
        Assert.Equal("Default", Assert.Single(ja).Label);
        Assert.Equal("MB", enums.ForGame(GameKind.MB2).GetEnum("items")!.Values[0].Label);
        Assert.Equal(["Default", "extra"], enums.GetEnum("items")!.Values.Select(v => v.Label));
    }

    [Theory]
    [InlineData("""{"ValuesRef":"missing"}""")]
    [InlineData("""{"ValuesRef":"../enums/good"}""")]
    [InlineData("""{"ValuesRef":"group#missing"}""")]
    [InlineData("""{"ValuesRef":"group"}""")]
    [InlineData("""{"ValuesRef":"group#loop"}""")]
    [InlineData("""{"ValuesRef":"group#ok","Value":"conflict"}""")]
    [InlineData("""{"ValuesRef":"group#ok"},{"Value":"DUP"}""")]
    [InlineData("""{"Value":"x","Levels":[],"LevelEffects":["x"]}""")]
    [InlineData("""{"Value":"x","LevelEffects":[null]}""")]
    [InlineData("""{"Value":"x","DescribedBy":"group"}""")]
    [InlineData("""{"Value":"x","DescribedBy":"group#dup"}""")]
    [InlineData("""{"Value":"x","Description":"x","DescribedBy":"group#dup"}""")]
    [InlineData("""{"ValuesRef":"group#ok","DefaultSpecials":[]}""")]
    [InlineData("""{"Value":"x","SpecialBinding":{}}""")]
    [InlineData("""{"Value":"x","SpecialBinding":{"Specials":["EAS_X"],"Unless":[{}]}}""")]
    [InlineData("""{"Value":"x","DefaultSpecials":["1","2","3","4","5"]}""")]
    [InlineData("""{"Value":"x","DefaultSpecials":[],"DefaultMeleeSpecials":["1","2","3","4","5"]}""")]
    [InlineData("""{"Value":"x","DefaultMeleeSpecials":["1"]}""")]
    [InlineData("""{"ValuesRef":"group#ok","DefaultMeleeSpecials":[]}""")]
    public void InvalidEnumComposition_SkipsOnlyAffectedList(string entries)
    {
        WriteTemplate("enum-values/group.json", """
            {"Groups":{"ok":[{"Value":"dup"}],"loop":[{"ValuesRef":"nested"}]}}
            """);
        WriteTemplate("enum-values/nested.json", """{"Values":[{"ValuesRef":"group#loop"}]}""");
        WriteTemplate("enums/bad.json", $$"""{"Id":"bad","Values":[{"Value":"first"},{{entries}}]}""");
        WriteTemplate("enums/good.json", """{"Id":"good","Values":[{"ValuesRef":"group#ok"}]}""");
        var enums = LoadTemplates().Enums;
        Assert.Null(enums.GetEnum("bad"));
        Assert.Equal("dup", Assert.Single(enums.GetEnum("good")!.Values).Value);
    }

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

    [Fact]
    public async Task BrokenTemplatesAndEnums_AreReportedAndTheRestStillLoads()
    {
        WriteTemplate("Templates/enums/broken.json", "{ not json");
        WriteTemplate("Templates/enums/good.json", """{"Id":"good","Values":[{"Value":"a"}]}""");
        WriteTemplate("Templates/formats/broken.json", """{"Format":"broken","Fields":{}}""");
        WriteTemplate("Templates/formats/nameless.json", """{"Format":null}""");
        WriteTemplate("Templates/formats/wrongtype.json", """{"Format":5}""");
        WriteTemplate("Templates/formats/good.json", """{"Format":"good","Extensions":[".good"]}""");
        var service = new TemplateService(Path.Combine(_dir, "Templates", "formats"),
            new EnumDataService(Path.Combine(_dir, "Templates", "enums")));

        Assert.Equal("good", Assert.Single(service.Templates).Format);
        Assert.NotNull(service.ResolveEnum("good"));
        Assert.Equal(["enums/broken.json", "formats/broken.json", "formats/nameless.json", "formats/wrongtype.json"],
            service.LoadProblems.Select(p => p[..p.IndexOf(':')]).Order(StringComparer.Ordinal));

        var notices = new List<string>();
        var vm = new JediEdit.ViewModels.MainViewModel(_dir, new AppSettings(), [], _ => true, settingsSaver: _ => true,
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; });
        await vm.InitializeAsync();
        await vm.InitializeAsync();
        Assert.Contains("formats/nameless.json", Assert.Single(notices));
    }

    [Fact]
    public void DynamicField_CopiesEveryWritableProperty()
    {
        var prototype = new FieldTemplate { Field = "proto", Label = "Proto" };
        var writable = typeof(FieldTemplate)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0)
            .ToArray();
        object? DummyValue(PropertyInfo property) => property.PropertyType switch
        {
            Type t when t == typeof(string) => "x",
            Type t when t == typeof(bool) => true,
            Type t when t == typeof(int) => 3,
            Type t when t == typeof(int?) => 7,
            Type t when t == typeof(double?) => 1.5,
            Type t when t == typeof(List<string>) => new List<string> { "a" },
            Type t when t == typeof(List<EnumValue>) => new List<EnumValue> { new("v", "V") },
            Type t when t == typeof(List<FieldTemplate>) => new List<FieldTemplate> { new() { Field = "child" } },
            Type t when t == typeof(List<FieldRelationTemplate>) => new List<FieldRelationTemplate> { new() { Message = "note" } },
            Type t when t == typeof(FieldVisibilityCondition) => new FieldVisibilityCondition { Field = "other" },
            _ => Fail(property)
        };

        static object? Fail(PropertyInfo property)
        {
            Assert.Fail($"Add a dummy value for new FieldTemplate property {property.Name} ({property.PropertyType}).");
            return null;
        }

        foreach (var property in writable)
            property.SetValue(prototype, DummyValue(property));
        prototype.Field = "proto";
        prototype.Label = "Proto";

        var template = new FormatTemplate
        {
            Format = "synthetic",
            DynamicFields = [new DynamicFieldTemplate { Pattern = "^WP_", Field = prototype }]
        };
        var clone = LoadTemplates().FindDynamicField(template, "WP_FooFlags");

        Assert.NotNull(clone);
        Assert.Equal("WP_FooFlags", clone.Field);
        Assert.Equal("W P Foo Flags", clone.Label);
        Assert.Equal("proto", prototype.Field);
        foreach (var property in writable.Where(p => p.Name is not ("Field" or "Label")))
            Assert.Equal(property.GetValue(prototype), property.GetValue(clone));
    }

    [Fact]
    public void DynamicField_WithLimitsPatternLengthAndDefault_AppliesInScanAndSaveCheck()
    {
        var template = new FormatTemplate
        {
            Format = "synthetic",
            Extensions = [".synthetic"],
            Header = new TemplateHeaderRef { TopLevel = true },
            DynamicFields =
            [
                new DynamicFieldTemplate
                {
                    Pattern = "^dyn",
                    Field = new FieldTemplate
                    {
                        Field = "dynProto", Type = "int", Min = 0, Max = 10,
                        Regex = "^[0-9]+$", MaxLength = 2, Default = "5", Description = "Synthetic."
                    }
                }
            ]
        };
        var enums = new EnumDataService(Path.Combine(_dir, "enums"));
        var field = MbchValidator.FindField(template, "dynValue");
        Assert.NotNull(field);
        Assert.Equal("dynValue", field.Field);
        Assert.Equal(0, field.Min);
        Assert.Equal(10, field.Max);
        Assert.Equal("^[0-9]+$", field.Regex);
        Assert.Equal(2, field.MaxLength);
        Assert.Equal("5", field.Default);

        var document = FaParser.Parse("dynValue 999\ndynOther xyz\n");
        var validation = MbchValidator.Validate(document, template, enums, document.Serialize());
        Assert.Contains(validation, i => i.Field == "dynValue" && i.Message.Contains("maximum"));
        Assert.Contains(validation, i => i.Field == "dynOther");

        var scan = FileDiagnosticsService.Scan(document, template, enums);
        Assert.Contains(scan, i => i.Key == "dynValue");
        Assert.Contains(scan, i => i.Key == "dynOther");
    }

    [Fact]
    public void ShippedTemplates_LoadWithoutProblems() => Assert.Empty(TestApp.Templates().LoadProblems);
}
