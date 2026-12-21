using System;
using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using ReactiveUI.Primitives;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Regression tests for the M3/M4 bug-fix passes (2026-09-07 audit):
/// transient status, template display names, character count, blockList errors,
/// filtered-row refresh, selection clearing, load ordering, and authored-form
/// preservation in the flags/levels editors.
/// </summary>
public class BugFixPassTests : IDisposable
{
    private readonly string _dir;

    public BugFixPassTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static string RepoRoot => TestPaths.RepoRoot;

    private string CopyCorpusFile(string name)
    {
        string target = Path.Combine(_dir, name);
        File.Copy(Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", name), target);
        return target;
    }

    private static GameProfile Load(MainViewModel vm, params string[] paths)
    {
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, paths);
        vm.RebuildRows();
        return profile;
    }

    // ---- B3: transient status must survive the next UpdateStatus -------------

    [CorpusFact]
    public void Bug3_TransientStatus_SurvivesUpdateStatus()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, CopyCorpusFile("a3a_alien.mbch"));

        vm.ShowTransientStatus("Saved copy: C:\\out\\x.mbch");

        // Trigger UpdateStatus through a filter change; the transient message wins.
        vm.FilterText = "a3a";

        Assert.Equal("Saved copy: C:\\out\\x.mbch", vm.StatusText);
    }

    [CorpusFact]
    public async System.Threading.Tasks.Task TransientStatus_ExpiresWithoutFurtherUpdateStatus()
    {
        var vm = new MainViewModel(
            RepoRoot,
            new AppSettings { AutoLoadLastProfile = false },
            [],
            transientStatusLifetime: TimeSpan.FromMilliseconds(30));
        Load(vm, CopyCorpusFile("a3a_alien.mbch"));

        vm.ShowTransientStatus("Saved copy: C:\\out\\x.mbch");
        Assert.Equal("Saved copy: C:\\out\\x.mbch", vm.StatusText);

        await System.Threading.Tasks.Task.Delay(300);

        Assert.DoesNotContain("Saved copy", vm.StatusText);
        Assert.Contains("Profile:", vm.StatusText);
    }

    [CorpusFact]
    public async System.Threading.Tasks.Task Bug3_ShadowedWarning_SurvivesUpdateStatus()
    {
        string dirA = Path.Combine(_dir, "a");
        string dirB = Path.Combine(_dir, "b");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        string first = Path.Combine(dirA, "dupe.mbch");
        string second = Path.Combine(dirB, "dupe.mbch");
        File.Copy(Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "a3a_alien.mbch"), first);
        File.Copy(Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", "Arena_anakin.mbch"), second);

        var vm = new MainViewModel(RepoRoot);
        Load(vm, first, second);

        // Loose duplicates: the later-loaded copy wins, the first is shadowed (B11).
        var shadowed = vm.Rows.Single(r => r.Entry.IsShadowed);
        await vm.TrySelectRowAsync(shadowed);
        string edited = shadowed.Entry.File.CurrentText.Replace("a3a_alien", "edited_shadow");
        vm.ApplyEditorText(edited);

        Assert.Contains("Warning: shadowed copy", vm.StatusText);
    }

    // ---- B4: template entry names must survive Refresh / edits ---------------

    [CorpusFact]
    public void Bug4_Refresh_KeepsTemplateName()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, CopyCorpusFile("a3a_alien.mbch"));

        var row = vm.Rows.Single();
        string before = row.DisplayName;
        Assert.NotEqual("a3a_alien.mbch", before); // the template name field populated it

        row.RefreshTemplateColumns(
            new TemplateService(Path.Combine(RepoRoot, "Templates", "formats"),
                new EnumDataService(Path.Combine(RepoRoot, "Templates", "enums"))),
            new EnumDataService(Path.Combine(RepoRoot, "Templates", "enums")));
        row.Refresh();

        Assert.Equal(before, row.DisplayName);
    }

    [CorpusFact]
    public async System.Threading.Tasks.Task Bug4_EditingName_ShowsNewTemplateNameInGrid()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, CopyCorpusFile("a3a_alien.mbch"));

        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        var nameField = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "renamed_class";
        vm.Form!.Commit();

        Assert.Equal("renamed_class", row.DisplayName);
    }

    // ---- B5: character count updates on commit -------------------------------

    private const string MbchWithWeaponInfo =
        "//test\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\"blocktest\"\r\n" +
        "\tweapons\t\tWP_MELEE\r\n" +
        "}\r\n" +
        "WeaponInfo0\r\n" +
        "{\r\n" +
        "\tWeaponToReplace\t\tWP_MELEE\r\n" +
        "\tclipSize\t\t5\r\n" +
        "}\r\n";

    [CorpusFact]
    public void Bug5_CharacterCount_UpdatesAfterCommit()
    {
        var vm = new MainViewModel(RepoRoot);
        var profile = Load(vm, CopyCorpusFile("a3a_alien.mbch"));

        var form = vm.BuildForm(profile.Files.Single())!;
        string before = form.CharacterCount;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "a3a_alien_with_a_much_longer_name";
        form.Commit();

        string expected = $"{MbchValidator.ByteCount(profile.Files.Single().CurrentText)}/{MbchValidator.MbchCharacterLimit} bytes";
        Assert.NotEqual(before, form.CharacterCount);
        Assert.Equal(expected, form.CharacterCount);
    }

    // ---- B6: blockList field errors must reach the form error line -----------

    [Fact]
    public void Bug6_BlockListFieldError_SurfacesInFormError()
    {
        string loosePath = Path.Combine(_dir, "blocktest.mbch");
        File.WriteAllText(loosePath, MbchWithWeaponInfo);

        var vm = new MainViewModel(RepoRoot);
        var profile = Load(vm, loosePath);

        var form = vm.BuildForm(profile.Files.Single())!;
        var blockList = form.BlockLists.Single(b => b.BlockName == "WeaponInfo");
        var instance = Assert.Single(blockList.Instances);
        var clipSize = instance.Fields.Single(f => f.Key == "clipSize");
        clipSize.Value = "not-a-number";
        form.Commit();

        Assert.Contains("Clip Size", form.Error);
        Assert.Contains("not a valid integer", form.Error);
    }

    [Fact]
    public void FieldValidationError_PersistsAcrossRepeatedCommitsUntilFixed()
    {
        string loosePath = Path.Combine(_dir, "blocktest_repeat.mbch");
        File.WriteAllText(loosePath, MbchWithWeaponInfo);

        var vm = new MainViewModel(RepoRoot);
        var profile = Load(vm, loosePath);
        var form = vm.BuildForm(profile.Files.Single())!;
        var clipSize = form.BlockLists.Single(b => b.BlockName == "WeaponInfo")
            .Instances.Single().Fields.Single(f => f.Key == "clipSize");

        clipSize.Value = "not-a-number";
        form.Commit(); // writes invalid value and reports the error
        form.Commit(); // original == Value; must not clear the error

        Assert.True(clipSize.HasError);
        Assert.Contains("not a valid integer", clipSize.Error);
        Assert.Contains("Clip Size", form.Error);
        Assert.Contains("not a valid integer", form.Error);

        clipSize.Value = "5";
        form.Commit();
        form.Commit();

        Assert.False(clipSize.HasError);
        Assert.DoesNotContain("Clip Size", form.Error);
    }

    // ---- B7: rows hidden by a filter must still report IsModified ------------

    [CorpusFact]
    public void Bug7_FilteredOutRow_StillCountsAsModified()
    {
        string first = CopyCorpusFile("a3a_alien.mbch");
        string second = CopyCorpusFile("Arena_anakin.mbch");

        var vm = new MainViewModel(RepoRoot);
        Load(vm, first, second);

        // Edit the Arena file WITHOUT it being selected.
        var arenaRow = vm.Rows.Single(r => r.Entry.File.EntryPath == "Arena_anakin.mbch");
        var form = vm.BuildForm(arenaRow.Entry.File)!;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "renamed";
        form.Commit();

        // Hide the edited row behind the name filter.
        vm.FilterText = "a3a";
        Assert.DoesNotContain(vm.Rows, r => r.Entry.File.EntryPath == "Arena_anakin.mbch");

        Assert.True(arenaRow.IsModified, "hidden row must still report its edit");
        Assert.True(vm.HasUnsavedFiles);
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);
    }

    // ---- B8: a filter removing the selected row must clear the editors -------

    [CorpusFact]
    public async System.Threading.Tasks.Task Bug8_FilterRemovingSelectedRow_ClearsEditors()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, CopyCorpusFile("a3a_alien.mbch"));

        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotNull(vm.Form);

        vm.FilterText = "zzz_no_match";

        Assert.Null(vm.SelectedRow);
        Assert.Null(vm.Form);
        Assert.Null(vm.Editor.Text);
        Assert.False(vm.Editor.IsEnabled);
    }

    // ---- diagnostics/status refresh (audit item 5) ----------------------------

    private string WriteBrokenFile()
    {
        string path = Path.Combine(_dir, "broken_fix.mbch");
        File.WriteAllText(path,
            "ClassInfo\r\n" +
            "{\r\n" +
            "\tname\t\t\"broken\"\r\n" +
            "\tclassflagsx\t\tCFL_NOPICKUPS\r\n" +
            "\tclassflags\t\tCFL_NOPICKUPS\r\n" +
            "}\r\n");
        return path;
    }

    [Fact]
    public async Task DiagnosticsFix_UpdatesUnsavedStatusAndIssues()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, WriteBrokenFile());
        await vm.TrySelectRowAsync(vm.Rows.Single());

        Assert.False(vm.HasUnsavedFiles);
        var issue = vm.DiagnosticIssues.First(i =>
            i.FixKind == DiagnosticFixKind.RenameKey && i.Key == "classflagsx");

        vm.ApplyDiagnosticFixCommand.Execute(issue).Subscribe(_ => { });

        Assert.True(vm.HasUnsavedFiles);
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);
        Assert.Contains("Modified: 1", vm.StatusText);
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Key == "classflagsx");
        Assert.DoesNotContain(vm.DiagnosticRows, r => r.Issue.Key == "classflagsx");
    }

    [CorpusFact]
    public async Task RevertAll_RefreshesDiagnosticsAndStatus()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, CopyCorpusFile("a3a_alien.mbch"));
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var form = vm.Form!;
        var maxHealth = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "maxhealth");
        maxHealth.Value = "abc";
        form.Commit();

        Assert.Contains(vm.DiagnosticIssues, i => i.Key == "maxhealth" && i.Severity == DiagnosticSeverity.Error);
        Assert.True(vm.HasUnsavedFiles);

        vm.RevertAllUnsavedChanges();

        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Key == "maxhealth");
        Assert.False(vm.HasUnsavedFiles);
        Assert.Equal(string.Empty, vm.UnsavedIndicator);
    }

    [Fact]
    public async Task ProfileSwitchAndFilterDeselect_ClearStaleDiagnostics()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, WriteBrokenFile());
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotEmpty(vm.DiagnosticIssues);

        vm.FilterText = "zzz_no_match";
        Assert.Null(vm.SelectedRow);
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Empty(vm.DiagnosticRows);

        vm.FilterText = string.Empty;
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.NotEmpty(vm.DiagnosticIssues);

        vm.SetActiveProfile(new GameProfile(new ProfileSettings { Name = "empty" }));
        Assert.Null(vm.SelectedRow);
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Empty(vm.DiagnosticRows);
    }

    // ---- B2: numeric columns sort numerically ---------------------------------

    private string WriteFile(string name, string maxHealth)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path,
            "//t\r\nClassInfo\r\n{\r\n" +
            "\tname\t\t\"" + Path.GetFileNameWithoutExtension(name) + "\"\r\n" +
            "\tmaxhealth\t\t" + maxHealth + "\r\n" +
            "}\r\n");
        return path;
    }

    [Fact]
    public void Bug2_NumericColumns_SortNumerically()
    {
        var vm = new MainViewModel(RepoRoot);
        Load(vm, WriteFile("a_small.mbch", "200"), WriteFile("b_large.mbch", "1000"));

        var small = vm.Rows.Single(r => r.Entry.File.EntryPath == "a_small.mbch");
        var large = vm.Rows.Single(r => r.Entry.File.EntryPath == "b_large.mbch");

        var ascending = new[] { small, large }.OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.MaxHealth), ascending: true));
        Assert.Equal("200", ascending.First().MaxHealth);

        var descending = new[] { small, large }.OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.MaxHealth), ascending: false));
        Assert.Equal("1000", descending.First().MaxHealth);
    }

    [Fact]
    public void Bug2_EmptyValues_SortAfterNumbers()
    {
        var vm = new MainViewModel(RepoRoot);
        string noHealth = Path.Combine(_dir, "c_none.mbch");
        File.WriteAllText(noHealth, "//t\r\nClassInfo\r\n{\r\n\tname\t\t\"c_none\"\r\n}\r\n");
        Load(vm, WriteFile("a_small.mbch", "200"), noHealth);

        var numeric = vm.Rows.Single(r => r.Entry.File.EntryPath == "a_small.mbch");
        var empty = vm.Rows.Single(r => r.Entry.File.EntryPath == "c_none.mbch");
        Assert.Equal("200", numeric.MaxHealth);
        Assert.Equal(string.Empty, empty.MaxHealth);

        var ordered = new[] { empty, numeric }
            .OrderBy(r => r, EntryRowSort.Create(nameof(EntryRowViewModel.MaxHealth), ascending: true));

        Assert.Same(numeric, ordered.First());
        Assert.Same(empty, ordered.Last());
    }

    // ---- B16: flags/levels editors preserve authored forms --------------------

    [Fact]
    public void Bug16_LevelsToggle_PreservesBareTokensAndExplicitLevels()
    {
        var enums = new EnumDataService(Path.Combine(RepoRoot, "Templates", "enums"));
        var template = new FieldTemplate { Field = "forcepowers", Label = "Force Powers", Type = "enumLevels", EnumRef = "force_powers" };
        var vm = new LevelsFieldViewModel(template, "fp_heal|fp_see,2", enums, isTopLevel: false, changed: () => { });

        // Authored lowercase tokens bind to the canonical enum values.
        var heal = vm.Rows.Single(r => r.Token == "FP_HEAL");
        Assert.False(heal.HasExplicitLevel);
        var see = vm.Rows.Single(r => r.Token == "FP_SEE");
        Assert.True(see.HasExplicitLevel);

        heal.Enabled = false;
        Assert.Equal("FP_SEE,2", vm.Value);

        heal.Enabled = true;
        // The bare authored token must NOT be rewritten as "FP_HEAL,1".
        Assert.Equal("FP_HEAL|FP_SEE,2", vm.Value);
    }

    [Fact]
    public void Bug16_LevelsToggle_DoesNotRewriteFpAll()
    {
        var enums = new EnumDataService(Path.Combine(RepoRoot, "Templates", "enums"));
        var template = new FieldTemplate { Field = "forcepowers", Label = "Force Powers", Type = "enumLevels", EnumRef = "force_powers" };
        var vm = new LevelsFieldViewModel(template, "FP_ALL|fp_heal", enums, isTopLevel: false, changed: () => { });

        var heal = vm.Rows.Single(r => r.Token == "FP_HEAL");
        heal.Enabled = false;
        heal.Enabled = true;

        Assert.Equal("FP_ALL|FP_HEAL", vm.Value);
    }

    [Fact]
    public void Bug16_FlagsToggle_PreservesAuthoredOrder()
    {
        var enums = new EnumDataService(Path.Combine(RepoRoot, "Templates", "enums"));
        var template = new FieldTemplate { Field = "classflags", Label = "Class Flags", Type = "enumFlags", EnumRef = "class_flags" };
        var vm = new FlagsFieldViewModel(template, "cfl_nopickups|cfl_acidblood", enums, isTopLevel: false, changed: () => { });

        // Toggling the second-authored flag must not reorder the first one behind it.
        var acid = vm.FlagItems.Single(i => i.Value == "CFL_ACIDBLOOD");
        acid.IsChecked = false;
        Assert.Equal("CFL_NOPICKUPS", vm.Value);
        acid.IsChecked = true;
        Assert.Equal("CFL_NOPICKUPS|CFL_ACIDBLOOD", vm.Value);
    }
}
