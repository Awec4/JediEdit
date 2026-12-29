using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using ReactiveUI.Primitives;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// EDIT-02: diagnostics are navigable. A jump targets the visible form field
/// for the issue, or the exact occurrence in raw text when the field is
/// hidden, missing, or shows a different occurrence. Jumping never edits.
/// </summary>
public class DiagnosticNavigationTests : TempFolderTests
{
    private async Task<(MainViewModel Vm, string Text)> OpenMbch(string body, params string[] extraTexts)
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        var paths = new List<string> { WriteText("nav.mbch", "//t\r\nClassInfo\r\n{\r\n" + body + "}\r\n") };
        for (int i = 0; i < extraTexts.Length; i++)
        {
            paths.Add(WriteText($"extra{i}.mbch", extraTexts[i]));
        }

        vm.Open(paths.ToArray());
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "nav.mbch"));
        Assert.NotNull(vm.Form);
        return (vm, vm.SelectedRow!.Entry.File.CurrentText);
    }

    private static DiagnosticIssue Issue(MainViewModel vm, string key, bool exactToken = false) =>
        vm.DiagnosticIssues.First(i => i.Key == key && (!exactToken || i.Token != null));

    [Fact]
    public async Task Navigate_ValueIssueOnVisibleField_JumpsToTheField()
    {
        var (vm, text) = await OpenMbch("\tname\t\t\"navtest\"\r\n\tmaxhealth\t\tabc\r\n");
        var issue = Issue(vm, "maxhealth", exactToken: true);
        FieldViewModel? jumped = null;
        var jumpedKind = DiagnosticJumpKind.None;
        vm.DiagnosticNavigationRequested += (raisedKind, field) => { jumpedKind = raisedKind; jumped = field; };

        var kind = vm.NavigateToDiagnostic(issue);

        Assert.Equal(DiagnosticJumpKind.FormField, kind);
        var form = vm.Form!;
        Assert.Same(form.Field("maxhealth"), jumped);
        Assert.Same(form.Sections.Single(s => s.Fields.Contains(jumped!)), form.SelectedTab);
        Assert.Contains("health", vm.Announcement, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(text, vm.SelectedRow!.Entry.File.CurrentText);
        Assert.Equal(text, vm.Editor.Text);

        // The pane button drives the same path through the command.
        jumped = null;
        jumpedKind = DiagnosticJumpKind.None;
        vm.JumpToDiagnosticCommand.Execute(issue).Subscribe(_ => { });
        Assert.Equal(DiagnosticJumpKind.FormField, jumpedKind);
        Assert.Same(form.Field("maxhealth"), jumped);
    }

    [Fact]
    public async Task Navigate_DuplicateKeyValueIssue_JumpsToExactLaterOccurrenceInRaw()
    {
        var (vm, text) = await OpenMbch("\tname\t\t\"navtest\"\r\n\tmaxhealth\t\t100\r\n\tmaxhealth\t\tabc\r\n");
        int version = vm.Editor.SelectionVersion;
        var valueIssue = Issue(vm, "maxhealth", exactToken: true);

        var kind = vm.NavigateToDiagnostic(valueIssue);

        Assert.Equal(DiagnosticJumpKind.RawText, kind);
        Assert.Equal(text.IndexOf("maxhealth", text.IndexOf("maxhealth", StringComparison.Ordinal) + 1,
            StringComparison.Ordinal), vm.SelectedRawOffset);
        Assert.True(vm.Editor.SelectionVersion > version);
        Assert.Equal(text, vm.SelectedRow!.Entry.File.CurrentText);

        // The duplicate-key issue itself (no single token) goes to the field
        // that shows the effective occurrence.
        var duplicateIssue = vm.DiagnosticIssues.Single(i => i.Key == "maxhealth" && i.Token == null);
        Assert.Equal(DiagnosticJumpKind.FormField, vm.NavigateToDiagnostic(duplicateIssue));
    }

    [Fact]
    public async Task Navigate_HiddenField_FallsBackToRawWithoutMutatingText()
    {
        var (vm, text) = await OpenMbch(
            "\tname\t\t\"navtest\"\r\n\tisCustomBuild\t\t0\r\n\tmbPoints\t\txyz\r\n");
        Assert.False(vm.Form!.Field("mbPoints").IsVisible);
        var issue = Issue(vm, "mbPoints", exactToken: true);

        var kind = vm.NavigateToDiagnostic(issue);

        Assert.Equal(DiagnosticJumpKind.RawText, kind);
        Assert.Equal(text.IndexOf("mbPoints", StringComparison.Ordinal), vm.SelectedRawOffset);
        Assert.Contains("mbPoints", vm.Announcement, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(text, vm.SelectedRow!.Entry.File.CurrentText);
        Assert.Equal(text, vm.Editor.Text);
    }

    [Fact]
    public async Task Navigate_UnknownKeyWithoutAField_FallsBackToRaw()
    {
        var (vm, text) = await OpenMbch("\tname\t\t\"navtest\"\r\n\thelth\t\t100\r\n");
        var issue = Issue(vm, "helth");

        Assert.Equal(DiagnosticJumpKind.RawText, vm.NavigateToDiagnostic(issue));
        Assert.Equal(text.IndexOf("helth", StringComparison.Ordinal), vm.SelectedRawOffset);
        Assert.Equal(text, vm.SelectedRow!.Entry.File.CurrentText);
    }

    [Fact]
    public async Task Navigate_MissingKey_FallsBackToItsBlockWithoutThrowing()
    {
        var (vm, text) = await OpenMbch("\tname\t\t\"navtest\"\r\n");
        var issue = new DiagnosticIssue(DiagnosticSeverity.Warning, "ClassInfo / nosuchkey",
            "No such key.", DiagnosticCodes.UnknownKey, null, DiagnosticFixKind.None, "ClassInfo", "nosuchkey", null);

        Assert.Equal(DiagnosticJumpKind.RawText, vm.NavigateToDiagnostic(issue));
        Assert.Equal(text.IndexOf("ClassInfo", StringComparison.Ordinal), vm.SelectedRawOffset);
        Assert.Equal(text, vm.SelectedRow!.Entry.File.CurrentText);
    }

    [Fact]
    public async Task ReturnTarget_IsTakenOnce_AndClearedBySelectionChange()
    {
        string other = "//t\r\nClassInfo\r\n{\r\n\tname\t\t\"other\"\r\n}\r\n";
        var (vm, _) = await OpenMbch("\tname\t\t\"navtest\"\r\n\tmaxhealth\t\tabc\r\n", other);
        var issue = Issue(vm, "maxhealth", exactToken: true);

        vm.NavigateToDiagnostic(issue);
        Assert.True(vm.TakeDiagnosticReturn(out var taken));
        Assert.Same(issue, taken);
        Assert.False(vm.TakeDiagnosticReturn(out _));

        vm.NavigateToDiagnostic(issue);
        var otherRow = vm.Rows.Single(r => r.Entry.File.FileName != "nav.mbch");
        await vm.TrySelectRowAsync(otherRow);
        Assert.False(vm.TakeDiagnosticReturn(out _));
    }

    [Fact]
    public void OffsetOf_FindsNestedTokensByTheirExactOccurrence()
    {
        var file = new GameFile(System.Text.Encoding.UTF8.GetBytes("x"), "x.mbch", null, null, 0);
        const string text = "ClassInfo\r\n{\r\n\thealth\t\t100\r\n\thealth\t\tabc\r\n}\r\n";
        var document = file.ParseText(text);
        var block = document.Tokens.OfType<FaBlockToken>().Single();
        var occurrences = block.Children.OfType<FaKeyValueToken>().ToList();

        Assert.Equal(text.IndexOf("health", StringComparison.Ordinal), document.OffsetOf((FaToken)occurrences[0]));
        Assert.Equal(text.IndexOf("health", text.IndexOf("health", StringComparison.Ordinal) + 1,
            StringComparison.Ordinal), document.OffsetOf((FaToken)occurrences[1]));
        Assert.Equal(-1, document.OffsetOf((FaToken)new FaKeyValueToken { Key = "health" }));
    }

    private async Task<(MainViewModel Vm, string Text)> OpenFile(string name, string text)
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText(name, text));
        await vm.TrySelectRowAsync(vm.Rows.First());
        return (vm, text);
    }

    [Fact]
    public async Task Navigate_RepeatedBlockName_JumpsToTheReportedBlock()
    {
        var (vm, _) = await OpenFile("nav.efx",
            "Particle\n{\n\tcount 1\n\tlife 100\n}\nParticle\n{\n\tcount 1\n\tlife abc\n}\n");
        FieldViewModel? jumped = null;
        vm.DiagnosticNavigationRequested += (_, field) => jumped = field;

        Assert.Equal(DiagnosticJumpKind.FormField, vm.NavigateToDiagnostic(Issue(vm, "life", exactToken: true)));

        Assert.Same(vm.Form!.Blocks[1], vm.Form.SelectedTab);
        Assert.Equal("abc", jumped!.Value);
    }

    [Fact]
    public async Task Navigate_AfterPendingRawEdit_StillFindsTheReportedBlock()
    {
        var (vm, text) = await OpenFile("nav.efx",
            "Particle\n{\n\tcount 1\n\tlife 100\n}\nParticle\n{\n\tcount 1\n\tlife abc\n}\n");
        var issue = Issue(vm, "life", exactToken: true);
        vm.Editor.Text = text + "// note\n";

        Assert.Equal(DiagnosticJumpKind.FormField, vm.NavigateToDiagnostic(issue));
        Assert.Same(vm.Form!.Blocks[1], vm.Form.SelectedTab);
    }

    [Fact]
    public async Task Navigate_UnknownTopLevelBlock_JumpsToItInRaw()
    {
        var (vm, text) = await OpenFile("nav.efx", "Particle\n{\n\tcount 1\n}\nBogus\n{\n}\n");

        Assert.Equal(DiagnosticJumpKind.RawText, vm.NavigateToDiagnostic(Issue(vm, "Bogus")));
        Assert.Equal(text.IndexOf("Bogus", StringComparison.Ordinal), vm.SelectedRawOffset);
    }

    [Fact]
    public async Task Navigate_DescriptionOutsideTheHeader_JumpsToItsField()
    {
        var (vm, _) = await OpenFile("nav.mbch",
            "ClassInfo\n{\n\tname \"x\"\n}\ndescription \"see http://x\"\n");
        FieldViewModel? jumped = null;
        vm.DiagnosticNavigationRequested += (_, field) => jumped = field;

        Assert.Equal(DiagnosticJumpKind.FormField, vm.NavigateToDiagnostic(Issue(vm, "description")));
        Assert.Same(vm.Form!.Field("description"), jumped);
    }

    [Fact]
    public async Task Navigate_BlockAndLoadIssues_JumpToTheirBlock()
    {
        var (vm, text) = await OpenFile("nav.mbch",
            "ClassInfo\n{\n\tname \"x\"\n}\nWeaponInfo0\n{\n}\nWeaponInfo0\n{\n}\n");
        int first = text.IndexOf("WeaponInfo0", StringComparison.Ordinal);

        var duplicate = vm.DiagnosticIssues.Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateBlock);
        Assert.Equal(DiagnosticJumpKind.RawText, vm.NavigateToDiagnostic(duplicate));
        Assert.Equal(text.IndexOf("WeaponInfo0", first + 1, StringComparison.Ordinal), vm.SelectedRawOffset);

        FieldViewModel? jumped = null;
        vm.DiagnosticNavigationRequested += (_, field) => jumped = field;
        var missing = vm.DiagnosticIssues.Single(i => i.Location == "WeaponInfo0:WeaponToReplace");
        Assert.Equal(DiagnosticJumpKind.FormField, vm.NavigateToDiagnostic(missing));
        Assert.Contains(jumped, vm.Form!.BlockLists.Single(b => b.BlockName == "WeaponInfo").Instances[0].Fields);
    }

    [Fact]
    public async Task Navigate_IssueAboutTheWholeFile_DoesNotClaimAPosition()
    {
        var (vm, _) = await OpenFile("nav.mbch", "ClassInfo\n{\n\tname \"x\"\n}\n");
        var issue = new DiagnosticIssue(DiagnosticSeverity.Error, "(file)", "Too large.", DiagnosticCodes.SizeLimitExceeded, null,
            DiagnosticFixKind.None, null, null, null);

        Assert.Equal(DiagnosticJumpKind.RawText, vm.NavigateToDiagnostic(issue));
        Assert.Equal(0, vm.SelectedRawOffset);
        Assert.Contains("no exact position", vm.Announcement);
    }
}
