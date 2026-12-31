using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class WeaponPowerTests : TempFolderTests
{
    private readonly MainViewModel _vm = TestApp.CreateViewModel();
    private readonly GameProfile _profile = new(new ProfileSettings { Name = "Weapons", Kind = GameKind.SWGL });

    private const string Root = "{\n weaponclass weapon_root\n attackDefinition main\n {\n  damage 30\n  fireTime 250\n  energypershot 2\n  spread 1\n }\n}\n";
    private const string Middle = "{\n weaponclass weapon_mid\n baseweapon WEAPON_ROOT\n attackDefinition MAIN\n {\n  damage 0\n  fireTime 0\n }\n}\n";
    private const string Child = "{\r\n weaponclass weapon_child\r\n baseweapon weapon_mid\r\n attackDefinition alt\r\n {\r\n  damage 999\r\n }\r\n}\r\n";

    private void Load(params (string Name, string Text)[] inputs)
    {
        _vm.SetActiveProfile(_profile);
        Add(inputs);
    }

    private void Add(params (string Name, string Text)[] inputs)
    {
        new FileService().LoadLooseFiles(_profile, inputs.Select(i => WriteText(i.Name, i.Text)).ToArray());
        _vm.RebuildRows();
    }

    private EntryRowViewModel Row(string name) =>
        _vm.Rows.Single(r => r.Extension == ".wpn" && r.DisplayName == "weapon_" + name);

    private FieldViewModel Main(string key) =>
        _vm.Form!.Blocks.Single(b => b.Title == "Main Attack").Fields.Single(f => f.Key == key);

    private SettingsDialogViewModel Balance(EntryRowViewModel row) => new(_vm.Settings, [], null,
        row.Entry.File.Document, extension: ".wpn", targetBlock: row.Entry.ResolveBlock(), weapons: row.Entry.Weapons);

    [Fact]
    public async Task InheritedMainAgreesAcrossGridSettingsAndFormWithoutWritingDefaults()
    {
        Load(("weapons.dat", Root), ("middle.wpn", Middle), ("child.wpn", Child));
        var child = Row("child");
        Assert.Equal("30 (weapon_root)", child.GridValues["mainDamage"]);
        Assert.Equal("250 (weapon_root)", child.GridValues["mainFireTime"]);
        Assert.Equal("120", child.GridValues["damagePerSecond"]);
        Assert.Equal("34", child.PowerEstimate);
        Assert.Equal(34, PowerEstimate.Estimate(child.Entry, _vm.Settings));
        var settings = Balance(child);
        Assert.Same(settings.Weapon, settings.Balance);
        Assert.Equal(120, settings.Balance.Attack!.DamagePerSecond);
        Assert.Equal(34, settings.Balance.Score);
        Assert.Equal(5, settings.Balance.Contributions["energypershot"]);
        Assert.Equal(5, settings.Balance.Contributions["spread"]);
        settings.Balance.Components.First().Weight = "1";
        Assert.Equal(120, settings.Balance.Attack!.DamagePerSecond);
        Assert.Equal(130, PowerEstimate.Estimate(child.Entry, settings.BuildSettings()));
        settings.Balance.ResetToDefaults();
        Assert.Equal(34, PowerEstimate.Estimate(child.Entry, settings.BuildSettings()));

        await _vm.TrySelectRowAsync(child);
        Assert.Empty(Main("damage").Value);
        Assert.Contains("30 (weapon_root)", Main("damage").Note);
        foreach (var tab in _vm.Form!.VisibleTabs) _vm.Form.SelectedTab = tab;
        _vm.Form.Commit();
        await _vm.TrySelectRowAsync(Row("mid"));
        Assert.Equal("0", Main("damage").Value);
        Assert.Contains("30 (weapon_root)", Main("damage").Note);
        _vm.Form!.Commit();
        Assert.All(_profile.Files, f => { Assert.Null(f.EditedText); Assert.Equal(f.RawBytes, f.ToBytes()); });
        Main("damage").Value = "40";
        _vm.Form.Commit();
        Assert.Equal(Middle.Replace("damage 0", "damage 40"), _vm.Editor.Text);
        Assert.Equal("160", child.GridValues["damagePerSecond"]);
        Assert.Equal("42", child.PowerEstimate);
        Assert.Equal(new WeaponValue(40, "weapon_mid"), Balance(child).Balance.Attack!.Damage);
        Assert.Equal(Child, child.Entry.File.CurrentText);
    }

    [Fact]
    public async Task EarlierWpnOutranksLaterStockAndReadersShareOneRebuiltSnapshot()
    {
        Load(("override.wpn", Root), ("multi.wpn", Middle + Child));
        Add(("weapons.dat", Root.Replace("damage 30", "damage 10")));
        var file = Row("root").Entry.File;
        Assert.True(file.AddOrder < _profile.Files.Single(f => f.Extension == ".dat").AddOrder);
        var child = Row("child").Entry.ResolveBlock()!;
        var before = _profile.Weapons;
        Assert.Equal(30, before.Resolve(child).Damage.Value);
        file.ReplaceDocument(file.ParseText(Root.Replace("damage 30", "damage 40")));
        var catalogs = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ =>
            Task.Run(() => _profile.Weapons, TestContext.Current.CancellationToken)));
        Assert.All(catalogs, c => Assert.Same(catalogs[0], c));
        Assert.NotSame(before, catalogs[0]);
        Assert.Equal(30, before.Resolve(child).Damage.Value);
        Assert.Equal(40, catalogs[0].Resolve(child).Damage.Value);
    }

    [Fact]
    public async Task WinnerAndRawEditsRefreshDescendantsIncludingSiblings()
    {
        Load(("weapons.dat", Root.Replace("damage 30", "damage 10")), ("multi.wpn", Middle + Child));
        Assert.Equal("40", Row("child").GridValues["damagePerSecond"]);
        Add(("override.wpn", Root));
        Assert.Equal("120", Row("child").GridValues["damagePerSecond"]);
        Assert.Equal(Row("root").PowerEstimate, Row("child").PowerEstimate);
        await _vm.TrySelectRowAsync(Row("root"));
        _vm.ApplyEditorText(Root.Replace("fireTime 250", "fireTime 500"));
        Assert.Equal("60", Row("child").GridValues["damagePerSecond"]);
        await _vm.TrySelectRowAsync(Row("mid"));
        Main("damage").Value = "50";
        _vm.Form!.Commit();
        Assert.Equal("100", Row("child").GridValues["damagePerSecond"]);
        Assert.Equal("30", Row("child").PowerEstimate);
    }

    [Theory]
    [InlineData("baseweapon weapon_missing", "missing base")]
    [InlineData("baseweapon weapon_child", "cycle")]
    [InlineData("attackDefinition main\n {\n  damage 10\n  fireTime 0\n }", "omitted")]
    [InlineData("attackDefinition main\n {\n  damage 0\n  fireTime 100\n }", "omitted")]
    public async Task UnavailableInputsNeverBecomeZeroPower(string body, string reason)
    {
        Load(("test.wpn", "{\n weaponclass weapon_mid\n " + body + "\n}\n" + Child));
        var child = Row("child");
        Assert.Equal("–", child.GridValues["damagePerSecond"]);
        Assert.Equal("–", child.PowerEstimate);
        Assert.Null(PowerEstimate.Estimate(child.Entry, _vm.Settings));
        var attack = Balance(child).Balance.Attack!;
        Assert.Contains(reason, (attack.Damage.Value == null ? attack.Damage : attack.FireTime).Source);
        await _vm.TrySelectRowAsync(child);
        var draft = _vm.Form!.CreateRandomizer();
        var spread = draft.AllFields.Single(f => f.Id == "main.spread");
        spread.Selected = true;
        spread.Minimum = spread.Maximum = "2";
        draft.Cap = "100";
        draft.Preview();
        Assert.False(draft.CanApply);
        Assert.Null(child.Entry.File.EditedText);
    }

    [Fact]
    public async Task AutoFillUsesMainDamageAndLeavesInheritedTimingAbsent()
    {
        Load(("root.wpn", Root), ("other.wpn", Root.Replace("weapon_root", "weapon_other").Replace("damage 30", "damage 60")),
            ("derived.wpn", Child.Replace("weapon_mid", "weapon_root")));
        var row = Row("child");
        await _vm.TrySelectRowAsync(row);
        var draft = new AutoFill(_vm, _vm.Form!);
        draft.Preview(draft.Fields.Single(f => f.Id == "main.damage"), null, true, "Target power", "50", "1");
        Assert.NotEmpty(draft.Alternatives);
        var choice = draft.Alternatives.First();
        Assert.Equal(50, choice.Score);
        Assert.True(draft.Accept(choice), draft.Summary);
        Assert.Equal("50", row.PowerEstimate);
        Assert.DoesNotContain("fireTime", row.Entry.File.CurrentText);
        Assert.Contains("damage 999", row.Entry.File.CurrentText);
    }

    [Fact]
    public void SingleOverridesChangeOnlyTheirContributionAndDpsStaysIndependent()
    {
        Load(("root.wpn", Root), ("copies.wpn",
            Middle.Replace("weapon_mid", "weapon_energy").Replace("damage 0", "energypershot 1") +
            Middle.Replace("weapon_mid", "weapon_spread").Replace("damage 0", "spread 3") +
            Middle.Replace("weapon_mid", "weapon_zero").Replace("damage 0", "spread 0\n  energypershot 0")));
        Assert.Equal("39", Row("energy").PowerEstimate);
        Assert.Equal("32", Row("spread").PowerEstimate);
        Assert.Equal("34", Row("zero").PowerEstimate);
        Assert.All(_vm.Rows, row => Assert.Equal("120", row.GridValues["damagePerSecond"]));
        Assert.Equal(1000d / 3, PowerEstimate.DamagePerSecond(1, 3));
        Assert.Null(PowerEstimate.DamagePerSecond(5, 0));
    }

    [Fact]
    public async Task WeaponCapRejectsImpossibleAndStalePreviews()
    {
        Load(("root.wpn", Root), ("mid.wpn", Middle), ("child.wpn", Child));
        var row = Row("child");
        await _vm.TrySelectRowAsync(row);
        var draft = _vm.Form!.CreateRandomizer();
        var damage = draft.AllFields.Single(f => f.Id == "main.damage");
        damage.Selected = true;
        damage.Minimum = damage.Maximum = "50";
        draft.Cap = "49";
        draft.Preview();
        Assert.False(draft.CanApply);
        draft.Cap = "50";
        draft.Preview();
        Assert.True(draft.CanApply, draft.Result);
        var file = Row("root").Entry.File;
        file.ReplaceDocument(file.ParseText(Root.Replace("fireTime 250", "fireTime 125")));
        Assert.False(draft.Apply());
        Assert.Equal(Child, row.Entry.File.CurrentText);
    }
}
