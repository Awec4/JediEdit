using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class ShaderResolverTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private readonly GameProfile _profile = new(new ProfileSettings());
    private readonly FileService _files = new();

    public void Dispose() => _root.Delete(true);

    private GameFile Loose(string name, string text)
    {
        string path = Path.Combine(_root.FullName, name);
        File.WriteAllText(path, text, Encoding.UTF8);
        return Assert.Single(_files.LoadLooseFiles(_profile, [path]));
    }

    private GameFile Pack(string name, string path, string text, params string[] images)
    {
        string archive = Path.Combine(_root.FullName, name);
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            foreach (string image in images) zip.CreateEntry(image);
            using var stream = zip.CreateEntry(path).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }
        return Assert.Single(_files.LoadPk3(_profile, archive).TextFiles);
    }

    private async Task<MainViewModel> Open()
    {
        var vm = new MainViewModel(TestPaths.RepoRoot);
        vm.SetActiveProfile(_profile);
        await vm.RebuildRowsAsync();
        return vm;
    }

    [Fact]
    public async Task MaterialNamesCompeteAcrossPathsUsingProfilePriority()
    {
        var first = Loose("first.shader", "Gfx/hero { }\n");
        Assert.Null(_profile.Shaders.Resolve(first.EntryPath));
        Assert.Same(first, _profile.Shaders.Resolve(@"gfx\HERO")?.File);
        var later = Loose("another.shader", "gfx/hero { }\n");
        Assert.Same(later, _profile.Shaders.Resolve("gfx/hero")?.File);
        var high = Pack("z.pk3", "shaders/a.shader", "gfx/HERO { }\n");
        Pack("a.pk3", "shaders/z.shader", "gfx/hero { }\n");
        Assert.Same(high, _profile.Shaders.Resolve("gfx/hero")?.File);
        var dl = Pack("DL_a.pk3", "shaders/win.shader", "gfx/hero { }\n");
        Loose("last.shader", "gfx/hero { }\n");
        Assert.Same(dl, _profile.Shaders.Resolve("gfx/hero")?.File);
        Assert.Single(_profile.Shaders.Names);

        var vm = await Open();
        Assert.Equal(6, vm.Rows.Count);
        Assert.Same(dl, vm.Rows.Single(r => r.Entry.IsDuplicateWinner).Entry.File);
        var shadow = vm.Rows.Single(r => r.Entry.File == first);
        Assert.True(shadow.IsShadowed);
        Assert.Equal("!", shadow.DiagnosticsBadge);
        await vm.TrySelectRowAsync(shadow);
        var issue = Assert.Single(vm.DiagnosticIssues);
        Assert.Contains("DL_a.pk3", issue.Message);
        Assert.Contains("shaders/win.shader", issue.Message);
        Assert.Equal(DiagnosticFixKind.None, issue.FixKind);
        Assert.All(_profile.Files, f => Assert.False(f.HasPendingEdits));
    }

    [Theory]
    [InlineData("")]
    [InlineData("gfx/new { }\n")]
    public async Task ReplacedFilesDoNotContributeOmittedMaterials(string replacement)
    {
        _root.CreateSubdirectory("shaders");
        Loose("shaders/all.shader", "gfx/loose { }\n");
        var old = Pack("a.pk3", "shaders/all.shader", "gfx/old { }\ngfx/other { }\n");
        var current = Pack("z.pk3", "SHADERS/All.SHADER", replacement);
        var fallback = Loose("extra.shader", "gfx/other { }\n");
        Assert.Null(_profile.Shaders.Resolve("gfx/old"));
        Assert.Null(_profile.Shaders.Resolve("gfx/loose"));
        Assert.Same(fallback, _profile.Shaders.Resolve("gfx/other")?.File);
        if (replacement.Length > 0) Assert.Same(current, _profile.Shaders.Resolve("gfx/new")?.File);
        var vm = await Open();
        Assert.All(vm.Rows.Where(r => r.Entry.File == old), r => Assert.True(r.IsShadowed));
        Assert.True(vm.Rows.Single(r => r.Entry.File == current).Entry.IsDuplicateWinner);
    }

    [Fact]
    public void ShaderSuggestionsIncludeEffectiveMaterialsAndDirectImagePaths()
    {
        Pack("base.pk3", "shaders/items.shader", "gfx/hidden { }", "gfx/icon.png");
        var file = Pack("z.pk3", "shaders/items.shader", "GFX/mark { }");
        var assets = _profile.Assets;
        IReadOnlyList<string> Suggestions() => new RefFieldViewModel(
            new FieldTemplate { Field = "mark", Type = "shaderRef", RefKind = "shader" },
            "", assets, true, () => { }).Suggestions;
        Assert.Equal(new[] { "gfx/icon.png", "GFX/mark" }, Suggestions());
        file.ReplaceDocument(file.ParseText("gfx/new { }"));
        Assert.Equal(new[] { "gfx/icon.png", "gfx/new" }, Suggestions());
        Assert.Null(new GameProfile(new ProfileSettings()).Shaders.Resolve("gfx/new"));
    }

    [Fact]
    public async Task DuplicateBlocksRawRenameAndRevertKeepTheExactSelection()
    {
        var file = Loose("edit.shader", "gfx/base { }\ngfx/base { { map missing } }\n");
        var vm = await Open();
        Assert.Equal(0, _profile.Shaders.Resolve("gfx/base")?.BlockIndex);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.IsShadowed));
        Assert.Equal(2, vm.DiagnosticIssues.Count);
        vm.ApplyEditorText("gfx/base { }\ngfx/new { { map $whiteimage } }\n");
        Assert.Equal("gfx/new", vm.SelectedRow!.DisplayName);
        Assert.Equal(1, _profile.Shaders.Resolve("gfx/new")?.BlockIndex);
        Assert.Empty(vm.DiagnosticIssues);
        Assert.All(vm.Rows, r => Assert.Equal(1, r.Entry.DuplicateCount));
        vm.RevertAllUnsavedChanges();
        Assert.Null(_profile.Shaders.Resolve("gfx/new"));
        Assert.True(vm.SelectedRow!.IsShadowed);
        Assert.Equal(2, vm.DiagnosticIssues.Count);
        Assert.Equal(file.RawBytes, file.ToBytes());
    }

    [Fact]
    public async Task LooseImageFallbackAndReloadClearBadges()
    {
        Loose("test.shader", "gfx/mark { { map gfx/skin.tga } }");
        var vm = await Open();
        Assert.Equal("!", Assert.Single(vm.Rows).DiagnosticsBadge);
        var dir = _root.CreateSubdirectory("gfx");
        File.WriteAllBytes(Path.Combine(dir.FullName, "Skin.PNG"), []);
        await vm.RebuildRowsAsync();
        Assert.Empty(Assert.Single(vm.Rows).DiagnosticsBadge);
    }

    [CorpusFact]
    public async Task ArchivedMaterialRowsAndLookupAgreeWithoutRewritingFiles()
    {
        foreach (string path in Directory.EnumerateFiles(TestPaths.ExampleFiles, "*.pk3", SearchOption.AllDirectories))
        {
            using var archive = ZipFile.OpenRead(path);
            foreach (var entry in archive.Entries)
            {
                _profile.Assets.AddFromArchiveEntry(entry.FullName, path);
                if (!entry.Name.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)) continue;
                using var input = entry.Open();
                using var bytes = new MemoryStream();
                input.CopyTo(bytes);
                _profile.AddFile(new GameFile(bytes.ToArray(), entry.FullName, path, null, 0));
            }
        }
        if (_profile.Files.Count == 0) return;
        var vm = await Open();
        var active = vm.Rows.Where(r => !r.IsShadowed && r.Entry.BlockPath != null).ToList();
        Assert.Equal(active.Count, _profile.Shaders.Names.Count());
        foreach (var row in active)
            Assert.Same(row.Entry, _profile.Shaders.Resolve(row.Entry.BlockPath!));
        foreach (var file in _profile.Files)
        {
            Assert.False(file.HasPendingEdits);
            Assert.True(file.RawBytes.AsSpan().SequenceEqual(file.ToBytes()), file.EntryPath);
        }
    }

    [Fact]
    public async Task ProbeImageSourcesWithoutDecodingAndRefreshAfterEdits()
    {
        const string text = """
            gfx/test
            {
                qer_editorimage gfx/editor
                { map "gfx/BASE.tga" }
                { clampMap gfx/missing }
                { animMap 5 gfx/base "gfx/absent frame" gfx/end.png }
                { map $lightmap }
                { map $whiteimage }
            }
            """;
        var file = Pack("images.pk3", "shaders/test.shader", text, "gfx/base.JPG", "gfx/end.png");
        var vm = await Open();
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.Equal(3, vm.DiagnosticIssues.Count);
        Assert.Contains(vm.DiagnosticIssues, i => i.Message.Contains("gfx/editor"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Location.Contains("Stage 2") && i.Message.Contains("gfx/missing"));
        Assert.Contains(vm.DiagnosticIssues, i => i.Location.Contains("Stage 3 / Frame 2") && i.Message.Contains("gfx/absent frame"));
        Assert.All(vm.DiagnosticIssues, i => Assert.Equal(DiagnosticSeverity.Warning, i.Severity));
        Assert.Equal(file.RawBytes, file.ToBytes());
        Assert.False(file.HasPendingEdits);

        var form = vm.Form!;
        form.Blocks[1].Fields.Single(f => f.Key == "clampMap").Value = "gfx/base";
        form.Commit();
        Assert.Equal(2, vm.DiagnosticIssues.Count);
        Assert.Contains("clampMap gfx/base", _profile.Shaders.Resolve("gfx/test")!.ResolveBlock()!.RawText);
        vm.ApplyEditorText("gfx/test { { map ../bad } }\n");
        Assert.Contains("../bad", Assert.Single(vm.DiagnosticIssues).Message);
        vm.ApplyEditorText("gfx/test { { map gfx/base } }\n");
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Equal("", vm.SelectedRow!.DiagnosticsBadge);
    }
}
