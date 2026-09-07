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
              "games": ["mb2", "mb3"],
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
}
