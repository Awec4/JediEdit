using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// AUD-06: safe fixes can be previewed across files, applied one at a time
/// with a re-scan after each, and undone as one batch. Fixes that need a
/// guess (spelling suggestions, removals of differing values) stay single
/// fixes. Files stay unsaved until the user saves them.
/// </summary>
public class BatchFixTests : TempFolderTests
{
    private static readonly EnumDataService Enums = TestApp.Enums();
    private static readonly TemplateService Templates = TestApp.Templates(Enums);

    private static List<DiagnosticIssue> Scan(string extension, string text, out FaDocument document)
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(text), "test" + extension, null, null, 0);
        document = file.Document;
        return FileDiagnosticsService.Scan(document, Templates.FindForFile(file.EntryPath)!, Enums).ToList();
    }

    private static string ClassWith(params string[] lines) =>
        "ClassInfo\r\n{\r\n\tname\t\t\"x\"\r\n" + string.Concat(lines.Select(l => $"\t{l}\r\n")) + "}\r\n";

    // ---- Safe classification (service) ----

    [Fact]
    public void RenameSuggestion_IsNotSafe()
    {
        var issues = Scan(".mbch", ClassWith("classflagsx\t\tCFL_NOPICKUPS"), out var document);
        var issue = issues.Single(i => i.FixKind == DiagnosticFixKind.RenameKey);
        Assert.False(FileDiagnosticsService.IsSafeBatchFix(document, issue));
    }

    [Fact]
    public void NearestNameCanonical_IsNotSafe_ButCasingOnlyIs()
    {
        var issues = Scan(".mbch", ClassWith("MBClass\t\tMB_CLASS_SODIER"), out var document);
        var nearest = issues.Single(i => i.FixKind == DiagnosticFixKind.ApplyCanonicalValue);
        Assert.False(FileDiagnosticsService.IsSafeBatchFix(document, nearest));

        var casingDoc = FaParser.Parse(ClassWith("MBClass\t\tmb_class_soldier"));
        var token = casingDoc.Descendants().OfType<FaKeyValueToken>().Single(t => t.Key == "MBClass");
        var block = casingDoc.Tokens.OfType<FaBlockToken>().Single();
        var casing = new DiagnosticIssue(DiagnosticSeverity.Error, "ClassInfo / MBClass", "Wrong casing.",
            DiagnosticCodes.UnknownEnumValue, "MB_CLASS_SOLDIER", DiagnosticFixKind.ApplyCanonicalValue,
            "ClassInfo", "MBClass", "MB_CLASS_SOLDIER", block, Token: token);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(casingDoc, casing));
    }

    [Fact]
    public void RemoveDuplicateKey_IdenticalValuesSafe_DifferingValuesNot()
    {
        string same = ClassWith("weapons\t\tWP_SABER|WP_MELEE", "weapons\t\tWP_SABER|WP_MELEE");
        var sameIssues = Scan(".mbch", same, out var sameDoc);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(sameDoc,
            sameIssues.Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateKey)));

        string different = ClassWith("weapons\t\tWP_SABER|WP_MELEE", "weapons\t\tWP_BLASTER");
        var differentIssues = Scan(".mbch", different, out var differentDoc);
        Assert.False(FileDiagnosticsService.IsSafeBatchFix(differentDoc,
            differentIssues.Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateKey)));
    }

    [Fact]
    public void RemoveDuplicateBlock_IdenticalBlocksSafe_DifferingNot()
    {
        const string block = "WeaponInfo0\r\n{\r\n\tWeaponToReplace\t\tWP_MELEE\r\n}\r\n";
        string same = ClassWith() + block + block;
        var sameIssues = Scan(".mbch", same, out var sameDoc);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(sameDoc,
            sameIssues.Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateBlock)));

        string different = ClassWith() + block +
            "WeaponInfo0\r\n{\r\n\tWeaponToReplace\t\tWP_SABER\r\n}\r\n";
        var differentIssues = Scan(".mbch", different, out var differentDoc);
        Assert.False(FileDiagnosticsService.IsSafeBatchFix(differentDoc,
            differentIssues.Single(i => i.FixKind == DiagnosticFixKind.RemoveDuplicateBlock)));
    }

    [Fact]
    public void BlankKeyUnknownKeySplitLinesAndComment_AreSafe()
    {
        var blank = Scan(".mbch", ClassWith("model", "maxhealth\t\t100"), out var blankDoc);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(blankDoc,
            blank.Single(i => i.FixKind == DiagnosticFixKind.RemoveKey && i.Message.Contains("no value"))));

        var unknown = Scan(".mbch", ClassWith("zzzunknown\t1"), out var unknownDoc);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(unknownDoc,
            unknown.Single(i => i.FixKind == DiagnosticFixKind.RemoveKey)));

        var split = Scan(".scl", "ClassInfo { name \"a\" maxhealth 100 maxarmor 50 }\r\n", out var splitDoc);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(splitDoc,
            split.Single(i => i.FixKind == DiagnosticFixKind.SplitLines)));

        var comment = Scan(".scl", "ClassInfo\n{\nmaxhealth 100//200\n}\n", out var commentDoc);
        Assert.True(FileDiagnosticsService.IsSafeBatchFix(commentDoc,
            comment.Single(i => i.FixKind == DiagnosticFixKind.SeparateComment)));
    }

    // ---- Preview and apply (view model) ----

    private const string DuplicateWeapons =
        "\tweapons\t\tWP_SABER|WP_MELEE\r\n\tweapons\t\tWP_SABER|WP_MELEE\r\n";

    private string ClassFile(string name, string extraLines) =>
        $"ClassInfo\r\n{{\r\n\tname\t\t\"{name}\"\r\n{extraLines}}}\r\n";

    private (MainViewModel Vm, GameFile A, GameFile B) OpenTwoFiles(string aLines, string bLines)
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", ClassFile("a", aLines)), WriteText("b.mbch", ClassFile("b", bLines)));
        GameFile File(string name) => vm.Rows.Single(r => r.Entry.File.FileName == name).Entry.File;
        return (vm, File("a.mbch"), File("b.mbch"));
    }

    [Fact]
    public async Task Preview_ListsOnlySafeFixesByFileWithOldAndNewText()
    {
        var (vm, a, _) = OpenTwoFiles(
            DuplicateWeapons + "\tmodel\r\n\tclassflagsx\t\tCFL_NOPICKUPS\r\n\tMBClass\t\tMB_CLASS_SODIER\r\n",
            DuplicateWeapons);
        await vm.RowChecks;
        string before = a.CurrentText;

        var preview = await vm.CreateBatchFixPreviewAsync();

        Assert.Equal(before, a.CurrentText);
        Assert.Equal(["a.mbch", "a.mbch", "b.mbch"], preview.Select(p => p.File.FileName));
        Assert.Equal(
            [DiagnosticFixKind.RemoveDuplicateKey, DiagnosticFixKind.RemoveKey, DiagnosticFixKind.RemoveDuplicateKey],
            preview.Select(p => p.Issue.FixKind));
        Assert.All(preview, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.OldText));
            Assert.False(string.IsNullOrWhiteSpace(p.NewText));
        });
        Assert.Contains("WP_MELEE", preview[0].OldText);
        Assert.Contains("model", preview[1].OldText);
        Assert.Equal("(line removed)", preview[1].NewText);
    }

    [Fact]
    public async Task Apply_TwoFixesInOneBlock_LeavesRestUntouched()
    {
        var (vm, a, _) = OpenTwoFiles(
            DuplicateWeapons + "\tmodel\r\n\tclassflagsx\t\tCFL_NOPICKUPS\r\n", DuplicateWeapons);
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "a.mbch"));
        var preview = (await vm.CreateBatchFixPreviewAsync()).Where(p => p.File == a).ToList();
        Assert.Equal(2, preview.Count);

        var result = await vm.ApplyBatchFixesAsync(preview, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Applied);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(
            ClassFile("a", "\tweapons\t\tWP_SABER|WP_MELEE\r\n\tclassflagsx\t\tCFL_NOPICKUPS\r\n"),
            a.CurrentText);
        Assert.True(a.HasPendingEdits);
    }

    [Fact]
    public async Task Apply_FileEditedWhilePreviewOpen_SkipsStaleFixAndAppliesTheRest()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        var preview = await vm.CreateBatchFixPreviewAsync();
        Assert.Equal(2, preview.Count);

        // While the preview is open the user edits a.mbch so its duplicates
        // now hold differing values: removing one would be a guess.
        var second = a.Document.Descendants().OfType<FaKeyValueToken>()
            .Where(t => t.Key == "weapons").Skip(1).Single();
        second.SetValue("WP_BLASTER", second.IsValueQuoted);
        a.MarkEdited();
        string editedA = a.CurrentText;

        var result = await vm.ApplyBatchFixesAsync(preview, null, TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Applied);
        Assert.Equal(1, result.Skipped);
        Assert.Contains(result.Messages, m => m.Contains("a.mbch") && m.Contains("no longer"));
        Assert.Equal(editedA, a.CurrentText);
        Assert.Equal(ClassFile("b", "\tweapons\t\tWP_SABER|WP_MELEE\r\n"), b.CurrentText);
    }

    [Fact]
    public async Task Apply_Cancelled_ChangesNothing()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        var preview = await vm.CreateBatchFixPreviewAsync();
        string beforeA = a.CurrentText, beforeB = b.CurrentText;

        var result = await vm.ApplyBatchFixesAsync(preview, null, new CancellationToken(canceled: true));

        Assert.True(result.Cancelled);
        Assert.Equal(0, result.Applied);
        Assert.Equal(preview.Count, result.Skipped);
        Assert.Equal(beforeA, a.CurrentText);
        Assert.Equal(beforeB, b.CurrentText);
        Assert.False(vm.CanUndoBatchFix);
    }

    [Fact]
    public async Task Undo_RestoresWholeBatchAndClearsUnsavedState()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        string beforeA = a.CurrentText, beforeB = b.CurrentText;
        var preview = await vm.CreateBatchFixPreviewAsync();

        var applied = await vm.ApplyBatchFixesAsync(preview, null, TestContext.Current.CancellationToken);
        Assert.Equal(2, applied.Applied);
        Assert.NotEqual(beforeA, a.CurrentText);
        Assert.True(vm.HasUnsavedFiles);
        Assert.True(vm.CanUndoBatchFix);

        var undone = vm.UndoLastBatchFix();

        Assert.Equal(2, undone.Restored);
        Assert.Equal(beforeA, a.CurrentText);
        Assert.Equal(beforeB, b.CurrentText);
        Assert.False(a.HasPendingEdits);
        Assert.False(b.HasPendingEdits);
        Assert.False(vm.HasUnsavedFiles);
        Assert.False(vm.CanUndoBatchFix);
    }

    [Fact]
    public async Task Dialog_UntickedFixIsLeftAlone()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        var preview = await vm.CreateBatchFixPreviewAsync();
        var dialog = Dialog(vm, preview);
        var unticked = dialog.Items.Single(i => !i.IsGroupHeader && i.Preview!.File == a);
        unticked.IsChecked = false;

        await dialog.ApplyAsync();

        Assert.True(dialog.HasApplied);
        Assert.Contains("Applied 1 fix", dialog.StatusText);
        Assert.Equal(ClassFile("a", DuplicateWeapons), a.CurrentText);
        Assert.Equal(ClassFile("b", "\tweapons\t\tWP_SABER|WP_MELEE\r\n"), b.CurrentText);
    }

    private static BatchFixDialogViewModel Dialog(MainViewModel vm, IReadOnlyList<BatchFixPreviewItem> preview) =>
        new(preview, vm.ApplyBatchFixesAsync, () => Task.FromResult(vm.UndoLastBatchFix()));

    [Theory]
    [InlineData(".veh", "Ship\n{\n\tname ship\n\tmodel models//players/ship\n}\n", false)]
    [InlineData(".veh", "Ship\n{\n\tname ship\n\tspeedMax 100//fast\n}\n", true)]
    public void SeparateComment_IsSafeOnlyWhenTheGameStopsAtTheComment(string extension, string text, bool safe)
    {
        var issue = Scan(extension, text, out var document).Single(i => i.FixKind == DiagnosticFixKind.SeparateComment);
        Assert.Equal(safe, FileDiagnosticsService.IsSafeBatchFix(document, issue));
    }

    [Fact]
    public async Task Apply_EqualProblems_FixesOnlyTheTickedOccurrence()
    {
        var (vm, a, _) = OpenTwoFiles("\tmaxhealth\t\t100//x\r\n\tmaxhealth\t\t100//x\r\n", "");
        await vm.RowChecks;
        string before = a.CurrentText;
        var comments = (await vm.CreateBatchFixPreviewAsync()).Where(p => p.Issue.FixKind == DiagnosticFixKind.SeparateComment).ToList();
        Assert.Equal(2, comments.Count);
        string expected = ClassFile("a", "\tmaxhealth\t\t100//x\r\n\tmaxhealth\t\t100 //x\r\n");

        Assert.Equal(1, (await vm.ApplyBatchFixesAsync([comments[1]], null, TestContext.Current.CancellationToken)).Applied);
        Assert.Equal(expected, a.CurrentText);

        // This occurrence is fixed; the equal one that was not ticked stays.
        var again = await vm.ApplyBatchFixesAsync([comments[1]], null, TestContext.Current.CancellationToken);
        Assert.Equal(0, again.Applied);
        Assert.Equal(1, again.Skipped);
        Assert.Equal(expected, a.CurrentText);

        // An undo parses the text again; the same occurrence is still found.
        vm.UndoLastBatchFix();
        Assert.Equal(before, a.CurrentText);
        Assert.Equal(1, (await vm.ApplyBatchFixesAsync([comments[1]], null, TestContext.Current.CancellationToken)).Applied);
        Assert.Equal(expected, a.CurrentText);
    }

    [Fact]
    public async Task Preview_ListsEqualFixesOfSameNamedBlocks()
    {
        static string Guard(string health) => $"guard\n{{\n\thealth {health}\n\tzzzunknown 1\n}}\n";
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.npc", Guard("10") + Guard("20")));
        await vm.RowChecks;

        var preview = await vm.CreateBatchFixPreviewAsync();
        Assert.Equal(2, preview.Count(p => p.Issue.Key == "zzzunknown"));

        var second = preview.Last(p => p.Issue.Key == "zzzunknown");
        await vm.ApplyBatchFixesAsync([second], null, TestContext.Current.CancellationToken);
        Assert.Equal(Guard("10") + "guard\n{\n\thealth 20\n}\n", second.File.CurrentText);
    }

    [Fact]
    public async Task Preview_CoversFilesBeyondTheStoredIssueLimit()
    {
        var body = new StringBuilder("gfx/many\n{\n");
        for (int i = 0; i <= MainViewModel.MaxStoredDiagnosticIssues; i++) body.Append($"\tzzzkey{i} 1\n");
        body.Append("}\n");
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.shader", body.ToString()), WriteText("b.mbch", ClassFile("b", DuplicateWeapons)));
        await vm.RowChecks;
        Assert.DoesNotContain(vm.ProfileDiagnosticIssues, p => p.File.FileName == "b.mbch");

        Assert.Equal("b.mbch", Assert.Single(await vm.CreateBatchFixPreviewAsync()).File.FileName);
    }

    [Fact]
    public async Task Apply_ManyFixes_ReportsProgressAndCanBeCancelledWithUndo()
    {
        const int count = 400;
        string text = string.Concat(Enumerable.Range(0, count).Select(i => $"npc{i}\n{{\n\thealth 10\n\tzzzunknown 1\n}}\n"));
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.npc", text));
        await vm.RowChecks;
        var file = vm.Rows[0].Entry.File;
        var preview = await vm.CreateBatchFixPreviewAsync();
        Assert.Equal(count, preview.Count);
        using var cancellation = new CancellationTokenSource();

        var result = await vm.ApplyBatchFixesAsync(preview, _ => cancellation.Cancel(), cancellation.Token);

        Assert.True(result.Cancelled);
        Assert.InRange(result.Applied, 1, count - 1);
        Assert.Equal(count, result.Applied + result.Skipped);
        Assert.NotEqual(text, file.CurrentText);
        vm.UndoLastBatchFix();
        Assert.Equal(text, file.CurrentText);
    }

    [Fact]
    public async Task Apply_ManyFiles_RefreshesEveryRowAndTheSelectedEditor()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(Enumerable.Range(0, 20).Select(i => WriteText($"f{i:00}.mbch", ClassFile("x", DuplicateWeapons))).ToArray());
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows[3]);

        var result = await vm.ApplyBatchFixesAsync(await vm.CreateBatchFixPreviewAsync(), null, TestContext.Current.CancellationToken);

        Assert.Equal(20, result.Applied);
        Assert.Empty(vm.ProfileDiagnosticIssues);
        Assert.All(vm.Rows, r => Assert.True(r.IsModified));
        Assert.Equal("f03.mbch", vm.SelectedRow!.Entry.File.FileName);
        Assert.Equal(vm.SelectedRow.Entry.File.CurrentText, vm.Editor.Text);
        Assert.NotNull(vm.Form);
    }

    [Fact]
    public async Task Dialog_AppliesOneBatchUntilItIsUndone()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        string beforeA = a.CurrentText, beforeB = b.CurrentText;
        var dialog = Dialog(vm, await vm.CreateBatchFixPreviewAsync());
        var fixB = dialog.Items.Single(i => !i.IsGroupHeader && i.Preview!.File == b);
        fixB.IsChecked = false;
        await dialog.ApplyAsync();
        Assert.False(dialog.CanApply);
        Assert.True(dialog.CanUndo);

        fixB.IsChecked = true;
        await dialog.ApplyAsync();
        Assert.Equal(beforeB, b.CurrentText);
        Assert.True(dialog.CanUndo);

        await dialog.UndoAsync();
        Assert.Equal(beforeA, a.CurrentText);
        Assert.False(dialog.CanUndo);
        Assert.True(dialog.CanApply);
        await dialog.ApplyAsync();
        Assert.Contains("Applied 2 fixes", dialog.StatusText);
        Assert.NotEqual(beforeB, b.CurrentText);
    }

    [Fact]
    public void Dialog_CommandError_IsShownInsteadOfThrown()
    {
        var dialog = new BatchFixDialogViewModel([],
            (_, _, _) => throw new InvalidOperationException("apply broke"),
            () => throw new InvalidOperationException("undo broke"));

        ((System.Windows.Input.ICommand)dialog.ApplyFixesCommand).Execute(null);
        Assert.True(SpinWait.SpinUntil(() => dialog.StatusText.Contains("apply broke"), 5000));
        Assert.False(dialog.IsApplying);
        Assert.True(dialog.CanApply);
        ((System.Windows.Input.ICommand)dialog.UndoFixesCommand).Execute(null);
        Assert.True(SpinWait.SpinUntil(() => dialog.StatusText.Contains("undo broke"), 5000));
    }

    [Fact]
    public async Task Undo_StepsBackThroughEarlierBatches()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons + "\tzzzunknown\t1\r\n", DuplicateWeapons);
        await vm.RowChecks;
        string beforeA = a.CurrentText, beforeB = b.CurrentText;
        var preview = await vm.CreateBatchFixPreviewAsync();
        await vm.ApplyBatchFixesAsync(preview.Where(p => p.Issue.Key == "weapons").ToList(), null,
            TestContext.Current.CancellationToken);
        string afterFirst = a.CurrentText;
        await vm.ApplyBatchFixesAsync(await vm.CreateBatchFixPreviewAsync(), null, TestContext.Current.CancellationToken);
        Assert.NotEqual(afterFirst, a.CurrentText);

        Assert.Equal(1, vm.UndoLastBatchFix().Restored);
        Assert.Equal(afterFirst, a.CurrentText);
        Assert.NotEqual(beforeB, b.CurrentText);
        Assert.True(vm.CanUndoBatchFix);

        Assert.Equal(2, vm.UndoLastBatchFix().Restored);
        Assert.Equal(beforeA, a.CurrentText);
        Assert.Equal(beforeB, b.CurrentText);
        Assert.False(vm.CanUndoBatchFix);
    }

    [Fact]
    public async Task Undo_NewestBatchChangedSince_StillReachesTheOneBefore()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        string beforeA = a.CurrentText;
        var preview = await vm.CreateBatchFixPreviewAsync();
        await vm.ApplyBatchFixesAsync([preview[0]], null, TestContext.Current.CancellationToken);
        await vm.ApplyBatchFixesAsync([preview[1]], null, TestContext.Current.CancellationToken);
        b.ReplaceDocument(b.ParseText(b.CurrentText + "// note\r\n"));
        string editedB = b.CurrentText;

        // The dialog undoes its own batch only.
        Assert.Equal(0, vm.UndoLastBatchFix(newestOnly: true).Restored);
        var result = vm.UndoLastBatchFix();

        Assert.Equal((1, 1), (result.Restored, result.Skipped));
        Assert.Equal(beforeA, a.CurrentText);
        Assert.Equal(editedB, b.CurrentText);
        Assert.Contains("b.mbch: changed since the batch", vm.StatusText);
    }

    [Fact]
    public async Task ClosingTheProfile_DropsTheBatchUndo()
    {
        var (vm, _, _) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        await vm.ApplyBatchFixesAsync(await vm.CreateBatchFixPreviewAsync(), null, TestContext.Current.CancellationToken);
        Assert.True(vm.CanUndoBatchFix);

        vm.ApplySettings(new AppSettings(), null, Array.Empty<ProfileSettings>());

        Assert.False(vm.CanUndoBatchFix);
    }

    [Fact]
    public async Task Undo_ReportsSkippedFilesAndKeepsOnlyThem()
    {
        var (vm, a, b) = OpenTwoFiles(DuplicateWeapons, DuplicateWeapons);
        await vm.RowChecks;
        string beforeA = a.CurrentText, beforeB = b.CurrentText;
        await vm.ApplyBatchFixesAsync(await vm.CreateBatchFixPreviewAsync(), null, TestContext.Current.CancellationToken);
        string fixedB = b.CurrentText;
        b.ReplaceDocument(b.ParseText(fixedB + "// note\r\n"));

        vm.UndoLastBatchFix();
        Assert.Equal(beforeA, a.CurrentText);
        Assert.Contains("1 file", vm.StatusText);
        Assert.Contains("b.mbch: changed since the batch", vm.StatusText);
        Assert.True(vm.CanUndoBatchFix);

        var again = vm.UndoLastBatchFix();
        Assert.Equal((0, 1), (again.Restored, again.Skipped));
        Assert.Contains("b.mbch: changed since the batch", vm.StatusText);

        // Taking the later edit back makes the file undoable again.
        b.ReplaceDocument(b.ParseText(fixedB));
        vm.UndoLastBatchFix();
        Assert.Equal(beforeB, b.CurrentText);
        Assert.False(vm.CanUndoBatchFix);
    }
}
