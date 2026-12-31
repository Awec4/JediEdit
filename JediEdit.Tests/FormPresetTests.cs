using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class FormPresetTests : TempFolderTests
{
    [Fact]
    public async Task BlankDraftCombinesSectionsAndBothTypesOfOverrideWithoutChangingAFile()
    {
        string path = Path.Combine(_dir, "presets.json");
        var vm = TestApp.CreateViewModel(presets: new PresetStore(path));
        var draft = new PresetDraft(vm, vm.Templates.FindForFile("blank.mbch")!);
        FieldViewModel Editor(string scope, string field) =>
            draft.Scopes.Single(s => s.Name == scope).Choices.Single(c => c.Pair.Field == field).Editor;
        Editor("Stats & Balance", "maxhealth").Value = "167";
        Editor("Force Powers", "forcepool").Value = "130";
        Editor("WeaponInfo0", "WeaponName").Value = "Side arm";
        Editor("ForceInfo0", "ForcePowerName").Value = "Push";
        Assert.Equal("ForceInfo1", draft.AddBlock("ForceInfo")!.Name);
        Assert.Null(vm.Presets.Save(draft.Capture("Scout", "Loadouts")));
        Assert.Null(vm.Form);
        var preset = Assert.Single(new PresetStore(path).Items);
        Assert.Equal(4, preset.Groups.Count);
        Assert.True(preset.Matches("loadouts", "WeaponInfo", "cout"));
        Assert.True(preset.Matches(null, "ForceInfo", null));
        Assert.False(preset.Matches("Weapons", null, null));
        Assert.False(preset.Matches(null, "Saber", null));

        const string target = "ClassInfo\n{\n name Target\n maxhealth 100\n forcepool 88\n}\n" +
            "WeaponInfo0\n{\n WeaponName \"Old\"\n}\nForceInfo0\n{\n ForcePowerName \"Before\"\n}\n";
        var file = vm.Open(WriteText("target.mbch", target)).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.Equal(4, vm.Form!.PreviewPreset(preset).Count(c => c.Changes));
        Assert.False(file.HasPendingEdits);
        Assert.Null(vm.Form.ApplyPreset(preset));
        Assert.Equal(target.Replace("100", "167").Replace("88", "130").Replace("Old", "Side arm")
            .Replace("Before", "Push"), vm.Editor.Text);
    }

    [Fact]
    public void LegacyPresetCanBeCategorizedAndReopened()
    {
        string path = WriteText("presets.json", """
            [{"Name":"Old","Template":"mbch","Scope":"WeaponInfo0","BlockOccurrence":1,
              "Fields":[{"Field":"Icon","Value":"gfx/icon"}]}]
            """);
        var store = new PresetStore(path);
        var old = Assert.Single(store.Items);
        Assert.Null(store.Rename(old, "New", "Icons"));
        var saved = Assert.Single(new PresetStore(path).Items);
        Assert.True(saved.Matches("Icons", "WeaponInfo", "New"));
        Assert.Equal("gfx/icon", saved.Groups.Single().Fields.Single().Value);
    }

    private static FormPreset Capture(EntryFormViewModel form, string scope, params string[] keys)
    {
        var draft = new PresetDraft(TestApp.CreateViewModel(), form.PresetTemplate, form);
        var source = draft.Scopes.Single(s => s.Name == scope);
        foreach (var choice in source.Choices) choice.Selected = keys.Contains(choice.Pair.Field);
        var preset = draft.Capture(scope);
        Assert.Equal(keys, preset.Groups.Single().Fields.Select(p => p.Field));
        return preset;
    }

    [Fact]
    public async Task SavedSelectionsReopenWithOnlySelectedTokensChanged()
    {
        const string source = "ClassInfo\r\n{\r\n name From\r\n weapons \"wp_melee | WP_SABER\"\r\n" +
            " forcepowers \"fp_push,3|fp_see\"\r\n forcepool 99\r\n maxhealth 140\r\n maxarmor 80\r\n}\r\n";
        const string target = "ClassInfo\r\n{\r\n name To\r\n weapons \"WP_BLASTER\" // keep\r\n" +
            " forcepowers \"FP_PUSH,1\"\r\n forcepool 99\r\n maxhealth 100\r\n maxarmor 10\r\n unknown \"café\"\r\n}\r\n";
        string path = Path.Combine(_dir, "presets.json");
        var store = new PresetStore(path);
        var from = TestApp.LoadLoose(WriteText("from.mbch", source));
        var form = TestApp.CreateForm(from, from.Files.Single());
        Assert.Contains(new PresetDraft(TestApp.CreateViewModel(), form.PresetTemplate, form).Scopes, s => s.Name == "Weapons");
        Assert.Null(store.Save(Capture(form, "Weapons", "weapons")));
        Assert.Null(store.Save(Capture(form, "Force Powers", "forcepowers", "forcepool")));
        Assert.Null(store.Save(Capture(form, "Stats & Balance", "maxhealth")));
        Assert.False(from.Files.Single().HasPendingEdits);

        var vm = TestApp.CreateViewModel(presets: new PresetStore(path));
        string original = WriteText("to.mbch", target);
        var file = vm.Open(original).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var presets = vm.Presets.Items;
        Assert.Equal(3, presets.Count);
        Assert.False(vm.Form!.PreviewPreset(presets[1])[1].Changes);
        Assert.Equal(File.ReadAllBytes(original), file.ToBytes());
        foreach (var preset in presets) Assert.Null(vm.Form.ApplyPreset(preset));
        var flags = Assert.IsType<FlagsFieldViewModel>(vm.Form.Field("weapons"));
        Assert.Contains(flags.FlagItems, f => f.IsChecked && f.Value == "WP_SABER");
        var levels = Assert.IsType<LevelsFieldViewModel>(vm.Form.Field("forcepowers"));
        Assert.Contains(levels.Rows, r => r.Token == "FP_PUSH" && r.Level == "3");
        Assert.Equal("140", vm.Rows.Single().MaxHealth);
        string expected = target.Replace("WP_BLASTER", "wp_melee | WP_SABER")
            .Replace("FP_PUSH,1", "fp_push,3|fp_see").Replace("100", "140");
        Assert.Equal(expected, vm.Editor.Text);
        string copy = Path.Combine(_dir, "copy.mbch");
        new SaveService().SaveLooseAsCopy(file, copy);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(expected), TestApp.LoadLoose(copy).Files.Single().ToBytes());
    }

    [Fact]
    public void HiddenMissingAndUnchangedFieldsDoNotDirtyTheFile()
    {
        var profile = TestApp.LoadLoose(WriteText("one.mbch", "ClassInfo\n{\n name One\n saber1_2 hidden\n}\n"));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);
        Assert.False(form.Field("saber1_2").IsVisible);
        var preset = new FormPreset("Test", "mbch", [new("Saber", 0, [new("saber1_2", "new"), new("gone", "1")])]);
        Assert.Equal(["hidden", "unavailable in this template"], form.PreviewPreset(preset).Select(c => c.Reason));
        Assert.NotNull(form.ApplyPreset(preset));
        Assert.NotNull(form.ApplyPreset(Capture(form, "Identity", "name")));
        Assert.Contains("missing ForceInfo0", form.PreviewPreset(preset with { Groups = [new("ForceInfo0", 1, [new("Icon", "test")])] })[0].Reason);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public async Task GameSpecificFieldsAreSkippedWhileAvailableFieldsCanBeAdded()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("hilts.sab", "first\n{\n forceBlocking 1\n}\nsecond\n{\n forceBlocking 1\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Last());
        var form = vm.Form!;
        var preset = new FormPreset("Combat", "sab", [new("Combat", 0, [new("forceBlocking", "0"), new("twoHanded", "1")])]);
        var preview = form.PreviewPreset(preset);
        Assert.Equal("unavailable in this game", preview[0].Reason);
        Assert.True(preview[1].Changes);
        Assert.Null(form.ApplyPreset(preset));
        Assert.Equal("1", form.Field("forceBlocking").Value);
        Assert.Equal("1", form.Field("twoHanded").Value);
        Assert.Same(form.TargetBlock, Assert.Single(vm.SelectedRow!.Entry.File.Document.FindBlocksByPrefix(""),
            b => b.Children.OfType<JediEdit.Models.Fa.FaKeyValueToken>().Any(t => t.Key == "twoHanded")));
    }

    [Fact]
    public void RepeatedBlockNamesTargetOnlyTheMatchingOccurrence()
    {
        const string text = "ClassInfo\n{\n name One\n}\nWeaponInfo0\n{\n Icon \"first\"\n}\nWeaponInfo0\n{\n Icon \"second\"\n}\n";
        var profile = TestApp.LoadLoose(WriteText("one.mbch", text));
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);
        var draft = new PresetDraft(TestApp.CreateViewModel(), form.PresetTemplate, form);
        var scope = draft.Scopes.Single(s => s.Occurrence == 2);
        scope.Choices.Single(c => c.Pair.Field == "Icon").Editor.Value = "changed";
        Assert.Equal(text, file.Document.Serialize());
        Assert.Null(form.ApplyPreset(draft.Capture("Icon")));
        Assert.Equal(text.Replace("second", "changed"), file.Document.Serialize());
    }

    [Fact]
    public void UnreadableStoreIsBackedUpAndChangesPersist()
    {
        string path = WriteText("presets.json", "[null]");
        var store = new PresetStore(path);
        Assert.NotNull(store.Problem);
        Assert.Empty(store.Items);
        Assert.Equal("[null]", File.ReadAllText(path + ".bad"));
        var preset = new FormPreset("Stats", "mbch", [new("Stats & Balance", 0, [new("maxhealth", "101")])]);
        Assert.Null(store.Save(preset));
        Assert.NotNull(store.Save(preset with { Name = " stats " }));
        Assert.Null(store.Rename(store.Items.Single(), "Health"));
        store = new PresetStore(path);
        Assert.Equal("Health", store.Items.Single().Name);
        Assert.Null(store.Delete(store.Items.Single()));
        Assert.Empty(new PresetStore(path).Items);
    }
}
