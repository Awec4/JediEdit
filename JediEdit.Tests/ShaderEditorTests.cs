using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class ShaderEditorTests : TempFolderTests
{
    private const string Other = "gfx/other { { map untouched } }\r\n";
    private const string First = "\t{ // base\r\n\t\tmap gfx/base\r\n\t\tcustomKey 01 // unknown\r\n\t}\r\n";
    private const string Gap = "\t// between passes\r\n";
    private const string Second = "\t{\r\n\t\tmap gfx/glow\r\n\t\ttcmod scroll 1  2\r\n\t\tTcMod rotate 40 // keep\r\n\t\tglow\r\n\t}\r\n";
    private const string Header = Other + "gfx/test\r\n{\r\n\tCuLL\tback // global\r\n";
    private const string Text = Header + First + Gap + Second + "}\r\n";
    private readonly GameProfile _profile = new(new ProfileSettings());
    private readonly MainViewModel _vm = TestApp.CreateViewModel();
    private GameFile File => Assert.Single(_profile.Files);
    private EntryFormViewModel Form => Assert.IsType<EntryFormViewModel>(_vm.Form);
    private FormBlockViewModel Stage => Assert.IsType<FormBlockViewModel>(Form.SelectedTab);

    private async Task Open(string text = Text, bool archive = false, string extension = ".shader")
    {
        _vm.SetActiveProfile(_profile);
        if (archive)
        {
            string source = Path.Combine(_dir, "input.pk3");
            using (var zip = ZipFile.Open(source, ZipArchiveMode.Create))
            using (var entry = zip.CreateEntry("shaders/input" + extension).Open())
                entry.Write(Encoding.UTF8.GetBytes(text));
            new FileService().LoadPk3(_profile, source);
        }
        else
        {
            string path = Path.Combine(_dir, "input" + extension);
            System.IO.File.WriteAllText(path, text, Encoding.UTF8);
            new FileService().LoadLooseFiles(_profile, [path]);
        }
        await _vm.RebuildRowsAsync();
        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.DisplayName == "gfx/test"));
    }

    [Fact]
    public async Task PartialPreviewAndAuthoredGlowEditsPreserveUnsupportedShaderText()
    {
        var original = Text.Replace(First, First.Replace("map gfx/base", "map gfx/base\r\n\t\tsurfaceSprites vertical 1 2 3 128"))
            .Replace("CuLL", "deformVertexes  autoSprite // keep\r\n\tCuLL");
        await Open(original);
        Form.SelectedTab = Form.Blocks[1];
        var preview = _vm.OpenPreview()!.Material!.Value;
        var pass = Assert.Single(preview.Material.Passes);
        Assert.Equal(preview.Stage, pass.Stage);
        Assert.True(pass.Glow);
        Assert.Contains(preview.Material.Diagnostics, d => d.Contains("surfaceSprites"));
        Assert.Equal(File.RawBytes, File.ToBytes());
        Assert.False(File.HasPendingEdits);
        Assert.IsType<BoolFieldViewModel>(Stage.Fields.Single(f => f.Key == "glow")).Checked = false;
        Assert.False(Assert.Single(_vm.OpenPreview()!.Material!.Value.Material.Passes).Glow);
        Assert.Equal(original.Replace("\t\tglow\r\n", ""), _vm.Editor.Text);
    }

    [Fact]
    public async Task PreviewUsesTheSelectedStageAndCapturesPendingEditsOnlyOnRefresh()
    {
        await Open();
        Form.SelectedTab = Form.Blocks[1];
        var preview = _vm.OpenPreview()!.Material!.Value;
        Assert.Equal(2, preview.Stage);
        Assert.Same(_profile.Textures, preview.Textures);
        Assert.Equal("gfx/test", preview.Material.Name);
        Assert.False(File.HasPendingEdits);
        Stage.Fields.Single(f => f.Key == "map").Value = "gfx/new";
        var refreshed = _vm.OpenPreview()!.Material!.Value;
        Assert.Equal("gfx/glow", preview.Material.Passes[1].Path);
        Assert.Equal("gfx/new", refreshed.Material.Passes[1].Path);
        Assert.Contains("map gfx/new", _vm.Editor.Text);
    }

    [Fact]
    public async Task PreviewOfShadowedMaterialUsesItsOwnDefinition()
    {
        await Open();
        _vm.ApplyEditorText(Text.Replace("gfx/other", "gfx/test"));
        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.Entry.IsShadowed));
        var preview = _vm.OpenPreview()!.Material!.Value;
        Assert.Equal("gfx/base", preview.Material.Passes[0].Path);
        _vm.ApplyEditorText("gfx/test { { animMap 2 first second } }");
        Assert.Equal("second", _vm.OpenPreview()!.Material!.Value.Material.Passes[0].Animation!.Paths[1]);
        _vm.ApplyEditorText("gfx/test { { animMap invalid } }");
        var content = _vm.OpenPreview()!;
        Assert.Null(content.Material);
        Assert.Contains("clampMap", content.Message);
    }

    [Fact]
    public async Task BrowsingMaterialsAndStageBoundariesDoesNotWrite()
    {
        await Open();
        Assert.Equal(2, _vm.Rows.Count);
        Assert.Equal("2", _vm.SelectedRow!.GridValues["Stages"]);
        Assert.Equal("back", _vm.SelectedRow.GridValues["cull"]);
        Assert.True(Form.ShowStages);
        Form.SelectedTab = Form.Blocks[0];
        Assert.False(Form.CanMoveStageUp);
        Form.MoveStageUp();
        Form.SelectedTab = Form.Blocks[1];
        Assert.False(Form.CanMoveStageDown);
        Form.MoveStageDown();
        Form.Commit();
        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.DisplayName == "gfx/other"));
        Assert.Single(Form.Blocks);
        Assert.False(File.HasPendingEdits);
        Assert.Equal(File.RawBytes, File.ToBytes());
    }

    [Fact]
    public async Task GlobalAndRepeatedEditsRoundTripThroughRaw()
    {
        await Open();
        var global = Form.Sections.Single().Fields;
        global.Single(f => f.Key == "cull").Value = "none";
        global.Single(f => f.Key == "surfaceparm").Value = "trans";
        global.Last(f => f.Key == "surfaceparm").Value = "nonsolid";
        var fields = Form.Blocks[1].Fields;
        fields.Where(f => f.Key == "tcMod").ElementAt(1).Value = "scale 3  4";
        fields.Last(f => f.Key == "tcMod").Value = "rotate 10";
        fields.Single(f => f.Key == "blendFunc").Value = "GL_ONE GL_ONE";
        Assert.IsType<BoolFieldViewModel>(fields.Single(f => f.Key == "glow")).Checked = false;
        Assert.IsType<BoolFieldViewModel>(fields.Single(f => f.Key == "depthWrite")).Checked = true;
        Form.Commit();
        Form.Commit();
        Assert.Equal(File.CurrentText, _vm.Editor.Text);
        Assert.Equal("none", _vm.SelectedRow!.GridValues["cull"]);
        Assert.Contains("CuLL\tnone // global\r\n\tsurfaceparm trans\r\n\tsurfaceparm nonsolid\r\n", File.CurrentText);
        Assert.Contains("TcMod scale 3  4 // keep", File.CurrentText);
        Assert.Contains("blendFunc GL_ONE GL_ONE\r\n", File.CurrentText);
        Assert.Contains("\t\tdepthWrite\r\n", File.CurrentText);
        Assert.DoesNotContain("\t\tglow\r\n", File.CurrentText);
        Assert.Contains(First, File.CurrentText);
        _vm.Editor.Text = File.CurrentText.Replace("rotate 10", "rotate 17")
            .Replace("map untouched }", "map untouched } { map extra }");
        _vm.ApplyEditorText(_vm.Editor.Text);
        Assert.Equal("2", _vm.Rows.Single(r => r.DisplayName == "gfx/other").GridValues["Stages"]);
        Assert.Equal(new[] { "scroll 1  2", "scale 3  4", "rotate 17", "" },
            Form.Blocks[1].Fields.Where(f => f.Key == "tcMod").Select(f => f.Value));
    }

    [Fact]
    public async Task ClearingOneDirectiveOnlyRemovesOneLineAcrossCommits()
    {
        // The last cull line is the one in effect, so clearing removes that one.
        await Open(Text.Replace("// global\r\n", "// global\r\n\tcull front\r\n"));
        Form.Sections.Single().Fields.Single(f => f.Key == "cull").Value = "";
        Form.Commit();
        Form.Commit();
        Assert.Equal(Text, File.CurrentText);
    }

    [Theory]
    [InlineData(false, ".shader")]
    [InlineData(true, ".shader")]
    [InlineData(false, ".mtr")]
    [InlineData(true, ".MTR")]
    public async Task StageOperationsPreserveUnknownDataAndSaveIndependently(bool archive, string extension)
    {
        await Open(archive: archive, extension: extension);
        Form.SelectedTab = Form.Blocks.First();
        Stage.Fields.Single(f => f.Key == "map").Value = "gfx/pending";
        Form.DuplicateStage();
        Assert.Equal("Stage 2", Stage.Title);
        Assert.Equal("gfx/pending", Stage.Fields.Single(f => f.Key == "map").Value);
        Stage.Fields.Single(f => f.Key == "map").Value = "gfx/copy";
        Form.MoveStageDown();
        Assert.Equal("Stage 3", Stage.Title);
        Assert.Equal("3", _vm.SelectedRow!.GridValues["Stages"]);
        Form.MoveStageUp();
        Form.RemoveStage();
        Assert.Equal(Text.Replace("gfx/base", "gfx/pending"), File.CurrentText);
        Form.MoveStageUp();
        string expected = Header + Second + Gap + First.Replace("gfx/base", "gfx/pending") + "}\r\n";
        Assert.Equal(expected, _vm.Editor.Text);
        var reopened = new GameProfile(new ProfileSettings());
        var save = new SaveService();
        if (archive)
        {
            string target = Path.Combine(_dir, "out.pk3");
            save.SaveToNewPk3(File.SourcePk3Path!, target, [File]);
            new FileService().LoadPk3(reopened, target);
        }
        else
        {
            string target = Path.Combine(_dir, "out" + extension);
            save.SaveLooseAsCopy(File, target);
            new FileService().LoadLooseFiles(reopened, [target]);
        }
        Assert.Equal(expected, Assert.Single(reopened.Files).CurrentText);
        Assert.Equal(File.ToBytes(), reopened.Files.Single().ToBytes());
    }

    [Fact]
    public async Task AddFirstStageAndRemoveLast()
    {
        await Open("gfx/test\n{\n}\n");
        Form.AddStage();
        Assert.Equal("Stage 1", Stage.Title);
        Assert.Equal("gfx/test\n{\n\t{\n\t\tmap $whiteimage\n\t}\n}\n", File.CurrentText);
        Form.RemoveStage();
        Assert.Empty(Form.Blocks);
        Assert.Same(Form.Sections.Single(), Form.SelectedTab);
        Assert.Equal("gfx/test\n{\n}\n", File.CurrentText);
    }

    [Fact]
    public async Task InvalidArgumentsPreventStructuralRebuild()
    {
        await Open();
        Form.SelectedTab = Form.Blocks.First();
        Stage.Fields.Single(f => f.Key == "map").Value = "invalid }";
        Form.DuplicateStage();
        Assert.NotEmpty(Form.Error);
        Assert.Equal(Text, File.CurrentText);
        Assert.False(File.HasPendingEdits);
    }
}
