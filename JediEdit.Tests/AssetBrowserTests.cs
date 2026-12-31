using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class AssetBrowserTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    [Theory]
    [InlineData(GameKind.SWGL)]
    [InlineData(GameKind.MB2)]
    [InlineData(GameKind.JA)]
    [InlineData(null)]
    public async Task SwglOnlyRegistrationsAndConfigLookupsFollowTheProfile(GameKind? kind)
    {
        var token = TestContext.Current.CancellationToken;
        string[] exclusive =
        [
            "ext_data/characters/ASE_Ajunta_default_def.cfg", "ext_data/characters/test_name_variant_NPC.cfg",
            "ext_data/characters/test_name_custom.cfg", "ext_data/characters/default.cfg",
            "ext_data/test.itm", "levelshots_sav/kejim_post.jpg",
            "gfx/menus/stance_switch_on.jpg", "gfx/menus/missions/Ep3_ORK/background.png",
            "menu/splash2.jpg", "gfx/effects/sabers/rgb_line.tga",
            "gfx/from_client.png", "gfx/from_server.tga", "gfx/from_ui.jpg"
        ];
        string[] unused =
        [
            "ext_data/characters/test_name_custom_def - Copy.cfg", "ext_data/other/test.itm",
            "ext_data/characters/notes.cfg", "sound/chars/tiervictory/absent.mp3", "menu/splash99.jpg"
        ];
        var files = exclusive.Concat(unused).Select(path => (path, Array.Empty<byte>())).ToList();
        files.AddRange([
            ("maps/test.bsp", []), ("menu/splash.jpg", []), ("gfx/shared.png", []),
            ("renamed.dll", "gfx/from_client\0swglcgamex86_64.dll\0"u8.ToArray()),
            ("server.dll", "gfx/from_server\0SWGL SP: v1\0"u8.ToArray()),
            ("swgluix86.dll", "gfx/from_ui\0"u8.ToArray()),
            ("custom.dll", "gfx/shared\0"u8.ToArray())
        ]);
        var browser = new AssetBrowserViewModel(kind == null ? null : new GameProfile(new() { Kind = kind.Value }));
        await browser.BrowseAsync(Pack("mixed.pk3", files.ToArray()), true, token);
        await browser.FindUnusedAsync(token);
        var expected = kind == GameKind.SWGL ? unused : unused.Concat(exclusive);
        Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), browser.Rows.Select(r => r.GamePath));
    }

    [Fact]
    public async Task StockGameRegistrationsAndSinglePlayerLookupsRespectProfileBoundaries()
    {
        var token = TestContext.Current.CancellationToken;
        string[] campaign =
        [
            "ext_data/items.dat", "maps/test.weather", "sound/chars/tiervictory/test.mp3", "gfx/menus/hex_pattern_3_gold.jpg",
            "sound/chr_e/tiervictory/test.mp3", "sound/chr_f/jaden_fmle/line.mp3",
            "sound/chars/jaden_fmle/line.mp3", "sound/chars/kyle/ms_line.mp3",
            "sound/chr_d/kyle/ms_line.mp3", "models/weapons2/test/rifle_w.glm", "effects/atst/shot.efx"
        ];
        string[] feedback = ["fffx/fffx.cfg", "fffx/joystick/weapons.ifr"];
        string[] unused = ["fffx/other/weapons.ifr", "sound/chr_e/jaden_fmle/unused.mp3", "maps/unused.weather"];
        var files = campaign.Concat(unused).Select(path => (path, Array.Empty<byte>())).ToList();
        files.AddRange([
            ("maps/test.bsp", []), ("fffx/fffx.cfg", "ffsets\n{\nfffx/joystick\n{\n}\n}"u8.ToArray()),
            ("fffx/joystick/weapons.ifr", []),
            ("ext_data/test.wpn", "model models/weapons2/test/rifle.md3"u8.ToArray()),
            ("scripts/scene.ibi", "sound/chars/jaden_male/line.wav\0sound/chars/kyle/mr_line.mp3\0"u8.ToArray()),
            ("effects/env/mini_flamejet.efx", []), ("sound/interface/secret_area.mp3", []),
            ("mpdefault.cfg", []), ("productid.txt", [])
        ]);
        string pack = Pack("campaign.pk3", files.ToArray());
        foreach (var kind in Enum.GetValues<GameKind>())
        {
            var browser = new AssetBrowserViewModel(new GameProfile(new() { Kind = kind }));
            await browser.BrowseAsync(pack, true, token);
            await browser.FindUnusedAsync(token);
            var expected = unused.Append("scripts/scene.ibi");
            if (kind != GameKind.JA) expected = expected.Concat(feedback);
            if (kind == GameKind.MB2) expected = expected.Concat(campaign);
            Assert.Equal(expected.Order(StringComparer.OrdinalIgnoreCase), browser.Rows.Select(r => r.GamePath));
        }
    }

    [Theory]
    [InlineData(GameKind.JA)]
    [InlineData(GameKind.MB2)]
    [InlineData(GameKind.SWGL)]
    public async Task SharedLookupsFollowReferencesWithoutHidingUnrelatedNeighbors(GameKind kind)
    {
        var token = TestContext.Current.CancellationToken;
        byte[] model = new byte[136];
        "2LGM"u8.CopyTo(model);
        "models/rig/skeleton"u8.CopyTo(model.AsSpan(72));
        var browser = new AssetBrowserViewModel(new GameProfile(new() { Kind = kind }));
        await browser.BrowseAsync(Pack("shared.pk3",
            ("maps/mp/test.bsp", "models/prop.md3\0models/rig/body.glm\0sound/chars/pilot/line.wav\0intro.roq\0"u8.ToArray()),
            ("levelshots/mp/test.jpg", []), ("levelshots/mp/test_small.png", []), ("levelshots/mp/other.jpg", []),
            ("eagle/mp/test.eal", []), ("eagle/mp/other.eal", []), ("forcecfg/light/skill.fcf", []),
            ("video/intro.roq", []), ("models/prop_1.md3", []), ("models/prop_2.md3", []), ("models/prop_3.md3", []),
            ("models/rig/body.glm", model), ("models/rig/animation.cfg", []),
            ("sound/chr_d/pilot/line.mp3", []), ("sound/chr_e/pilot/line.mp3", []), ("sound/chr_f/pilot/line.wav", []),
            ("sound/chr_f/pilot/other.mp3", []), ("sound/chr_x/pilot/line.mp3", []),
            ("sound/sound.txt", "subWaves movers/doors open close // unused"u8.ToArray()),
            ("sound/movers/doors/open.wav", []), ("sound/movers/doors/close.mp3", []), ("sound/movers/doors/unused.wav", []),
            ("models/players/test/animevents.cfg", "walk AEV_SOUND 1 sound/chars/pilot/walk0%d.wav 1 2 0\nrun AEV_SOUNDCHAN 3 CHAN_AUTO sound/test%i.wav 2 4 0"u8.ToArray()),
            ("sound/chr_e/pilot/walk02.mp3", []), ("sound/chr_e/pilot/walk03.mp3", []),
            ("sound/test1.wav", []), ("sound/test3.mp3", [])), true, token);
        await browser.FindUnusedAsync(token);
        Assert.Equal(["eagle/mp/other.eal", "levelshots/mp/other.jpg", "models/prop_3.md3",
            "sound/chr_e/pilot/walk03.mp3", "sound/chr_f/pilot/other.mp3", "sound/chr_x/pilot/line.mp3",
            "sound/movers/doors/unused.wav", "sound/test1.wav"], browser.Rows.Select(r => r.GamePath));
    }

    [Fact]
    public async Task MapSourcesCanExceedTheDefaultTextLimitAndSharedLoadersResolveDerivedNames()
    {
        var token = TestContext.Current.CancellationToken;
        string path = Path.Combine(_dir, "source.pk3");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "textures/final.tga", "scripts/scene/path.rof", "maps/test.bsp",
                         "botroutes/test.wnt", "botroutes/absent.wnt", "music/test/theme.mp3", "music/other/theme.mp3",
                         "maps/mp/arena.bsp", "botroutes/mp/arena.wnt", "music/test/transition.mp3",
                         "ext_data/MP/netf_overrides.txt", "sound/chars/mp_generic_male/misc/choke1.mp3" })
                zip.CreateEntry(name);
            using (var writer = new StreamWriter(zip.CreateEntry("ext_data/dms.dat").Open()))
                writer.Write("musicfiles\n{\n theme\n {\n exit\n {\n nextfile transition\n }\n }\n}\n" +
                    "levelmusic\n{\n test\n {\n explore theme\n }\n}\n");
            using var map = new StreamWriter(zip.CreateEntry("maps/test.map").Open());
            string comment = "//" + new string(' ', 4096);
            for (int i = 0; i <= FileService.MaxTextEntryBytes / 4096; i++) map.WriteLine(comment);
            map.WriteLine("textures/final\n\"roff\" \"scene/path\"");
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, token);
        await browser.FindUnusedAsync(token);
        Assert.Equal(["botroutes/absent.wnt", "music/other/theme.mp3"], browser.Rows.Select(r => r.GamePath));
    }

    [Theory]
    [InlineData(GameKind.MB2)]
    [InlineData(GameKind.JA)]
    [InlineData(GameKind.SWGL)]
    public async Task CodeReferencesRespectTheSelectedProfileEvenWithMixedPackages(GameKind kind)
    {
        var token = TestContext.Current.CancellationToken;
        var profile = new GameProfile(new ProfileSettings { Kind = kind });
        File.WriteAllBytes(Path.Combine(_dir, "game.so"), "gfx/loose\0Movie Battles II R22.7.00\0"u8.ToArray());
        new FileService().LoadPk3(profile, Pack("renamed.pk3",
            ("cgamex86.dll", "gfx/variant%d.png\0effects/blaster/deflect.efx\0Movie Battles II R22.7.00\0"u8.ToArray()),
            ("ui.dll", "gfx/other%i.tga\0sound/%s/%s\0"u8.ToArray()),
            ("gfx/other1.jpg", []), ("gfx/variant2.png", []), ("gfx/loose.tga", []),
            ("sound/weapons/saber/saberhup3.mp3", []), ("effects/blaster/deflect.efx", []),
            ("gfx/2d/crosshairb.tga", []), ("menu/splash.jpg", []),
            ("maps/arena.bsp", []), ("levelshots/arena2.jpg", []), ("levelshots/arena_small.tga", []),
            ("ui/cfg/layout/default.cfg", []), ("ui/hudvariants/custom.txt", []),
            ("fonts/ocr_a.fontdat", []), ("fonts/ocr_a.mbfont", []), ("fonts/primejedi.fontdat", []),
            ("sound/player/footsteps/concrete_walk1.mp3", []), ("sound/player/footsteps/dirt_run2.mp3", []),
            ("gfx/hud/perfectblock12.tga", []), ("effects/amban/ambanshock.efx", []),
            ("sound/announcer/victory3.mp3", []), ("sound/announcer/victory_old.mp3", [])));
        var browser = new AssetBrowserViewModel(profile);
        await browser.LoadAsync(token);
        await browser.FindUnusedAsync(token);
        string[] expected = kind == GameKind.MB2 ? ["sound/announcer/victory_old.mp3"] :
            ["effects/amban/ambanshock.efx", "fonts/ocr_a.mbfont", "fonts/primejedi.fontdat",
             "gfx/hud/perfectblock12.tga", "gfx/loose.tga", "gfx/variant2.png", "levelshots/arena2.jpg",
             "sound/announcer/victory3.mp3", "sound/announcer/victory_old.mp3", "sound/player/footsteps/concrete_walk1.mp3",
             "ui/cfg/layout/default.cfg", "ui/hudvariants/custom.txt"];
        Assert.Equal(expected, browser.Rows.Select(r => r.GamePath));
    }

    [Fact]
    public async Task OpenJKDerivedFilesRequireTheCorrespondingMapOrReference()
    {
        var token = TestContext.Current.CancellationToken;
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("implicit.pk3",
            ("maps/Test.bsp", "test/intro\0"u8.ToArray()), ("scripts/test/intro.ibi", []),
            ("maps/test/dm_0000.tga", []), ("levelshots/test.jpg", []),
            ("maps/other/dm_0000.tga", []), ("maps/test/dm_old.tga", []), ("levelshots/other.jpg", []),
            ("ext_data/sabers/collection.sab", []), ("strings/english/test.str", []),
            ("scripts/test.arena", []), ("scripts/test.bot", []),
            ("ui/test.menu", "smallFont \"custom\" 12"u8.ToArray()), ("fonts/custom.fontdat", []),
            ("fonts/custom.tga", []), ("fonts/jap_16_1024_2.tga", []), ("fonts/polish.fontdat", []),
            ("test.wpn", "icon gfx/hud/test\nmodel models/weapons2/test.md3\nskyparms env/test 512 -"u8.ToArray()),
            ("gfx/hud/test_na.png", []), ("models/weapons2/test_hand.md3", []), ("env/test_up.jpg", []),
            ("gfx/hud/other_na.png", [])), true, token);
        await browser.FindUnusedAsync(token);
        Assert.Equal(["gfx/hud/other_na.png", "levelshots/other.jpg", "maps/other/dm_0000.tga", "maps/test/dm_old.tga",
            "ui/test.menu"],
            browser.Rows.Select(r => r.GamePath));
    }

    [Fact]
    public async Task UnusedScanRetriesChangedArchivesAndClearsTheWarning()
    {
        var token = TestContext.Current.CancellationToken;
        string archive = Pack("retry.pk3", ("one.npc", "model gfx/used"u8.ToArray()),
            ("two.npc", []), ("gfx/used.png", []));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(archive, true, token);
        var original = File.GetLastWriteTimeUtc(archive);
        File.SetLastWriteTimeUtc(archive, original.AddMinutes(-1));
        await browser.FindUnusedAsync(token);
        Assert.Contains("Incomplete scan. Skipped 2", browser.Status);
        Assert.Equal("gfx/used.png", Assert.Single(browser.Rows).GamePath);
        File.SetLastWriteTimeUtc(archive, original);
        await browser.FindUnusedAsync(token);
        Assert.DoesNotContain("Incomplete", browser.Status);
        Assert.Empty(browser.Rows);
    }

    [Fact]
    public async Task UnusedScanSkipsOversizedMembersAndMissingSourcesAndRetries()
    {
        var token = TestContext.Current.CancellationToken;
        string archive = Pack("refs.pk3", ("big.npc", new byte[FileSizeLimits.MiB + 1]),
            ("other.npc", "model gfx/used"u8.ToArray()), ("gfx/used.png", []), ("gfx/free.png", []));
        string loose = WriteText("missing.npc", "model gfx/free");
        var browser = new AssetBrowserViewModel(null, fileLimits: new FileSizeLimits { TextMiB = 1 });
        await browser.BrowseAsync(archive, true, token);
        await browser.BrowseAsync(loose, false, token);
        string moved = loose + ".bak";
        File.Move(loose, moved);
        await browser.FindUnusedAsync(token);
        Assert.Contains("Incomplete scan. Skipped 2", browser.Status);
        Assert.Equal("gfx/free.png", Assert.Single(browser.Rows).GamePath);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.FindUnusedAsync(new CancellationToken(true)));
        Assert.Equal("gfx/free.png", Assert.Single(browser.Rows).GamePath);
        Assert.Contains("Skipped 2", browser.UsageWarning);
        File.Move(moved, loose);
        await browser.FindUnusedAsync(token);
        Assert.Contains("Skipped 1", browser.Status);
        Assert.Empty(browser.Rows);
    }

    [Fact]
    public async Task UnusedAssetsProtectMapPairsCodeLiteralsAndReferencesFromExcludedFiles()
    {
        var token = TestContext.Current.CancellationToken;
        File.WriteAllBytes(Path.Combine(_dir, "jampgamex86.dll"),
            [.. "\0sound/code.wav\0\0"u8, .. System.Text.Encoding.Unicode.GetBytes("gfx/wide\0")]);
        new FileService().LoadPk3(_profile, Pack("usage.pk3",
            ("maps/A.BSP", "textures/wall\0"u8.ToArray()), ("maps/a.siege", []), ("maps/b.siege", []), ("maps/mp/b.bsp", []),
            ("maps/test.map", []), ("ext_data/test.veh", []), ("ext_data/test.vwp", []),
            ("ext_data/test.WPN", "sound sound/shot.wav"u8.ToArray()),
            ("ext_data/test.npc", "model hero\n// gfx/free"u8.ToArray()),
            ("models/players/hero/model.glm", []), ("models/players/spare/model.glm", []),
            ("textures/wall.tga", []), ("sound/code.wav", []), ("sound/shot.mp3", []), ("gfx/wide.tga", []),
            ("scripts/set.shader", "textures/wall\n{\n}\n"u8.ToArray()),
            ("gfx/free.png", []), ("vm/cgame.qvm", "\0gfx/used\0"u8.ToArray()), ("gfx/used.jpg", [])));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(token);
        await browser.FindUnusedAsync(token);
        Assert.Equal(["gfx/free.png", "maps/b.siege"], browser.Rows.Select(r => r.GamePath));
        Assert.All(browser.Rows, r => Assert.Equal(DiagnosticSeverity.Information, r.UsageIssue?.Severity));
        browser.IncludePlayers = true;
        Assert.Equal("models/players/spare/model.glm", Assert.Single(browser.Rows, r => r.GamePath.EndsWith(".glm")).GamePath);
        browser.UnusedOnly = false;
        Assert.Null(browser.Rows.Single(r => r.GamePath == "maps/mp/b.bsp").MapPartner);
        Assert.Null(browser.Rows.Single(r => r.GamePath == "maps/a.siege").UsageIssue);
        Assert.Contains("maps/A.BSP", browser.Rows.Single(r => r.GamePath == "maps/a.siege").Details);
        Assert.Contains("maps/a.siege", browser.Rows.Single(r => r.GamePath == "maps/A.BSP").Details);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task UnusedScanIgnoresSelfDeclarationsAndInvalidatesAfterStaging()
    {
        var token = TestContext.Current.CancellationToken;
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("stage.pk3",
            ("scripts/one.shader", "gfx/solo\n{\n {\n map gfx/icon\n }\n}\n"u8.ToArray()),
            ("gfx/icon.png", [])), true, token);
        await browser.FindUnusedAsync(token);
        Assert.Equal("scripts/one.shader", Assert.Single(browser.Rows).GamePath);
        browser.Delete();
        Assert.False(browser.HasUsage);
        Assert.False(browser.UnusedOnly);
        await browser.FindUnusedAsync(token);
        Assert.Equal("gfx/icon.png", Assert.Single(browser.Rows).GamePath);
    }

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.CreateEntry("textures/");
        foreach (var entry in entries)
        {
            using var output = zip.CreateEntry(entry.Path).Open();
            output.Write(entry.Data);
        }
        return path;
    }

    [Fact]
    public async Task AssetCategorySwitchesReuseMatchesAndRefreshChangedDeclarations()
    {
        var entries = Enumerable.Range(0, 2000)
            .Select(i => ($"textures/test/image{i}.PNG", new byte[] { 1 }))
            .Append(("scripts/mixed.shader", "textures/test/wall\n{\n}\ngfx/test\n{\n}\n"u8.ToArray())).ToArray();
        new FileService().LoadPk3(_profile, Pack("many.pk3", entries));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Shaders";
        var textures = browser.Categories.Single(c => c.Id == "textures");
        var graphics = browser.Categories.Single(c => c.Id == "graphics");
        browser.Category = textures;
        Assert.Equal(entries.Length, browser.Rows.Count);
        browser.Category = graphics;
        Assert.Equal("scripts/mixed.shader", Assert.Single(browser.Rows).GamePath);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5; i++)
        {
            browser.Category = textures;
            browser.Category = graphics;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        // Allow result arrays and notifications, but not a filename per row per switch.
        Assert.True(allocated < 500_000, $"Allocated {allocated:N0} bytes");

        var file = _profile.Files.Single(f => f.IsMaterialFile);
        file.ReplaceDocument(file.ParseText("textures/test/new\n{\n}\n"));
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Empty(browser.Rows);
        file.RevertToOriginal();
        browser.ApplyFilter();
        Assert.Single(browser.Rows);
    }

    [Fact]
    public async Task AssetCategoryShadowedTextDoesNotOverrideWinningEffect()
    {
        var service = new FileService();
        foreach (string name in new[] { "a.pk3", "z.pk3" })
            service.LoadPk3(_profile, Pack(name, ("effects/custom.efx", "Flash\n{\n}\n"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Id == "screen");
        browser.Selected = browser.Rows.Single(r => r.Priority == "Shadowed");
        using var inspector = browser.Inspect();
        inspector.Page(0, token);
        inspector.ReadText(token);
        Assert.True(inspector.StageText("Electricity\n{\n}\n"));
        Assert.Equal("screen", browser.Category.Id);
        Assert.Equal(2, browser.Rows.Count);
        browser.Category = browser.Categories.Single(c => c.Id == "electric");
        Assert.Empty(browser.Rows);
    }

    [Fact]
    public async Task AssetCategoryFollowsStagedLinksWithoutChangingProfile()
    {
        string path = Pack("links.pk3", ("effects/shot.efx", "FXRunner\n{\n playFX a\n}\n"u8.ToArray()),
            ("effects/a.efx", "size 1"u8.ToArray()), ("effects/b.efx", "size 2"u8.ToArray()));
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Id == "shot");
        Assert.Equal(["effects/a.efx", "effects/shot.efx"], browser.Rows.Select(r => r.GamePath));
        browser.Selected = browser.Rows.Last();
        using var inspector = browser.Inspect();
        inspector.Page(0, token);
        inspector.ReadText(token);
        Assert.True(inspector.StageText("FXRunner\n{\n playFX b\n}\n"));
        Assert.Equal(["effects/b.efx", "effects/shot.efx"], browser.Rows.Select(r => r.GamePath));
        Assert.True(browser.Category.Matches(_profile.Assets.Categories.Effect("a")));
        Assert.False(browser.Category.Matches(_profile.Assets.Categories.Effect("b")));
    }

    [Fact]
    public async Task AssetCategoryReplacesOldLinksWhenAnEditedWinnerMoves()
    {
        new FileService().LoadPk3(_profile, Pack("links.pk3",
            ("effects/shot.efx", "FXRunner\n{\n playFX a\n}\n"u8.ToArray()),
            ("effects/a.efx", "size 1"u8.ToArray()), ("effects/b.efx", "size 2"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Selected = browser.Rows.Single(r => r.GamePath == "effects/shot.efx");
        using var inspector = browser.Inspect();
        inspector.Page(0, token);
        inspector.ReadText(token);
        Assert.True(inspector.StageText("FXRunner\n{\n playFX b\n}\n"));
        browser.RenameOrMove("effects/new/shot.efx");
        browser.Category = browser.Categories.Single(c => c.Id == "shot");
        Assert.Equal(["effects/b.efx", "effects/new/shot.efx"], browser.Rows.Select(r => r.GamePath));
        Assert.True(browser.Category.Matches(_profile.Assets.Categories.Effect("a")));
    }

    [Fact]
    public async Task AssetCategoryDeletionPromotesShadowedLinksAndRemovesLastSource()
    {
        var service = new FileService();
        service.LoadPk3(_profile, Pack("a.pk3",
            ("effects/shot.efx", "Particle\n{\n impactFX b\n}\n"u8.ToArray()),
            ("effects/a.efx", "size 1"u8.ToArray()), ("effects/b.efx", "size 2"u8.ToArray())));
        service.LoadPk3(_profile, Pack("z.pk3", ("effects/shot.efx", "Particle\n{\n impactFX a\n}\n"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Effects";
        var impact = browser.Categories.Single(c => c.Id == "impact");
        browser.Selected = browser.Rows.Single(r => r.Priority == "Winner");
        browser.Delete();
        browser.Category = impact;
        Assert.Equal("effects/b.efx", Assert.Single(browser.Rows).GamePath);
        browser.Category = AssetCategory.Any;
        browser.Selected = browser.Rows.Single(r => r.GamePath == "effects/shot.efx" && !r.Deleted);
        browser.Delete();
        browser.Category = impact;
        Assert.Empty(browser.Rows);
        Assert.True(impact.Matches(_profile.Assets.Categories.Effect("a")));
    }

    [Fact]
    public async Task AssetCategoryMoveUsesOriginalContentWithDestinationName()
    {
        new FileService().LoadPk3(_profile, Pack("move.pk3",
            ("effects/custom.efx", "Electricity\n{\n}\nParticle\n{\n shader gfx/effects/gcircle\n}\n"u8.ToArray())));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Effects";
        browser.RenameOrMove("effects/sonic.efx");
        foreach (string id in new[] { "electric", "shockwave" })
        {
            browser.Category = browser.Categories.Single(c => c.Id == id);
            Assert.Equal("effects/sonic.efx", Assert.Single(browser.Rows).GamePath);
        }
        Assert.False(browser.Category.Matches(_profile.Assets.Categories.Effect("custom")));
    }

    [Fact]
    public async Task AssetCategoryUsesStagedEffectContentAndRestoresOriginalOnRevert()
    {
        string path = Pack("effects.pk3", ("effects/custom.efx", "Flash\n{\n}\n"u8.ToArray()));
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        var token = TestContext.Current.CancellationToken;
        await browser.LoadAsync(token);
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Id == "screen");
        Assert.Single(browser.Rows);
        using (var inspector = browser.Inspect())
        {
            inspector.Page(0, token);
            inspector.ReadText(token);
            Assert.True(inspector.StageText("Electricity\n{\n}\n"));
        }
        Assert.Equal(AssetCategory.Any, browser.Category);
        browser.Category = browser.Categories.Single(c => c.Id == "electric");
        Assert.Single(browser.Rows);
        browser.Revert();
        Assert.Empty(browser.Rows);
        browser.Category = browser.Categories.Single(c => c.Id == "screen");
        Assert.Single(browser.Rows);
    }

    [Fact]
    public async Task AssetCategoryFiltersCombineWithSearchAndTrackStagedPaths()
    {
        string path = Pack("assets.pk3", ("models/players/scout/model.glm", [1]), ("models/weapons2/test.md3", [2]),
            ("effects/bolt/explosion.efx", "size 1"u8.ToArray()), ("ext_data/vehicles/test.veh", "test\n{\n model scout\n}"u8.ToArray()),
            ("scripts/mixed.shader", "textures/test/wall\n{\n}\nmodels/players/scout/body\n{\n}\n"u8.ToArray()),
            ("textures/test/image.png", [3]));
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.AssetType = "Models";
        browser.Category = browser.Categories.Single(c => c.Label == "Vehicle");
        Assert.Equal("models/players/scout/model.glm", Assert.Single(browser.Rows).GamePath);
        browser.AssetType = "Shaders";
        Assert.Equal(2, browser.Rows.Count);
        browser.Category = browser.Categories.Single(c => c.Label == "Vehicle skins");
        Assert.Equal("scripts/mixed.shader", Assert.Single(browser.Rows).GamePath);
        using (var inspector = browser.Inspect())
        {
            inspector.Page(0, TestContext.Current.CancellationToken);
            string text = inspector.ReadText(TestContext.Current.CancellationToken);
            Assert.True(inspector.StageText(text.Replace("models/players/scout", "textures/metal")));
        }
        Assert.Equal(AssetCategory.Any, browser.Category);
        Assert.Equal("scripts/mixed.shader", browser.Selected?.GamePath);
        browser.Revert();
        browser.Category = browser.Categories.Single(c => c.Label == "Map textures");
        Assert.Equal(2, browser.Rows.Count);
        browser.Filter = "image";
        browser.ApplyFilter();
        Assert.Equal("textures/test/image.png", Assert.Single(browser.Rows).GamePath);
        browser.Filter = "";
        browser.AssetType = "Effects";
        browser.Category = browser.Categories.Single(c => c.Label == "Explosion");
        Assert.Equal("effects/bolt/explosion.efx", Assert.Single(browser.Rows).GamePath);
        browser.RenameOrMove("effects/bolt/shot.efx");
        Assert.Equal("Effects", browser.AssetType);
        browser.StagedOnly = true;
        Assert.Equal("effects/bolt/shot.efx", Assert.Single(browser.Rows).GamePath);
    }

    private string ReviewText(AssetBrowserViewModel browser) =>
        string.Join("\n", browser.Review(Path.Combine(_dir, "reviewed.pk3")).Items.Select(i => i.Description));

    private static byte[] Read(ZipArchive archive, string name)
    {
        using var bytes = new MemoryStream();
        using var stream = archive.GetEntry(name)!.Open();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    [Fact]
    public async Task UnknownTextStagesAlongsideProfileEditsAndCanBeReopened()
    {
        byte[] data = [0xef, 0xbb, 0xbf, .. "é\r\nb\nc\r"u8];
        string path = Pack("mixed.pk3", ("models/a.skin", data), ("notes.txt", "old"u8.ToArray()),
            ("opaque", [0, 255]));
        var notes = Assert.Single(new FileService().LoadPk3(_profile, path).TextFiles);
        notes.ReplaceDocument(FaParser.Parse("new"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "notes.txt");
        using (var pending = browser.Inspect())
        {
            pending.Page(0, TestContext.Current.CancellationToken);
            Assert.False(pending.CanEdit);
        }
        browser.Selected = browser.Rows.Single(r => r.GamePath.EndsWith(".skin"));
        browser.RenameOrMove("models/b.skin");
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.True(asset.CanEdit);
            string original = asset.ReadText(TestContext.Current.CancellationToken);
            Assert.Equal("é\r\nb\nc\r", original);
            Assert.False(asset.StageText(original));
            Assert.True(asset.StageText(original.Replace("b", "ñ")));
        }
        Assert.Contains("text edit", ReviewText(browser));
        browser.Duplicate("models/c.skin");
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("é\r\nñ\nc\r", asset.ReadText(TestContext.Current.CancellationToken));
        }
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(target);
        byte[] expected = [0xef, 0xbb, 0xbf, .. "é\r\nñ\nc\r"u8];
        Assert.Equal(expected, Read(archive, "models/b.skin"));
        Assert.Equal(expected, Read(archive, "models/c.skin"));
        Assert.Equal("new"u8.ToArray(), Read(archive, "notes.txt"));
        Assert.Equal(new byte[] { 0, 255 }, Read(archive, "opaque"));
        using var originalArchive = ZipFile.OpenRead(path);
        Assert.Equal(data, Read(originalArchive, "models/a.skin"));
    }

    [Fact]
    public async Task HexPagesRespectEntryIndexAndPartialFinalRow()
    {
        byte[] bytes = new byte[AssetInspector.PageSize * 2 + 3];
        bytes[AssetInspector.PageSize] = 42;
        "A~"u8.CopyTo(bytes.AsSpan(bytes.Length - 3));
        string path = Pack("binary.pk3", ("same", [1]), ("same", bytes));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.Member.Index == 2);
        using var asset = browser.Inspect();
        Assert.Equal(2, asset.LastPage);
        Assert.StartsWith("00000000  00", asset.Page(0, TestContext.Current.CancellationToken));
        Assert.False(asset.CanEdit);
        Assert.Throws<OperationCanceledException>(() => asset.Page(1, new CancellationToken(true)));
        string last = asset.Page(2, TestContext.Current.CancellationToken);
        Assert.StartsWith("00002000  41 7E 00", last);
        Assert.EndsWith("A~.", last);
        Assert.StartsWith("00001000  2A", asset.Page(1, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => asset.Page(3, TestContext.Current.CancellationToken));
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task TextProbeChecksEntireInputOnlyOnRequest()
    {
        string path = Pack("probe.pk3", ("early", [0]), ("late", [.. Enumerable.Repeat((byte)65, 4096), 0]),
            ("bad", [0xff, 0xfe, 65]), ("other.dat", "text"u8.ToArray()), ("items.dat", "ok"u8.ToArray()));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, TestContext.Current.CancellationToken);
        foreach (var row in browser.Rows)
        {
            browser.Selected = row;
            using var asset = browser.Inspect();
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal(row.GamePath is "late" or "bad" or "items.dat", asset.CanEdit);
            if (!asset.CanEdit)
                Assert.Throws<InvalidOperationException>(() => asset.ReadText(TestContext.Current.CancellationToken));
            else if (row.GamePath != "items.dat")
                Assert.Throws<InvalidDataException>(() => asset.ReadText(TestContext.Current.CancellationToken));
        }
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task InspectAddedFileRetainsUtf8AcrossAsciiOnlyStagedVersion()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("empty.pk3"), true, TestContext.Current.CancellationToken);
        Assert.False(browser.CanInspect);
        await browser.AddAsync(WriteText("external", "é"), "scripts/new.script", TestContext.Current.CancellationToken);
        using (var first = browser.Inspect())
        {
            first.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("é", first.ReadText(TestContext.Current.CancellationToken));
            Assert.True(first.StageText("ascii"));
        }
        using (var second = browser.Inspect())
        {
            second.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("ascii", second.ReadText(TestContext.Current.CancellationToken));
            Assert.True(second.StageText("漢"));
        }
        string target = Path.Combine(_dir, "new.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal("漢"u8.ToArray(), Read(archive, "scripts/new.script"));
    }

    [Fact]
    public async Task StaleSourceReleasesOpenReplacementBeforeInspectorCloses()
    {
        string path = WriteText("source", "original");
        string input = WriteText("input", "replacement");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        using var asset = browser.Inspect();
        asset.Page(0, TestContext.Current.CancellationToken);
        File.AppendAllText(path, "changed");
        Assert.Throws<IOException>(() => asset.Page(0, TestContext.Current.CancellationToken));
        using var exclusive = File.Open(input, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedStagingTracksCurrentBytesAndRestoresOpeningChanges(bool priorChanges)
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("edit.pk3", ("file", "source"u8.ToArray())), true, TestContext.Current.CancellationToken);
        if (priorChanges)
        {
            browser.RenameOrMove("renamed");
            await browser.ReplaceAsync(WriteText("input", "replacement"), TestContext.Current.CancellationToken);
        }
        string details = browser.Selected!.Details;
        using var asset = browser.Inspect();
        asset.Page(0, TestContext.Current.CancellationToken);
        string original = asset.ReadText(TestContext.Current.CancellationToken);
        Assert.True(asset.StageText("X"));
        Assert.Equal("X", asset.OriginalText);
        Assert.False(asset.StageText("X"));
        Assert.Equal(1L, asset.Length);
        Assert.StartsWith("00000000  58", asset.Page(0, TestContext.Current.CancellationToken));
        Assert.Equal("X", asset.ReadText(TestContext.Current.CancellationToken));
        Assert.True(asset.StageText(original));
        Assert.False(asset.StageText(original));
        Assert.Equal(original, asset.ReadText(TestContext.Current.CancellationToken));
        Assert.Equal(priorChanges, browser.HasChanges);
        Assert.Equal(details, browser.Selected!.Details);
    }

    [Fact]
    public void ProfileLoaderHonorsCustomLooseAndArchiveLimits()
    {
        var limits = new FileSizeLimits { TextMiB = 1, ArchiveMiB = 1 };
        string loose = WriteText("large.txt", new string('a', limits.TextBytes + 1));
        string archive = Pack("text.pk3", ("first.txt", "x"u8.ToArray()),
            ("second.txt", Enumerable.Repeat((byte)'x', limits.TextBytes).ToArray()));
        new ProfileLoader(limits).LoadPaths(_profile, [archive], [loose]);
        Assert.False(_profile.Files.Single(f => f.EntryPath == "first.txt").IsUnavailable);
        Assert.True(_profile.Files.Single(f => f.EntryPath == "second.txt").IsUnavailable);
        Assert.True(_profile.Files.Single(f => f.LoosePath == loose).IsUnavailable);
    }

    [Theory]
    [InlineData("source.MAP", 2)]
    [InlineData("other.txt", 1)]
    public async Task InspectorAppliesIndependentLimitsToEncodedBytes(string name, int limit)
    {
        var token = TestContext.Current.CancellationToken;
        var browser = new AssetBrowserViewModel(null, fileLimits: new FileSizeLimits { TextMiB = 1, MapMiB = 2 });
        await browser.BrowseAsync(WriteText(name, "\uFEFFtest"), false, token);
        using var asset = browser.Inspect();
        asset.Page(0, token);
        asset.ReadText(token);
        string exact = new('x', limit * FileSizeLimits.MiB - 3);
        Assert.True(asset.StageText(exact));
        Assert.Throws<InvalidDataException>(() => asset.StageText(exact + "x"));
    }

    [Fact]
    public async Task MapSourceCanStageAndReopenTextAboveTheDefaultLimit()
    {
        var token = TestContext.Current.CancellationToken;
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("map.pk3", ("maps/test.MAP", "{}"u8.ToArray())), true, token);
        using (var asset = browser.Inspect())
        {
            asset.Page(0, token);
            asset.ReadText(token);
            Assert.True(asset.StageText(new string('x', FileService.MaxTextEntryBytes + 1)));
        }
        using var reopened = browser.Inspect();
        reopened.Page(0, token);
        Assert.Equal(FileService.MaxTextEntryBytes + 1, reopened.ReadText(token).Length);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task MapSourceTextLimitIsInclusive(int extraBytes, bool editable)
    {
        string path = WriteText("test.map", new string('x', AssetInspector.PageSize));
        using (var stream = File.OpenWrite(path))
            stream.SetLength(64 * 1024 * 1024 + extraBytes);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        using var asset = browser.Inspect();
        asset.Page(0, TestContext.Current.CancellationToken);
        Assert.Equal(editable, asset.CanEdit);
        if (!editable) Assert.Contains("64 MiB", asset.Hint);
    }

    [Fact]
    public async Task OversizedLooseFileAllowsDirectJumpToLastByteAndRejectsStaleReads()
    {
        string path = WriteText("large", new string('x', AssetInspector.PageSize));
        using (var stream = File.OpenWrite(path))
        {
            stream.Position = FileService.MaxTextEntryBytes;
            stream.WriteByte(255);
        }
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.False(asset.CanEdit);
            Assert.StartsWith("01000000  FF", asset.Page(asset.LastPage, TestContext.Current.CancellationToken));
        }
        File.AppendAllText(path, "changed");
        using var stale = browser.Inspect();
        Assert.Throws<IOException>(() => stale.Page(0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LooseUnknownTextEnforcesLegacyEncodingAndSavesOnlyToCopy()
    {
        string path = WriteText("readme", "text");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, false, TestContext.Current.CancellationToken);
        using (var asset = browser.Inspect())
        {
            asset.Page(0, TestContext.Current.CancellationToken);
            Assert.Equal("text", asset.ReadText(TestContext.Current.CancellationToken));
            Assert.Throws<System.Text.EncoderFallbackException>(() => asset.StageText("漢"));
            Assert.True(asset.StageText("café"));
        }
        string target = Path.Combine(_dir, "copy");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 99, 97, 102, 233 }, File.ReadAllBytes(target));
        Assert.Equal("text", File.ReadAllText(path));
    }

    [Fact]
    public async Task StructuralEditsRoundTripTogetherWithoutChangingSource()
    {
        byte[] intact = [0, 255, 128, 42];
        string source = Pack("assets.pk3", ("info.txt", "before\r\n"u8.ToArray()),
            ("textures/old", [1]), ("gone", [4]), ("keep", intact));
        byte[] original = File.ReadAllBytes(source);
        var text = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        text.ReplaceDocument(FaParser.Parse("after\r\n"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "info.txt");
        browser.RenameOrMove(@"scripts\briefing.txt");
        browser.Duplicate("scripts/copy.txt");
        browser.Selected = browser.Rows.Single(r => r.GamePath == "textures/old");
        await browser.ReplaceAsync(WriteText("input", "replacement"), TestContext.Current.CancellationToken);
        browser.RenameOrMove("textures/new");
        browser.Duplicate("textures/duplicate");
        Assert.False(browser.CanExport);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "gone");
        browser.Delete();
        Assert.False(browser.CanEditPath);
        Assert.True(browser.CanExport);
        await browser.AddAsync(WriteText("skin", "model,shader"), "models/test.skin", TestContext.Current.CancellationToken);
        Assert.Equal("models/test.skin", browser.Selected?.GamePath);
        Assert.Contains("Delete #4 gone", ReviewText(browser));
        Assert.Contains("info.txt → scripts/briefing.txt", ReviewText(browser));
        string output = Path.Combine(_dir, "edited.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        Assert.False(browser.HasChanges);
        Assert.Equal(4, browser.Rows.Count);
        Assert.True(text.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var zip = ZipFile.OpenRead(output);
        Assert.Null(zip.GetEntry("info.txt"));
        Assert.Null(zip.GetEntry("textures/old"));
        Assert.Null(zip.GetEntry("gone"));
        Assert.Equal("after\r\n"u8.ToArray(), Read(zip, "scripts/briefing.txt"));
        Assert.Equal("after\r\n"u8.ToArray(), Read(zip, "scripts/copy.txt"));
        Assert.Equal("replacement"u8.ToArray(), Read(zip, "textures/new"));
        Assert.Equal("replacement"u8.ToArray(), Read(zip, "textures/duplicate"));
        Assert.Equal("model,shader"u8.ToArray(), Read(zip, "models/test.skin"));
        Assert.Equal(intact, Read(zip, "keep"));
        var reopened = new AssetBrowserViewModel(null);
        await reopened.BrowseAsync(output, true, TestContext.Current.CancellationToken);
        Assert.Equal(6, reopened.Rows.Count);
        Assert.All(reopened.Rows, r => Assert.Equal("Only copy", r.State));
    }

    [Fact]
    public async Task DeletingWinnerExposesOtherSourceAndRevertRestoresPriority()
    {
        string first = Pack("a.pk3", ("path", [1]));
        string second = Pack("z.pk3", ("PATH", [2]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(first, true, TestContext.Current.CancellationToken);
        await browser.BrowseAsync(second, true, TestContext.Current.CancellationToken);
        Assert.Equal("Winner", browser.Selected?.Priority);
        browser.Delete();
        Assert.Contains(first, ReviewText(browser));
        Assert.Equal("Only copy", browser.Rows.Single(r => r.Member.Source == first).Priority);
        browser.Revert();
        Assert.Equal("Winner", browser.Selected?.Priority);
        Assert.False(browser.HasChanges);
        browser.Duplicate("copy");
        browser.Selected = browser.Rows.Single(r => r.Member.Source == second && !r.IsNew);
        browser.Delete();
        string output = Path.Combine(_dir, "new.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(output);
        Assert.Null(zip.GetEntry("PATH"));
        Assert.Equal(new byte[] { 2 }, Read(zip, "copy"));
    }

    [Fact]
    public async Task VacatedNamesCanBeReusedAndWholeSourceRevertHandlesConflicts()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("a.pk3", ("a", [1])), true, TestContext.Current.CancellationToken);
        browser.Duplicate("extra");
        await browser.BrowseAsync(Pack("b.pk3", ("b", [2])), true, TestContext.Current.CancellationToken);
        var original = browser.Selected!;
        browser.RenameOrMove("moved/b");
        browser.Duplicate("B");
        browser.Selected = original;
        Assert.Throws<InvalidDataException>(browser.Revert);
        Assert.Throws<InvalidDataException>(() => browser.RenameOrMove("b"));
        Assert.Equal("moved/b", original.GamePath);
        browser.RevertSource();
        Assert.True(browser.HasChanges);
        Assert.Equal("b", original.GamePath);
        browser.StagedOnly = true;
        Assert.Equal("extra", Assert.Single(browser.Rows).GamePath);
        browser.Delete();
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task UnsafeOrConflictingNamesFailBeforeStagingAndCaseOnlyRenameWorks()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("a.pk3", ("a", [1]), ("folder/b", [2])), true, TestContext.Current.CancellationToken);
        foreach (string path in new[] { "", "../x", "a//b", "/x", @"C:\x", "con.txt", "x.", "x ",
                     "a/..", @"folder\B", "FOLDER", "folder/b/sub", "sub/aux.cfg", "bad\nname" })
        {
            Assert.Throws<InvalidDataException>(() => browser.RenameOrMove(path));
            Assert.Throws<InvalidDataException>(() => browser.Duplicate(path));
        }
        Assert.Throws<InvalidDataException>(() => browser.Duplicate("A"));
        Assert.False(browser.HasChanges);
        browser.RenameOrMove("A");
        string output = Path.Combine(_dir, "renamed.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal(new byte[] { 1 }, Read(zip, "A"));
        Assert.Null(zip.GetEntry("a"));
    }

    [Fact]
    public async Task ReopenAfterDeletingLastMemberAndRejectStaleEmptyInventory()
    {
        string source = Pack("last.pk3", ("last", [1]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        browser.Delete();
        string empty = Path.Combine(_dir, "empty.pk3");
        await browser.SaveAsync(empty, TestContext.Current.CancellationToken);
        var loaded = new FileService().LoadPk3(_profile, empty);
        Assert.Equal(0, loaded.TotalEntries);
        var reopened = new AssetBrowserViewModel(null);
        await reopened.BrowseAsync(empty, true, TestContext.Current.CancellationToken);
        Assert.True(Assert.Single(reopened.Rows).IsRoot);
        using (var zip = ZipFile.Open(empty, ZipArchiveMode.Update)) zip.CreateEntry("added-elsewhere");
        var stale = new AssetBrowserViewModel(_profile);
        await stale.LoadAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => stale.AddAsync(WriteText("test", "x"), "new", TestContext.Current.CancellationToken));
        Assert.False(stale.HasChanges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExplicitDirectoriesRejectFilePathsBeforeStaging(bool useProfile)
    {
        string source = Pack("a.pk3", ("sample", [1]));
        using (var zip = ZipFile.Open(source, ZipArchiveMode.Update)) zip.CreateEntry(@"extra\empty\");
        var browser = new AssetBrowserViewModel(useProfile ? _profile : null);
        if (useProfile)
        {
            Assert.Equal(1, new FileService().LoadPk3(_profile, source).TotalEntries);
            await browser.LoadAsync(TestContext.Current.CancellationToken);
        }
        else await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        Assert.Single(browser.Rows);
        Assert.Throws<InvalidDataException>(() => browser.Duplicate("TEXTURES"));
        Assert.Throws<InvalidDataException>(() => browser.RenameOrMove("extra"));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            browser.AddAsync(WriteText("input", "hello"), "extra/EMPTY", TestContext.Current.CancellationToken));
        Assert.False(browser.HasChanges);
        browser.Duplicate("textures/allowed");
        string output = Path.Combine(_dir, "out.pk3");
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var saved = ZipFile.OpenRead(output);
        Assert.NotNull(saved.GetEntry("textures/"));
        Assert.Equal(new byte[] { 1 }, Read(saved, "textures/allowed"));
    }

    [Fact]
    public async Task AddedAndDuplicatedImportsKeepDistinctDescriptionsAndPayloads()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("empty.pk3"), true, TestContext.Current.CancellationToken);
        await browser.AddAsync(WriteText("source", "one"), "new", TestContext.Current.CancellationToken);
        Assert.Equal("Add new (replacement)", browser.Selected?.Description);
        browser.Duplicate("copy");
        Assert.Equal("Duplicate", browser.Selected?.State);
        Assert.Equal("Duplicate new → copy (replacement)", browser.Selected?.Description);
        await browser.ReplaceAsync(WriteText("alt", "two"), TestContext.Current.CancellationToken);
        browser.RenameOrMove("moved");
        Assert.Contains("Duplicate (replacement) new → moved", ReviewText(browser));
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(target);
        Assert.Equal("one"u8.ToArray(), Read(zip, "new"));
        Assert.Equal("two"u8.ToArray(), Read(zip, "moved"));
    }

    [Theory]
    [InlineData("ORIGINAL")]
    [InlineData("source.pk3")]
    public async Task StructuralEditsKeepMatchingOriginalPathAndSourceFilters(string filter)
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("source.pk3", ("original", [1])), true, TestContext.Current.CancellationToken);
        browser.Filter = filter;
        browser.ApplyFilter();
        var row = browser.Selected;
        browser.RenameOrMove("moved");
        Assert.Equal(filter, browser.Filter);
        Assert.Same(row, browser.Selected);
        browser.Delete();
        Assert.Equal(filter, browser.Filter);
        Assert.Same(row, Assert.Single(browser.Rows));
    }

    [Fact]
    public async Task RepairChecksOnlyOutputPathsAndRetainsTheSelectedMembersBytes()
    {
        string source = Pack("bad.pk3", ("../bad", [1]), ("../move", [2]), ("Same", [3]),
            ("same", [4]), ("folder", [5]), ("folder/child", [6]));
        byte[] original = File.ReadAllBytes(source);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        void Select(string name) => browser.Selected = browser.Rows.Single(r => r.Member.Name == name);
        Select("../bad");
        browser.Delete();
        browser.Revert();
        Assert.False(browser.HasChanges);
        browser.Delete();
        Select("../move");
        browser.RenameOrMove("safe");
        Select("Same");
        Assert.False(browser.CanReplace);
        browser.RenameOrMove("distinct");
        browser.Revert();
        Assert.Equal("Ambiguous", browser.Selected?.State);
        browser.RenameOrMove("distinct");
        string target = Path.Combine(_dir, "fixed.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Select("folder");
        browser.Delete();
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var saved = ZipFile.OpenRead(target);
        Assert.Null(saved.GetEntry("../bad"));
        Assert.Null(saved.GetEntry("../move"));
        Assert.Null(saved.GetEntry("folder"));
        Assert.Equal(new byte[] { 2 }, Read(saved, "safe"));
        Assert.Equal(new byte[] { 3 }, Read(saved, "distinct"));
        Assert.Equal(new byte[] { 4 }, Read(saved, "same"));
        Assert.Equal(new byte[] { 6 }, Read(saved, "folder/child"));
    }

    [Fact]
    public async Task RepairCannotApplyOneDirtyTextEditToTwoMembers()
    {
        string source = Pack("ambiguous.pk3", ("a.txt", [65]), ("A.txt", [66]));
        var files = new FileService().LoadPk3(_profile, source).TextFiles;
        files[0].ReplaceDocument(FaParser.Parse("edited"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.RenameOrMove("unique.txt");
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
    }

    [Fact]
    public async Task EmptyArchiveAcceptsImportsAndChangedInputCannotPublish()
    {
        string path = Pack("empty.pk3");
        new FileService().LoadPk3(_profile, path);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(browser.CanAdd);
        Assert.False(browser.CanExport);
        Assert.False(browser.CanEditPath);
        string input = WriteText("input", "original");
        await browser.AddAsync(input, "file", TestContext.Current.CancellationToken);
        browser.RenameOrMove("ui/test.menu");
        browser.Duplicate("copy");
        browser.Delete();
        File.AppendAllText(input, "changed");
        string output = Path.Combine(_dir, "new.pk3");
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(output, TestContext.Current.CancellationToken));
        Assert.True(browser.HasChanges);
        Assert.False(File.Exists(output));
        browser.StagedOnly = true;
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        await browser.SaveAsync(output, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal("originalchanged"u8.ToArray(), Read(zip, "ui/test.menu"));
        Assert.Null(zip.GetEntry("copy"));
    }

    [Fact]
    public async Task LooseFilesAndDirtyTextCannotBeDeleted()
    {
        var browser = new AssetBrowserViewModel(_profile);
        await browser.BrowseAsync(WriteText("loose", "a"), false, TestContext.Current.CancellationToken);
        Assert.False(browser.CanEditPath);
        Assert.Throws<InvalidOperationException>(browser.Delete);
        Assert.Throws<InvalidOperationException>(() => browser.Duplicate("other"));
        string path = Pack("dirty.pk3", ("dirty.txt", "old"u8.ToArray()));
        var file = Assert.Single(new FileService().LoadPk3(_profile, path).TextFiles);
        file.ReplaceDocument(FaParser.Parse("edited"));
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.Member.Archived);
        Assert.Throws<InvalidOperationException>(browser.Delete);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public async Task ProfileLoadCanRetryAfterCancellationAndKeepsStagedRowsOnRepeat()
    {
        string archive = Pack("assets.pk3", ("a", [1]), ("b", [2]));
        string loose = WriteText("loose", "original");
        var files = new FileService();
        files.LoadPk3(_profile, archive);
        files.LoadLooseFiles(_profile, [loose]);
        var browser = new AssetBrowserViewModel(_profile);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            browser.LoadAsync(new CancellationToken(true)));
        await Task.WhenAll(browser.LoadAsync(TestContext.Current.CancellationToken), browser.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Equal(3, browser.Rows.Count);
        await browser.ReplaceAsync(loose, TestContext.Current.CancellationToken);
        var staged = browser.Selected;
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, browser.Rows.Count);
        Assert.Same(staged, browser.Selected);
        Assert.True(browser.CanRevert);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            browser.BrowseAsync(Path.Combine(_dir, ".", "assets.pk3"), true, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BrowseNormalizesAliasesBeforeSelectingOrRejectingDuplicates(bool archive)
    {
        string path = archive ? Pack("a.pk3", ("a", [1])) : WriteText("a", "data");
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(WriteText("first", "first"), false, TestContext.Current.CancellationToken);
        await browser.BrowseAsync(Path.Combine(_dir, ".", Path.GetFileName(path)), archive, TestContext.Current.CancellationToken);
        Assert.Equal(Path.GetFullPath(path), browser.Selected?.Member.Source);
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.BrowseAsync(path, archive, TestContext.Current.CancellationToken));
        Assert.Equal(2, browser.Rows.Count);
    }

    [Fact]
    public async Task StagingRevertAndSaveNotifyComputedState()
    {
        var browser = new AssetBrowserViewModel(null);
        Assert.False(browser.CanReplace);
        await browser.BrowseAsync(WriteText("input", "old"), false, TestContext.Current.CancellationToken);
        Assert.True(browser.CanReplace);
        var changes = new List<bool>();
        var summaries = new List<string>();
        browser.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(browser.HasChanges)) changes.Add(browser.HasChanges);
            if (args.PropertyName == nameof(browser.Summary)) summaries.Add(browser.Summary);
        };
        string replacement = WriteText("replacement", "new");
        await browser.ReplaceAsync(replacement, TestContext.Current.CancellationToken);
        browser.Revert();
        await browser.ReplaceAsync(replacement, TestContext.Current.CancellationToken);
        await browser.SaveAsync(Path.Combine(_dir, "copy"), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { true, false, true, false }, changes);
        Assert.Collection(summaries,
            value => Assert.EndsWith("1 staged", value),
            value => Assert.EndsWith("0 staged", value),
            value => Assert.EndsWith("1 staged", value),
            value => Assert.EndsWith("0 staged", value));
    }

    [Fact]
    public async Task MixedArchiveSavePreservesOriginalAndUntouchedBytes()
    {
        byte[] payload = [0, 255, 128, 42];
        string source = Pack("a.pk3", ("textures/Alpha", payload), ("b.odd", []),
            ("c.dat", payload), ("info.txt", "old\r\n"u8.ToArray()));
        byte[] original = File.ReadAllBytes(source);
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        file.ReplaceDocument(FaParser.Parse("new\r\n"));
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(4, browser.Rows.Count);
        browser.Filter = "ALPHA";
        browser.ApplyFilter();
        Assert.Equal(1, Assert.Single(browser.Rows).Member.Index);
        await browser.ReplaceAsync(WriteText("one", "first"), TestContext.Current.CancellationToken);
        string exported = Path.Combine(_dir, "export");
        await browser.ExportAsync(exported, TestContext.Current.CancellationToken);
        Assert.Equal(payload, File.ReadAllBytes(exported));
        browser.Filter = "b.odd";
        browser.ApplyFilter();
        await browser.ReplaceAsync(WriteText("two", "second"), TestContext.Current.CancellationToken);
        Assert.Contains("info.txt", ReviewText(browser));
        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.False(browser.HasChanges);
        Assert.True(file.HasPendingEdits);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var zip = ZipFile.OpenRead(target);
        Assert.Equal("first"u8.ToArray(), Read(zip, "textures/Alpha"));
        Assert.Equal("second"u8.ToArray(), Read(zip, "b.odd"));
        Assert.Equal(payload, Read(zip, "c.dat"));
        Assert.Equal("new\r\n"u8.ToArray(), Read(zip, "info.txt"));
        Assert.NotNull(zip.GetEntry("textures/"));
    }

    [Fact]
    public async Task LooseBinaryPathsPersistAndSaveSeparately()
    {
        string dat = WriteText("binary.dat", "\0\0\0\0");
        string other = WriteText("custom", "raw");
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(_profile);
        await vm.OpenPathsAsync([], [dat, other]);
        Assert.Equal(new[] { dat, other }, _profile.Settings.LoosePaths);
        Assert.Empty(_profile.Files);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        await browser.ReplaceAsync(other, TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Last();
        await browser.ReplaceAsync(dat, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(other, TestContext.Current.CancellationToken));
        string target = Path.Combine(_dir, "copy");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal(File.ReadAllBytes(dat), File.ReadAllBytes(target));
        Assert.Equal("raw", File.ReadAllText(other));
        browser.StagedOnly = true;
        Assert.Equal(dat, Assert.Single(browser.Rows).Member.Source);
        browser.Revert();
        Assert.Empty(browser.Rows);
        Assert.False(browser.HasChanges);
    }

    [Fact]
    public void SuggestedPk3NameWinsOverItsSource()
    {
        string source = Path.Combine(_dir, "MBII", "name.pk3");
        string suggested = AssetBrowserViewModel.SuggestSaveName(source);
        Assert.Equal("name_edited.pk3", suggested);
        Assert.True(Pk3Ordering.Compare(Path.Combine(_dir, "MBII", suggested), source) > 0);
        Assert.Equal("model_edited.glm", AssetBrowserViewModel.SuggestSaveName("model.glm"));
    }

    [Theory]
    [InlineData("textures/a.tga", "textures/a.tga")]
    [InlineData("textures/a.tga", "Textures/A.tga")]
    [InlineData("textures/a.tga", "textures\\a.tga")]
    public async Task LastMemberAtOnePathIsReadAndListedFirst(string first, string last)
    {
        string source = Pack("a.pk3", (first, [1]), ("textures/a.jpg", [2]), (last, [3]));
        new FileService().LoadPk3(_profile, source);

        Assert.Equal([3], new AssetResolver(_profile).ReadBytes("textures/a.tga", cancellation: TestContext.Current.CancellationToken));
        // The extension lookup keeps its order: another format is not a duplicate.
        Assert.True(_profile.Assets.TryGetImageSource("textures/a", out var image));
        Assert.Equal(last, image.EntryName);

        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        var rows = browser.Rows.Where(r => r.State == "Ambiguous").ToArray();
        // Pack writes a folder entry first.
        Assert.Equal([3, 1], rows.Select(r => r.Member.Index));
    }

    [Fact]
    public async Task PriorityUsesVirtualFoldersArchiveOrderAndLooseAddOrder()
    {
        var files = new FileService();
        string a = WriteText("first/textures/a", "a");
        string b = WriteText("second/textures/A", "b");
        files.LoadLooseFiles(_profile, [a, b]);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Path.GetFullPath(b), browser.Rows[0].Member.Source);
        Assert.Equal("Winner", browser.Rows[0].State);
        string z = Pack("z.pk3", ("textures/a", []));
        await browser.BrowseAsync(z, true, TestContext.Current.CancellationToken);
        await browser.BrowseAsync(Pack("a.pk3", ("Textures/A", [])), true, TestContext.Current.CancellationToken);
        Assert.Equal(z, browser.Rows[0].Member.Source);
        Assert.All(browser.Rows.Skip(1), row => Assert.Equal("Shadowed", row.State));
    }

    [Fact]
    public async Task UnchangedAndRestoredAmbiguousPathsDoNotIntroduceNewConflicts()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("duplicate.pk3", ("dir/A", [1]), ("dir/a", [2])), true, TestContext.Current.CancellationToken);
        var original = browser.Rows.Single(row => row.GamePath == "dir/A");
        browser.Selected = original;
        browser.RenameOrMove(@"dir\A");
        Assert.False(browser.HasChanges);
        Assert.Throws<InvalidDataException>(() => browser.RenameOrMove("dir/a"));
        browser.RenameOrMove("unique");
        browser.RenameOrMove("unique");
        Assert.True(browser.CanRevert);
        browser.RenameOrMove(@"dir\A");
        Assert.False(browser.HasChanges);
        Assert.Same(original, browser.Selected);
        Assert.Equal("Ambiguous", original.State);
    }

    [Fact]
    public async Task AmbiguousNamesAreIndividuallyExportableButNotReplaceable()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("dup.pk3", ("A", [1]), ("a", [2]), ("a", [3])), true, TestContext.Current.CancellationToken);
        foreach (var row in browser.Rows)
        {
            browser.Selected = row;
            Assert.Equal("Ambiguous", row.State);
            Assert.False(browser.CanReplace);
            string target = Path.Combine(_dir, $"out{row.Member.Index}");
            await browser.ExportAsync(target, TestContext.Current.CancellationToken);
            Assert.Equal(row.Member.Index, (int)File.ReadAllBytes(target)[0]);
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.ReplaceAsync(target, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task FailedAndCanceledSavesRetainReplacementAndDiscardTemporaryFiles()
    {
        string source = Pack("source.pk3", ("original", [1]));
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(source, true, TestContext.Current.CancellationToken);
        string change = WriteText("replacement", "new");
        await browser.ReplaceAsync(change, TestContext.Current.CancellationToken);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => browser.SaveAsync(target, new CancellationToken(true)));
        var modified = File.GetLastWriteTimeUtc(change);
        File.WriteAllText(change, "alt");
        File.SetLastWriteTimeUtc(change, modified);
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        await browser.ReplaceAsync(change, TestContext.Current.CancellationToken);
        File.AppendAllText(source, "changed");
        await Assert.ThrowsAsync<IOException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.True(browser.CanRevert);
    }

    [Fact]
    public async Task BadChecksumDoesNotPublishCorruptExportOrRepackedArchive()
    {
        string path = Pack("bad.pk3", ("broken", [1, 2, 3]), ("other", [4]));
        byte[] bytes = File.ReadAllBytes(path);
        int name = bytes.AsSpan().LastIndexOf("broken"u8);
        // The CRC is at offset 16 of the 46-byte ZIP central-directory header.
        bytes[name - 46 + 16] ^= 1;
        File.WriteAllBytes(path, bytes);
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(path, true, TestContext.Current.CancellationToken);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.ExportAsync(target, TestContext.Current.CancellationToken));
        browser.Selected = browser.Rows.Last();
        await browser.ReplaceAsync(WriteText("input", "new"), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task RefusesUnsafeArchiveAndConflictingTextEdit()
    {
        string source = Pack("a.pk3", ("note.txt", "old"u8.ToArray()), ("../escape", []));
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        var browser = new AssetBrowserViewModel(_profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Filter = "note";
        browser.ApplyFilter();
        string input = WriteText("input", "new");
        await browser.ReplaceAsync(input, TestContext.Current.CancellationToken);
        string target = Path.Combine(_dir, "out.pk3");
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        file.ReplaceDocument(FaParser.Parse("dirty"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.ReplaceAsync(input, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task LooseTexturesAndSoundsAreRestoredWithTheProfile()
    {
        string texture = WriteText("textures/wall.png", "image");
        string sound = WriteText("sound/hit.wav", "audio");
        var settings = new ProfileSettings { Name = "restart" };
        var first = TestApp.CreateViewModel(profiles: [settings]);
        first.SetActiveProfile(new GameProfile(settings));
        await first.OpenPathsAsync([], [texture, sound]);

        string json = System.Text.Json.JsonSerializer.Serialize(settings);
        var stored = System.Text.Json.JsonSerializer.Deserialize<ProfileSettings>(json)!;
        var second = TestApp.CreateViewModel(new AppSettings { LastProfileId = stored.Id }, [stored]);
        await second.InitializeAsync();

        // The app opens the browser this way, but the member is not public.
        var browser = (AssetBrowserViewModel)typeof(MainViewModel).GetMethod("CreateAssetBrowser",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(second, [null])!;
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new[] { sound, texture }.Select(Path.GetFullPath), browser.Rows.Select(r => r.Member.Source).Order());
    }

    [Fact]
    public async Task FastTypingAppliesOnlyLastFilterAndKeepsMatchingSelection()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("many.pk3", ("a.bin", [1]), ("b.bin", [2]), ("c.dat", [3])), true, TestContext.Current.CancellationToken);
        var selected = browser.Selected = browser.Rows.Single(r => r.GamePath == "b.bin");
        int changes = 0;
        browser.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(browser.Rows)) changes++; };
        foreach (string filter in new[] { "c.dat", ".", ".b", ".bi", ".bin" }) browser.Filter = filter;
        await browser.PendingFilter;
        Assert.Equal(1, changes);
        Assert.Equal(["a.bin", "b.bin"], browser.Rows.Select(r => r.GamePath));
        Assert.Same(selected, browser.Selected);
        browser.Filter = "c.dat";
        browser.ApplyFilter();
        Assert.Equal("c.dat", Assert.Single(browser.Rows).GamePath);
        await browser.PendingFilter;
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task DelayedFilterReportsFailureAndAcceptsMoreTyping()
    {
        var browser = new AssetBrowserViewModel(null);
        await browser.BrowseAsync(Pack("filter.pk3", ("a.bin", [1]), ("b.bin", [2])), true, TestContext.Current.CancellationToken);
        static void Fail(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(AssetBrowserViewModel.Rows))
                throw new InvalidOperationException("Cannot update rows");
        }
        browser.PropertyChanged += Fail;
        browser.Filter = "a.bin";
        await browser.PendingFilter;
        Assert.Contains("Cannot update rows", browser.Status);
        browser.PropertyChanged -= Fail;
        browser.Filter = "b.bin";
        await browser.PendingFilter;
        Assert.Equal("b.bin", Assert.Single(browser.Rows).GamePath);
    }
}
