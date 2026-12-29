using System.IO.Compression;
using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed partial class McpTests
{
    [Fact]
    public void BundlePreviewAndExportFollowCyclesThroughWholeShaderFilesAndKeepRawBytes()
    {
        var root = Effect("root", "playfx child\nshader gfx/glow");
        var child = Effect("child", "playfx root\nshader gfx/glow\nsound sound/beep.wav");
        byte[] childBytes = [0xef, 0xbb, 0xbf, .. Encoding.UTF8.GetBytes(child.Text.Replace("\n", "\r\n"))];
        var shader = Shader("glow", "gfx/glow", "textures/glow");
        byte[] pixels = [9, 8, 7, 6];
        LoadArchive((root.Path, Encoding.UTF8.GetBytes(Effect("root", "sound sound/unwanted.wav").Text)),
            (child.Path, childBytes), (shader.Path, Encoding.UTF8.GetBytes(shader.Text)),
            ("Textures/GLOW.tga", pixels), ("sound/beep.mp3", [5]), ("unrelated.txt", [1]));
        var tools = Tools();
        const string name = "bundle.pk3";
        string target = Path.Combine(_dir, name);
        using var preview = JsonDocument.Parse(tools.Validate([root], name, includeDependencies: true));
        var rows = preview.RootElement.GetProperty("Bundle").EnumerateArray().ToArray();
        Assert.Equal(5, rows.Length);
        Assert.Equal(shader.Path, rows.Single(r => r.GetProperty("Path").GetString() == "Textures/GLOW.tga")
            .GetProperty("ReferencedBy").GetString());
        Assert.False(File.Exists(target));
        using var saved = JsonDocument.Parse(tools.Save(name, [root], includeDependencies: true,
            expectedBundleId: preview.RootElement.GetProperty("BundleId").GetString()));
        Assert.Equal(preview.RootElement.GetProperty("Bundle").ToString(), saved.RootElement.GetProperty("Bundle").ToString());
        Assert.Empty(Messages(saved.RootElement.ToString(), "Errors"));
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(5, archive.Entries.Count);
        Assert.Equal(Encoding.UTF8.GetBytes(root.Text), Bytes(archive, root.Path));
        Assert.Equal(childBytes, Bytes(archive, child.Path));
        Assert.Equal(pixels, Bytes(archive, "Textures/GLOW.tga"));
        Assert.Equal(new byte[] { 5 }, Bytes(archive, "sound/beep.mp3"));
        Assert.Null(archive.GetEntry("unrelated.txt"));
        Assert.Throws<ModelContextProtocol.McpException>(() => tools.Save(name, [root], true));
    }

    [Fact]
    public void BundleUsesLastDuplicateTextAndBinaryMembersInOneArchive()
    {
        var root = Effect("root", "playfx child");
        var first = Effect("child", "sound sound/old.wav");
        var last = Effect("child", "sound sound/new.wav");
        LoadArchive((root.Path, Encoding.UTF8.GetBytes(root.Text)),
            (first.Path, Encoding.UTF8.GetBytes(first.Text)), ("sound/new.wav", [3]),
            (last.Path, Encoding.UTF8.GetBytes(last.Text)), ("sound/old.wav", [1]), ("sound/new.wav", [2]));
        var tools = Tools();
        using var preview = JsonDocument.Parse(tools.Validate([root], "dup.pk3", includeDependencies: true));
        Assert.Empty(Messages(preview.RootElement.ToString(), "Errors"));
        var paths = preview.RootElement.GetProperty("Paths").EnumerateArray().Select(p => p.GetString()).ToArray();
        Assert.Contains("sound/new.wav", paths);
        Assert.DoesNotContain("sound/old.wav", paths);
        using var saved = JsonDocument.Parse(tools.Save("dup.pk3", [root], includeDependencies: true,
            expectedBundleId: preview.RootElement.GetProperty("BundleId").GetString()));
        Assert.Empty(Messages(saved.RootElement.ToString(), "Errors"));
        using var archive = ZipFile.OpenRead(Path.Combine(_dir, "dup.pk3"));
        Assert.Equal(3, archive.Entries.Count);
        Assert.Equal(Encoding.UTF8.GetBytes(last.Text), Bytes(archive, last.Path));
        Assert.Equal(new byte[] { 2 }, Bytes(archive, "sound/new.wav"));
        Assert.Null(archive.GetEntry("sound/old.wav"));
    }

    private static byte[] Bytes(ZipArchive archive, string path)
    {
        using var stream = archive.GetEntry(path)!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    [Fact]
    public void PreviewIdPreventsSilentChangesToDependenciesBetweenCheckAndSave()
    {
        string image = WriteText("base/textures/source.tga", "one");
        _profile.LoosePaths.Add(image);
        var tools = Tools();
        var shader = Shader("test", "gfx/test", "textures/source");
        using var preview = JsonDocument.Parse(tools.Validate([shader], includeDependencies: true));
        Assert.Equal(2, preview.RootElement.GetProperty("Bundle").GetArrayLength());
        File.WriteAllText(image, "two");
        var errors = Messages(tools.Save("changed.pk3", [shader], true,
            preview.RootElement.GetProperty("BundleId").GetString()), "Errors");
        Assert.Contains(errors, e => e.Contains("differs from the preview"));
        Assert.False(File.Exists(Path.Combine(_dir, "changed.pk3")));
    }

    [Fact]
    public void ProposedPathsMaskSavedCopiesAndUnresolvedReferencesAreReported()
    {
        var source = Effect("child", "sound sound/old.wav");
        LoadArchive((source.Path, Encoding.UTF8.GetBytes(source.Text)), ("sound/old.wav", [8]));
        var tools = Tools();
        var parent = Effect("parent", "playfx CHILD");
        var replacement = Effect("child", "shader gfx/unavailable");
        using var plan = JsonDocument.Parse(tools.Validate([parent, replacement], includeDependencies: true));
        Assert.Equal(2, plan.RootElement.GetProperty("Bundle").GetArrayLength());
        Assert.Contains("gfx/unavailable", plan.RootElement.GetProperty("Warnings").ToString());
        Assert.DoesNotContain("old.wav", plan.RootElement.ToString());
    }

    [Fact]
    public async Task DesktopPreviewPinsTheSelectedFileAndLooseDependenciesWithoutOverwritingThem()
    {
        var root = Effect("root", "playfx child");
        var child = Effect("child", "shader gfx/test");
        string source = WriteText("base/" + root.Path, root.Text);
        string nested = WriteText("base/" + child.Path, child.Text);
        string image = WriteText("base/gfx/test.tga", "original");
        string output = Path.Combine(_dir, "desktop.pk3");
        var vm = TestApp.CreateViewModel(pickSaveTarget: (_, _, _) => Task.FromResult<string?>(output));
        var profile = vm.Open(source, nested, image);
        var file = profile.Files.First(f => f.FileName == "root.efx");
        var plain = await vm.PreviewPackageAsync(file, PackageBundle.GamePath(file), false, TestContext.Current.CancellationToken);
        Assert.Single(plain.Members);
        var plan = await vm.PreviewPackageAsync(file, root.Path, true, TestContext.Current.CancellationToken);
        Assert.Equal(3, plan.Members.Count);
        Assert.False(File.Exists(output));
        File.WriteAllText(image, "different");
        await vm.ExportPackageAsync(plan);
        using var archive = ZipFile.OpenRead(output);
        Assert.Equal("original", Encoding.UTF8.GetString(Bytes(archive, "gfx/test.tga")));
        Assert.Equal("different", File.ReadAllText(image));
        Assert.Equal(root.Text, File.ReadAllText(source));
    }

    [Fact]
    public void ModelDependenciesIncludeSkeletonClipsDefaultSkinAndMappedTextures()
    {
        byte[] mesh = ModelFixtures.Glm("models/test/rig", ModelFixtures.Mesh("body", System.Numerics.Vector3.Zero));
        LoadArchive(("models/test/model.glm", mesh), ("models/test/rig.gla", [1, 2]),
            ("models/test/animation.cfg", Encoding.ASCII.GetBytes("idle 0 1 0 10\n")),
            ("models/test/model_default.skin", Encoding.ASCII.GetBytes("body,gfx/paint\n")),
            ("gfx/paint.png", [3]), ("textures/test.tga", [4]));
        using var result = JsonDocument.Parse(Tools().Validate(
            [Effect("show", "model models/test/model.glm")], includeDependencies: true));
        var paths = result.RootElement.GetProperty("Paths").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.Contains("models/test/rig.gla", paths);
        Assert.Contains("models/test/animation.cfg", paths);
        Assert.Contains("models/test/model_default.skin", paths);
        Assert.Contains("gfx/paint.png", paths);
        Assert.Contains("textures/test.tga", paths);
    }

    [Fact]
    public void MaterialsNamedWithAnImageExtensionIncludeTheirShaderFile()
    {
        byte[] mesh = ModelFixtures.Glm("models/test/rig", ModelFixtures.Mesh("body", System.Numerics.Vector3.Zero));
        var shader = Shader("paint", "gfx/paint", "gfx/glow");
        LoadArchive(("models/test/model.glm", mesh), ("models/test/rig.gla", [1]),
            ("models/test/model_default.skin", Encoding.ASCII.GetBytes("body,gfx/paint.tga\n")),
            (shader.Path, Encoding.UTF8.GetBytes(shader.Text)), ("gfx/paint.tga", [3]), ("gfx/glow.tga", [4]));
        using var result = JsonDocument.Parse(Tools().Validate(
            [Effect("show", "model models/test/model.glm")], includeDependencies: true));
        string paths = result.RootElement.GetProperty("Paths").ToString();
        Assert.Contains(shader.Path, paths);
        Assert.Contains("gfx/glow.tga", paths);
    }

    [Fact]
    public void LooseDependenciesKeepTheirGamePathBelowFoldersWithAssetNames()
    {
        var child = Effect("child", "shader gfx/hero");
        _profile.LoosePaths.Add(WriteText("models/MBII/" + child.Path, child.Text));
        _profile.LoosePaths.Add(WriteText("models/MBII/gfx/hero.tga", "pixels"));
        using var result = JsonDocument.Parse(Tools().Validate([Effect("root", "playfx child")], includeDependencies: true));
        Assert.Equal(["effects/root.efx", "effects/child.efx", "gfx/hero.tga"],
            result.RootElement.GetProperty("Paths").EnumerateArray().Select(p => p.GetString()));
    }

    [Theory]
    [InlineData("hero.mbch", "ext_data/mb2/character/hero.mbch")]
    [InlineData("a.mbtc", "ext_data/mb2/teamconfig/a.mbtc")]
    [InlineData("a.npc", "ext_data/npcs/a.npc")]
    [InlineData("a.vwp", "ext_data/vehicles/weapons/a.vwp")]
    [InlineData("a.scl", "ext_data/siege/classes/a.scl")]
    [InlineData("a.team", "ext_data/siege/teams/a.team")]
    [InlineData("a.siege", "maps/a.siege")]
    [InlineData("scripts/a.npc", "ext_data/npcs/a.npc")]
    [InlineData("models/MBII/ext_data/npcs/sub/a.npc", "ext_data/npcs/sub/a.npc")]
    [InlineData("models/MBII/models/players/x/animation.cfg", "models/players/x/animation.cfg")]
    [InlineData("models/MBII/gfx/hero.tga", "gfx/hero.tga")]
    [InlineData("models/MBII/scripts/a.cfg", "scripts/a.cfg")]
    [InlineData("notes.txt", "notes.txt")]
    [InlineData("MBII/scripts/ui/foo.txt", "scripts/ui/foo.txt")]
    [InlineData("mymod/scripts/ui/foo.txt", "scripts/ui/foo.txt")]
    [InlineData("models/MBII/models/players/x/gfx/a.cfg", "models/players/x/gfx/a.cfg")]
    public void LooseFilesGetTheFolderTheGameReads(string path, string expected)
    {
        string full = Path.Combine(_dir, path);
        Assert.Equal(expected, PackageBundle.GamePath(new GameFile([], Path.GetFileName(path), null, full, 0)));
    }

    [Fact]
    public void FoldersOfTheProfileShowWhereAGamePathStarts()
    {
        // Neither folder name tells that models/players is part of the game path.
        string path = Path.Combine(_dir, "mymod", "models", "players", "x", "gfx", "a.cfg");
        string mod = Path.Combine(_dir, "mymod");
        var file = new GameFile([], "a.cfg", null, path, 0);
        const string expected = "models/players/x/gfx/a.cfg";
        Assert.Equal(expected, PackageBundle.GamePath(file, new() { GameDirectory = mod }));
        Assert.Equal(expected, PackageBundle.GamePath(file, new() { Pk3Paths = [Path.Combine(mod, "a.pk3")] }));
    }

    [Fact]
    public void BareNamesOfLooseDependenciesKeepTheFolderOfTheFile()
    {
        _profile.LoosePaths.Add(WriteText("models/MBII/sound/beep.wav", "sound"));
        _profile.LoosePaths.Add(WriteText("models/MBII/gfx/hero.png", "pixels"));
        using var result = JsonDocument.Parse(Tools().Validate(
            [Effect("root", "sound beep.wav\nshader hero.png")], includeDependencies: true));
        Assert.Equal(["effects/root.efx", "gfx/hero.png", "sound/beep.wav"],
            result.RootElement.GetProperty("Paths").EnumerateArray().Select(p => p.GetString()).Order());
    }

    [Fact]
    public void ClipsNextToALooseSkeletonAreIncludedWithoutBeingLoaded()
    {
        WriteText("base/models/test/rig.gla", "rig");
        WriteText("base/models/test/animation.cfg", "idle 0 1 0 10\n");
        WriteText("base/models/test/other.cfg", "private");
        string model = Path.Combine(_dir, "base", "models", "test", "model.glm");
        File.WriteAllBytes(model, ModelFixtures.Glm("models/test/rig",
            ModelFixtures.Mesh("body", System.Numerics.Vector3.Zero)));
        _profile.LoosePaths.Add(model);
        using var result = JsonDocument.Parse(Tools().Validate(
            [Effect("show", "model models/test/model.glm\nsound models/test/other.cfg")], includeDependencies: true));
        string paths = result.RootElement.GetProperty("Paths").ToString();
        Assert.Contains("models/test/rig.gla", paths);
        Assert.Contains("models/test/animation.cfg", paths);
        Assert.DoesNotContain("other.cfg", paths);
    }

    [Fact]
    public void BundleIdCoversTheFilenameBecauseItRanksShaders()
    {
        var tools = Tools();
        McpAsset[] assets = [Shader("new", "gfx/shared", "$whiteimage")];
        string Id(string name) => JsonDocument.Parse(tools.Validate(assets, name, true))
            .RootElement.GetProperty("BundleId").GetString()!;
        string id = Id("a.pk3");
        Assert.NotEqual(id, Id("zz_z.pk3"));
        Assert.Contains(Messages(tools.Save("zz_z.pk3", assets, true, id), "Errors"), e => e.Contains("differs from the preview"));
        Assert.False(File.Exists(Path.Combine(_dir, "zz_z.pk3")));
        Assert.Empty(Messages(tools.Save("a.pk3", assets, true, id), "Errors"));
    }

    [Fact]
    public void LooseImagesAreReadWhenBundlingSoTheyAreNeverStale()
    {
        string image = WriteText("base/textures/source.tga", "one");
        _profile.LoosePaths.Add(image);
        var tools = Tools();
        var shader = Shader("test", "gfx/test", "textures/source");
        tools.Validate([shader], includeDependencies: true);
        File.WriteAllText(image, "newer");
        tools.Save("fresh.pk3", [shader], true);
        using var archive = ZipFile.OpenRead(Path.Combine(_dir, "fresh.pk3"));
        Assert.Equal("newer", Encoding.UTF8.GetString(Bytes(archive, "textures/source.tga")));
    }

    [Fact]
    public void LooseTextChangedAfterLoadingIsRefusedInsteadOfBundledStale()
    {
        var child = Effect("child", "playfx root");
        string path = WriteText("base/" + child.Path, child.Text);
        _profile.LoosePaths.Add(path);
        var tools = Tools();
        var root = Effect("root", "playfx child");
        using var before = JsonDocument.Parse(tools.Validate([root], includeDependencies: true));
        Assert.Equal(2, before.RootElement.GetProperty("Bundle").GetArrayLength());
        File.WriteAllText(path, Effect("child", "sound sound/new.wav").Text);
        var error = Assert.Throws<ModelContextProtocol.McpException>(() => tools.Save("stale.pk3", [root], true));
        Assert.Contains("File changed", error.Message);
        Assert.False(File.Exists(Path.Combine(_dir, "stale.pk3")));
    }

    [Fact]
    public async Task CancelledPreviewStopsBeforeFollowingDependencies()
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("base/effects/a.efx", Effect("a", "playfx b").Text)).Files.Single();
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            vm.PreviewPackageAsync(file, "effects/a.efx", true, source.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            vm.PreviewPackageAsync(file, "../a.efx", true, source.Token));
        Assert.Throws<OperationCanceledException>(() => PackageBundle.Plan(new GameProfile(_profile),
            TestApp.Templates(), [file], true, source.Token));
        Assert.Throws<OperationCanceledException>(() => PackageBundle.Plan(new GameProfile(_profile),
            TestApp.Templates(), [file], false, source.Token));
    }

    [Fact]
    public void ConcurrentFirstUseOfADocumentGivesEveryThreadTheSameInstance()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("a\n{\n b c\n}\n", 2000)));
        for (int round = 0; round < 20; round++)
        {
            var file = new GameFile(bytes, "a.npc", null, null, 0);
            var seen = new JediEdit.Models.Fa.FaDocument[4];
            using var start = new Barrier(seen.Length);
            var threads = Enumerable.Range(0, seen.Length).Select(i => new Thread(() =>
            {
                start.SignalAndWait();
                seen[i] = file.Document;
            })).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
            Assert.All(seen, document => Assert.Same(file.Document, document));
        }
    }

    [Fact]
    public void TemplateLinksReachNestedSaberEffectsAndAllSoundSetMembers()
    {
        var saber = "spark\n{\n blockEffect effects/flash\n}\n";
        LoadArchive(("ext_data/sabers/spark.sab", Encoding.UTF8.GetBytes(saber)),
            ("effects/flash.efx", Encoding.UTF8.GetBytes(Effect("flash", "sound voice").Text)),
            ("sound/chars/voice/one.wav", [1]), ("sound/chars/voice/misc/two.mp3", [2]));
        var npc = new McpAsset("ext_data/npcs/unit.npc", "unit\n{\n saber spark\n}\n");
        using var response = JsonDocument.Parse(Tools().Validate([npc], includeDependencies: true));
        string paths = response.RootElement.GetProperty("Paths").ToString();
        Assert.Contains("spark.sab", paths);
        Assert.Contains("flash.efx", paths);
        Assert.Contains("one.wav", paths);
        Assert.Contains("two.mp3", paths);
    }

    [Fact]
    public void BundleIncludesSwglPickupAndDoesNotCopyArbitraryFileTypes()
    {
        _profile.Kind = GameKind.SWGL;
        LoadArchive(("ext_data/item.itm", Encoding.UTF8.GetBytes("{\n itemname ITM_NEW\n classname x\n type IT_WEAPON\n tag weapon_x\n}\n")),
            ("models/private.txt", [1]));
        var weapon = new McpAsset("ext_data/new.wpn", "{\n weaponclass weapon_X\n}\n");
        using var response = JsonDocument.Parse(Tools().Validate([weapon, Effect("a", "model models/private.txt")], includeDependencies: true));
        string paths = response.RootElement.GetProperty("Paths").ToString();
        Assert.Contains("item.itm", paths);
        Assert.DoesNotContain("private.txt", paths);
    }
}
