using System.IO;
using System.Linq;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// Regression tests for the selection/unsaved-changes behavior:
/// - Bug 1: browsing the form must not mark the file edited.
/// - Bug 2: confirming discard must revert files to their original bytes.
/// - Feature 1: no prompt on navigation, unsaved-files indicator, modified-only
///   filter (auto-activated on decline).
/// </summary>
public class UnsavedChangesBehaviorTests : IDisposable
{
    private readonly string _dir;

    public UnsavedChangesBehaviorTests()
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

    private static string RepoTemplates => Path.Combine(TestPaths.RepoRoot);

    private string CopyCorpusFile(string name)
    {
        string target = Path.Combine(_dir, name);
        File.Copy(Path.Combine(TestPaths.ExampleFiles, "ext_data", "MB2", "character", name), target);
        return target;
    }

    [CorpusFact]
    public void Bug1_CommitWithoutEdits_DoesNotMarkFileEdited()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var enums = new EnumDataService(Path.Combine(RepoTemplates, "Templates", "enums"));
        var templates = new TemplateService(Path.Combine(RepoTemplates, "Templates", "formats"), enums);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();

        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        // Simulate focus moving through the form without any user edit.
        form.Commit();

        Assert.False(file.HasPendingEdits, "merely browsing the form must not dirty the file");
        Assert.Equal(originalBytes, file.ToBytes());
    }

    [CorpusFact]
    public void Bug1_EditedThenReverted_CommitsNothing()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var enums = new EnumDataService(Path.Combine(RepoTemplates, "Templates", "enums"));
        var templates = new TemplateService(Path.Combine(RepoTemplates, "Templates", "formats"), enums);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [loosePath]);
        var file = profile.Files.Single();

        var form = new EntryFormViewModel(file, templates.FindForExtension(".mbch")!, enums, profile.Assets, () => { });

        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "typed-then-reverted";
        nameField.Value = "a3a_alien"; // back to the original value
        form.Commit();

        Assert.False(file.HasPendingEdits);
        Assert.Equal(originalBytes, file.ToBytes());
    }

    [CorpusFact]
    public void Bug2_RevertAllUnsavedChanges_RestoresOriginalBytesAndFlags()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();

        var row = vm.Rows.Single();
        var form = vm.BuildForm(row.Entry.File)!;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "renamed";
        form.Commit();

        Assert.True(row.Entry.File.HasPendingEdits);
        Assert.True(vm.HasUnsavedChanges);

        vm.RevertAllUnsavedChanges();

        Assert.False(row.Entry.File.HasPendingEdits);
        Assert.Equal(originalBytes, row.Entry.File.ToBytes());
        Assert.False(vm.HasUnsavedChanges);
        Assert.Equal(File.ReadAllText(loosePath), row.Entry.File.CurrentText);
    }

    [CorpusFact]
    public async System.Threading.Tasks.Task ConfirmClose_CommitsPendingFormEditBeforePrompting()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        bool prompted = false;
        string? promptMessage = null;

        var vm = new MainViewModel(
            RepoTemplates,
            new AppSettings { AutoLoadLastProfile = false },
            [],
            profileSaver: _ => true,
            confirm: (_, message) =>
            {
                prompted = true;
                promptMessage = message;
                return System.Threading.Tasks.Task.FromResult(false);
            });
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var nameField = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "pending_close";
        Assert.False(vm.HasUnsavedChanges, "edit is still pending in the focused field");

        bool closed = await vm.ConfirmCloseAsync();

        Assert.True(prompted, "pending form edit must trigger the close confirmation");
        Assert.Contains("1 unsaved file", promptMessage);
        Assert.False(closed);
        Assert.True(vm.HasUnsavedChanges);
        Assert.True(vm.ChangedOnlyFilter);
    }

    [CorpusFact]
    public async System.Threading.Tasks.Task ConfirmClose_CommitsPendingRawEditorTextBeforePrompting()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        bool prompted = false;

        var vm = new MainViewModel(
            RepoTemplates,
            new AppSettings { AutoLoadLastProfile = false },
            [],
            profileSaver: _ => true,
            confirm: (_, _) =>
            {
                prompted = true;
                return System.Threading.Tasks.Task.FromResult(true);
            });
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());

        vm.Editor.Text = vm.Editor.Text!.Replace("a3a_alien", "raw_pending");
        Assert.False(vm.HasUnsavedChanges);

        bool closed = await vm.ConfirmCloseAsync();

        Assert.True(prompted, "pending raw-editor text must trigger the close confirmation");
        Assert.True(closed);
        Assert.False(vm.HasUnsavedChanges);
    }

    [CorpusFact]
    public async System.Threading.Tasks.Task ConfirmProfileSwitch_CommitsPendingEditsAndHonorsDecline()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        bool prompted = false;

        var vm = new MainViewModel(
            RepoTemplates,
            new AppSettings { AutoLoadLastProfile = false },
            [],
            profileSaver: _ => true,
            confirm: (_, _) =>
            {
                prompted = true;
                return System.Threading.Tasks.Task.FromResult(false);
            });
        var settings = new ProfileSettings { Name = "current" };
        var profile = new GameProfile(settings);
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var nameField = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "pending_switch";

        bool allowed = await vm.ConfirmProfileSwitchAsync();

        Assert.True(prompted);
        Assert.False(allowed);
        Assert.Same(settings, vm.ActiveProfileSettings);
        Assert.True(vm.HasUnsavedChanges, "declining the switch must keep the edited file dirty");
        Assert.Contains(
            vm.Rows,
            r => r.Entry.File.HasPendingEdits);
    }

    [CorpusFact]
    public void Feature1_ModifiedOnlyFilter_ShowsOnlyEditedRows()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        string secondPath = CopyCorpusFile("Arena_anakin.mbch");

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath, secondPath]);
        vm.RebuildRows();

        Assert.False(vm.ChangedOnlyFilter);
        Assert.Equal(string.Empty, vm.UnsavedIndicator);

        // Edit one of the two files through its form.
        var row = vm.Rows.Single(r => r.Entry.File.EntryPath == "a3a_alien.mbch");
        var form = vm.BuildForm(row.Entry.File)!;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "renamed";
        form.Commit();

        Assert.Equal(1, vm.Rows.Count(r => r.IsModified));
        Assert.True(vm.HasUnsavedFiles);
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);

        vm.ChangedOnlyFilter = true;
        Assert.Single(vm.Rows);
        Assert.True(vm.Rows.Single().IsModified);

        // Reverting resets the indicator and clears the filtered view's rows.
        vm.RevertAllUnsavedChanges();
        Assert.False(vm.HasUnsavedFiles);
        Assert.Equal(string.Empty, vm.UnsavedIndicator);
        Assert.Empty(vm.Rows);
    }

    [CorpusFact]
    public async Task Feature1_SelectionChange_DoesNotPromptOrReset()
    {
        string first = CopyCorpusFile("a3a_alien.mbch");
        string second = CopyCorpusFile("Arena_anakin.mbch");

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [first, second]);
        vm.RebuildRows();

        var firstRow = vm.Rows.Single(r => r.Entry.File.EntryPath == "a3a_alien.mbch");
        var secondRow = vm.Rows.Single(r => r.Entry.File.EntryPath == "Arena_anakin.mbch");

        await vm.TrySelectRowAsync(firstRow);
        var form = vm.Form!;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "edited-in-memory";
        form.Commit();

        // Navigation proceeds without any reset; the edit stays on its file.
        await vm.TrySelectRowAsync(secondRow);

        Assert.True(firstRow.Entry.File.HasPendingEdits);
        Assert.Equal("edited-in-memory", GetClassValue(firstRow.Entry.File.Document, "name"));
        Assert.True(vm.HasUnsavedFiles);
        Assert.False(vm.ChangedOnlyFilter, "navigation must not toggle the filter");
    }

    [Fact]
    public void Bug2Fix_CommitsWithNonCanonicalTokens_DoNotDirtyTheFile()
    {
        // Authored with lowercase tokens, spaces around pipes, and an omitted
        // level: the form editors must not canonicalize any of this on commit
        // (the old flags/levels Commit overrides did - every LostFocus, e.g. a
        // tab switch, rewrote the value and marked the file edited).
        string loosePath = WriteCustomFile("flags_test.mbch", NonCanonicalMbch);
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();

        var row = vm.Rows.Single();
        var form = vm.BuildForm(row.Entry.File)!;
        var fields = form.Sections.SelectMany(s => s.Fields).ToList();
        Assert.Contains(fields, f => f is FlagsFieldViewModel);
        Assert.Contains(fields, f => f is LevelsFieldViewModel);

        // Simulate focus churn: several tab switches / field-to-field moves.
        form.Commit();
        form.Commit();
        form.Commit();

        Assert.False(row.Entry.File.HasPendingEdits, "committing an untouched form must not dirty the file");
        Assert.Equal(originalBytes, row.Entry.File.ToBytes());
        Assert.Equal(File.ReadAllText(loosePath), row.Entry.File.CurrentText);
    }

    [CorpusFact]
    public void Bug2Fix_ChangedOnlyFilter_Uncheck_RestoresAllRows()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");
        string secondPath = CopyCorpusFile("Arena_anakin.mbch");

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath, secondPath]);
        vm.RebuildRows();

        var row = vm.Rows.Single(r => r.Entry.File.EntryPath == "a3a_alien.mbch");
        var form = vm.BuildForm(row.Entry.File)!;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "renamed";
        form.Commit();

        vm.ChangedOnlyFilter = true;
        Assert.Single(vm.Rows);
        Assert.True(vm.Rows.Single().IsModified);

        // Unchecking must restore the full list.
        vm.ChangedOnlyFilter = false;
        Assert.False(vm.ChangedOnlyFilter);
        Assert.Equal(2, vm.Rows.Count);
    }

    [CorpusFact]
    public async Task Bug2Fix_FormEdit_KeepsRawEditorInSync()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var form = vm.Form!;
        var nameField = form.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "renamed";
        form.Commit();

        Assert.Contains("renamed", vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name").Value);
        Assert.Equal(vm.SelectedRow!.Entry.File.CurrentText, vm.Editor.Text);
    }

    [CorpusFact]
    public async Task Bug2Fix_RawEditorCommit_RebuildsForm()
    {
        string loosePath = CopyCorpusFile("a3a_alien.mbch");

        var vm = new MainViewModel(RepoTemplates);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();

        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        string edited = row.Entry.File.CurrentText.Replace("a3a_alien", "raw_renamed");
        vm.ApplyEditorText(edited);

        Assert.True(row.Entry.File.HasPendingEdits);
        var nameField = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        Assert.Equal("raw_renamed", nameField.Value);
    }

    [Fact]
    public void Bug2Fix_BoolUncheck_WritesZero()
    {
        var doc = FaParser.Parse("ClassInfo\n{\n\tloopanim\t\t0\n}\n");
        var enums = new EnumDataService(Path.Combine(RepoTemplates, "Templates", "enums"));
        var template = new FieldTemplate { Field = "loopanim", Label = "Loop", Type = "bool" };
        var field = new BoolFieldViewModel(template, "0", isTopLevel: false, changed: () => { });

        field.Checked = true;
        field.Commit(doc, "ClassInfo", enums);
        Assert.Equal("1", GetClassValue(doc, "loopanim"));

        // The uncheck direction must mirror into Value ("0"), not be skipped.
        field.Checked = false;
        field.Commit(doc, "ClassInfo", enums);
        Assert.Equal("0", GetClassValue(doc, "loopanim"));
    }

    private const string NonCanonicalMbch =
        "//test\r\n" +
        "\r\n" +
        "ClassInfo\r\n" +
        "{\r\n" +
        "\tname\t\t\"flags_test\"\r\n" +
        "\tweapons\t\tWP_MELEE\r\n" +
        "\tforcepowers\t\tfp_heal|fp_see,2\r\n" +
        "\tmaxhealth\t\t50\r\n" +
        "\tmodel\t\t\"alpha_alien\"\r\n" +
        "\tskin\t\t\"default\"\r\n" +
        "\tMBClass\t\tMB_CLASS_ELITETROOPER\r\n" +
        "\tclassflags\t\tcfl_acidblood | cfl_nopickups\r\n" +
        "}\r\n";

    private string WriteCustomFile(string name, string text)
    {
        string target = Path.Combine(_dir, name);
        File.WriteAllText(target, text);
        return target;
    }

    private static string GetClassValue(FaDocument document, string key)
    {
        var classInfo = document.FindBlock("ClassInfo");
        return classInfo?.Children.OfType<FaKeyValueToken>()
            .FirstOrDefault(t => t.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?.Value ?? string.Empty;
    }
}
