using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetCategoryTests : TempFolderTests
{
    private static AssetCategoryDefinition Models => TemplateService.Default.Value.Categories.Find("model")!;
    private static AssetCategoryDefinition Shaders => TemplateService.Default.Value.Categories.Find("shader")!;
    private static AssetCategoryDefinition Effects => TemplateService.Default.Value.Categories.Find("effect")!;

    [Fact]
    public void VehicleAndWeaponReferencesOverrideFoldersAndRefreshAfterEdits()
    {
        var profile = new GameProfile(new ProfileSettings());
        var vehicle = new GameFile("ship\n{\n model Scout\n}\n"u8.ToArray(), "ship.veh", null, null, 0);
        profile.AddFile(vehicle);
        var categories = profile.Assets.Categories;
        Assert.Equal(Models.Require("vehicle"), categories.Model(@"Models\Players\SCOUT\model.glm"));
        Assert.Equal(Models.Require("vehicle"), categories.Model("scout", folder: true));
        Assert.Equal(Shaders.Require("vehicle"), categories.Shader("models/players/scout/body"));
        Assert.Equal(Models.Require("player"), categories.Model("models/players/scout2/model.glm"));
        Assert.Equal(Models.Require("props"), categories.Model("models/map_objects/toy.md3"));
        Assert.Same(categories, profile.Assets.Categories);

        profile.AddFile(new GameFile("hilt\n{\n saberModel models/map_objects/toy.md3\n}\n"u8.ToArray(), "toy.sab", null, null, 0));
        Assert.Equal(Models.Require("weapon"), profile.Assets.Categories.Model("models/map_objects/toy.md3"));
        Assert.Equal(Shaders.Require("vehicle"), profile.Assets.Categories.Shader("models/players/scout/body"));
        vehicle.ReplaceDocument(vehicle.ParseText("ship\n{\n model pilot\n}\n"));
        Assert.Equal(Shaders.Require("player"), profile.Assets.Categories.Shader("models/players/scout/helmet"));
        Assert.Equal(Models.Require("player"), profile.Assets.Categories.Model("scout", folder: true));
        Assert.Equal(Models.Require("vehicle"), profile.Assets.Categories.Model("pilot", folder: true));
    }

    [Fact]
    public void EffectRolesOverlapAndIgnoreMisleadingSubstrings()
    {
        var weapon = new GameFile("gun\n{\n impactFX Effects/Bolt/Explosion.efx\n muzzleFX bolt/flash\n shotFX bolt/flash\n}\n"u8.ToArray(),
            "gun.vwp", null, null, 0);
        var categories = new AssetCategories([weapon]);
        Assert.Equal(Effects.Require("impact") | Effects.Require("explosion"), categories.Effect(@"bolt\explosion"));
        Assert.Equal(Effects.Require("shot") | Effects.Require("muzzle"), categories.Effect("effects/Bolt/flash.EFX"));
        Assert.Equal(Effects.Require("muzzle"), categories.Effect("blaster/altmuzzle_flash"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("blaster/shot02y"));
        Assert.Equal(Effects.Require("impact"), categories.Effect("blaster/wall_impact"));
        Assert.Equal(Effects.Require("smoke"), categories.Effect("shotgun/muzzle_smoke"));
        Assert.Equal(Effects.Require("gore"), categories.Effect("gore/shotspurt_red"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("shotgun/muzzle_charge"));
    }

    [Fact]
    public void SharedModelAndMaterialFoldersHaveBrowsableCategories()
    {
        var categories = new AssetCategories([]);
        foreach (var (folder, tag) in new[]
        {
            ("objects", "props"), ("city_props", "props"), ("flags", "props"),
            ("ammo", "items"), ("items", "items"), ("chunks", "effects"),
            ("effects", "effects"), ("weaphits", "effects"), ("items_extra", "misc")
        })
        {
            Assert.Equal(Models.Require(tag), categories.Model($"models/{folder}/mesh.md3"));
            Assert.Equal(Shaders.Require(tag), categories.Shader($"models/{folder}/skin"));
            Assert.Contains(Models.Options, c => c.Id == tag);
            Assert.Contains(Shaders.Options, c => c.Id == tag);
        }
        Assert.Equal(Models.Require("props"), categories.Model("maps/models/prop/mesh.md3"));
        Assert.Equal(Shaders.Require("ui"), categories.Shader("models/fa_icons/class/icon.jpg"));
        Assert.Equal(Shaders.Require("ui"), categories.Shader("forcecircle2"));
        Assert.Equal(Shaders.Require("misc"), categories.Shader("forcecircle_extra"));
        Assert.Equal(Shaders.Require("textures"), categories.Shader(@"MAPS\Outpost\dm_0001.tga"));
        Assert.Equal(Shaders.Require("textures"), categories.Shader("rmg_fog_snow_night"));
        Assert.Equal(Shaders.Require("level"), categories.Shader("levelshots_sav/outpost.jpg"));
        Assert.Equal(Shaders.Require("effects"), categories.Shader("outpost/gfx/effects/flame"));
        Assert.Equal(Shaders.Require("graphics"), categories.Shader("outpost/gfx/misc/lens"));
        Assert.Equal(Shaders.Require("player"), categories.Shader("models/players/test/gfx/effects/visor"));
    }

    [Fact]
    public void LoadedMapAndWeaponSiblingsDisambiguateGenericNames()
    {
        var assets = new AssetIndex();
        Assert.Equal(Models.Require("misc"), assets.Categories.Model("models/outpost/barrel.md3"));
        Assert.Equal(Effects.Require("misc"), assets.Categories.Effect("rifle/rings"));
        assets.Add(AssetKind.Map, "mp_duel_Outpost");
        assets.Add(AssetKind.Effect, "RIFLE/muzzle_flash");
        assets.Add(AssetKind.Image, "maps/night_version/lm_0000.tga");
        var categories = assets.Categories;
        Assert.Equal(Models.Require("props"), categories.Model("models/outpost/barrel.md3"));
        Assert.Equal(Shaders.Require("props"), categories.Shader("models/custom_outpost/barrel"));
        Assert.Equal(Shaders.Require("textures"), categories.Shader("mp_duel_outpost/0123456789ABCDEF0123456789ABCDEF"));
        Assert.Equal(Shaders.Require("textures"), categories.Shader("night_version/0123456789ABCDEF0123456789ABCDEF"));
        Assert.Equal(Shaders.Require("misc"), categories.Shader("unrelated/0123456789ABCDEF0123456789ABCDEF"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("rifle/rings"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("effects/rifle/line_cap.efx"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("other/rings"));
    }

    [Fact]
    public void MapPackCluesRequireTheWinningModelAndCompanionFilesToShareAnArchive()
    {
        var assets = new AssetIndex();
        const string pack = "map.pk3";
        const string part = "models/scenery_abc/statue/guard_head.md3";
        const string skin = "models/scenery_abc/statue/head.jpg";
        const string bottle = "models/market/bottle3.md3";
        const string pillar = "models/hangar2city/pillar.md3";
        foreach (var name in new[] { part, bottle, pillar, "models/unrelated/other.md3", "models/hangar2city/actor.glm" })
            assets.AddFromArchiveEntry(name, pack);
        Assert.Equal(Models.Require("misc"), assets.Categories.Model(pillar));
        assets.AddFromArchiveEntry("maps/mp_abc.bsp", pack);
        assets.AddFromArchiveEntry("maps/mp_hangar.bsp", pack);
        Assert.Equal(Models.Require("props"), assets.Categories.Model(pillar));
        Assert.Equal(Models.Require("misc"), assets.Categories.Model("models/hangar2city/actor.glm"));
        Assert.Equal(Models.Require("misc"), assets.Categories.Model("models/unrelated/other.md3"));
        Assert.Equal(Models.Require("misc"), assets.Categories.Model(part));
        assets.AddFromArchiveEntry(skin, pack);
        Assert.Equal(Models.Require("props"), assets.Categories.Model(part));
        Assert.Equal(Shaders.Require("props"), assets.Categories.Shader(skin));
        assets.AddFromArchiveEntry("models/market/bottle.skin", "a.pk3");
        Assert.Equal(Models.Require("misc"), assets.Categories.Model(bottle));
        assets.AddFromArchiveEntry("models/market/bottle.skin", pack);
        Assert.Equal(Models.Require("props"), assets.Categories.Model(bottle));
        assets.AddFromArchiveEntry(skin, "z.pk3");
        Assert.Equal(Shaders.Require("misc"), assets.Categories.Shader(skin));
        Assert.Equal(Models.Require("misc"), assets.Categories.Model(part));
    }

    [Fact]
    public void AmbiguousMaterialNamesUseStageImagesWithoutOverridingKnownPaths()
    {
        var profile = new GameProfile(new ProfileSettings());
        var shader = new GameFile("""
            plain
            {
                {
                    map $whiteimage
                }
            }
            reflection
            {
                {
                    clampMap GFX/Misc/ripple
                }
            }
            grate
            {
                {
                    map textures/lab/grate.tga
                }
                {
                    map $lightmap
                }
            }
            mixed
            {
                {
                    map textures/lab/grate
                }
                {
                    map models/players/pilot/visor
                }
            }
            textures/known
            {
                {
                    map gfx/effects/glow
                }
            }
            """u8.ToArray(), "shaders/custom.shader", null, null, 0);
        profile.AddFile(shader);
        var categories = profile.Assets.Categories;
        Assert.Equal(Shaders.Require("graphics"), categories.Shader("plain"));
        Assert.Equal(Shaders.Require("graphics"), categories.Shader("reflection"));
        Assert.Equal(Shaders.Require("textures"), categories.Shader("grate"));
        Assert.Equal(Shaders.Require("misc"), categories.Shader("mixed"));
        Assert.Equal(Shaders.Require("textures"), categories.Shader("textures/known"));
        Assert.False(shader.HasPendingEdits);
        shader.ReplaceDocument(shader.ParseText("grate\n{\n {\n map gfx/effects/spark\n }\n}\n"));
        Assert.Equal(Shaders.Require("effects"), profile.Assets.Categories.Shader("grate"));
    }

    [Fact]
    public void RootPcxNeedsACorrespondingTerrainMaterial()
    {
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(new GameFile("textures/outpost/terrain_0\n{\n}\n"u8.ToArray(), "scripts/map.shader", null, null, 0));
        var categories = profile.Assets.Categories;
        Assert.Equal(Shaders.Require("textures"), categories.Shader("OUTPOST.PCX"));
        Assert.Equal(Shaders.Require("misc"), categories.Shader("outpost.png"));
        Assert.Equal(Shaders.Require("misc"), categories.Shader("other.pcx"));
        Assert.Equal(Shaders.Require("misc"), categories.Shader("custom/outpost.pcx"));
    }

    [Fact]
    public void EffectFamiliesRecognizeVariantsWithoutTreatingElectricalBoltsAsShots()
    {
        var categories = new AssetCategories([]);
        Assert.Equal(Effects.Require("environmental"), categories.Effect("env/regulator_bolt"));
        Assert.Equal(Effects.Require("environmental"), categories.Effect("canyon/waterfall_mist"));
        Assert.Equal(Effects.Require("jetpack"), categories.Effect("jetpack_r/thrust"));
        Assert.Equal(Effects.Require("beams"), categories.Effect("tripmine/laser"));
        Assert.Equal(Effects.Require("debris"), categories.Effect("materials/gravel_large"));
        Assert.Equal(Effects.Require("gore"), categories.Effect("blood/spat_med"));
        Assert.Equal(Effects.Require("impact") | Effects.Require("saber"), categories.Effect("blade/hitperson_old"));
        Assert.Equal(Effects.Require("impact"), categories.Effect("bolt/bounce01c"));
        Assert.Equal(Effects.Require("impact"), categories.Effect("bolt/deflect_passthrough"));
        Assert.Equal(Effects.Require("explosion"), categories.Effect("mine/altdetonate"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("turret/shotnpc"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("other/white"));
    }

    private static GameFile EffectFile(string name, string text) =>
        new(System.Text.Encoding.UTF8.GetBytes(text), $"effects/{name}.efx", null, null, 0);

    [Fact]
    public void PrimitiveAndResourceHintsUseParsedFieldsAndKeepStrongRoles()
    {
        var categories = new AssetCategories([
            EffectFile("a", "Particle\n{\n shaders [\n gfx/effects/alpha_smoke.tga\n gfx/misc/sparkblue\n ]\n}\n"),
            EffectFile("b", "Sound\n{\n sound sound/weapons/explosions/big.wav\n}\n"),
            EffectFile("c", "Electricity\n{\n shader gfx/misc/blueline\n}\n"),
            EffectFile("d", "Cylinder\n{\n shader gfx/misc/shockwave\n}\n"),
            EffectFile("e", "CameraShake\n{\n}\nSound\n{\n sound boom.wav\n}\n"),
            EffectFile("f", "Particle\n{\n name explosion\n // shader gfx/fire2\n shader gfx/white\n}\n"),
            EffectFile("g", "Emitter\n{\n flags useModel usePhysics\n model models/ammo/round.md3\n}\n"),
            EffectFile("h", "Emitter\n{\n flags useModel\n bounce 0.25\n model models/ammo/round.md3\n}\n"),
            EffectFile("blaster/shot", "Particle\n{\n shader gfx/effects/alpha_smoke\n}\nCameraShake\n{\n}\n"),
            EffectFile("blaster/muzzle_charge", "Particle\n{\n shader gfx/effects/bluefrontflash\n}\n")
        ]);
        Assert.Equal(Effects.Require("smoke") | Effects.Require("debris"), categories.Effect("a"));
        Assert.Equal(Effects.Require("explosion"), categories.Effect("b"));
        Assert.Equal(Effects.Require("electric"), categories.Effect("c"));
        Assert.Equal(Effects.Require("shockwave"), categories.Effect("d"));
        Assert.Equal(Effects.Require("screen"), categories.Effect("e"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("f"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("g"));
        Assert.Equal(Effects.Require("debris"), categories.Effect("h"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("blaster/shot"));
        Assert.Equal(Effects.Require("charge"), categories.Effect("blaster/muzzle_charge"));
        foreach (var tag in new[] { "electric", "shockwave", "screen", "charge" })
            Assert.Contains(Effects.Options, option => option.Id == tag);
    }

    [Fact]
    public void VehicleAndSonicCluesRequireMatchingContext()
    {
        var vehicle = new GameFile("ship\n{\n model scout\n}\n"u8.ToArray(), "ship.veh", null, null, 0);
        var categories = new AssetCategories([
            vehicle,
            EffectFile("one", "Emitter\n{\n models [\n models/players/scout/shield.md3\n ]\n}\n"),
            EffectFile("two", "Emitter\n{\n model models/players/pilot/shield.md3\n}\n"),
            EffectFile("custom/sonic", "Particle\n{\n shader gfx/effects/gcircle\n}\n"),
            EffectFile("custom/other", "Particle\n{\n shader gfx/effects/gcircle\n}\n")
        ]);
        Assert.Equal(Effects.Require("vehicle"), categories.Effect("one"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("two"));
        Assert.Equal(Effects.Require("shockwave"), categories.Effect("custom/sonic"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("custom/other"));

        vehicle.ReplaceDocument(vehicle.ParseText("ship\n{\n model pilot\n}\n"));
        categories.RefreshEdits();
        Assert.Equal(Effects.Require("misc"), categories.Effect("one"));
        Assert.Equal(Effects.Require("vehicle"), categories.Effect("two"));
    }

    [Fact]
    public void DirectReferencesAreNormalizedAndDoNotPropagateThroughCycles()
    {
        var categories = new AssetCategories([
            new GameFile("ForceInfo\n{\n ConeEffect \"Effects/Custom/wave.EFX\"\n}\n"u8.ToArray(), "test.mbch", null, null, 0),
            EffectFile("custom/wave", "Electricity\n{\n}\n"),
            EffectFile("custom/shot", "FXRunner\n{\n playFX [\n effects\\custom\\A.efx\n ]\n}\nParticle\n{\n impactFX custom/b\n}\n"),
            EffectFile("custom/a", "FXRunner\n{\n playFX custom/c\n}\n"),
            EffectFile("custom/b", "Decal\n{\n shader gfx/test\n}\n"),
            EffectFile("custom/c", "FXRunner\n{\n playFX custom/a\n}\n")
        ]);
        Assert.Equal(Effects.Require("force") | Effects.Require("electric"), categories.Effect("custom/wave"));
        Assert.Equal(Effects.Require("misc"), categories.Effect("custom/c"));
        Assert.Equal(Effects.Require("shot"), categories.Effect("custom/a"));
        Assert.Equal(Effects.Require("impact"), categories.Effect("custom/b"));
    }

    [Fact]
    public void ContentFollowsWinningEffectAndEditsWithoutModifyingFiles()
    {
        var profile = new GameProfile(new ProfileSettings());
        var first = EffectFile("custom/unknown", "Electricity\n{\n}\n");
        var winner = EffectFile("custom/unknown", "Flash\n{\n}\n");
        profile.AddFile(first);
        profile.AddFile(winner);
        Assert.Equal(Effects.Require("screen"), profile.Assets.Categories.Effect("custom/unknown"));
        Assert.False(first.HasPendingEdits);
        Assert.False(winner.HasPendingEdits);
        winner.ReplaceDocument(winner.ParseText("Particle\n{\n shader gfx/effects/bubble\n}\n"));
        Assert.Equal(Effects.Require("environmental"), profile.Assets.Categories.Effect("custom/unknown"));
    }

    [Fact]
    public async Task GridRechecksActiveCategoryAfterRawEdits()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("custom.efx", "Electricity\n{\n}\n"));
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".efx");
        vm.SelectedCategory = vm.RowCategories!.Single(c => c.Id == "electric");
        Assert.True(await vm.OpenEntryAsync(Assert.Single(vm.Rows)));
        vm.ApplyEditorText("Flash\n{\n}\n");
        Assert.Empty(vm.Rows);
        vm.SelectedCategory = vm.RowCategories!.Single(c => c.Id == "screen");
        Assert.True(Assert.Single(vm.Rows).Entry.File.HasPendingEdits);
    }

    [Theory]
    [InlineData("modelRef", AssetKind.Model, "models/items/test.md3", "model")]
    [InlineData("effectRef", AssetKind.Effect, "bolt/shot", "effect")]
    public void ImpliedKindsSupplySuggestionsAndCategories(string type, AssetKind kind, string name, string category)
    {
        var assets = new AssetIndex();
        assets.Add(kind, name);
        var template = new FieldTemplate { Field = "asset", Type = type };
        var field = new RefFieldViewModel(template, "", assets, false, () => { });
        var list = new ListFieldViewModel(template, [], assets, () => { });
        Assert.Equal(name, Assert.Single(field.Suggestions));
        Assert.Equal(name, Assert.Single(list.Suggestions));
        Assert.Equal(category, field.CategorySource?.TypeId);
        Assert.Equal(category, list.CategorySource?.TypeId);
    }

    [Fact]
    public async Task ConcurrentCategoryReadersSeeCompletedAdditions()
    {
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(EffectFile("custom", "Flash\n{\n}\n"));
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readers = Enumerable.Range(0, 4).Select(async _ =>
        {
            await start.Task;
            for (int i = 0; i < 100; i++)
            {
                var snapshot = profile.Assets.Categories;
                Assert.Equal(Effects.Require("screen"), snapshot.Effect("custom"));
                Assert.Equal(Models.Require("player"), snapshot.Model("pilot", folder: true));
            }
        }).ToArray();
        start.SetResult();
        for (int i = 0; i < 100; i++)
        {
            profile.AddFile(EffectFile($"extra{i}", "Flash\n{\n}\n"));
            profile.Assets.Add(AssetKind.Effect, $"extra{i}");
        }
        await Task.WhenAll(readers);
        Assert.Equal(Effects.Require("screen"), profile.Assets.Categories.Effect("extra99"));
    }

    [Fact]
    public async Task BrowserLoadWarmsWinnersAndOnlyChangedRolesRequireNewAnalysis()
    {
        var profile = new GameProfile(new ProfileSettings());
        var weapon = new GameFile("gun\n{\n shotFX custom/a\n}\n"u8.ToArray(), "gun.vwp", null, null, 0);
        profile.AddFile(weapon);
        foreach (string name in new[] { "a", "b", "c" })
            profile.AddFile(EffectFile($"custom/{name}", "Flash\n{\n}\n"));
        var browser = new AssetBrowserViewModel(profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        var snapshot = profile.Assets.Categories;
        Assert.Equal(3, snapshot.EffectAnalysisCount);
        weapon.ReplaceDocument(weapon.ParseText("gun\n{\n shotFX custom/b\n}\n"));
        snapshot = profile.Assets.Categories;
        Assert.Equal(Effects.Require("screen"), snapshot.Effect("custom/a"));
        Assert.True((snapshot.Effect("custom/b") & Effects.Require("shot")) != 0);
        Assert.Equal(Effects.Require("screen"), snapshot.Effect("custom/c"));
        Assert.Equal(5, snapshot.EffectAnalysisCount);
    }

    [Fact]
    public void WarmEffectsFallsBackForBrokenPrimitivesAndPropagatesCancellation()
    {
        var broken = EffectFile("shot", "Flash\n{\n}\n");
        var block = Assert.IsType<JediEdit.Models.Fa.FaBlockToken>(broken.Document.Tokens.First());
        block.Key = null!;
        var tags = new AssetCategories([broken, EffectFile("other", "Flash\n{\n}\n")]);
        tags.WarmEffects(TestContext.Current.CancellationToken);
        Assert.Equal(Effects.Require("shot"), tags.Effect("shot"));
        Assert.Equal(Effects.Require("screen"), tags.Effect("other"));
        Assert.Throws<OperationCanceledException>(() => tags.WarmEffects(new CancellationToken(true)));
    }

    [Fact]
    public void RetiredPickerKeepsOriginalInventoryAcrossReplacementAndAdditions()
    {
        var profile = new GameProfile(new ProfileSettings());
        var original = new GameFile("Flash\n{\n}\n"u8.ToArray(), "effects/original.efx", "a.pk3", null, 0);
        profile.InstallArchive("a.pk3", [], [original]);
        var old = profile.Assets;
        var picker = AssetCategorySource.For(old, "effect")!;
        var matches = picker.Filter(picker.Options.Single(c => c.Id == "screen"))!;
        profile.InstallTogether(() =>
        {
            profile.InstallArchive("a.pk3", [], [EffectFile("replacement", "Flash\n{\n}\n")]);
            var member = new AssetMember("b.pk3", default, "effects/extra.efx", 0, 0, 0, 0);
            profile.InstallArchive("b.pk3", [member], [EffectFile("extra", "Flash\n{\n}\n")]);
        });
        Assert.Empty(old.GetNames(AssetKind.Effect));
        Assert.Contains("extra", profile.Assets.GetNames(AssetKind.Effect));
        profile.AddFile(EffectFile("later", "Flash\n{\n}\n"));
        Assert.True(matches("original"));
        Assert.False(matches("replacement"));
        Assert.False(matches("later"));
        Assert.Equal(Effects.Require("misc"), profile.Assets.Categories.Effect("original"));
        Assert.Equal(Effects.Require("screen"), profile.Assets.Categories.Effect("later"));
    }

    [Fact]
    public void ExistingPickerTracksEditsRevertsAndProfileAdditions()
    {
        var profile = new GameProfile(new ProfileSettings());
        var file = EffectFile("custom", "Flash\n{\n}\n");
        profile.AddFile(file);
        var picker = AssetCategorySource.For(profile.Assets, "effect")!;
        var matches = picker.Filter(picker.Options.Single(c => c.Id == "screen"))!;
        Assert.True(matches("custom"));
        var snapshot = profile.Assets.Categories;
        file.ReplaceDocument(file.ParseText("Electricity\n{\n}\n"));
        Assert.False(matches("custom"));
        Assert.Same(snapshot, profile.Assets.Categories);
        file.RevertToOriginal();
        Assert.True(matches("custom"));
        profile.AddFile(EffectFile("another", "Flash\n{\n}\n"));
        Assert.True(matches("another"));
    }

    [Fact]
    public void SiblingTexturesReuseTheDirectoryMatchWithoutPerNameCacheEntries()
    {
        var categories = new AssetCategories([]);
        var textures = Shaders.Require("textures");
        string[] names = Enumerable.Range(0, 2000).Select(i => $"textures/city/wall{i}.png").ToArray();
        Assert.Equal(textures, categories.Shader("textures/city/first.png"));
        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (string name in names)
            if (categories.Shader(name) != textures) Assert.Fail(name);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 100_000, $"Allocated {allocated:N0} bytes");
        Assert.Equal(Shaders.Require("graphics"), categories.Shader("gfx/city/wall.png"));
    }

    [Fact]
    public void ManyAmbiguousShadersShareOneBlockListAndRefreshOnReplacement()
    {
        var profile = new GameProfile(new ProfileSettings());
        string[] names = Enumerable.Range(0, 1000).Select(i => $"plain{i}").ToArray();
        string text = string.Concat(names.Select(n => n + "\n{\n {\n map $whiteimage\n }\n}\n"));
        var file = new GameFile(System.Text.Encoding.UTF8.GetBytes(text), "scripts/many.shader", null, null, 0);
        profile.AddFile(file);
        var tags = profile.Assets.Categories;
        var graphics = Shaders.Require("graphics");
        Assert.Equal(graphics, tags.Shader(names[0]));
        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (string name in names)
            if (tags.Shader(name) != graphics) Assert.Fail(name);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        // Rebuilding a list of 1,000 references per name costs at least 8 MB on x64.
        Assert.True(allocated < 4_000_000, $"Allocated {allocated:N0} bytes");
        file.ReplaceDocument(file.ParseText("plain999\n{\n {\n map textures/wall\n }\n}\n"));
        Assert.Equal(Shaders.Require("textures"), profile.Assets.Categories.Shader("plain999"));
    }

    [Fact]
    public void GridUsesShaderDeclarationsAndClearsCategoriesAcrossTypes()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("mixed.shader", "models/weapons2/test/body\n{\n}\ntextures/test/wall\n{\n}\n"),
            WriteText("muzzle_flash.efx", "size 1\n"), WriteText("shot.efx", "size 2\n"));
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".shader");
        vm.SelectedCategory = vm.RowCategories!.Single(c => c.Label == "Weapon skins");
        Assert.Equal("models/weapons2/test/body", Assert.Single(vm.Rows).Entry.BlockPath);
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".efx");
        Assert.Equal(2, vm.Rows.Count);
        vm.SelectedCategory = vm.RowCategories!.Single(c => c.Label == "Weapon shot");
        Assert.Equal("shot.efx", Assert.Single(vm.Rows).Entry.File.FileName);
        vm.SelectedFileTypeTab = vm.FileTypeTabs.First();
        Assert.False(vm.HasRowCategories);
        Assert.Equal(4, vm.Rows.Count);
    }
}
