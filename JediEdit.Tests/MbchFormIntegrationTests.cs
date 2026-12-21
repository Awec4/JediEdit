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

    [CorpusFact]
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

    [CorpusFact]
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

    [CorpusFact]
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

    [CorpusFact]
    public void FormEdit_QuotedWeaponName_PreservesQuotes()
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

        var weaponList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var weaponName = Assert.Single(weaponList.Instances).Fields.Single(f => f.Key == "WeaponName");
        var token = file.Document.FindBlock("WeaponInfo0")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("WeaponName", StringComparison.OrdinalIgnoreCase));
        Assert.True(token.IsValueQuoted);
        Assert.Equal("Claws", token.Value);

        weaponName.Value = "Sharp Claws";
        form.Commit();

        Assert.False(weaponName.HasError);
        Assert.True(token.IsValueQuoted, "editing a quoted string field must keep its quotes");
        Assert.Equal("Sharp Claws", token.Value);
        string serialized = file.Document.Serialize();
        Assert.Contains("\"Sharp Claws\"", serialized);

        var reparsed = FaParser.Parse(serialized);
        var reparsedToken = reparsed.FindBlock("WeaponInfo0")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("WeaponName", StringComparison.OrdinalIgnoreCase));
        Assert.True(reparsedToken.IsValueQuoted);
        Assert.Equal("Sharp Claws", reparsedToken.Value);
    }

    [Fact]
    public void FormEdit_UnquotedString_StaysUnquoted()
    {
        string loosePath = Path.Combine(_dir, "unquoted.mbch");
        File.WriteAllText(loosePath,
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"quote_test\"\r\n" +
            "\tspecial1\t\tEAS_HI_FLAME\r\n" +
            "}\r\n");

        string formatsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
        string enumsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(enumsDir);
        var templates = new TemplateService(formatsDir, enums);
        var profile = new GameProfile(new ProfileSettings { Name = "loose" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();
        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        var special1 = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "special1");
        special1.Value = "EAS_HI_RECHARGE";
        form.Commit();

        var token = file.Document.FindBlock("ClassInfo")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("special1", StringComparison.OrdinalIgnoreCase));
        Assert.False(token.IsValueQuoted);
        Assert.Equal("EAS_HI_RECHARGE", token.Value);
        Assert.DoesNotContain("\"EAS_HI_RECHARGE\"", file.Document.Serialize());
    }

    [Fact]
    public void FormEdit_DuplicateBlockInstances_EditTheSelectedInstance()
    {
        string loosePath = Path.Combine(_dir, "duplicate_blocks.mbch");
        File.WriteAllText(loosePath,
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"duptest\"\r\n" +
            "}\r\n" +
            "WeaponInfo0\r\n" +
            "{\r\n" +
            "\tWeaponToReplace\t\tWP_MELEE\r\n" +
            "\tclipSize\t\t5\r\n" +
            "}\r\n" +
            "WeaponInfo0\r\n" +
            "{\r\n" +
            "\tWeaponToReplace\t\tWP_SABER\r\n" +
            "\tclipSize\t\t9\r\n" +
            "}\r\n");

        string formatsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
        string enumsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(enumsDir);
        var templates = new TemplateService(formatsDir, enums);
        var profile = new GameProfile(new ProfileSettings { Name = "loose" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();
        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        var weaponList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        Assert.Equal(2, weaponList.Instances.Count);
        var secondClip = weaponList.Instances[1].Fields.Single(f => f.Key == "clipSize");
        secondClip.Value = "12";
        form.Commit();

        var blocks = file.Document.FindBlocksByPrefix("WeaponInfo0");
        Assert.Equal(2, blocks.Count);
        Assert.Equal("5", blocks[0].Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("clipSize", StringComparison.OrdinalIgnoreCase)).Value);
        Assert.Equal("12", blocks[1].Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("clipSize", StringComparison.OrdinalIgnoreCase)).Value);
    }

    [Fact]
    public void FormEdit_NewStringWithWhitespace_IsQuoted()
    {
        string loosePath = Path.Combine(_dir, "new_string.mbch");
        File.WriteAllText(loosePath,
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"blocktest\"\r\n" +
            "}\r\n" +
            "WeaponInfo0\r\n" +
            "{\r\n" +
            "\tWeaponToReplace\t\tWP_MELEE\r\n" +
            "}\r\n");

        string formatsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
        string enumsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(enumsDir);
        var templates = new TemplateService(formatsDir, enums);
        var profile = new GameProfile(new ProfileSettings { Name = "loose" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();
        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        var weaponList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var weaponName = Assert.Single(weaponList.Instances).Fields.Single(f => f.Key == "WeaponName");
        Assert.Equal(string.Empty, weaponName.Value);
        weaponName.Value = "New Blaster";
        form.Commit();

        Assert.False(weaponName.HasError);
        var token = file.Document.FindBlock("WeaponInfo0")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("WeaponName", StringComparison.OrdinalIgnoreCase));
        Assert.True(token.IsValueQuoted);
        Assert.Equal("New Blaster", token.Value);
        Assert.Contains("\"New Blaster\"", file.Document.Serialize());
    }

    [CorpusFact]
    public void FormEdit_WeaponNameWithDoubleQuote_IsRejectedWithoutMutatingFile()
    {
        string sourcePath = Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch");
        string loosePath = Path.Combine(_dir, "a3a_alien.mbch");
        File.Copy(sourcePath, loosePath);
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        string formatsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "formats");
        string enumsDir = Path.Combine(TestPaths.RepoRoot, "Templates", "enums");
        var enums = new EnumDataService(enumsDir);
        var templates = new TemplateService(formatsDir, enums);
        var profile = new GameProfile(new ProfileSettings { Name = "loose" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();
        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        var weaponList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var weaponName = Assert.Single(weaponList.Instances).Fields.Single(f => f.Key == "WeaponName");
        weaponName.Value = "Sharp \"Claws\"";
        form.Commit();

        Assert.True(weaponName.HasError);
        Assert.Contains("double quote", weaponName.Error);
        Assert.Contains("double quote", form.Error);
        Assert.False(file.HasPendingEdits);
        Assert.Equal(originalBytes, file.ToBytes());

        var token = file.Document.FindBlock("WeaponInfo0")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("WeaponName", StringComparison.OrdinalIgnoreCase));
        Assert.True(token.IsValueQuoted);
        Assert.Equal("Claws", token.Value);
    }

    [CorpusFact]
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
