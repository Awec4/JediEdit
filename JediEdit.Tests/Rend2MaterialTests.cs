using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class Rend2MaterialTests : TempFolderTests
{
    private const string Original = "gfx/a { { map gfx/one } }\ngfx/b { { map $whiteimage } }\ngfx/c { { map $whiteimage } }\n";
    private const string Replacement = "gfx/a { { map $whiteimage\n normalMap gfx/n } { map $whiteimage\n glow } }\n" +
        "gfx/B { { map  $whiteimage // same\n } }\ngfx/new { { map $whiteimage } }\n";

    private readonly GameProfile _profile = new(new ProfileSettings());

    private void Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name + ".pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (entry, data) in entries)
            {
                using var stream = zip.CreateEntry(entry).Open();
                stream.Write(data);
            }
        }
        new FileService().LoadPk3(_profile, path);
    }

    private GameFile Pack(string name, string path, string text)
    {
        Pack(name, (path, Encoding.UTF8.GetBytes(text)));
        return _profile.Files[^1];
    }

    private GameEntry? Rend2(string name) => _profile.Shaders.Resolve(name, GameRenderer.Rend2);
    private GameEntry? Classic(string name) => _profile.Shaders.Resolve(name);

    private async Task<MainViewModel> Open()
    {
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.RebuildRowsAsync();
        return vm;
    }

    private static EntryRowViewModel Row(MainViewModel vm, GameFile file, string? name = null) =>
        vm.Rows.Single(r => r.Entry.File == file && r.Entry.BlockPath == name);

    private static async Task<List<DiagnosticIssue>> Notes(MainViewModel vm, EntryRowViewModel row)
    {
        await vm.TrySelectRowAsync(row);
        return vm.DiagnosticIssues.Where(i => i.Location.EndsWith("/ Rend2")).ToList();
    }

    [Fact]
    public async Task ReplacementInAnotherArchiveHidesTheWholeFileInRend2Only()
    {
        var shader = Pack("z", "shaders/test.shader", Original);
        // A lower-priority archive still supplies the .mtr, because each extension is ranked separately.
        var material = Pack("a", "Shaders/Test.MTR", Replacement);

        Assert.All(["gfx/a", "gfx/b", "gfx/c"], name => Assert.Same(shader, Classic(name)!.File));
        Assert.Same(shader, _profile.Shaders.Resolve("gfx/a", GameRenderer.Vulkan)!.File);
        Assert.Null(Classic("gfx/new"));
        Assert.All(["gfx/a", "gfx/b", "gfx/new"], name => Assert.Same(material, Rend2(name)!.File));
        Assert.Null(Rend2("gfx/c"));
        Assert.DoesNotContain("gfx/new", _profile.Shaders.Names);

        var vm = await Open();
        Assert.Equal(6, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.False(r.IsShadowed || r.HasDuplicates));

        var changed = await Notes(vm, Row(vm, material, "gfx/a"));
        Assert.Contains("stage 1 changed, 1 stage added", changed[0].Message);
        Assert.Contains("omits 1 material: gfx/c.", changed[1].Message);
        Assert.Equal("gfx/c", changed[1].Related!.BlockPath);
        Assert.Contains("same content", (await Notes(vm, Row(vm, material, "gfx/B")))[0].Message);
        Assert.Contains("Only Rend2", (await Notes(vm, Row(vm, material, "gfx/new")))[0].Message);

        var hidden = Assert.Single(await Notes(vm, Row(vm, shader, "gfx/a")));
        Assert.Equal(DiagnosticSeverity.Information, hidden.Severity);
        Assert.Contains("Shaders/Test.MTR", hidden.Message);
        Assert.Equal("!", Row(vm, shader, "gfx/c").DiagnosticsBadge);
        var omitted = Assert.Single(await Notes(vm, Row(vm, shader, "gfx/c")));
        Assert.Equal(DiagnosticSeverity.Warning, omitted.Severity);

        await vm.OpenRelatedEntryAsync(changed[1]);
        Assert.Equal("gfx/c", vm.SelectedRow!.Entry.BlockPath);
        await vm.OpenRelatedEntryAsync(hidden);
        Assert.Same(material, vm.SelectedRow!.Entry.File);
        Assert.All(_profile.Files, f => Assert.False(f.HasPendingEdits));
        Assert.All(_profile.Files, f => Assert.Equal(f.RawBytes, f.ToBytes()));
    }

    [Fact]
    public async Task EmptyFilesFallBackAndCommentsAloneReplaceEverything()
    {
        var shader = Pack("s", "shaders/test.shader", Original);
        Pack("a", "shaders/test.mtr", Replacement);
        // The empty winner hides the other .mtr, and Rend2 then falls back to the .shader file.
        var empty = Pack("b", "shaders/test.mtr", "");
        Assert.Same(shader, Rend2("gfx/a")!.File);
        Assert.Null(Rend2("gfx/new"));

        var vm = await Open();
        Assert.Contains("is empty", Assert.Single(await Notes(vm, Row(vm, empty))).Message);
        Assert.Empty(await Notes(vm, Row(vm, shader, "gfx/b")));

        await vm.TrySelectRowAsync(Row(vm, empty));
        vm.ApplyEditorText("// nothing here\n");
        Assert.Null(Rend2("gfx/a"));
        Assert.Contains("omits 3 materials: gfx/a, gfx/b, gfx/c.",
            Assert.Single(await Notes(vm, Row(vm, empty))).Message);
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(await Notes(vm, Row(vm, shader, "gfx/b"))).Severity);
        vm.RevertAllUnsavedChanges();
        Assert.Same(shader, Rend2("gfx/a")!.File);
        Assert.Empty(await Notes(vm, Row(vm, shader, "gfx/b")));
    }

    [Fact]
    public async Task OrphanIsEditableButNamesTheMissingShaderFile()
    {
        var orphan = Pack("a", "shaders/only.mtr", Replacement);
        Assert.Null(Rend2("gfx/a"));
        Assert.Null(Classic("gfx/a"));
        var vm = await Open();
        var issue = Assert.Single(await Notes(vm, Row(vm, orphan, "gfx/a")));
        Assert.Equal(DiagnosticSeverity.Warning, issue.Severity);
        Assert.Contains("Expected shaders/only.shader.", issue.Message);
        Assert.True(vm.Editor.IsEnabled);
        Assert.NotNull(vm.Form);

        // Loading the counterpart is enough to use the file.
        Pack("b", "shaders/only.shader", "");
        await vm.RebuildRowsAsync();
        Assert.Same(orphan, Rend2("gfx/a")!.File);
        Assert.Contains("Only Rend2", Assert.Single(await Notes(vm, Row(vm, orphan, "gfx/a"))).Message);
    }

    [Fact]
    public async Task LooseShadersFolderPairsWithArchives()
    {
        var shader = Pack("s", "shaders/test.shader", Original);
        new FileService().LoadLooseFiles(_profile, [WriteText("shaders/test.mtr", Replacement)]);
        Assert.Equal("shaders/test.mtr", _profile.Files[^1].EntryPath);
        Assert.Same(_profile.Files[^1], Rend2("gfx/a")!.File);
        Assert.Same(shader, Classic("gfx/a")!.File);

        // References lead to the file every renderer starts from.
        var vm = await Open();
        await vm.OpenReferenceAsync(new("shader", "gfx/a"));
        Assert.Same(shader, vm.SelectedRow!.Entry.File);
    }

    [Fact]
    public async Task StageEditsUpdateTheComparisonOnBothSides()
    {
        var shader = Pack("s", "shaders/test.shader", "gfx/a { { map $whiteimage } }\n");
        var material = Pack("m", "shaders/test.mtr", "gfx/a { { map $whiteimage } }\n");
        var vm = await Open();
        Assert.Contains("same content", Assert.Single(await Notes(vm, Row(vm, material, "gfx/a"))).Message);

        // A form edit keeps the rows. A raw edit also rebuilds the index behind them.
        await vm.TrySelectRowAsync(Row(vm, shader, "gfx/a"));
        vm.Form!.Blocks[0].Fields.Single(f => f.Key == "blendFunc").Value = "add";
        vm.Form.Commit();
        Assert.Contains("stage 1 changed", Assert.Single(await Notes(vm, Row(vm, material, "gfx/a"))).Message);
        Assert.Contains("stage 1 changed", Assert.Single(await Notes(vm, Row(vm, shader, "gfx/a"))).Message);
        vm.ApplyEditorText("gfx/a { cull none\n { map $whiteimage } }\n");
        Assert.Contains("global properties changed", Assert.Single(await Notes(vm, Row(vm, material, "gfx/a"))).Message);
        Assert.False(material.HasPendingEdits);
        Assert.True(shader.HasPendingEdits);
    }

    [Fact]
    public async Task StageEditOnlyComparesTheEditedMaterialAndItsCounterpart()
    {
        var shader = Pack("s", "shaders/test.shader", Original);
        var material = Pack("m", "shaders/test.mtr", Original);
        var vm = await Open();
        await vm.TrySelectRowAsync(Row(vm, material, "gfx/b"));
        var siblings = vm.Rows.Where(r => r.Entry.BlockPath != "gfx/b")
            .Select(r => (r.Entry, r.Entry.RendererNotes)).ToList();
        Assert.All(siblings, pair => Assert.NotEmpty(pair.RendererNotes));

        vm.Form!.Blocks[0].Fields.Single(f => f.Key == "blendFunc").Value = "add";
        vm.Form.Commit();

        Assert.All(siblings, pair => Assert.Same(pair.RendererNotes, pair.Entry.RendererNotes));
        foreach (var file in new[] { shader, material })
            Assert.Contains("stage 1 changed", Assert.Single(await Notes(vm, Row(vm, file, "gfx/b"))).Message);
    }

    [Fact]
    public async Task CompetingDefinitionsAreRankedAmongTheFilesRend2Reads()
    {
        var first = Pack("a", "shaders/one.shader", "gfx/x { }\n");
        Pack("b", "shaders/two.shader", "gfx/y { }\n");
        var material = Pack("c", "shaders/two.mtr", "gfx/x { cull none }\ngfx/x { }\n");
        Assert.Same(first, Classic("gfx/x")!.File);
        Assert.Same(material, Rend2("gfx/x")!.File);
        Assert.Equal(0, Rend2("gfx/x")!.BlockIndex);

        var vm = await Open();
        var rows = vm.Rows.Where(r => r.Entry.File == material).ToList();
        Assert.True(rows[0].IsWinner && rows[1].IsShadowed);
        Assert.False(Row(vm, first, "gfx/x").IsShadowed || Row(vm, first, "gfx/x").HasDuplicates);
        await vm.TrySelectRowAsync(rows[0]);
        vm.DuplicatesActive = true;
        Assert.Equal(2, vm.DuplicateItems.Count);
        Assert.Contains(vm.DuplicateItems, i => i.Row.Entry.File == first);
    }

    [Fact]
    public async Task PreviewStartsWithTheSelectionAndSwitchesToTheOtherDefinition()
    {
        var shader = Pack("s", "shaders/test.shader", Original);
        var material = Pack("m", "shaders/test.mtr", Replacement);
        var vm = await Open();
        await vm.TrySelectRowAsync(Row(vm, shader, "gfx/a"));
        var preview = vm.OpenPreview()!.Material!.Value;
        Assert.Equal(GameRenderer.Classic, preview.OwnTarget);
        Assert.Same(preview.Material, preview.For(GameRenderer.Vulkan).Material);
        var rend2 = preview.For(GameRenderer.Rend2);
        Assert.False(rend2.IsSelected);
        Assert.Equal(2, rend2.Material.Passes.Count);
        Assert.Contains("shaders/test.mtr", rend2.Source);
        Assert.Contains(rend2.Material.Diagnostics, d => d.Contains("normalMap"));

        await vm.TrySelectRowAsync(Row(vm, shader, "gfx/c"));
        preview = vm.OpenPreview()!.Material!.Value;
        Assert.True(preview.Rend2.IsSelected);
        Assert.Contains("Rend2 has no definition", preview.Rend2.Note);

        await vm.TrySelectRowAsync(Row(vm, material, "gfx/a"));
        preview = vm.OpenPreview()!.Material!.Value;
        Assert.Equal(GameRenderer.Rend2, preview.OwnTarget);
        Assert.True(preview.Rend2.IsSelected);
        Assert.Equal("gfx/one", Assert.Single(preview.Classic.Material.Passes).Path);
        await vm.TrySelectRowAsync(Row(vm, material, "gfx/new"));
        Assert.Contains("Classic and Vulkan have no definition", vm.OpenPreview()!.Material!.Value.Classic.Note);
        Assert.All(_profile.Files, f => Assert.False(f.HasPendingEdits));
    }

    [Fact]
    public async Task ModelTargetChangesMaterialsWithoutReloadingTheMesh()
    {
        Pack("m", ("hilt.md3", Md3ReaderTests.Fixture()), ("hilt.skin", "part_0,gfx/a.tga\npart_1,gfx/c\n"u8.ToArray()),
            ("shaders/test.shader", Encoding.UTF8.GetBytes(Original)),
            ("shaders/test.mtr", Encoding.UTF8.GetBytes(Replacement)));
        var vm = new ModelPreviewViewModel();
        vm.SetContext(_profile, null);
        vm.Path = "hilt.md3";
        vm.Active = true;
        await vm.Loading;
        var classic = vm.Preview!;
        Assert.Contains("gfx/one", classic.Warnings);

        vm.Target = GameRenderer.Rend2;
        await vm.Loading;
        var rend2 = vm.Preview!;
        Assert.True(classic.Vertices.Equals(rend2.Vertices));
        Assert.Equal(2, rend2.Batches.ToArray().Max(b => b.Material.Passes.Length));
        Assert.DoesNotContain("gfx/one", rend2.Warnings);
        Assert.Contains("omits it", rend2.Warnings);
        Assert.Contains("gfx/a from shaders/test.mtr", vm.Status);

        vm.Target = GameRenderer.Classic;
        await vm.Loading;
        Assert.Equal(classic.Warnings, vm.Preview!.Warnings);
        Assert.DoesNotContain("test.mtr", vm.Status);
    }
}
