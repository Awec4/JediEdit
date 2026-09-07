using System.IO;
using System.IO.Compression;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M2 acceptance: load real .mbch classes from a pk3 and loose files, edit via
/// the template-driven form, and save — the result must round-trip byte-stably
/// apart from the edited tokens (plan §M2 manual acceptance, automated).
/// </summary>
public class MbchFormIntegrationTests : IDisposable
{
    private readonly string _dir;

    public MbchFormIntegrationTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string CreatePk3WithClasses()
    {
        string path = Path.Combine(_dir, "classes.pk3");
        using var archive = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        string[] sources =
        [
            "a3a_alien.mbch",
            "Arena_anakin.mbch",
            "h2_JarJar.mbch",
            "h3_SpecForMar.mbch",
            "v1_ORSithTr.mbch"
        ];

        foreach (string name in sources)
        {
            string sourcePath = Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", name);
            if (!File.Exists(sourcePath))
            {
                continue;
            }

            var entry = archive.CreateEntry("ext_data/MB2/character/" + name);
            using var stream = entry.Open();
            stream.Write(File.ReadAllBytes(sourcePath));
        }

        return path;
    }

    private static (GameProfile Profile, TemplateService Templates) LoadProfileWithPk3(string pk3)
    {
        string formatsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
        string enumsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(enumsDir);
        var templates = new TemplateService(formatsDir, enums);

        var profile = new GameProfile(new ProfileSettings { Name = "integration" });
        new FileService().LoadPk3(profile, pk3);

        return (profile, templates);
    }

    [Fact]
    public void FormEdit_RoundTripsWithOnlyEditedTokensChanged()
    {
        string pk3 = CreatePk3WithClasses();
        var (profile, templates) = LoadProfileWithPk3(pk3);

        var alienFile = profile.Files.Single(f => f.EntryPath.EndsWith("a3a_alien.mbch", StringComparison.Ordinal));
        var originalDoc = FaParser.Parse(File.ReadAllText(
            Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch")));

        var template = templates.FindForExtension(".mbch")!;
        var form = new EntryFormViewModel(alienFile, template, templates.Enums, profile.Assets, () => { });

        // Edit two fields through the form model (as the UI would).
        var nameField = form.Sections.First().Fields.Single(f => f.Key == "name");
        nameField.Value = "a3a_alien_renamed";
        var healthField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "maxhealth");
        healthField.Value = "80";
        form.Commit();

        Assert.True(alienFile.HasPendingEdits);

        var editedDoc = alienFile.Document;
        Assert.Equal("a3a_alien_renamed", GetClassValue(editedDoc, "name"));
        Assert.Equal("80", GetClassValue(editedDoc, "maxhealth"));

        // Only the ClassInfo subtree differs from the original document.
        Assert.Equal(originalDoc.Tokens.Count, editedDoc.Tokens.Count);
        int differing = originalDoc.Tokens
            .Zip(editedDoc.Tokens, FaDocument.DeepEquals)
            .Count(equal => !equal);
        Assert.Equal(1, differing);

        // Serialization is idempotent.
        Assert.Equal(editedDoc.Serialize(), FaParser.Parse(editedDoc.Serialize()).Serialize());
    }

    [Fact]
    public void SaveAsCopy_PreservesUneditedBytes()
    {
        string pk3 = CreatePk3WithClasses();
        var (profile, templates) = LoadProfileWithPk3(pk3);

        var alienFile = profile.Files.Single(f => f.EntryPath.EndsWith("a3a_alien.mbch", StringComparison.Ordinal));
        var template = templates.FindForExtension(".mbch")!;
        var form = new EntryFormViewModel(alienFile, template, templates.Enums, profile.Assets, () => { });

        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "a3a_alien_renamed";
        form.Commit();

        string target = Path.Combine(_dir, "classes_edited.pk3");
        new SaveService().SaveToNewPk3(pk3, target, [alienFile]);

        using var saved = ZipFile.OpenRead(target);
        var entry = saved.Entries.Single(e => e.FullName.EndsWith("a3a_alien.mbch", StringComparison.Ordinal));
        using var reader = new StreamReader(entry.Open());
        string content = reader.ReadToEnd();
        Assert.Contains("a3a_alien_renamed", content);

        var untouched = saved.Entries.Single(e => e.FullName.EndsWith("Arena_anakin.mbch", StringComparison.Ordinal));
        using var untouchedReader = new StreamReader(untouched.Open());
        string untouchedContent = untouchedReader.ReadToEnd();
        Assert.Equal(
            File.ReadAllText(Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "Arena_anakin.mbch")),
            untouchedContent);
    }

    [Fact]
    public void LooseEdit_SaveAsCopy_IsByteStableApartFromEdits()
    {
        string sourcePath = Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch");
        string loosePath = Path.Combine(_dir, "a3a_alien.mbch");
        File.Copy(sourcePath, loosePath);

        string formatsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
        string enumsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(enumsDir);
        var templates = new TemplateService(formatsDir, enums);

        var profile = new GameProfile(new ProfileSettings { Name = "loose" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();

        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });
        var speedField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "speed");
        speedField.Value = "1.10";
        form.Commit();

        string target = Path.Combine(_dir, "a3a_alien_edited.mbch");
        new SaveService().SaveLooseAsCopy(file, target);

        var editedDoc = FaParser.Parse(File.ReadAllText(target));
        Assert.Equal("1.10", GetClassValue(editedDoc, "speed"));

        var originalDoc = FaParser.Parse(File.ReadAllText(sourcePath));
        int differing = originalDoc.Tokens
            .Zip(editedDoc.Tokens, FaDocument.DeepEquals)
            .Count(equal => !equal);
        Assert.Equal(1, differing);
    }

    [Fact]
    public void BlockList_AddAndRemoveInstance()
    {
        string sourcePath = Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch");
        var document = FaParser.Parse(File.ReadAllText(sourcePath));

        Assert.Single(document.FindBlocksByPrefix("WeaponInfo"));

        var added = document.AddBlock("WeaponInfo1");
        Assert.Equal("WeaponInfo1", added.Key);
        document.SetValue("WeaponInfo1", "WeaponToReplace", "WP_BLASTER", quoted: false);
        document.SetValue("WeaponInfo1", "WeaponName", "New Blaster", quoted: true);

        Assert.Equal(2, document.FindBlocksByPrefix("WeaponInfo").Count);
        string serialized = document.Serialize();
        Assert.Contains("WP_BLASTER", serialized);
        Assert.Contains("New Blaster", serialized);

        document.RemoveBlock(added);
        Assert.Single(document.FindBlocksByPrefix("WeaponInfo"));
    }

    private static string GetClassValue(FaDocument document, string key)
    {
        var classInfo = document.FindBlock("ClassInfo");
        return classInfo?.Children.OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?.Value ?? string.Empty;
    }
}
