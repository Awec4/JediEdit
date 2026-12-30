using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// AUD-01: the profile diagnostics window lists the whole profile, grouped by file,
/// reusing the issues the background row checks already found. Jumping to a
/// profile issue opens its entry and re-checks its file first.
/// </summary>
public class ProfileDiagnosticsTests : TempFolderTests
{
    private static string BrokenClass(string name, string health) =>
        $"ClassInfo\r\n{{\r\n\tname\t\t\"{name}\"\r\n\tmaxhealth\t\t{health}\r\n}}\r\n";

    private async Task<MainViewModel> OpenTwoBroken(string secondHealth = "xyz")
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("one.mbch", BrokenClass("one", "abc")),
            WriteText("two.mbch", BrokenClass("two", secondHealth)));
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "one.mbch"));
        return vm;
    }

    [Fact]
    public async Task WholeProfile_ListsBothFilesWithSameKey_GroupedByFile()
    {
        var vm = await OpenTwoBroken();
        vm.ProfileDiagnostics.IsOpen = true;

        Assert.Equal(2, vm.ProfileDiagnosticIssues.Count);
        // One group header per file, each followed by its own issue.
        var headers = vm.ProfileDiagnostics.Rows.Where(r => r.IsGroupHeader).ToList();
        Assert.Equal(2, headers.Count);
        Assert.Contains("one.mbch", headers[0].FileLabel);
        Assert.Contains("two.mbch", headers[1].FileLabel);
        var issues = vm.ProfileDiagnostics.Rows.Where(r => !r.IsGroupHeader).ToList();
        Assert.Equal(2, issues.Count);
        Assert.All(issues, r => Assert.Equal("maxhealth", r.Issue.Key));
        Assert.Contains("2 issue(s) in whole profile", vm.ProfileDiagnostics.Count);
        int headerTwo = vm.ProfileDiagnostics.Rows.IndexOf(headers[1]);
        Assert.Same(issues[1], vm.ProfileDiagnostics.Rows[headerTwo + 1]);
    }

    [Fact]
    public async Task SeverityAndTextFilters_NarrowEachListOnItsOwn()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("mix.mbch",
            "ClassInfo\r\n{\r\n\tname\t\t\"mix\"\r\n\tclassflagsx\tCFL_NOPICKUPS\r\n\tzzzunknown\t1\r\n}\r\n"));
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows.Single());

        // The misspelling is an error, the unknown key a warning.
        vm.FileDiagnostics.SeverityFilter = DiagnosticSeverityFilter.Errors;
        Assert.All(vm.FileDiagnostics.Rows, r => Assert.Equal(DiagnosticSeverity.Error, r.Issue.Severity));
        Assert.Contains(vm.FileDiagnostics.Rows, r => r.Issue.Key == "classflagsx");

        vm.FileDiagnostics.SeverityFilter = DiagnosticSeverityFilter.All;
        vm.FileDiagnostics.FilterText = "zzzunknown";
        var only = Assert.Single(vm.FileDiagnostics.Rows);
        Assert.Equal("zzzunknown", only.Issue.Key);

        // The profile list has the same filters with its own values.
        vm.ProfileDiagnostics.IsOpen = true;
        Assert.Contains(vm.ProfileDiagnostics.Rows, r => !r.IsGroupHeader && r.Issue.Key == "classflagsx");
        vm.ProfileDiagnostics.SeverityFilter = DiagnosticSeverityFilter.Warnings;
        Assert.Contains(vm.ProfileDiagnostics.Rows, r => !r.IsGroupHeader && r.Issue.Key == "zzzunknown");
        Assert.DoesNotContain(vm.ProfileDiagnostics.Rows, r => !r.IsGroupHeader && r.Issue.Key == "classflagsx");
    }

    [Fact]
    public async Task FilteredOutRow_StillAppearsInWholeProfile()
    {
        var vm = await OpenTwoBroken();
        vm.FilterText = "one";
        Assert.DoesNotContain(vm.Rows, r => r.Entry.File.FileName == "two.mbch");

        vm.ProfileDiagnostics.IsOpen = true;
        Assert.Contains(vm.ProfileDiagnosticIssues, p => p.File.FileName == "two.mbch");
        Assert.Contains(vm.ProfileDiagnostics.Rows, r => r.ShowFileLabel && r.FileLabel!.Contains("two.mbch"));
    }

    [Fact]
    public async Task EditRemovingProblem_RemovesItFromWholeProfile()
    {
        var vm = await OpenTwoBroken();
        vm.ProfileDiagnostics.IsOpen = true;
        Assert.Equal(2, vm.ProfileDiagnosticIssues.Count);

        var field = vm.Form!.Field("maxhealth");
        field.Value = "100";
        vm.Form!.Commit();

        Assert.Single(vm.ProfileDiagnosticIssues);
        Assert.Equal("two.mbch", vm.ProfileDiagnosticIssues[0].File.FileName);
    }

    [Fact]
    public async Task JumpToOtherFileIssue_OpensItsEntryAndReturnsToProfileRow()
    {
        var vm = await OpenTwoBroken();
        vm.ProfileDiagnostics.IsOpen = true;
        var target = vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "two.mbch");
        string before = target.File.CurrentText;
        FieldViewModel? jumped = null;
        vm.DiagnosticNavigationRequested += (_, f) => jumped = f;

        var kind = await vm.NavigateToDiagnosticAsync(target.Issue);

        Assert.Equal(DiagnosticJumpKind.FormField, kind);
        Assert.Equal("two.mbch", vm.SelectedRow!.Entry.File.FileName);
        Assert.Same(vm.Form!.Field("maxhealth"), jumped);
        Assert.Equal(before, target.File.CurrentText);
        Assert.True(vm.TakeDiagnosticReturn(out _, out var returned));
        Assert.NotNull(returned);
        Assert.Equal("two.mbch", returned!.File.FileName);
        Assert.Equal(target.Issue.Location, returned.Issue.Location);
    }

    [Fact]
    public async Task JumpToIssueOfChangedFile_ChecksAgainAndDoesNotJump()
    {
        var vm = await OpenTwoBroken();
        vm.ProfileDiagnostics.IsOpen = true;
        var target = vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "two.mbch");

        // The file is edited after its issue was stored: maxhealth is valid now.
        var token = target.File.Document.Descendants().OfType<FaKeyValueToken>()
            .Single(t => t.Key == "maxhealth");
        token.SetValue("100", token.IsValueQuoted);
        target.File.MarkEdited();

        var kind = await vm.NavigateToDiagnosticAsync(target.Issue);

        Assert.Equal(DiagnosticJumpKind.None, kind);
        Assert.Equal("two.mbch", vm.SelectedRow!.Entry.File.FileName);
        Assert.Contains("no longer reported", vm.Announcement);
        Assert.False(vm.TakeDiagnosticReturn(out _));
    }

    [Fact]
    public void WhileChecking_ProfileListSaysItIsIncomplete() => ProfileLoadingTests.OnUiThread(async () =>
    {
        string pack = Pack("a.pk3", ("ext_data/mb2/character/hero.mbch",
            "classinfo\n{\n  name \"Hero\"\n  maxhealth abc\n}\n"));
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [pack] };
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false },
            [settings], _ => true, settingsSaver: _ => true);
        await vm.ActivateProfileAsync(settings);
        Assert.True(vm.IsCheckingRows);

        vm.ProfileDiagnostics.IsOpen = true;
        Assert.False(vm.CanPreviewBatchFixes);
        Assert.Contains("still running", vm.ProfileDiagnostics.Notice);
        Assert.Contains("incomplete", vm.ProfileDiagnostics.Notice);

        await vm.RowChecks;
        Assert.True(vm.CanPreviewBatchFixes);
        Assert.False(vm.IsCheckingRows);
        Assert.DoesNotContain("incomplete", vm.ProfileDiagnostics.Notice);
        Assert.Contains(vm.ProfileDiagnosticIssues, p => p.Issue.Key == "maxhealth");
    });

    [Fact]
    public void ProfileSwitchDuringChecks_DropsStoredIssues() => ProfileLoadingTests.OnUiThread(async () =>
    {
        string pack = Pack("a.pk3", ("ext_data/mb2/character/hero.mbch",
            "classinfo\n{\n  name \"Hero\"\n  maxhealth abc\n}\n"));
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [pack] };
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false },
            [settings], _ => true, settingsSaver: _ => true);
        await vm.ActivateProfileAsync(settings);
        Assert.True(vm.IsCheckingRows);
        var pending = vm.RowChecks;

        vm.SetActiveProfile(new GameProfile(new ProfileSettings { Name = "empty" }));
        vm.ProfileDiagnostics.IsOpen = true;
        await pending;

        Assert.Empty(vm.ProfileDiagnosticIssues);
        Assert.DoesNotContain(vm.ProfileDiagnostics.Rows, r => !r.IsGroupHeader);
        Assert.False(vm.ShowDiagnosticsTab);
    });

    [Fact]
    public void StoredIssues_AreCappedWithANote()
    {
        // Shader directives are reported without a spelling search, so a file
        // can carry thousands of distinct issues quickly.
        var body = new StringBuilder("gfx/many\n{\n");
        for (int i = 0; i < MainViewModel.MaxStoredDiagnosticIssues + 5; i++)
        {
            body.Append($"\tzzzkey{i} 1\n");
        }

        body.Append("}\n");
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("many.shader", body.ToString()));
        vm.ProfileDiagnostics.IsOpen = true;

        Assert.Equal(MainViewModel.MaxStoredDiagnosticIssues, vm.ProfileDiagnosticIssues.Count);
        Assert.Contains("10,000", vm.ProfileDiagnostics.Notice);
        Assert.Contains("more were found", vm.ProfileDiagnostics.Notice);
    }

    [Fact]
    public void FixOnSelectedEntry_FoundByBackgroundCheck_ChangesTheFile() => ProfileLoadingTests.OnUiThread(async () =>
    {
        string pack = Pack("a.pk3", ("ext_data/npcs/guard.npc",
            "guard\n{\n\thealth 10\n\thealth 10\n}\n"));
        var settings = new ProfileSettings { Kind = GameKind.MB2, Pk3Paths = [pack] };
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false },
            [settings], _ => true, settingsSaver: _ => true);
        await vm.ActivateProfileAsync(settings);
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows.Single());
        vm.ProfileDiagnostics.IsOpen = true;
        var issue = vm.ProfileDiagnosticIssues.Single(p => p.Issue.FixKind == DiagnosticFixKind.RemoveDuplicateKey);
        // The worker checked its own copy of the document.
        Assert.DoesNotContain(issue.Issue.TargetBlock, issue.File.Document.Tokens);

        ((System.Windows.Input.ICommand)vm.ApplyDiagnosticFixCommand).Execute(issue.Issue);
        for (int i = 0; i < 200 && !issue.File.HasPendingEdits; i++) await Task.Delay(10);

        Assert.Equal("guard\n{\n\thealth 10\n}\n", issue.File.CurrentText);
        Assert.True(issue.File.HasPendingEdits);
    });

    [Fact]
    public async Task JumpToIssueOfSelectedEntry_KeepsItsFileForTheReturn()
    {
        var vm = await OpenTwoBroken();
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "two.mbch"));
        vm.ProfileDiagnostics.IsOpen = true;
        var target = vm.ProfileDiagnosticIssues.Single(p => p.File.FileName == "two.mbch");

        await vm.NavigateToDiagnosticAsync(target.Issue);

        Assert.True(vm.TakeDiagnosticReturn(out _, out var returned));
        Assert.Equal("two.mbch", returned!.File.FileName);
    }

    [Fact]
    public async Task RefreshWithoutChanges_KeepsTheRowsOfTheList()
    {
        var vm = await OpenTwoBroken();
        vm.ProfileDiagnostics.IsOpen = true;
        var rows = vm.ProfileDiagnostics.Rows.ToList();
        var changes = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
        vm.ProfileDiagnostics.Rows.CollectionChanged += (_, e) => changes.Add(e.Action);

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "two.mbch"));
        Assert.Empty(changes);

        // Fixing the second file removes its header and issue, and leaves the first file's rows.
        vm.Form!.Field("maxhealth").Value = "100";
        vm.Form!.Commit();
        Assert.Equal(rows.Take(2), vm.ProfileDiagnostics.Rows);
        Assert.DoesNotContain(System.Collections.Specialized.NotifyCollectionChangedAction.Reset, changes);
    }

    [Fact]
    public async Task ClosedWindow_KeepsNoRowsAndLeavesTheFileListAlone()
    {
        var vm = await OpenTwoBroken();
        Assert.Empty(vm.ProfileDiagnostics.Rows);
        Assert.Equal(2, vm.ProfileDiagnosticIssues.Count);
        Assert.Null(Assert.Single(vm.FileDiagnostics.Rows).ProfileIssue);

        vm.ProfileDiagnostics.IsOpen = true;
        Assert.Equal(4, vm.ProfileDiagnostics.Rows.Count);
        Assert.Single(vm.FileDiagnostics.Rows);

        vm.ProfileDiagnostics.IsOpen = false;
        Assert.Empty(vm.ProfileDiagnostics.Rows);
    }

    [Fact]
    public void ProfileWithoutProblems_SaysSo()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.ProfileDiagnostics.IsOpen = true;
        Assert.Equal("No problems found in this profile.", vm.ProfileDiagnostics.Notice);
        Assert.False(vm.FileDiagnostics.ShowNotice);
    }

    private static string Guard(string body) => $"guard\n{{\n{body}}}\n";

    [Fact]
    public async Task EqualProblemsOfSameNamedEntries_AreListedAndFixedSeparately()
    {
        string first = Guard("\thealth 10\n\tzzzunknown 1\n");
        string second = Guard("\thealth 20\n\tzzzunknown 1\n");
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.npc", first + second));
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows[0]);
        vm.ProfileDiagnostics.IsOpen = true;

        var unknown = vm.ProfileDiagnosticIssues.Where(p => p.Issue.Key == "zzzunknown").ToList();
        Assert.Equal(2, unknown.Count);
        Assert.Equal([0, 1], unknown.Select(p => p.Row.Entry.BlockIndex));

        await vm.NavigateToDiagnosticAsync(unknown[1].Issue);
        Assert.Equal(1, vm.SelectedRow!.Entry.BlockIndex);

        await vm.TrySelectRowAsync(vm.Rows[0]);
        var file = unknown[1].File;
        ((System.Windows.Input.ICommand)vm.ApplyDiagnosticFixCommand).Execute(unknown[1].Issue);
        for (int i = 0; i < 200 && !file.HasPendingEdits; i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Equal(first + Guard("\thealth 20\n"), file.CurrentText);
    }

    [Fact]
    public async Task EqualProblemsOnTwoLines_AreListedAndMatchedByLine()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", "ClassInfo\r\n{\r\n\tname\t\t\"a\"\r\n\tmaxhealth\t\t100//x\r\n\tmaxhealth\t\t100//x\r\n}\r\n"));
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var comments = vm.ProfileDiagnosticIssues.Where(p => p.Issue.FixKind == DiagnosticFixKind.SeparateComment).ToList();
        Assert.Equal(2, comments.Count);
        Assert.Equal(vm.DiagnosticIssues.Count, vm.ProfileDiagnosticIssues.Count);
        var lines = vm.SelectedRow!.Entry.File.Document.Descendants().OfType<FaKeyValueToken>()
            .Where(t => t.Key == "maxhealth").ToList();
        Assert.Same(lines[0], vm.MatchFreshIssue(comments[0])!.Token);
        Assert.Same(lines[1], vm.MatchFreshIssue(comments[1])!.Token);
    }

    [Fact]
    public async Task FileWideProblem_IsListedOncePerFile()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        string path = Path.Combine(_dir, "a.npc");
        File.WriteAllText(path, Guard("\thealth 10\n") + "other\n{\n\thealth 10\n}\n", Encoding.Unicode);
        vm.Open(path);
        await vm.RowChecks;

        Assert.Equal(2, vm.Rows.Count);
        Assert.Single(vm.ProfileDiagnosticIssues, p => p.Issue.Code == DiagnosticCodes.Utf16File);
    }

    [Fact]
    public async Task ApplySettings_RefreshesBothDiagnosticLists()
    {
        var vm = await OpenTwoBroken();
        vm.ProfileDiagnostics.IsOpen = true;
        foreach (var file in vm.Rows.Select(r => r.Entry.File))
        {
            var token = file.Document.Descendants().OfType<FaKeyValueToken>().Single(t => t.Key == "maxhealth");
            token.SetValue("100", token.IsValueQuoted);
            file.MarkEdited();
        }

        vm.ApplySettings(new AppSettings(), null);

        Assert.Empty(vm.ProfileDiagnosticIssues);
        Assert.Empty(vm.DiagnosticIssues);
        Assert.Empty(vm.ProfileDiagnostics.Rows);
    }

    private string Pack(string name, params (string Path, string Text)[] entries)
    {
        string archive = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(archive, ZipArchiveMode.Create);
        foreach (var (path, text) in entries)
        {
            using var stream = zip.CreateEntry(path).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        return archive;
    }
}
