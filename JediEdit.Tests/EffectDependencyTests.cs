using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Missing assets and cycles behind synthetic effects, and going to what an effect names.</summary>
public sealed class EffectDependencyTests : TempFolderTests
{
    private readonly MainViewModel _vm = TestApp.CreateViewModel();
    private GameProfile _profile = null!;

    private string Write(string path, string text = "")
    {
        string full = Path.Combine(_dir, "base", path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
        return full;
    }

    private string Effect(string name, params string[] lines) =>
        Write($"effects/{name}.efx", $"FxRunner\n{{\n{string.Concat(lines.Select(l => $"\t{l}\n"))}}}\n");

    private async Task Open(params string[] paths)
    {
        _profile = new GameProfile(new ProfileSettings { Name = "t" });
        _vm.SetActiveProfile(_profile);
        new FileService().LoadLooseFiles(_profile, paths);
        await _vm.RebuildRowsAsync();
    }

    private EntryRowViewModel Row(string name) => _vm.Rows.Single(r => Path.GetFileName(r.Entry.File.EntryPath) == name);

    private async Task<string[]> Issues(string name)
    {
        await _vm.TrySelectRowAsync(Row(name + ".efx"));
        return _vm.DiagnosticIssues.Select(i => $"{i.Location}: {i.Message}").ToArray();
    }

    [Fact]
    public async Task DirectMissingAssetsNameTheirPrimitive()
    {
        await Open(Effect("a", "shader gfx/none", "models\n[\nmodels/none.md3\n]", "sound sound/none.wav", "playfx x/none", "shader $whiteimage"));
        Assert.Equal(
        [
            "FxRunner 1 / shader: Missing shader 'gfx/none'.", "FxRunner 1 / models: Missing model 'models/none.md3'.",
            "FxRunner 1 / sound: Missing sound 'sound/none.wav'.", "FxRunner 1 / playfx: Missing effect 'x/none'."
        ], await Issues("a"));
        Assert.Equal("!", Row("a.efx").DiagnosticsBadge);
    }

    [Fact]
    public async Task AvailableAssetsAndSpellingsAreClean()
    {
        Write("gfx/image.tga");
        Write("models/m.md3");
        Write("sound/s.mp3");
        await Open(
            Effect("a", "shader gfx/image", "shader gfx/image.jpg", "shader gfx/MATERIAL", "model models/m.md3", "sound sound/s.wav",
                "playfx sub/b", "deathfx effects/sub/b.efx", "impactfx SUB\\b"),
            Effect("sub/b"), Write("shaders/x.shader", "gfx/material\n{\n\tcull none\n}\n"));
        Assert.Empty(await Issues("a"));
    }

    [Fact]
    public async Task NestedProblemsShowTheFullPath()
    {
        await Open(Effect("a", "playfx b", "deathfx b"), Effect("b", "playfx c"), Effect("c", "shader gfx/none", "playfx gone"));
        Assert.Equal(
        [
            "FxRunner 1 / playfx: Missing effect 'gone' in a nested effect: a → b → c → gone",
            "FxRunner 1 / playfx: Missing shader 'gfx/none' in a nested effect: a → b → c → gfx/none"
        ], (await Issues("a")).Order());
        Assert.Single(await Issues("b"), i => i.Contains("b → c → gone"));
    }

    [Fact]
    public async Task CyclesShowTheFullPath()
    {
        await Open(Effect("root", "playfx a"), Effect("a", "playfx b"), Effect("b", "deathfx a"), Effect("self", "emitfx self"));
        Assert.Contains("This effect starts itself again and may never end: a → b → a", Assert.Single(await Issues("a")));
        Assert.Contains("A nested effect starts itself again and may never end: root → a → b → a", Assert.Single(await Issues("root")));
        Assert.Contains("self → self", Assert.Single(await Issues("self")));
    }

    [Fact]
    public async Task EditingANestedEffectOrMaterialRefreshesTheEffectsThatUseIt()
    {
        string shader = Write("shaders/x.shader", "gfx/one\n{\n}\n");
        await Open(Effect("a", "playfx b"), Effect("b", "shader gfx/one"), Effect("other", "shader gfx/none"), shader);
        Assert.Equal("", Row("a.efx").DiagnosticsBadge);

        await _vm.TrySelectRowAsync(Row("b.efx"));
        _vm.ApplyEditorText("FxRunner\n{\n\tshader gfx/two\n}\n");
        Assert.Equal("!", Row("a.efx").DiagnosticsBadge);
        Assert.Contains("a → b → gfx/two", Assert.Single(await Issues("a")));

        await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.Extension == ".shader"));
        _vm.ApplyEditorText("gfx/two\n{\n}\n");
        Assert.Equal("", Row("a.efx").DiagnosticsBadge);
        Assert.Equal("", Row("b.efx").DiagnosticsBadge);
        Assert.Equal("!", Row("other.efx").DiagnosticsBadge);
    }

    [Fact]
    public async Task RevertingAllEditsRefreshesTheEffectsThatUseThem()
    {
        await Open(Effect("a", "playfx b"), Effect("b"));
        await _vm.TrySelectRowAsync(Row("b.efx"));
        _vm.ApplyEditorText("FxRunner\n{\n\tshader gfx/none\n}\n");
        Assert.Equal("!", Row("a.efx").DiagnosticsBadge);
        _vm.RevertAllUnsavedChanges();
        await _vm.RowChecks;
        Assert.Equal("", Row("b.efx").DiagnosticsBadge);
        Assert.Equal("", Row("a.efx").DiagnosticsBadge);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevertingAMaterialNameRefreshesTheEffectsThatUseIt(bool all)
    {
        await Open(Effect("a", "playfx b"), Effect("b", "shader gfx/one"), Write("shaders/x.shader", "gfx/one\n{\n}\n"));
        var row = _vm.Rows.Single(r => r.Extension == ".shader");
        await _vm.TrySelectRowAsync(row);
        _vm.ApplyEditorText("gfx/two\n{\n}\n");
        Assert.Equal("!", Row("a.efx").DiagnosticsBadge);
        if (all) _vm.RevertAllUnsavedChanges();
        else await _vm.ApplyComparisonRevertAsync(_vm.CompareChanges(row.Entry.File, TestContext.Current.CancellationToken));
        await _vm.RowChecks;
        Assert.Equal("", Row("a.efx").DiagnosticsBadge);
        Assert.Equal("", Row("b.efx").DiagnosticsBadge);
    }

    [Fact]
    public async Task APipeInANameIsNotASeparator()
    {
        await Open(Effect("a", "playfx \"x|y\"", "shaders\n[\n\"gfx/a|b\"\n]"));
        Assert.Equal(["FxRunner 1 / playfx: Missing effect 'x|y'.", "FxRunner 1 / shaders: Missing shader 'gfx/a|b'."],
            (await Issues("a")).Order());
        var form = Assert.IsType<EntryFormViewModel>(_vm.Form);
        var list = Assert.IsType<ListFieldViewModel>(form.Blocks[0].Fields.Single(f => f.FieldTemplate.Field == "playfx"));
        Assert.Equal(["x|y"], form.ReferencesIn(list).Select(r => r.Name));
        list.Add();
        list.Rows[1].Text = "z";
        Assert.Equal(["x|y", "z"], form.ReferencesIn(list).Select(r => r.Name));
        Assert.True(list.CanGoToReference);
    }

    [Fact]
    public async Task AnEffectOnDiskOutsideTheFileListStillCounts()
    {
        Effect("unloaded", "sound sound/none.wav");
        await Open(Effect("a", "playfx unloaded"));
        Assert.Contains("a → unloaded → sound/none.wav", Assert.Single(await Issues("a")));
    }

    [Fact]
    public async Task AMissingNameStaysEditableAndTheListOffersLoadedEffects()
    {
        await Open(Effect("a", "playfx gone", "playfx b"), Effect("b"));
        await _vm.TrySelectRowAsync(Row("a.efx"));
        var form = Assert.IsType<EntryFormViewModel>(_vm.Form);
        var list = Assert.IsType<ListFieldViewModel>(form.Blocks[0].Fields.Single(f => f.Key == "playfx"));
        Assert.True(list.IsReference);
        Assert.Equal(["a", "b"], list.Suggestions);
        Assert.Equal(["gone", "b"], form.ReferencesIn(list).Select(r => r.Name));
        list.Rows[0].Text = "still/gone";
        form.Commit();
        Assert.Contains("\tplayfx still/gone\n\tplayfx b\n", Row("a.efx").Entry.File.CurrentText);
        Assert.Contains("still/gone", Assert.Single(await Issues("a")));

        form = Assert.IsType<EntryFormViewModel>(_vm.Form);
        await form.GoToReferenceAsync(new AssetReference("effect", "b"));
        Assert.Equal("b.efx", Path.GetFileName(_vm.SelectedRow!.Entry.File.EntryPath));
    }

    [Fact]
    public async Task ListFieldsSuggestLoadedAssets()
    {
        string pk3 = Path.Combine(_dir, "a.pk3");
        using (var zip = System.IO.Compression.ZipFile.Open(pk3, System.IO.Compression.ZipArchiveMode.Create))
        {
            foreach (string name in new[] { "gfx/i.tga", "models/m.md3", "sound/s.wav" }) zip.CreateEntry(name);
            using var writer = new StreamWriter(zip.CreateEntry("effects/a.efx").Open());
            writer.Write("Particle\n{\n}\nEmitter\n{\n}\nSound\n{\n}\nFxRunner\n{\n}\n");
        }

        _profile = new GameProfile(new ProfileSettings { Name = "t" });
        _vm.SetActiveProfile(_profile);
        new FileService().LoadPk3(_profile, pk3);
        await _vm.RebuildRowsAsync();
        await _vm.TrySelectRowAsync(Row("a.efx"));
        var form = Assert.IsType<EntryFormViewModel>(_vm.Form);
        string[] Names(int block, string key) =>
            Assert.IsType<ListFieldViewModel>(form.Blocks[block].Fields.Single(f => f.Key == key)).Suggestions.ToArray();
        Assert.Equal(["gfx/i.tga"], Names(0, "shaders"));
        Assert.Equal(["models/m.md3"], Names(1, "models"));
        Assert.Equal(["sound/s.wav"], Names(2, "sounds"));
        Assert.Equal(["a"], Names(3, "playfx"));
    }
}
