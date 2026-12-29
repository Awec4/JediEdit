using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class EditorModelPreviewTests : TempFolderTests
{
    private const string Character = "WeaponInfo\r\n{\r\n NewWorldModel other.md3\r\n}\r\n" +
        "ClassInfo\r\n{\r\n name test\r\n MoDeL\t \"pilot\"\r\n sKiN   \"red\"  // keep\r\n" +
        " SKIN_2 blue\r\n Model_4 guard\r\n skin_4 gold\r\n}\r\n";

    [Fact]
    public async Task PendingFormAndRawValuesDriveAppearanceWithoutCommittingEitherEditor()
    {
        var main = TestApp.CreateViewModel();
        main.Open(WriteText("test.mbch", Character));
        await main.TrySelectRowAsync(Assert.Single(main.Rows));
        var file = main.SelectedRow!.Entry.File;
        var skin = main.Form!.Field("skin");
        var vm = main.ModelPreview;
        skin.Value = "green";
        vm.Active = true;
        Assert.Equal("models/players/pilot/model.glm", vm.Path);
        Assert.Equal("models/players/pilot/model_green.skin", vm.Skin);
        Assert.Contains(vm.Skin, vm.Skins);
        Assert.Equal(["Primary", "Variant 2", "Variant 4"], vm.Variants);
        vm.Variant = "Variant 2";
        Assert.Equal("models/players/pilot/model_blue.skin", vm.Skin);
        vm.Variant = "Variant 4";
        Assert.Equal("models/players/guard/model.glm", vm.Path);
        Assert.Equal("models/players/guard/model_gold.skin", vm.Skin);
        vm.Active = false;
        Assert.True(skin.IsDirty);
        Assert.Equal(Character, main.Editor.Text);
        skin.Value = "red";
        vm.Active = true;
        Assert.Equal("Variant 4", vm.Variant);
        vm.Variant = "Primary";
        Assert.Equal("models/players/pilot/model_red.skin", vm.Skin);
        vm.Active = false;
        main.Editor.Text = Character.Replace("pilot", "scout");
        vm.Active = true;
        Assert.Equal("models/players/scout/model.glm", vm.Path);
        vm.Active = false;
        await vm.Loading;
        Assert.Null(vm.Preview);
        Assert.Contains("scout", main.Editor.Text);
        Assert.False(file.HasPendingEdits);
        Assert.Equal(Encoding.ASCII.GetBytes(Character), file.ToBytes());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SkinEditsSurviveBrowsingSaveAndReopenAndFollowRevert(bool archive)
    {
        string source = Path.Combine(_dir, archive ? "source.pk3" : "test.mbch");
        string target = Path.Combine(_dir, archive ? "copy.pk3" : "copy.mbch");
        if (archive)
        {
            using var zip = ZipFile.Open(source, ZipArchiveMode.Create);
            using var stream = zip.CreateEntry("ext_data/mb2/character/test.mbch").Open();
            stream.Write(Encoding.ASCII.GetBytes(Character));
        }
        else File.WriteAllText(source, Character);

        static GameProfile Open(string path)
        {
            if (!path.EndsWith(".pk3")) return TestApp.LoadLoose(path);
            var profile = new GameProfile(new ProfileSettings());
            new FileService().LoadPk3(profile, path);
            return profile;
        }

        var main = TestApp.CreateViewModel();
        main.SetActiveProfile(Open(source));
        await main.TrySelectRowAsync(Assert.Single(main.Rows));
        var file = main.SelectedRow!.Entry.File;
        var vm = main.ModelPreview;
        vm.Active = true;
        var form = Assert.IsType<EntryFormViewModel>(main.Form);
        form.Field("skin").Value = "green";
        form.Commit();
        Assert.EndsWith("model_green.skin", vm.Skin);
        main.ApplyEditorText(main.Editor.Text!.Replace("green", "yellow"));
        Assert.EndsWith("model_yellow.skin", vm.Skin);
        vm.Skin = SkinResolver.Embedded;
        vm.Active = false;
        Assert.True(file.HasPendingEdits);
        var edited = Character.Replace("red", "yellow");
        Assert.Equal(edited, file.CurrentText);
        var saves = new SaveService();
        if (archive) saves.SaveToNewPk3(source, target, [file]);
        else saves.SaveLooseAsCopy(file, target);
        Assert.Equal(edited, Assert.Single(Open(target).Files).CurrentText);
        Assert.Equal(Character, Assert.Single(Open(source).Files).CurrentText);
        vm.Active = true;
        await main.ApplyComparisonRevertAsync(main.CompareChanges(file, TestContext.Current.CancellationToken));
        Assert.EndsWith("model_red.skin", vm.Skin);
        Assert.False(file.HasPendingEdits);
        vm.Active = false;
    }

    [Theory]
    [InlineData("test.sab", "hilt", "SaBeRmOdEl")]
    [InlineData("test.wpn", "", "WEAPONmodel")]
    public void NamedFieldWinsWithinSelectedBlock(string name, string key, string field)
    {
        var text = $"{key}\n{{\n {field} first.md3\n}}\n{key}\n{{\n other wrong.md3\n {field}\t  \"right.GLM\"\n}}\n";
        var file = new GameFile(Encoding.ASCII.GetBytes(text), name, null, null, 0);
        var vm = new ModelPreviewViewModel();
        vm.SetContext(new GameProfile(new ProfileSettings()), new GameEntry(file)
            { BlockIndex = 1, BlockPath = key.Length == 0 ? null : key });
        vm.Active = true;
        Assert.Equal("right.GLM", vm.Path);
        vm.Active = false;
        Assert.Equal(text, file.CurrentText);
        Assert.False(file.HasPendingEdits);
    }
}
