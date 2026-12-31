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
/// Browsing never marks a file edited, discarding restores the original bytes, navigation
/// does not prompt, and the unsaved indicator and modified-only filter follow the edits.
/// </summary>
public class UnsavedChangesBehaviorTests : TempFolderTests
{
    private string WriteDrone() => WriteText(SampleClasses.DroneFile, SampleClasses.Drone);

    private string WriteKnight() => WriteText(SampleClasses.KnightFile, SampleClasses.Knight);

    [Fact]
    public void CommitWithoutEdits_DoesNotMarkFileEdited()
    {
        string loosePath = WriteDrone();
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var profile = TestApp.LoadLoose(loosePath);
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);

        // Simulate focus moving through the form without any user edit.
        form.Commit();

        Assert.False(file.HasPendingEdits, "merely browsing the form must not dirty the file");
        Assert.Equal(originalBytes, file.ToBytes());
    }

    [Fact]
    public void EditedThenReverted_CommitsNothing()
    {
        string loosePath = WriteDrone();
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var profile = TestApp.LoadLoose(loosePath);
        var file = profile.Files.Single();
        var form = TestApp.CreateForm(profile, file);

        var nameField = form.Field("name");
        nameField.Value = "typed-then-reverted";
        nameField.Value = "cave_drone"; // back to the original value
        form.Commit();

        Assert.False(file.HasPendingEdits);
        Assert.Equal(originalBytes, file.ToBytes());
    }

    [Fact]
    public void RevertAllUnsavedChanges_RestoresOriginalBytesAndFlags()
    {
        string loosePath = WriteDrone();
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var vm = TestApp.CreateViewModel();
        vm.Open(loosePath);

        var row = vm.Rows.Single();
        var form = vm.BuildForm(row.Entry.File)!;
        var nameField = form.Field("name");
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

    [Fact]
    public async Task ConfirmClose_CommitsPendingFormEditBeforePrompting()
    {
        string loosePath = WriteDrone();
        bool prompted = false;
        string? promptMessage = null;

        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [],
            profileSaver: _ => true,
            confirmClose: (_, message) =>
            {
                prompted = true;
                promptMessage = message;
                return Task.FromResult(CloseChoice.Cancel);
            });
        vm.Open(loosePath);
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

    [Fact]
    public async Task ConfirmClose_CommitsPendingRawEditorTextBeforePrompting()
    {
        string loosePath = WriteDrone();
        bool prompted = false;

        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [],
            profileSaver: _ => true,
            confirmClose: (_, _) =>
            {
                prompted = true;
                return Task.FromResult(CloseChoice.Discard);
            });
        vm.Open(loosePath);
        await vm.TrySelectRowAsync(vm.Rows.Single());

        vm.Editor.Text = vm.Editor.Text!.Replace("cave_drone", "raw_pending");
        Assert.False(vm.HasUnsavedChanges);

        bool closed = await vm.ConfirmCloseAsync();

        Assert.True(prompted, "pending raw-editor text must trigger the close confirmation");
        Assert.True(closed);
        Assert.False(vm.HasUnsavedChanges);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConfirmProfileSwitch_CommitsPendingEditsAndHonorsDecline(bool fromThemeSettings)
    {
        string loosePath = WriteDrone();
        bool prompted = false;

        string? restored = null;
        var original = new AppSettings { AutoLoadLastProfile = false, Theme = $"custom/{Guid.NewGuid():D}" };
        var vm = TestApp.CreateViewModel(original,
            [],
            profileSaver: _ => true,
            applyAppearance: settings => { restored = settings.Theme; return null; },
            confirm: (_, _) =>
            {
                prompted = true;
                return Task.FromResult(false);
            });
        var settings = new ProfileSettings { Name = "current" };
        var profile = new GameProfile(settings);
        vm.SetActiveProfile(profile);
        new FileService().LoadLooseFiles(profile, [loosePath]);
        vm.RebuildRows();
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var nameField = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        nameField.Value = "pending_switch";

        if (fromThemeSettings)
        {
            await vm.AcceptSettingsAsync(new AppSettings { Theme = "light" }, null, []);
            Assert.Equal(original.Theme, restored);
            Assert.Equal(original.Theme, vm.Settings.Theme);
        }
        else Assert.False(await vm.ConfirmProfileSwitchAsync());

        Assert.True(prompted);
        Assert.Same(settings, vm.ActiveProfileSettings);
        Assert.True(vm.HasUnsavedChanges, "declining the switch must keep the edited file dirty");
        Assert.Contains(
            vm.Rows,
            r => r.Entry.File.HasPendingEdits);
    }

    [Fact]
    public void ModifiedOnlyFilter_ShowsOnlyEditedRows()
    {
        string loosePath = WriteDrone();
        string secondPath = WriteKnight();

        var vm = TestApp.CreateViewModel();
        vm.Open(loosePath, secondPath);

        Assert.False(vm.ChangedOnlyFilter);
        Assert.Equal(string.Empty, vm.UnsavedIndicator);

        // Edit one of the two files through its form.
        var row = vm.Rows.Single(r => r.Entry.File.EntryPath == SampleClasses.DroneFile);
        var form = vm.BuildForm(row.Entry.File)!;
        var nameField = form.Field("name");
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

    [Fact]
    public async Task SelectionChange_DoesNotPromptOrReset()
    {
        string first = WriteDrone();
        string second = WriteKnight();

        var vm = TestApp.CreateViewModel();
        vm.Open(first, second);

        var firstRow = vm.Rows.Single(r => r.Entry.File.EntryPath == SampleClasses.DroneFile);
        var secondRow = vm.Rows.Single(r => r.Entry.File.EntryPath == SampleClasses.KnightFile);

        await vm.TrySelectRowAsync(firstRow);
        var form = vm.Form!;
        var nameField = form.Field("name");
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
    public void CommitsWithNonCanonicalTokens_DoNotDirtyTheFile()
    {
        // Authored with lowercase tokens, spaces around pipes, and an omitted
        // level: the form editors must not canonicalize any of this on commit
        // (the old flags/levels Commit overrides did - every LostFocus, e.g. a
        // tab switch, rewrote the value and marked the file edited).
        string loosePath = WriteCustomFile("flags_test.mbch", NonCanonicalMbch);
        byte[] originalBytes = File.ReadAllBytes(loosePath);

        var vm = TestApp.CreateViewModel();
        vm.Open(loosePath);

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

    [Fact]
    public void ChangedOnlyFilter_Uncheck_RestoresAllRows()
    {
        string loosePath = WriteDrone();
        string secondPath = WriteKnight();

        var vm = TestApp.CreateViewModel();
        vm.Open(loosePath, secondPath);

        var row = vm.Rows.Single(r => r.Entry.File.EntryPath == SampleClasses.DroneFile);
        var form = vm.BuildForm(row.Entry.File)!;
        var nameField = form.Field("name");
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

    [Fact]
    public async Task FormEdit_KeepsRawEditorInSync()
    {
        string loosePath = WriteDrone();

        var vm = TestApp.CreateViewModel();
        vm.Open(loosePath);

        await vm.TrySelectRowAsync(vm.Rows.Single());
        var form = vm.Form!;
        var nameField = form.Field("name");
        nameField.Value = "renamed";
        form.Commit();

        Assert.Contains("renamed", vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name").Value);
        Assert.Equal(vm.SelectedRow!.Entry.File.CurrentText, vm.Editor.Text);
    }

    [Fact]
    public async Task RawEditorCommit_RebuildsForm()
    {
        string loosePath = WriteDrone();

        var vm = TestApp.CreateViewModel();
        vm.Open(loosePath);

        var row = vm.Rows.Single();
        await vm.TrySelectRowAsync(row);
        string edited = row.Entry.File.CurrentText.Replace("cave_drone", "raw_renamed");
        vm.ApplyEditorText(edited);

        Assert.True(row.Entry.File.HasPendingEdits);
        var nameField = vm.Form!.Sections.SelectMany(s => s.Fields).Single(f => f.Key == "name");
        Assert.Equal("raw_renamed", nameField.Value);
    }

    [Fact]
    public void BoolUncheck_WritesZero()
    {
        var doc = FaParser.Parse("ClassInfo\n{\n\tloopanim\t\t0\n}\n");
        var enums = TestApp.Enums();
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

    [Fact]
    public void FilteredOutRow_StillCountsAsModified()
    {
        string first = WriteDrone();
        string second = WriteKnight();

        var vm = TestApp.CreateViewModel();
        vm.Open(first, second);

        // Edit the Arena file WITHOUT it being selected.
        var arenaRow = vm.Rows.Single(r => r.Entry.File.EntryPath == SampleClasses.KnightFile);
        var form = vm.BuildForm(arenaRow.Entry.File)!;
        var nameField = form.Field("name");
        nameField.Value = "renamed";
        form.Commit();

        // Hide the edited row behind the name filter.
        vm.FilterText = "cave";
        Assert.DoesNotContain(vm.Rows, r => r.Entry.File.EntryPath == SampleClasses.KnightFile);

        Assert.True(arenaRow.IsModified, "hidden row must still report its edit");
        Assert.True(vm.HasUnsavedFiles);
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);
    }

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
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteBrokenFile());
        await vm.TrySelectRowAsync(vm.Rows.Single());

        Assert.False(vm.HasUnsavedFiles);
        var issue = vm.DiagnosticIssues.First(i =>
            i.FixKind == DiagnosticFixKind.RenameKey && i.Key == "classflagsx");

        vm.ApplyDiagnosticFixCommand.Execute(issue).Subscribe(_ => { });

        Assert.True(vm.HasUnsavedFiles);
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);
        Assert.Contains("Modified: 1", vm.StatusText);
        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Key == "classflagsx");
        Assert.DoesNotContain(vm.FileDiagnostics.Rows, r => r.Issue.Key == "classflagsx");
    }

    [Fact]
    public async Task RevertAll_RefreshesDiagnosticsAndStatus()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteDrone());
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var form = vm.Form!;
        var maxHealth = form.Field("maxhealth");
        maxHealth.Value = "abc";
        form.Commit();

        Assert.Contains(vm.DiagnosticIssues, i => i.Key == "maxhealth" && i.Severity == DiagnosticSeverity.Error);
        Assert.True(vm.HasUnsavedFiles);

        vm.RevertAllUnsavedChanges();

        Assert.DoesNotContain(vm.DiagnosticIssues, i => i.Key == "maxhealth");
        Assert.False(vm.HasUnsavedFiles);
        Assert.Equal(string.Empty, vm.UnsavedIndicator);
    }
}
