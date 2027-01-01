using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JediEdit.ViewModels;
using JediEdit.Views;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    [Fact]
    public Task VehicleCompanionButtonIsKeyboardAccessible() => Run(async () =>
    {
        var (vm, window) = Open(Write("test.veh", "test\n{\n type VH_FIGHTER\n}\n"));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, b => b.Content as string == "Create NPC…");
        Assert.True(button.Focus());
        Assert.True(button.Command?.CanExecute(null));
    });

    [Fact]
    public Task OpenNpcButtonNavigatesByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(Write("scout.veh", "scout\n{\n type VH_FIGHTER\n}\n"),
            Write("pack.npc", "other\n{\n}\nscout\n{\n class CLASS_VEHICLE\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".veh"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, b => b.Content as string == "Open NPC").Focus());
        Press(window, PhysicalKey.Enter);
        Assert.Equal(".npc", vm.SelectedRow!.Extension);
        Assert.Equal(1, vm.SelectedRow.Entry.BlockIndex);
    });

    [Fact]
    public Task OpenVehicleButtonNavigatesByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(Write("pack.veh", "other\n{\n}\nscout\n{\n type VH_FIGHTER\n}\n"),
            Write("pilot.npc", "pilot\n{\n class CLASS_VEHICLE\n playerModel scout\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".npc"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, b => b.Content as string == "Open VEH").Focus());
        Press(window, PhysicalKey.Enter);
        Assert.Equal(".veh", vm.SelectedRow!.Extension);
        Assert.Equal(1, vm.SelectedRow.Entry.BlockIndex);
    });

    [Fact]
    public Task EditorWorkflowTests_PresetsStatisticsAndAutoFillOpenAndCancel() => Run(async () =>
    {
        var (vm, window) = Open(Write("example.mbch", "ClassInfo\n{\n name unit\n maxhealth 100\n}\n"));
        var row = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(row);
        Dispatcher.UIThread.RunJobs();
        var draft = vm.Form!.CreateRandomizer();
        var presets = new PresetDialog(draft, vm);
        presets.Show(window);
        Dispatcher.UIThread.RunJobs();
        var starter = Find<ComboBox>(presets, c => c.Name == "SectionFilter");
        starter.SelectedItem = "Tank";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("maxhealth", Find<TextBox>(presets, b => b.Name == "Rules").Text);
        Find<TextBox>(presets, b => b.Name == "RuleStep").Text = "25";
        Assert.True(Find<Button>(presets, b => b.Name == "UpdateRule").Focus());
        Press(presets, PhysicalKey.Enter);
        Assert.Contains("\"Step\": 25", Find<TextBox>(presets, b => b.Name == "Rules").Text);
        Assert.True(Find<Button>(presets, b => b.Name == "Duplicate").Focus());
        Press(presets, PhysicalKey.Enter);
        Assert.Equal("Tank copy", Find<TextBox>(presets, b => b.Name == "NewName").Text);
        presets.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Null(draft.Preset);
        Assert.Empty(vm.Settings.Generators);
        Assert.True(Find<Button>(window, b => b.Name == "SuggestValue").Focus());
        Press(window, PhysicalKey.Enter);
        var fill = Assert.IsType<AutoFillDialog>(Assert.Single(window.OwnedWindows));
        Assert.Equal("Balanced", Find<ComboBox>(fill, c => c.Name == "Mode").SelectedItem);
        fill.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.True(Find<Button>(window, b => b.Name == "Statistics").Focus());
        Press(window, PhysicalKey.Enter);
        var report = Assert.IsType<StatisticsDialog>(Assert.Single(window.OwnedWindows));
        var fields = Find<ListBox>(report, l => l.Name == "Fields");
        await Until(() => fields.ItemCount > 0);
        Assert.True(fields.ItemCount > 0, Find<TextBlock>(report, t => t.Name == "Summary").Text);
        Find<TextBox>(report, b => b.Name == "Search").Text = "mbch.maxhealth";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, fields.ItemCount);
        report.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Null(row.Entry.File.EditedText);
        window.Close();
    });

    [Fact]
    public Task GenerationSearchKeepsTheEditedPresetEvenWhenHidden() => Run(async () =>
    {
        var (vm, window) = Open(Write("example.scl", "ClassInfo\n{\n name unit\n maxhealth 100\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var presets = new PresetDialog(vm.Form!.CreateRandomizer(), vm);
        presets.Show(window);
        Dispatcher.UIThread.RunJobs();
        var starters = Find<ComboBox>(presets, c => c.Name == "SectionFilter");
        Assert.True(starters.IsVisible);
        Assert.Contains("Infantry", starters.Items);
        starters.SelectedItem = "Heavy";
        var save = Find<Button>(presets, b => b.Name == "Rename");
        save.Focus();
        Press(presets, PhysicalKey.Enter);
        var original = Assert.Single(vm.Settings.Generators).Preset;
        var search = Find<TextBox>(presets, b => b.Name == "Search");
        var name = Find<TextBox>(presets, b => b.Name == "NewName");
        name.Text = "Armored";
        search.Text = "Hea";
        Dispatcher.UIThread.RunJobs();
        Assert.Same(original, Find<ComboBox>(presets, c => c.Name == "Saved").SelectedItem);
        Assert.Equal("Armored", name.Text);
        search.Text = "absent";
        Dispatcher.UIThread.RunJobs();
        save.Focus();
        Press(presets, PhysicalKey.Enter);
        Assert.Equal("Armored", Assert.Single(vm.Settings.Generators).Preset.Name);
        presets.Close();
        window.Close();
    });

    [Fact]
    public Task Presets_SelectAndUnselectAllOnlyAffectTheCurrentSection() => Run(() =>
    {
        var dialog = new PresetDialog(TestApp.CreateViewModel(), null);
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var scopes = Find<ListBox>(dialog, l => l.Name == "Scope");
        var weapon = scopes.Items.OfType<PresetScope>().Single(s => s.Name == "WeaponInfo0");
        var force = scopes.Items.OfType<PresetScope>().Single(s => s.Name == "ForceInfo0");
        weapon.Choices[0].Selected = true;
        scopes.SelectedItem = force;
        Dispatcher.UIThread.RunJobs();
        var name = force.Choices.Single(c => c.Editor.Key == "ForcePowerName");
        name.Editor.Value = "Push";
        Assert.True(Find<Button>(dialog, b => b.Name == "SelectAll").Focus());
        Press(dialog, PhysicalKey.Enter);
        Assert.Equal(force.Choices.Count, force.Count);
        Assert.Equal(1, weapon.Count);
        Assert.True(Find<Button>(dialog, b => b.Name == "UnselectAll").Focus());
        Press(dialog, PhysicalKey.Enter);
        Assert.Equal(0, force.Count);
        Assert.Equal("Push", name.Editor.Value);
        Assert.True(weapon.Choices[0].Selected);
        Assert.Equal("1 field selected in 1 section", Find<TextBlock>(dialog, t => t.Name == "Summary").Text);
        dialog.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Presets_EditAcrossSectionsAndFilterWithoutAnOpenFile() => Run(() =>
    {
        var vm = TestApp.CreateViewModel();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, b => b.Name == "BlankPresets").Focus());
        Press(window, PhysicalKey.Enter);
        var dialog = Assert.IsType<PresetDialog>(Assert.Single(window.OwnedWindows));
        var scopes = Find<ListBox>(dialog, l => l.Name == "Scope");
        void Edit(string section, string field, string value)
        {
            scopes.SelectedItem = scopes.Items.OfType<PresetScope>().Single(s => s.Name == section);
            Dispatcher.UIThread.RunJobs();
            Find<TextBox>(dialog, b => b.DataContext is FieldViewModel f && f.Key == field).Text = value;
            Dispatcher.UIThread.RunJobs();
        }
        Edit("WeaponInfo0", "WeaponName", "Side arm");
        Edit("ForceInfo0", "ForcePowerName", "Push");
        Find<TextBox>(dialog, b => b.Name == "PresetName").Text = "Powers";
        Find<TextBox>(dialog, b => b.Name == "Category").Text = "Scout";
        Assert.True(Find<Button>(dialog, b => b.Name == "Save").Focus());
        Press(dialog, PhysicalKey.Enter);
        var preset = Assert.Single(vm.Presets.Items);
        Assert.Equal(2, preset.Groups.Count);
        Assert.False(Find<Button>(dialog, b => b.Name == "Apply").IsEnabled);
        var categories = Find<ComboBox>(dialog, b => b.Name == "CategoryFilter");
        categories.SelectedItem = "Scout";
        Assert.Equal(1, categories.SelectedIndex);
        var matches = Find<ComboBox>(dialog, b => b.Name == "Saved");
        Assert.Equal(preset, matches.SelectedItem);
        Find<TextBox>(dialog, b => b.Name == "Search").Text = "other";
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(matches.Items);
        dialog.Close();
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Presets_KeyboardSavePreviewAndApply() => Run(async () =>
    {
        var (vm, window) = Open(Write("one.mbch", "ClassInfo\n{\n name One\n maxhealth 135\n}\n"),
            Write("two.mbch", "ClassInfo\n{\n name Two\n maxhealth 100\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.MaxHealth == "135"));
        vm.Form!.SelectedTab = vm.Form.Sections.Single(s => s.Title == "Stats & Balance");
        Dispatcher.UIThread.RunJobs();

        PresetDialog OpenPresets()
        {
            Assert.True(Find<Button>(window, b => b.Name == "Presets").Focus());
            Press(window, PhysicalKey.Enter);
            return Assert.IsType<PresetDialog>(Assert.Single(window.OwnedWindows));
        }

        var dialog = OpenPresets();
        Find<TextBox>(dialog, b => b.Name == "PresetName").Text = "Health";
        Assert.True(Find<CheckBox>(dialog, c => c.DataContext is PresetChoice { Pair.Field: "maxhealth" }).Focus());
        Press(dialog, PhysicalKey.Space);
        Find<TextBox>(dialog, b => b.DataContext is NumberFieldViewModel { Key: "maxhealth" }).Text = "145";
        Assert.True(Find<Button>(dialog, b => b.Name == "Save").Focus());
        Press(dialog, PhysicalKey.Enter);
        Assert.Single(vm.Presets.Items);
        Assert.True(Find<Button>(dialog, b => b.Name == "Apply").IsEnabled);
        Assert.Equal("135", vm.SelectedRow!.MaxHealth);
        Assert.False(vm.SelectedRow.Entry.File.HasPendingEdits);
        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.MaxHealth == "100"));
        Dispatcher.UIThread.RunJobs();
        dialog = OpenPresets();
        Assert.True(Find<TextBlock>(dialog, b => b.Text?.Contains("100 → 145") == true).IsEffectivelyVisible);
        Assert.False(vm.SelectedRow!.Entry.File.HasPendingEdits);
        Assert.True(Find<Button>(dialog, b => b.Name == "Apply").Focus());
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        Assert.Equal("145", vm.SelectedRow.MaxHealth);
        vm.RevertAllUnsavedChanges();
        window.Close();
    });

    [Fact]
    public Task GoToButton_ReachesEntriesAndReferencesTabLeadsBack() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.sab", "hilt\n{\n}\n"),
            Write("one.mbch", "ClassInfo\n{\n\tname One\n\tsaber1 hilt\n\tsaber2 HILT\n\tsaber1_2 \"HiLt\"\n}\nWeaponInfo0\n{\n\tIcon \"gfx/x\"\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".mbch"));
        Dispatcher.UIThread.RunJobs();

        vm.Form!.SelectedTab = vm.Form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        Dispatcher.UIThread.RunJobs();
        Assert.True(GoTo(window, "Icon").IsEffectivelyVisible);

        vm.Form.SelectedTab = vm.Form.Sections.Single(s => s.Fields.Any(f => f.Key == "saber1"));
        Dispatcher.UIThread.RunJobs();
        Assert.False(GoTo(window, "saberDamageStyle").IsVisible);
        var button = GoTo(window, "saber1");
        Assert.True(button.IsEffectivelyEnabled);
        Assert.StartsWith("Go to ", Avalonia.Automation.AutomationProperties.GetName(button));
        Assert.True(button.Focus());
        Press(window, PhysicalKey.Enter);
        for (int i = 0; i < 200 && vm.IsFormLoading; i++) await Task.Delay(10);
        Assert.Equal("hilt", vm.SelectedRow!.Entry.BlockPath);

        Press(window, PhysicalKey.Digit6, RawInputModifiers.Control);
        Assert.True(vm.ReferencesActive);
        await vm.ReferenceSearch;
        Dispatcher.UIThread.RunJobs();
        Find<Button>(window, b => b.DataContext is JediEdit.ViewModels.ReferenceOccurrence { Number: 1 } && b.IsEffectivelyVisible).Focus();
        Press(window, PhysicalKey.Enter);
        for (int i = 0; i < 200 && vm.IsFormLoading; i++) await Task.Delay(10);
        Assert.Equal(".mbch", vm.SelectedRow!.Extension);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("saber1", EntryFormPane.FieldOf(Focused(window))?.Key);
        Press(window, PhysicalKey.F8);
        Assert.Equal("saber2", EntryFormPane.FieldOf(Focused(window))?.Key);
        Press(window, PhysicalKey.F8, RawInputModifiers.Shift);
        Assert.Equal("saber1", EntryFormPane.FieldOf(Focused(window))?.Key);
        Press(window, PhysicalKey.F8, RawInputModifiers.Shift);
        var raw = Find<TextBox>(window, t => t.Name == "EditorBox");
        Assert.True(raw.IsFocused);
        Assert.Equal("HiLt", raw.SelectedText);
        Assert.False(vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "saber1_2").IsVisible);
        Find<Button>(window, b => Equals(b.Content, "Back") && b.IsEffectivelyVisible).Focus();
        Press(window, PhysicalKey.Enter);
        for (int i = 0; i < 200 && vm.IsFormLoading; i++) await Task.Delay(10);
        Assert.True(vm.ReferencesActive);
        Assert.Equal("hilt", vm.SelectedRow!.Entry.BlockPath);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();

        static Button GoTo(Window window, string key) => Find<Button>(window, b =>
            b.Classes.Contains("goToAsset") && b.DataContext is JediEdit.ViewModels.FieldViewModel f && f.Key == key);
    });

    [Fact]
    public Task PlayButton_PlaysByKeyboardWithoutWritingTheTypedText() => Run(async () =>
    {
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        const string text = "hilt\n{\n soundOn on\n soundLoop sound/gone.wav\n}\n";
        string folder = Directory.CreateDirectory(Path.Combine(_dir, "sound")).FullName;
        foreach (string name in new[] { "on.wav", "typed.wav" }) File.WriteAllBytes(Path.Combine(folder, name), SoundPlayerTests.Wav(2));
        var (vm, window) = Open(Write("a.sab", text), Path.Combine(folder, "on.wav"), Path.Combine(folder, "typed.wav"));
        vm.Sounds = new()
        {
            Output = () =>
            {
                var output = new SoundPlayerTests.FakeOutput();
                lock (outputs) outputs.Add(output);
                return output;
            }
        };
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".sab"));
        Dispatcher.UIThread.RunJobs();
        var form = vm.Form!;
        var sounds = form.Sections.Single(s => s.Fields.Any(f => f.Key == "soundOn"));
        form.SelectedTab = sounds;
        Dispatcher.UIThread.RunJobs();
        var file = vm.SelectedRow!.Entry.File;
        var field = sounds.Fields.Single(f => f.Key == "soundOn");
        var play = PlayButton("soundOn");
        Assert.Equal($"Play {field.AccessibleName}", Avalonia.Automation.AutomationProperties.GetName(play));
        Assert.False(PlayButton("soundOff").IsEffectivelyEnabled);

        Assert.True(Find<EntryFormPane>(window).FocusField(field));
        field.Value = "sound/typed.wav";
        play.Focus();
        Press(window, PhysicalKey.Enter);
        await Until(() => outputs.Count == 1 && Equals(play.Content, "Stop"));
        Assert.True(play.IsFocused);
        Assert.StartsWith("sound/typed.wav", field.SoundNote);
        Assert.Equal(text, file.Document.Serialize());
        Press(window, PhysicalKey.Enter);
        await Until(() => outputs[0].Disposed && Equals(play.Content, "Play"));

        // Leaving the button writes the text, as leaving the field does.
        PlayButton("soundLoop").Focus();
        Press(window, PhysicalKey.Enter);
        var missing = sounds.Fields.Single(f => f.Key == "soundLoop");
        await Until(() => missing.SoundNote.Contains("was not found"));
        Find<EntryFormPane>(window).FocusField(missing);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("soundOn \"sound/typed.wav\"", file.Document.Serialize());

        // The button goes out of sight with its section and its window.
        play.Focus();
        Press(window, PhysicalKey.Enter);
        await Until(() => outputs.Count == 2);
        form.SelectedTab = form.Sections.First(s => s != sounds);
        await Until(() => outputs[1].Disposed);
        form.SelectedTab = sounds;
        Dispatcher.UIThread.RunJobs();
        PlayButton("soundOn").Focus();
        Press(window, PhysicalKey.Enter);
        await Until(() => outputs.Count == 3);
        window.WindowState = WindowState.Minimized;
        await Until(() => outputs[2].Disposed);
        window.Close();

        Button PlayButton(string key) => Find<Button>(window, b =>
            b.Classes.Contains("playSound") && b.DataContext is JediEdit.ViewModels.FieldViewModel f && f.Key == key);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PlayMenu_ChoosesASoundByKeyboardWithoutWritingTheTypedText(bool choose) => Run(async () =>
    {
        var outputs = new List<SoundPlayerTests.FakeOutput>();
        foreach (string name in new[] { "one.wav", "two.wav" }) File.WriteAllBytes(Path.Combine(_dir, name), SoundPlayerTests.Wav(2));
        const string text = "Sound\n{\n\tsounds\n\t[\n\t\tone.wav\n\t\tgone.wav\n\t]\n}\n";
        var (vm, window) = Open(Write("a.efx", text), Path.Combine(_dir, "one.wav"), Path.Combine(_dir, "two.wav"));
        vm.Sounds = new()
        {
            Output = () =>
            {
                var output = new SoundPlayerTests.FakeOutput();
                lock (outputs) outputs.Add(output);
                return output;
            }
        };
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".efx"));
        Dispatcher.UIThread.RunJobs();
        vm.Form!.SelectedTab = vm.Form.Blocks[0];
        Dispatcher.UIThread.RunJobs();
        var list = vm.Form.Blocks[0].Fields.OfType<JediEdit.ViewModels.ListFieldViewModel>().Single(f => f.Key == "sounds");
        var file = vm.SelectedRow!.Entry.File;
        var play = Find<Button>(window, b => b.Classes.Contains("playSound") && b.DataContext == list);
        Assert.True(Find<EntryFormPane>(window).FocusField(list));
        list.Rows[1].Text = "two.wav";
        play.Focus();
        Press(window, PhysicalKey.Enter);
        await Until(() => Focused(window) is MenuItem);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("two.wav", Assert.IsType<TextBlock>(Assert.IsType<MenuItem>(Focused(window)).Header).Text);
        Assert.Equal(text, file.Document.Serialize());
        Press(window, choose ? PhysicalKey.Enter : PhysicalKey.Escape);
        await Until(() => play.IsFocused);
        if (choose)
        {
            await Until(() => outputs.Count == 1 && Equals(play.Content, "Stop"));
            Assert.StartsWith("two.wav", list.SoundNote);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(text, file.Document.Serialize());

        // Leaving the button still writes the text.
        Assert.True(Find<EntryFormPane>(window).FocusField(list));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("two.wav", file.Document.Serialize());
        window.Close();
        await Until(() => outputs.All(o => o.Disposed));
    });

    [Fact]
    public Task ShadowedReferenceUsesRawAndRemovalKeepsTheCaret() => Run(async () =>
    {
        const string text = "ClassInfo\n{\n name One\n saber1 other\n saber1 \"hilt\"\n}\n";
        var (vm, window) = Open(Write("a.sab", "hilt\n{\n}\n"), Write("one.mbch", text));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".sab"));
        Press(window, PhysicalKey.Digit6, RawInputModifiers.Control);
        await vm.ReferenceSearch;
        var occurrence = Assert.Single(Assert.Single(vm.ReferenceItems).Occurrences);
        await vm.NavigateReferenceAsync(0, occurrence);
        Dispatcher.UIThread.RunJobs();
        var raw = Find<TextBox>(window, t => t.Name == "EditorBox");
        Assert.True(raw.IsFocused);
        Assert.Equal("hilt", raw.SelectedText);
        Assert.False(vm.HasUnsavedChanges);

        raw.Text = text.Replace("hilt", "gone");
        raw.SelectionStart = raw.SelectionEnd = raw.CaretIndex = 3;
        await vm.NavigateReferenceAsync(0, occurrence);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("no longer available", vm.Announcement);
        Assert.True(raw.IsFocused);
        Assert.Equal(3, raw.CaretIndex);
        window.Close();
    });

    [Fact]
    public Task InheritedWeaponDamageSurvivesFocusAndTabChanges() => Run(async () =>
    {
        const string source = "{\n weaponclass weapon_parent\n attackDefinition main\n {\n  damage 40\n  fireTime 200\n }\n}\n" +
            "{\n weaponclass weapon_child\n baseweapon weapon_parent\n}\n";
        var (vm, window) = Open(Write("pair.wpn", source));
        var child = vm.Rows.Single(r => r.DisplayName == "weapon_child");
        await vm.TrySelectRowAsync(child);
        vm.Form!.SelectedTab = vm.Form.Blocks.Single(b => b.Title == "Main Attack");
        Dispatcher.UIThread.RunJobs();
        var box = Find<TextBox>(window, b => b.DataContext is NumberFieldViewModel { Key: "damage" });
        Assert.True(box.Focus());
        Assert.Contains("40 (weapon_parent)", Assert.IsType<NumberFieldViewModel>(box.DataContext).Note);
        vm.Form.SelectedTab = vm.Form.Blocks.Single(b => b.Title == "Alt Attack");
        Dispatcher.UIThread.RunJobs();
        vm.Form.Commit();
        Assert.Null(child.Entry.File.EditedText);
        Assert.Equal(source, child.Entry.File.CurrentText);
        window.Close();
    });

    [Fact]
    public Task WeaponAttack_ShowsNamedValuesPerDifficulty() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.wpn",
            "{\n\tweaponclass weapon_a\n\tattackDefinition main\n\t{\n\t\tnpcDamage 6 12 16\n\t}\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.Form!.SelectedTab = vm.Form.Blocks.Single(b => b.Title == "Main Attack");
        Dispatcher.UIThread.RunJobs();

        var hard = Find<TextBox>(window, b => AutomationProperties.GetName(b) == "NPC Damage Hard");
        Assert.True(hard.IsEffectivelyVisible);
        Assert.Equal(("16", "Hard"), (hard.Text, hard.PlaceholderText));
        window.Close();
    });

    [Fact]
    public Task EffectForm_AddsPrimitivesAndListEntriesByKeyboard() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.efx",
            "Particle\n{\n\tshader gfx/a\n\torigin 1 2 3\n\trgb\n\t{\n\t\tstart 1 0 0\n\t}\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.Form!.SelectedTab = vm.Form.Blocks.Single();
        Dispatcher.UIThread.RunJobs();

        TextBox Box(string name) => Find<TextBox>(window, b => AutomationProperties.GetName(b) == name);
        Assert.Equal(("2", ""), (Box("Origin Y").Text, Box("Origin Y max").Text));
        Assert.True(Box("Start Red").IsEffectivelyVisible);

        Find<Button>(window, b => AutomationProperties.GetName(b) == "Add to Shaders").Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Contains(window.GetVisualDescendants().OfType<FilterableDropdown>(),
            d => AutomationProperties.GetName(d) == "Shaders 2" && d.IsEffectivelyVisible);
        Find<Button>(window, b => AutomationProperties.GetName(b) == "Remove Shaders 2").Focus();
        Press(window, PhysicalKey.Enter);

        Find<Button>(window, b => Equals(b.Content, "Add primitive")).Focus();
        Press(window, PhysicalKey.Enter);
        Assert.Equal(["Particle 1", "Particle 2"], vm.Form!.Blocks.Select(b => b.Title));
        Assert.StartsWith("Particle\n{\n\tshader gfx/a\n\torigin 1 2 3\n", vm.SelectedRow!.Entry.File.CurrentText);
        window.Close();
    });

    [Fact]
    public Task GoToButton_ShowsTheAssetInTheAssetsWindow() => Run(async () =>
    {
        string pk3 = Path.Combine(_dir, "a.pk3");
        using (var zip = System.IO.Compression.ZipFile.Open(pk3, System.IO.Compression.ZipArchiveMode.Create))
        {
            for (int i = 0; i < 300; i++) zip.CreateEntry($"gfx/{i:000}.tga");
            zip.CreateEntry("models/players/kyle/model.glm");
        }

        var (vm, window) = Open();
        await vm.OpenPathsAsync([pk3], []);
        await vm.OpenReferenceAsync(new JediEdit.Services.AssetReference("model", "kyle"));
        var dialog = Assert.IsType<AssetBrowserDialog>(Assert.Single(window.OwnedWindows));
        var list = Find<ListBox>(dialog);
        for (int i = 0; i < 200 && !list.IsEffectivelyEnabled; i++) await Task.Delay(10);
        Dispatcher.UIThread.RunJobs();
        var selected = Assert.IsType<JediEdit.ViewModels.AssetRow>(list.SelectedItem);
        Assert.Equal("models/players/kyle/model.glm", selected.GamePath);
        Assert.NotNull(list.ContainerFromItem(selected));
        dialog.Close();
        window.Close();
    });

    [Fact]
    public Task Glossary_OpensAtTheFocusedValueAndReturnsFocus() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbch",
            "ClassInfo\n{\n\tname One\n\tmbclass MB_CLASS_JEDI\n\tsaberstyle SS_FAST|SS_STAFF\n\tattributes MB_ATT_BLASTER,2\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);

        void Show(string key)
        {
            vm.Form!.SelectedTab = vm.Form.Sections.Single(s => s.Fields.Any(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase)));
            Dispatcher.UIThread.RunJobs();
        }

        GlossaryDialog Dialog() => Assert.IsType<GlossaryDialog>(Assert.Single(window.OwnedWindows));
        void Close(GlossaryDialog dialog)
        {
            // The key press closes the dialog, so there is no release to send.
            dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OwnedWindows);
        }

        // A checkbox explains itself, not the field's first value.
        Show("saberstyle");
        var staff = Find<CheckBox>(window, c => c.DataContext is JediEdit.ViewModels.FlagItemViewModel { Value: "SS_STAFF" });
        staff.Focus();
        Press(window, PhysicalKey.F1, RawInputModifiers.Shift);
        var dialog = Dialog();
        var item = Assert.IsType<ListBoxItem>(Focused(dialog));
        Assert.Contains("SS_STAFF, Saber styles", AccessibleName(item));
        Assert.Equal(Find<TextBox>(dialog, t => t.Name == "Explanation").Text, AccessibleHelp(item));
        Assert.True(CheckNames(dialog, "Glossary") > 8);
        Close(dialog);
        Assert.Same(staff, Focused(window));
        Assert.True(staff.IsChecked);

        // The menu key offers the same without changing the value.
        Press(window, PhysicalKey.ContextMenu);
        Assert.Equal("Show in glossary", Assert.IsType<MenuItem>(Focused(window)).Header);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("Field note…", Assert.IsType<MenuItem>(Focused(window)).Header);
        Press(window, PhysicalKey.ArrowUp);
        Press(window, PhysicalKey.Enter);
        dialog = Dialog();
        Assert.Contains("SS_STAFF", AccessibleName(Assert.IsType<ListBoxItem>(Focused(dialog))));
        Close(dialog);

        Show("attributes");
        var level = Find<TextBox>(window, t => t.DataContext is JediEdit.ViewModels.LevelRowViewModel { Token: "MB_ATT_BLASTER" });
        level.Focus();
        Press(window, PhysicalKey.F1, RawInputModifiers.Shift);
        dialog = Dialog();
        Assert.Contains("MB_ATT_BLASTER", AccessibleName(Assert.IsType<ListBoxItem>(Focused(dialog))));
        Close(dialog);

        Show("mbclass");
        var combo = Find<ComboBox>(window, c => c.DataContext is JediEdit.ViewModels.FieldViewModel f &&
            f.Key.Equals("mbclass", StringComparison.OrdinalIgnoreCase));
        combo.Focus();
        Press(window, PhysicalKey.F1, RawInputModifiers.Shift);
        dialog = Dialog();
        Assert.Contains("MB_CLASS_JEDI", AccessibleName(Assert.IsType<ListBoxItem>(Focused(dialog))));
        Close(dialog);

        var button = Find<Button>(window, b => b.Classes.Contains("glossary") && b.DataContext == combo.DataContext);
        Assert.StartsWith("Explain ", AccessibleName(button));
        button.Focus();
        Press(window, PhysicalKey.Enter);
        dialog = Dialog();
        Assert.Contains("MB_CLASS_JEDI", AccessibleName(Assert.IsType<ListBoxItem>(Focused(dialog))));
        Close(dialog);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("glossary") &&
            b.IsVisible && b.DataContext is JediEdit.ViewModels.FieldViewModel { HasGlossary: false });
        Assert.False(vm.HasUnsavedChanges);
        window.Close();
    });

    [Fact]
    public Task Glossary_SearchesByKeyboardFromTheToolbar() => Run(() =>
    {
        var (_, window) = Open();
        var help = Find<Button>(window, b => b.Name == "HelpButton");
        help.Focus();
        Press(window, PhysicalKey.Enter);
        var items = Assert.IsType<MenuFlyout>(help.Flyout).Items.OfType<MenuItem>().ToList();
        Assert.Equal(["Glossary…", "Keyboard shortcuts", "Profile field notes…"], items.Select(i => i.Header));
        Assert.True(items[0].IsEffectivelyVisible);
        var menu = Assert.IsAssignableFrom<TopLevel>(TopLevel.GetTopLevel(items[0]));
        if (!items[0].IsFocused) menu.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(items[0].IsFocused);
        menu.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.IsType<GlossaryDialog>(Assert.Single(window.OwnedWindows));
        var search = Find<TextBox>(dialog, t => t.Name == "Search");
        Assert.True(search.IsFocused);
        dialog.KeyTextInput("ss_staff");
        Dispatcher.UIThread.RunJobs();
        Press(dialog, PhysicalKey.ArrowDown);
        Assert.Contains("SS_STAFF", AccessibleName(Assert.IsType<ListBoxItem>(Focused(dialog))));
        var summary = Find<TextBlock>(dialog, t => t.Name == "Summary");
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(summary));
        Press(dialog, PhysicalKey.Tab);
        Assert.Equal("Explanation", Assert.IsType<TextBox>(Focused(dialog)).Name);
        dialog.Close();
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(PhysicalKey.ArrowDown, RawInputModifiers.Alt)]
    [InlineData(PhysicalKey.F4, RawInputModifiers.None)]
    public Task Dropdown_ShortcutShowsEveryOption(PhysicalKey key, RawInputModifiers modifiers) => Run(() =>
    {
        var dropdown = new FilterableDropdown { ItemsSource = new[] { "alpha", "beta", "gamma" }, Text = "beta" };
        var window = new Window { Content = dropdown };
        window.Show();
        dropdown.Focus();
        Press(window, key, modifiers);
        Assert.True(dropdown.IsDropDownOpen);
        var list = Find<ListBox>(Find<Popup>(dropdown).Child!);
        Assert.Equal(3, list.ItemCount);
        Assert.Equal("beta", dropdown.Text);
        Press(window, key, modifiers);
        Assert.False(dropdown.IsDropDownOpen);
        Assert.Equal("beta", dropdown.Text);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Escape_ClosesDropdownBeforeClearingRelatedFiles() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.mbtc", "name \"x\"\r\n"), Write("b.mbtc", "name \"x\"\r\n"));
        await vm.TrySelectRowAsync(vm.Rows[0]);
        await vm.ShowRelatedAsync(vm.Rows[0]);
        Find<TabControl>(window, t => t.Name == "EditorTabs").SelectedItem =
            window.GetVisualDescendants().OfType<TabItem>().Single(t => t.Name == "PreviewTab");
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsShowingRelated);

        var combo = Find<ComboBox>(window, c => c.Name == "ModelRenderer");
        combo.Focus();
        Press(window, PhysicalKey.F4);
        Assert.True(combo.IsDropDownOpen);
        Press(window, PhysicalKey.Escape);
        Assert.False(combo.IsDropDownOpen);
        Assert.True(vm.IsShowingRelated);

        Find<DataGrid>(window, g => g.Name == "EntriesGrid").Focus();
        Press(window, PhysicalKey.Escape);
        Assert.False(vm.IsShowingRelated);
        window.Close();
    });

    [Fact]
    public Task DragHandle_MovesSubclassAndKeepsFocus() => Run(async () =>
    {
        var (vm, window) = Open(Write("team.mbtc",
            "name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"_c1\"\r\n\tclass2 \"_c2\"\r\n}\r\n" +
            "SubclassesForClass1\r\n{\r\n\tsubclass1 \"_sub\"\r\n}\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        for (int i = 0; i < 200 && vm.Form == null; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Form!.SelectedTab = vm.Form.ClassList;
        Find<TabControl>(window, t => t.Name == "EditorTabs").SelectedItem =
            window.GetVisualDescendants().OfType<TabItem>().Single(t => t.Name == "FormTab");
        Dispatcher.UIThread.RunJobs();
        var classes = vm.Form.ClassList!.Classes;
        var subclass = classes[0].Subclasses.Single();

        // The mouse still starts a drag, even from the handle's edge, rather than a click.
        var handle = Find<Button>(window, b => b.Classes.Contains("dragHandle"));
        var edge = handle.TranslatePoint(new Point(1, 1), window)!.Value;
        window.MouseDown(edge, MouseButton.Left);
        Assert.False(handle.IsPressed);
        window.MouseUp(edge, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        handle.Focus();
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Escape);
        Assert.False(vm.HasUnsavedChanges);

        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Same(classes[1], subclass.ParentClass);
        Assert.Contains("SubclassesForClass2", vm.Editor.Text);
        var focused = Assert.IsType<Button>(window.FocusManager!.GetFocusedElement());
        Assert.Same(subclass, focused.DataContext);
        window.Close();
    });

    private static object? Focused(Window window) => window.FocusManager!.GetFocusedElement();

    [Fact]
    public Task EveryControl_HasAReadableName() => Run(async () =>
    {
        var (vm, window) = Open(
            Write("a.mbch", "ClassInfo\r\n{\r\n\tname \"alpha\"\r\n\tmbclass mb_class_soldier\r\n\tweapons wp_blaster | wp_melee\r\n" +
                "\tattributes mb_att_blaster\r\n}\r\nWeaponInfo0\r\n{\r\n\tweapontoreplace wp_blaster\r\n}\r\n"),
            Write("t.mbtc", "name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"alpha\"\r\n}\r\n" +
                "SubclassesForClass1\r\n{\r\n\tsubclass1 \"_s\"\r\n}\r\n"),
            Write("s.sab", "saber\r\n{\r\n\tnumblades 2\r\n}\r\n"));
        var tabs = Find<TabControl>(window, t => t.Name == "EditorTabs");
        int checkedControls = 0;

        foreach (var row in vm.Rows.ToList())
        {
            await vm.TrySelectRowAsync(row);
            await WaitForForm(vm);
            foreach (var tab in tabs.Items.OfType<TabItem>().Where(t => t.IsVisible))
            {
                tabs.SelectedItem = tab;
                if (tab.Name != "FormTab")
                {
                    Check($"{row.DisplayName}, {tab.Name}");
                    continue;
                }

                foreach (var section in vm.Form!.AllTabs)
                {
                    vm.Form.SelectedTab = section;
                    Check($"{row.DisplayName}, {section.Title}");
                }
            }
        }

        Assert.True(checkedControls > 200);
        Assert.False(vm.HasUnsavedChanges);
        window.Close();

        void Check(string where) => checkedControls += CheckNames(window, where);
    });

    [Fact]
    public Task FormField_ReportsEditsAndErrors() => Run(async () =>
    {
        var (vm, window) = Open(Write("t.mbtc", "name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n}\r\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        await WaitForForm(vm);
        Dispatcher.UIThread.RunJobs();
        var box = Find<EntryFormPane>(window).GetVisualDescendants().OfType<TextBox>().First(t => t.Text == "team");
        Assert.Equal("Name", AccessibleName(box));
        Assert.DoesNotContain("Edited", AccessibleHelp(box) ?? "");

        box.Text = "te\"am";
        Assert.StartsWith("Edited", AccessibleHelp(box));
        vm.CommitPendingEditorEdits();
        Assert.Contains("cannot contain a double quote", AccessibleHelp(box));

        box.Text = "team2";
        vm.CommitPendingEditorEdits();
        Assert.DoesNotContain("double quote", AccessibleHelp(box));

        // Focus lands on the text box inside a dropdown, so that is what needs the name.
        vm.Form!.SelectedTab = vm.Form.ClassList;
        Dispatcher.UIThread.RunJobs();
        var dropdown = Find<FilterableDropdown>(Find<EntryFormPane>(window));
        var inner = Find<TextBox>(dropdown);
        Assert.Equal("Class 1", AccessibleName(inner));
        dropdown.Text = "b";
        Assert.StartsWith("Edited", AccessibleHelp(inner));
        vm.ApplyEditorText("name \"team\"\r\nclasses\r\n{\r\n\tclass1 \"a\"\r\n}\r\n");
        window.Hide();
    });
}
