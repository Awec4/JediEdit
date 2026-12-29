using System.IO.Compression;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>SWGL's .itm forms, and the warning about weapons that no item gives.</summary>
public sealed class ItmEditorTests : TempFolderTests
{
    private const string Item =
        "//Rifle\r\n{\r\nitemname\tITM_MY_RIFLE\r\n\r\nclassname\tweapon_x\r\n" +
        "icon         \tgfx/hud/x\r\n// Ammo\r\ncount\t\t400\r\ntype\t\tIT_WEAPON\r\ntag\t\t\tweapon_x\r\nmax\t\t 8  8 16\r\n}";
    private const string Weapon = "{\n\tweaponclass weapon_X\n}\n";

    private readonly MainViewModel _vm = TestApp.CreateViewModel();

    private async Task<GameProfile> Load(GameKind game, params (string Name, string Text)[] files)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = game });
        _vm.SetActiveProfile(profile);
        Add(profile, files);
        await _vm.RebuildRowsAsync();
        return profile;
    }

    private void Add(GameProfile profile, params (string Name, string Text)[] files) =>
        new FileService().LoadLooseFiles(profile, files.Select(f => WriteText(f.Name, f.Text)).ToArray());

    private EntryRowViewModel Row(string extension) => _vm.Rows.Single(r => r.Extension == extension);

    private async Task<string[]> WeaponIssues()
    {
        Assert.True(await _vm.TrySelectRowAsync(Row(".wpn")));
        var messages = _vm.DiagnosticIssues.Select(i => i.Message).ToArray();
        Assert.Equal(messages.Length > 0 ? "!" : "", Row(".wpn").DiagnosticsBadge);
        return messages;
    }

    private static List<DiagnosticIssue> Scan(string text) => FileDiagnosticsService.Scan(
        FaParser.Parse(text), TestApp.Templates().FindForFile("a.itm")!, TestApp.Enums().ForGame(GameKind.SWGL)).ToList();

    [Fact]
    public async Task Form_EditsNewItemsAndKeepsOtherLines()
    {
        var profile = await Load(GameKind.SWGL, ("a.itm", Item), ("x.wpn", Weapon));
        var row = Row(".itm");
        Assert.Equal("ITM_MY_RIFLE", row.DisplayName);
        Assert.Equal("", row.DiagnosticsBadge);
        Assert.True(await _vm.TrySelectRowAsync(row));
        var form = _vm.Form!;

        Assert.Equal(["Item", "Visuals", "Bounds"], form.Sections.Select(s => s.Title));
        Assert.Contains("ITM_BLASTER_PICKUP", Assert.IsType<RefFieldViewModel>(form.Field("itemname")).Suggestions);
        Assert.True(form.Field("tag").CanGoToReference);
        form.Commit();
        Assert.Equal(Item, profile.Files[0].Document.Serialize());

        form.Field("count").Value = "50";
        form.Commit();
        Assert.Equal(Item.Replace("400", "50"), profile.Files[0].Document.Serialize());
    }

    [Theory]
    // A block can change some values of a built-in item.
    [InlineData("itemname ITM_TUSKEN_RIFLE_PICKUP\n\ticon gfx/x", null, false)]
    [InlineData("itemname ITM_NEW\n\ttag WP_BLASTER", "needs a classname", false)]
    [InlineData("classname x\n\titemname ITM_NEW", "must be the first key", false)]
    [InlineData("classname x", "'itemname' is required", true)]
    [InlineData("itemname ITM_NEW\n\tclassname x\n\ttag nonsense", "not an allowed", false)]
    public void Checks_FollowTheLoader(string body, string? message, bool major)
    {
        var issues = Scan($"{{\n\t{body}\n}}\n");
        if (message == null)
        {
            Assert.Empty(issues);
            return;
        }

        var issue = Assert.Single(issues);
        Assert.Contains(message, issue.Message);
        Assert.Equal(major, issue.IsMajor);
    }

    [Theory]
    [InlineData("a.itm", "itemname ITM_NEW\n\tclassname x\n\ttype IT_WEAPON\n\ttag weapon_x", true)]
    [InlineData("items.dat", "itemname ITM_BLASTER_PICKUP\n\tclassname x\n\ttype it_weapon\n\ttag WEAPON_x", true)]
    [InlineData("a.itm", "itemname ITM_NEW\n\tclassname weapon_x\n\ttype IT_AMMO\n\ttag weapon_x", false)]
    [InlineData("a.itm", "itemname ITM_NEW\n\tclassname weapon_x\n\ttype IT_WEAPON\n\ttag weapon_y", false)]
    // Both values go to the item that was named before.
    [InlineData("a.itm", "type IT_WEAPON\n\ttag weapon_x\n\titemname ITM_NEW\n\tclassname x", false)]
    [InlineData("a.npc", "type IT_WEAPON\n\ttag weapon_x", false)]
    public async Task Weapon_NeedsAWeaponItemWithItsClass(string file, string item, bool valid)
    {
        await Load(GameKind.SWGL, ("x.wpn", Weapon), (file, $"{{\n\t{item}\n}}\n"));
        var issues = await WeaponIssues();
        if (valid) Assert.Empty(issues);
        else Assert.Contains("has an item for 'weapon_X'", Assert.Single(issues));
    }

    [Fact]
    public async Task BuiltInItem_KeepsTheValuesOfItemsDat()
    {
        const string stock = "{\n\titemname ITM_BLASTER_PICKUP\n\tclassname weapon_blaster\n\ttype IT_WEAPON\n\ttag WP_BLASTER\n}\n";
        const string change = "{\n\titemname ITM_BLASTER_PICKUP\n\ttag weapon_x\n}\n";
        var profile = await Load(GameKind.SWGL, ("x.wpn", Weapon), ("items.dat", stock), ("a.itm", change));
        Assert.Empty(await WeaponIssues());

        // The item no longer gives the blaster.
        var enums = TestApp.Enums().ForGame(GameKind.SWGL);
        var blaster = FaParser.Parse("{\n\tweaponclass weapon_blaster\n}\n").Tokens.OfType<FaBlockToken>().Single();
        Assert.Single(profile.WeaponItems(enums)!.Scan(blaster, enums));
        profile.Files.Single(f => f.Extension == ".itm").ReplaceDocument(FaParser.Parse(""));
        Assert.Empty(profile.WeaponItems(enums)!.Scan(blaster, enums));
    }

    [Fact]
    public void WeaponItemsUseLastDuplicateItemFileInOneArchive()
    {
        string path = Path.Combine(_dir, "dup.pk3");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (string tag in new[] { "weapon_x", "weapon_y" })
            {
                using var writer = new StreamWriter(archive.CreateEntry("ext_data/a.itm").Open());
                writer.Write("{\n\titemname ITM_NEW\n\tclassname x\n\ttype IT_WEAPON\n\ttag " + tag + "\n}\n");
            }
        }

        var profile = new GameProfile(new ProfileSettings { Name = "t", Kind = GameKind.SWGL });
        new FileService().LoadPk3(profile, path);
        var enums = TestApp.Enums().ForGame(GameKind.SWGL);
        var items = profile.WeaponItems(enums)!;
        static FaBlockToken Weapon(string name) =>
            FaParser.Parse("{\n\tweaponclass " + name + "\n}\n").Tokens.OfType<FaBlockToken>().Single();
        // The last copy gives weapon_y, so only weapon_x is missing an item.
        Assert.Single(items.Scan(Weapon("weapon_x"), enums));
        Assert.Empty(items.Scan(Weapon("weapon_y"), enums));
    }

    [Theory]
    [InlineData("weapon_blaster", false)]
    [InlineData("weapon_x", true)]
    public async Task WithoutItemsDat_StockWeaponsAreNotReported(string name, bool reported)
    {
        await Load(GameKind.SWGL, ("x.wpn", $"{{\n\tweaponclass {name}\n}}\n{{\n\tammo AMMO_BLASTER\n\tammomax 5\n}}\n"));
        Assert.Equal(reported ? ["!", ""] : ["", ""], _vm.Rows.Select(r => r.DiagnosticsBadge));
    }

    [Fact]
    public async Task OtherGames_DoNotNeedItems()
    {
        await Load(GameKind.JA, ("x.wpn", Weapon));
        Assert.DoesNotContain(await WeaponIssues(), m => m.Contains("has an item"));
    }

    [Fact]
    public async Task EditingOrLoadingAnItem_UpdatesTheWeapon()
    {
        var profile = await Load(GameKind.SWGL, ("x.wpn", Weapon), ("a.itm", Item));
        Assert.Empty(await WeaponIssues());

        Assert.True(await _vm.TrySelectRowAsync(Row(".itm")));
        _vm.Form!.Field("type").Value = "IT_AMMO";
        _vm.CommitPendingEditorEdits();
        Assert.Single(await WeaponIssues());

        Add(profile, ("b.itm", Item.Replace("MY_RIFLE", "OTHER")));
        _vm.RebuildRows();
        Assert.Empty(await WeaponIssues());
    }

    [Theory]
    [InlineData("ext_data/a.itm", true)]
    [InlineData("ext_data/items.dat", true)]
    [InlineData("ext_data/MP/items.dat", false)]
    [InlineData("other/a.itm", false)]
    [InlineData("ext_data/weapons.dat", false)]
    public void ItemsAreOnlyReadFromExtData(string path, bool read)
    {
        Assert.Equal(read, WeaponItems.IsSource(new GameFile([], path, "z.pk3", null, 0)));
        Assert.Equal(read || path.StartsWith("other"),
            WeaponItems.IsSource(new GameFile([], Path.GetFileName(path), null, "C:/game/" + path, 0)));
    }
}
