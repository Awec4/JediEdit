using System.Text;
using JediEdit.Models.Game;
using Xunit;

namespace JediEdit.Tests;

public sealed class PlayerDefinitionTests
{
    [Theory]
    [InlineData("missing", "known", true)]
    [InlineData("known", "missing", false)]
    public async Task RepeatedSlotsCheckTheValueShownInTheForm(string first, string second, bool warns)
    {
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.SWGL });
        vm.SetActiveProfile(profile);
        profile.AddFile(new GameFile(Encoding.UTF8.GetBytes($"ui_weaponOne {first}\nui_weaponOne {second}\n"),
            "ext_data/characters/test_def.cfg", "test.pk3", null, 0));
        profile.Assets.Add(AssetKind.Weapon, "known");
        vm.RebuildRows();
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.Equal(first, vm.Form!.Field("ui_weaponOne").Value);
        Assert.Equal(warns, vm.DiagnosticIssues.Any(d => d.Code == "player-missing"));
    }

    [Fact]
    public async Task PlayerSlotsRespectProfilePathAndEmptyValues()
    {
        const string path = "ext_data/characters/test_DEF.cfg";
        const string text = "ui_npc_type hero\r\nui_weaponOne missing\nui_npc_weapon weapon_none\nui_saber empty\nui_health 90 // keep\r\nunknown x\n";
        var templates = TestApp.Templates();
        Assert.Null(templates.FindForFile(path, GameKind.JA));
        Assert.Null(templates.FindForFile("scripts/test_def.cfg", GameKind.SWGL));
        var vm = TestApp.CreateViewModel();
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.SWGL });
        vm.SetActiveProfile(profile);
        var file = new GameFile(Encoding.UTF8.GetBytes(text), path, "test.pk3", null, 0);
        profile.AddFile(file);
        profile.Assets.Add(AssetKind.Npc, "hero");
        vm.RebuildRows();
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.Equal("ui_weaponOne", Assert.Single(vm.DiagnosticIssues, d => d.Code == "player-missing").Key);
        vm.Form!.Field("ui_health").Value = "99";
        vm.Form!.Commit();
        var reopened = new GameFile(Encoding.UTF8.GetBytes(vm.Editor.Text!), path, "test.pk3", null, 0);
        Assert.Equal(text.Replace("90", "99"), reopened.CurrentText);
    }
}
