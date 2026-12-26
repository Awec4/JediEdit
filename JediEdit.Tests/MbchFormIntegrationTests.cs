using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Loads .mbch classes from a pk3 and loose files, edits them through the form and saves.
/// Only the edited tokens may change.
/// </summary>
public class MbchFormIntegrationTests : TempFolderTests
{
    private string CreatePk3WithClasses()
    {
        string path = Path.Combine(_dir, "classes.pk3");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in new[]
                 {
                     (SampleClasses.DroneFile, SampleClasses.Drone), (SampleClasses.KnightFile, SampleClasses.Knight)
                 })
        {
            using var writer = new StreamWriter(archive.CreateEntry("ext_data/MB2/character/" + name).Open());
            writer.Write(text);
        }

        return path;
    }

    private static GameProfile LoadPk3(string pk3)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "integration" });
        new FileService().LoadPk3(profile, pk3);
        return profile;
    }

    private (GameFile File, EntryFormViewModel Form) OpenLoose(string name, string text)
    {
        var profile = TestApp.LoadLoose(WriteText(name, text));
        var file = profile.Files.Single();
        return (file, TestApp.CreateForm(profile, file));
    }

    [Fact]
    public void FormEdit_RoundTripsWithOnlyEditedTokensChanged()
    {
        string pk3 = CreatePk3WithClasses();
        var profile = LoadPk3(pk3);

        var droneFile = profile.Files.Single(f => f.EntryPath.EndsWith(SampleClasses.DroneFile, StringComparison.Ordinal));
        var originalDoc = FaParser.Parse(SampleClasses.Drone);

        var form = TestApp.CreateForm(profile, droneFile);

        // Edit two fields through the form model (as the UI would).
        var nameField = form.Sections.First().Fields.Single(f => f.Key == "name");
        nameField.Value = "cave_drone_renamed";
        var healthField = form.Field("maxhealth");
        healthField.Value = "80";
        form.Commit();

        Assert.True(droneFile.HasPendingEdits);

        var editedDoc = droneFile.Document;
        Assert.Equal("cave_drone_renamed", GetClassValue(editedDoc, "name"));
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
        var profile = LoadPk3(pk3);

        var droneFile = profile.Files.Single(f => f.EntryPath.EndsWith(SampleClasses.DroneFile, StringComparison.Ordinal));
        var form = TestApp.CreateForm(profile, droneFile);

        var nameField = form.Field("name");
        nameField.Value = "cave_drone_renamed";
        form.Commit();

        string target = Path.Combine(_dir, "classes_edited.pk3");
        new SaveService().SaveToNewPk3(pk3, target, [droneFile]);

        using var saved = ZipFile.OpenRead(target);
        var entry = saved.Entries.Single(e => e.FullName.EndsWith(SampleClasses.DroneFile, StringComparison.Ordinal));
        using var reader = new StreamReader(entry.Open());
        string content = reader.ReadToEnd();
        Assert.Contains("cave_drone_renamed", content);

        var untouched = saved.Entries.Single(e => e.FullName.EndsWith(SampleClasses.KnightFile, StringComparison.Ordinal));
        using var untouchedReader = new StreamReader(untouched.Open());
        string untouchedContent = untouchedReader.ReadToEnd();
        Assert.Equal(
            SampleClasses.Knight,
            untouchedContent);
    }

    [Fact]
    public void LooseEdit_SaveAsCopy_IsByteStableApartFromEdits()
    {
        var (file, form) = OpenLoose(SampleClasses.DroneFile, SampleClasses.Drone);
        var speedField = form.Field("speed");
        speedField.Value = "1.10";
        form.Commit();

        string target = Path.Combine(_dir, "cave_drone_edited.mbch");
        new SaveService().SaveLooseAsCopy(file, target);

        var editedDoc = FaParser.Parse(File.ReadAllText(target));
        Assert.Equal("1.10", GetClassValue(editedDoc, "speed"));

        var originalDoc = FaParser.Parse(SampleClasses.Drone);
        int differing = originalDoc.Tokens
            .Zip(editedDoc.Tokens, FaDocument.DeepEquals)
            .Count(equal => !equal);
        Assert.Equal(1, differing);
    }

    [Fact]
    public void FormEdit_QuotedWeaponName_PreservesQuotes()
    {
        var (file, form) = OpenLoose(SampleClasses.DroneFile, SampleClasses.Drone);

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
        var (file, form) = OpenLoose("unquoted.mbch",
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"quote_test\"\r\n" +
            "\tspecial1\t\tEAS_HI_FLAME\r\n" +
            "}\r\n");

        var special1 = form.Field("special1");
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
        var (file, form) = OpenLoose("duplicate_blocks.mbch",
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

    [Theory]
    [InlineData("New Blaster")]
    [InlineData("Blaster}")]
    public void FormEdit_NewStringThatWouldNotStayOneToken_IsQuoted(string value)
    {
        var (file, form) = OpenLoose("new_string.mbch",
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"blocktest\"\r\n" +
            "}\r\n" +
            "WeaponInfo0\r\n" +
            "{\r\n" +
            "\tWeaponToReplace\t\tWP_MELEE\r\n" +
            "}\r\n");

        var weaponList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var weaponName = Assert.Single(weaponList.Instances).Fields.Single(f => f.Key == "WeaponName");
        Assert.Equal(string.Empty, weaponName.Value);
        weaponName.Value = value;
        form.Commit();

        Assert.False(weaponName.HasError);
        var token = file.Document.FindBlock("WeaponInfo0")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("WeaponName", StringComparison.OrdinalIgnoreCase));
        Assert.True(token.IsValueQuoted);
        Assert.Equal(value, token.Value);
        Assert.Contains($"\"{value}\"", file.Document.Serialize());
    }

    [Fact]
    public void FormEdit_WeaponNameWithDoubleQuote_IsRejectedWithoutMutatingFile()
    {
        var (file, form) = OpenLoose(SampleClasses.DroneFile, SampleClasses.Drone);

        var weaponList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var weaponName = Assert.Single(weaponList.Instances).Fields.Single(f => f.Key == "WeaponName");
        weaponName.Value = "Sharp \"Claws\"";
        form.Commit();

        Assert.True(weaponName.HasError);
        Assert.Contains("double quote", weaponName.Error);
        Assert.Contains("double quote", form.Error);
        Assert.False(file.HasPendingEdits);
        Assert.Equal(SampleClasses.Drone, Encoding.UTF8.GetString(file.ToBytes()));

        var token = file.Document.FindBlock("WeaponInfo0")!.Children.OfType<FaKeyValueToken>()
            .Single(t => t.Key.Equals("WeaponName", StringComparison.OrdinalIgnoreCase));
        Assert.True(token.IsValueQuoted);
        Assert.Equal("Claws", token.Value);
    }

    [Fact]
    public void BlockList_AddAndRemoveInstance()
    {
        var document = FaParser.Parse(SampleClasses.Drone);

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

    private const string MbchWithWeaponInfo =
        "//test\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\"blocktest\"\r\n" +
        "\tweapons\t\tWP_MELEE\r\n" +
        "}\r\n" +
        "WeaponInfo0\r\n" +
        "{\r\n" +
        "\tWeaponToReplace\t\tWP_MELEE\r\n" +
        "\tclipSize\t\t5\r\n" +
        "}\r\n";

    [Fact]
    public void DeprecatedWeaponAnimations_AreKnownAndKept()
    {
        const string old = "\tidleanim   dc15_ready // old\r\n\tfiringAnim\t\tNOT_AN_ANIM\r\n\tOverchargeEffect\t\"a/b\"\r\n";
        var (file, form) = OpenLoose("oldanims.mbch",
            MbchWithWeaponInfo.Replace("\tclipSize", old + "\tclipSize"));
        var fields = form.BlockLists.Single(b => b.BlockName == "WeaponInfo").Instances.Single().Fields;
        Assert.Equal("dc15_ready", fields.Single(f => f.Key == "idleAnim").Value);

        var templates = TestApp.Templates();
        var issues = FileDiagnosticsService.Scan(
            file.Document, templates.FindForExtension(".mbch")!, templates.Enums.ForGame(GameKind.MB2));
        Assert.DoesNotContain(issues, i => i.Key is "idleanim" or "firingAnim");
        Assert.Contains(issues, i => i.Key == "OverchargeEffect"); // never a real key

        fields.Single(f => f.Key == "clipSize").Value = "9";
        form.Commit();
        Assert.Contains(old, file.CurrentText);
        Assert.Contains("clipSize\t\t9", file.CurrentText);
    }

    [Fact]
    public void CharacterCount_UpdatesAfterCommit()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText(SampleClasses.DroneFile, SampleClasses.Drone));

        var form = vm.BuildForm(profile.Files.Single())!;
        string before = form.CharacterCount;
        var nameField = form.Field("name");
        nameField.Value = "cave_drone_with_a_much_longer_name";
        form.Commit();

        string expected = $"{MbchValidator.ByteCount(profile.Files.Single().CurrentText)}/{MbchValidator.MbchCharacterLimit} bytes";
        Assert.NotEqual(before, form.CharacterCount);
        Assert.Equal(expected, form.CharacterCount);
    }

    [Fact]
    public void BlockListFieldError_SurfacesInFormError()
    {
        string loosePath = Path.Combine(_dir, "blocktest.mbch");
        File.WriteAllText(loosePath, MbchWithWeaponInfo);

        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(loosePath);

        var form = vm.BuildForm(profile.Files.Single())!;
        var blockList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var instance = Assert.Single(blockList.Instances);
        var clipSize = instance.Fields.Single(f => f.Key == "clipSize");
        clipSize.Value = "not-a-number";
        form.Commit();

        Assert.Contains("Clip Size", form.Error);
        Assert.Contains("not a valid integer", form.Error);
    }

    [Fact]
    public void FieldValidationError_PersistsAcrossRepeatedCommitsUntilFixed()
    {
        string loosePath = Path.Combine(_dir, "blocktest_repeat.mbch");
        File.WriteAllText(loosePath, MbchWithWeaponInfo);

        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(loosePath);
        var form = vm.BuildForm(profile.Files.Single())!;
        var clipSize = form.BlockLists.Single(b => b.BlockName == "WeaponInfo")
            .Instances.Single().Fields.Single(f => f.Key == "clipSize");

        clipSize.Value = "not-a-number";
        form.Commit(); // writes invalid value and reports the error
        form.Commit(); // original == Value; must not clear the error

        Assert.True(clipSize.HasError);
        Assert.Contains("not a valid integer", clipSize.Error);
        Assert.Contains("Clip Size", form.Error);
        Assert.Contains("not a valid integer", form.Error);

        clipSize.Value = "5";
        form.Commit();
        form.Commit();

        Assert.False(clipSize.HasError);
        Assert.DoesNotContain("Clip Size", form.Error);
    }
}
