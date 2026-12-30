using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace JediEdit.Tests;

public sealed class FieldReferenceTests : TempFolderTests
{
    [Fact]
    public void RegenerationRemovesOnlyObsoleteReferencePagesAndIncludesFieldSemantics()
    {
        string obsolete = Path.Combine(_dir, "old.md");
        string notes = Path.Combine(_dir, "notes.md");
        File.WriteAllText(obsolete, "# old field reference\n\nRepeated scalar keys use the **first** value.");
        File.WriteAllText(notes, "# Notes");
        FieldReference.WritePages(Path.Combine(TestPaths.RepoRoot, "Templates"), _dir);
        Assert.False(File.Exists(obsolete));
        Assert.Equal("# Notes", File.ReadAllText(notes));
        string Read(string format) => File.ReadAllText(Path.Combine(_dir, format + ".md"));
        Assert.Contains("SpaceSeparated True", Read("efx"));
        Assert.Contains("FP_ALL", Read("mbch"));
        Assert.Contains("StoreEnumIndex True", Read("wpn"));
        Assert.Contains("NumericEnum True", Read("vwp"));
        Assert.Contains("Relations ", Read("vwp"));
    }

    [Fact]
    public void ReferenceMatchesComposedTemplatesAndEnumFiles()
    {
        string root = TestPaths.RepoRoot;
        string directory = Path.Combine(root, "docs", "reference");
        const string update = "Run dotnet run --project tools/Inspector -- Templates reference docs/reference";
        var pages = FieldReference.Pages(Path.Combine(root, "Templates")).ToList();
        Assert.NotEmpty(pages);
        Assert.True(Directory.GetFiles(directory, "*.md").Length == pages.Count, update);
        foreach (var (name, text) in pages)
        {
            string path = Path.Combine(directory, name);
            Assert.True(File.Exists(path) && File.ReadAllText(path) == text, name + " is stale. " + update);
            Assert.DoesNotContain("\r", text);
            foreach (Match link in Regex.Matches(text, @"\]\((\.\./\.\./Templates/enums/[^)]+)\)"))
                Assert.True(File.Exists(Path.Combine(directory, link.Groups[1].Value)), link.Value);
        }
    }

    [Fact]
    public void FormatSchemaExamplesParse()
    {
        string readme = File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "Templates", "formats", "README.md"));
        var examples = Regex.Matches(readme, @"(?s)```json(.*?)```");
        Assert.NotEmpty(examples);
        foreach (Match example in examples)
            using (JsonDocument.Parse(example.Groups[1].Value)) { }
    }
}
