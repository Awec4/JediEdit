using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>
/// AUD-18: per-file undo and redo across form commits, raw edits, fixes,
/// block adds and reverts. Restores go through the raw-edit path, so the
/// form, grid and diagnostics rebuild; undoing everything returns the
/// original bytes and clears the unsaved state. The batch undo of AUD-06
/// stays separate beside this history.
/// </summary>
public class UndoRedoTests : TempFolderTests
{
    private const string ClassText =
        "ClassInfo\r\n{\r\n\tname\t\t\"x\"\r\n\tmaxhealth\t\t100\r\n}\r\n";

    private async Task<(MainViewModel Vm, GameFile File)> OpenSelectedAsync(string name, string text)
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText(name, text));
        var file = vm.Rows.Single(r => r.Entry.File.FileName == name).Entry.File;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == name));
        return (vm, file);
    }

    private static Task RunCommand(IObservable<ReactiveUI.Primitives.RxVoid> command)
    {
        var observer = new Completion();
        command.Subscribe(observer);
        return observer.Task;
    }

    private sealed class Completion : IObserver<ReactiveUI.Primitives.RxVoid>
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Task => _done.Task.WaitAsync(TimeSpan.FromSeconds(20));
        public void OnNext(ReactiveUI.Primitives.RxVoid value) { }
        public void OnError(Exception error) => _done.TrySetException(error);
        public void OnCompleted() => _done.TrySetResult();
    }

    private static void SetField(MainViewModel vm, string key, string value)
    {
        var form = vm.Form!;
        form.Field(key).Value = value;
        form.Commit();
    }

    [Fact]
    public async Task FormEdit_UndoRedo_RestoresOriginalBytes()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        Assert.False(vm.CanUndo);
        Assert.False(vm.Undo());

        SetField(vm, "maxhealth", "120");
        string edited = file.CurrentText;
        Assert.NotEqual(ClassText, edited);
        Assert.True(file.HasPendingEdits);
        Assert.True(vm.CanUndo);
        Assert.False(vm.CanRedo);
        Assert.Contains("Undo:", vm.NextUndoText);
        Assert.Contains("Maximum Health", vm.NextUndoText);

        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
        Assert.Equal(Encoding.UTF8.GetBytes(ClassText), file.ToBytes());
        Assert.False(file.HasPendingEdits);
        Assert.False(vm.HasUnsavedFiles);
        Assert.True(vm.CanRedo);
        Assert.Contains("Undid:", vm.StatusText);
        Assert.Equal("100", vm.Form!.Field("maxhealth").Value);

        Assert.True(vm.Redo());
        Assert.Equal(edited, file.CurrentText);
        Assert.True(file.HasPendingEdits);
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public async Task RawEdit_Undo_RestoresBytesAndForm()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        vm.ApplyEditorText(ClassText.Replace("100", "175"));
        Assert.Contains("175", file.CurrentText);

        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.Equal("100", vm.Form!.Field("maxhealth").Value);
    }

    [Fact]
    public async Task FormRawForm_StepsBackAndForwardOneEditAtATime()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "110");
        string afterForm = file.CurrentText;
        vm.ApplyEditorText(afterForm.Replace("110", "120"));
        string afterRaw = file.CurrentText;
        SetField(vm, "maxhealth", "130");
        string afterSecondForm = file.CurrentText;
        Assert.Equal(3, file.UndoStepCount);

        Assert.True(vm.Undo());
        Assert.Equal(afterRaw, file.CurrentText);
        Assert.True(vm.Undo());
        Assert.Equal(afterForm, file.CurrentText);
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.False(vm.Undo());

        Assert.True(vm.Redo());
        Assert.Equal(afterForm, file.CurrentText);
        Assert.True(vm.Redo());
        Assert.Equal(afterRaw, file.CurrentText);
        Assert.True(vm.Redo());
        Assert.Equal(afterSecondForm, file.CurrentText);
        Assert.False(vm.Redo());
    }

    [Fact]
    public async Task QuickEditsToTheSameField_JoinIntoOneStep()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "110");
        SetField(vm, "maxhealth", "120");
        SetField(vm, "maxhealth", "130");

        Assert.Equal(1, file.UndoStepCount);
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public async Task NewEditAfterUndo_ClearsRedo()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "120");
        Assert.True(vm.Undo());
        Assert.True(vm.CanRedo);

        SetField(vm, "name", "y");
        Assert.False(vm.CanRedo);
        Assert.False(vm.Redo());
        Assert.Contains("maxhealth\t\t100", file.CurrentText);
    }

    [Fact]
    public async Task TwoFiles_HistoriesStaySeparate()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", ClassText), WriteText("b.mbch", ClassText.Replace("\"x\"", "\"b\"")));
        GameFile File(string name) => vm.Rows.Single(r => r.Entry.File.FileName == name).Entry.File;
        var a = File("a.mbch");
        var b = File("b.mbch");
        string bOriginal = b.CurrentText;

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "a.mbch"));
        SetField(vm, "maxhealth", "110");
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "b.mbch"));
        SetField(vm, "maxhealth", "220");

        // Undoing with a.mbch selected leaves b.mbch edited.
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.FileName == "a.mbch"));
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, a.CurrentText);
        Assert.Contains("220", b.CurrentText);
        Assert.True(vm.CanUndo);

        // With a.mbch clean, undo falls back to the newest remaining edit.
        Assert.True(vm.Undo());
        Assert.Equal(bOriginal, b.CurrentText);
        Assert.False(a.HasPendingEdits);
        Assert.False(b.HasPendingEdits);
    }

    [Fact]
    public async Task RevertAll_IsItselfUndoable()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "120");
        string edited = file.CurrentText;

        vm.RevertAllUnsavedChanges();
        Assert.Equal(ClassText, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.True(vm.CanUndo);

        Assert.True(vm.Undo());
        Assert.Equal(edited, file.CurrentText);
        Assert.True(file.HasPendingEdits);
    }

    [Fact]
    public async Task BatchFixes_AreOneUndoStepPerFile()
    {
        const string duplicates =
            "ClassInfo\r\n{\r\n\tname\t\t\"a\"\r\n\tweapons\t\tWP_SABER|WP_MELEE\r\n\tweapons\t\tWP_SABER|WP_MELEE\r\n}\r\n";
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", duplicates));
        var file = vm.Rows.Single().Entry.File;
        await vm.RowChecks;
        await vm.TrySelectRowAsync(vm.Rows.Single());

        var preview = await vm.CreateBatchFixPreviewAsync();
        var applied = await vm.ApplyBatchFixesAsync(preview, null, TestContext.Current.CancellationToken);
        Assert.Equal(1, applied.Applied);
        Assert.Equal(1, file.UndoStepCount);
        Assert.Contains("Apply safe fixes", vm.NextUndoText);

        Assert.True(vm.CanUndoBatchFix);
        Assert.True(vm.Undo());
        Assert.Equal(duplicates, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        // The batch is already undone, so its own undo has nothing left to do.
        Assert.False(vm.CanUndoBatchFix);
        Assert.True(vm.Redo());
        Assert.True(vm.Undo());
        Assert.Equal(duplicates, file.CurrentText);
    }

    [Fact]
    public async Task UndoAndRedoAcrossFiles_FollowTheOrderOfActions()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", ClassText), WriteText("b.mbch", ClassText), WriteText("c.mbch", ClassText));
        EntryRowViewModel Row(string name) => vm.Rows.Single(r => r.Entry.File.FileName == name);
        // Recorded directly, so that both steps can share one clock tick.
        Row("b.mbch").Entry.File.RecordUndoEntry(ClassText, ClassText + "// b", "Edit b");
        Row("a.mbch").Entry.File.RecordUndoEntry(ClassText, ClassText + "// a", "Edit a");
        await vm.TrySelectRowAsync(Row("c.mbch"));

        Assert.Contains("Edit a", vm.NextUndoText);
        Assert.True(vm.Undo());
        Assert.Contains("Edit b", vm.NextUndoText);
        Assert.True(vm.Undo());
        // Redo takes back the latest undo first.
        Assert.Contains("Edit b", vm.NextRedoText);
        Assert.True(vm.Redo());
        Assert.Contains("Edit a", vm.NextRedoText);
        Assert.True(vm.Redo());
        Assert.Contains("Edit a", vm.NextUndoText);
    }

    [Fact]
    public async Task AddingABlock_IsUndoable()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        var blockList = vm.Form!.AllTabs.OfType<FormBlockListViewModel>().First();
        blockList.AddInstance();
        Assert.NotEqual(ClassText, file.CurrentText);
        Assert.Contains("Add WeaponInfo", vm.NextUndoText);

        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public async Task BomAndMixedLineEndings_RoundTripExactly()
    {
        const string text = "ClassInfo\r\n{\n\tname \"x\"\r\n\tmaxhealth 100\n}\r\n";
        byte[] original = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];
        string path = Path.Combine(_dir, "bom.mbch");
        File.WriteAllBytes(path, original);
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(path);
        var file = vm.Rows.Single().Entry.File;
        await vm.TrySelectRowAsync(vm.Rows.Single());

        SetField(vm, "maxhealth", "120");
        byte[] edited = file.ToBytes();
        Assert.True(edited.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));

        Assert.True(vm.Undo());
        Assert.Equal(original, file.ToBytes());
        Assert.True(vm.Redo());
        Assert.Equal(edited, file.ToBytes());
    }

    [Fact]
    public async Task SaveCopy_KeepsTheHistory()
    {
        string target = Path.Combine(_dir, "copy.pk3");
        var vm = TestApp.CreateViewModel(new AppSettings(), [],
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(target));
        vm.Open(WriteText("a.mbch", ClassText));
        var file = vm.Rows.Single().Entry.File;
        await vm.TrySelectRowAsync(vm.Rows.Single());
        SetField(vm, "maxhealth", "120");

        await RunCommand(vm.SaveEntryCommand.Execute());

        Assert.True(File.Exists(target));
        Assert.True(file.HasPendingEdits);
        Assert.True(vm.CanUndo);
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
    }

    [Fact]
    public async Task Reload_ClearsTheHistory()
    {
        string path = WriteText("a.mbch", ClassText);
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(path);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        SetField(vm, "maxhealth", "120");
        Assert.True(vm.CanUndo);

        vm.Open(path);
        Assert.False(vm.CanUndo);
        Assert.False(vm.Undo());
        Assert.Equal(ClassText, vm.Rows.Single().Entry.File.CurrentText);
    }

    [Fact]
    public void History_IsLimitedTo100StepsAnd16MiB()
    {
        var steps = new GameFile(Encoding.UTF8.GetBytes("a 0\n"), "steps.mbch", null, null, 0);
        for (int i = 1; i <= 120; i++)
        {
            steps.Document.SetValue(null, "a", i.ToString(), quoted: false);
            steps.MarkEdited();
        }

        Assert.Equal(GameFile.MaxUndoSteps, steps.UndoStepCount);

        var bytes = new GameFile(Encoding.UTF8.GetBytes("a 0\n"), "bytes.mbch", null, null, 0);
        for (int i = 0; i < 30; i++)
        {
            bytes.Document.SetValue(null, "a", new string('x', 600_000) + i, quoted: true);
            bytes.MarkEdited();
        }

        Assert.True(bytes.UndoStepCount < 30, $"expected trimming, kept {bytes.UndoStepCount}");
        Assert.True(bytes.UndoHistoryBytes <= GameFile.MaxUndoBytes,
            $"kept {bytes.UndoHistoryBytes} bytes over {GameFile.MaxUndoBytes}");
    }

    [Fact]
    public async Task AddingAShaderStage_IsUndoable()
    {
        const string text = "gfx/mat\n{\n\t{ map gfx/a }\n}\n";
        var (vm, file) = await OpenSelectedAsync("mat.shader", text);

        vm.Form!.AddStage();

        Assert.NotEqual(text, file.CurrentText);
        Assert.Contains("Add stage", vm.NextUndoText);
        Assert.True(vm.Undo());
        Assert.Equal(text, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.True(vm.Redo());
        Assert.NotEqual(text, file.CurrentText);
    }

    [Fact]
    public void QuickEditsToTheSameFieldOfDifferentEntries_DoNotCoalesce()
    {
        // Two ClassInfo blocks share one block key, so the coalesce key must
        // carry the entry index, not just the key type.
        const string twoClasses =
            "ClassInfo\r\n{\r\n\tname\t\t\"a\"\r\n\tmaxhealth\t\t100\r\n}\r\n" +
            "ClassInfo\r\n{\r\n\tname\t\t\"b\"\r\n\tmaxhealth\t\t200\r\n}\r\n";
        var profile = TestApp.LoadLoose(WriteText("a.mbch", twoClasses));
        var file = profile.Files.Single();
        var blocks = file.Document.Tokens.OfType<FaBlockToken>().ToList();
        Assert.Equal(2, blocks.Count);

        var first = TestApp.CreateForm(profile, file, blocks[0]);
        first.Field("maxhealth").Value = "110";
        first.Commit();
        var second = TestApp.CreateForm(profile, file, blocks[1]);
        second.Field("maxhealth").Value = "220";
        second.Commit();

        // Same field, different entries: two steps, so undoing once takes
        // back only the second entry's edit.
        Assert.Equal(2, file.UndoStepCount);
        var entry = file.TakeUndoEntry()!;
        file.RestoreHistoryText(entry.BeforeText);
        Assert.Contains("\tmaxhealth\t\t110", file.CurrentText);
        Assert.Contains("\tmaxhealth\t\t200", file.CurrentText);
    }

    [Fact]
    public async Task ChangingAFieldBackQuickly_LeavesNoEmptyStep()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "120");
        SetField(vm, "maxhealth", "100");

        Assert.Equal(0, file.UndoStepCount);
        Assert.Equal(0, file.UndoHistoryBytes);
        Assert.False(vm.CanUndo);
        Assert.False(file.HasPendingEdits);
        Assert.False(vm.HasUnsavedFiles);
        Assert.Equal(ClassText, file.CurrentText);

        // An earlier edit stays the next step, and keeps the file modified.
        SetField(vm, "name", "y");
        string named = file.CurrentText;
        SetField(vm, "maxhealth", "120");
        SetField(vm, "maxhealth", "100");
        Assert.Equal(named, file.CurrentText);
        Assert.Equal(1, file.UndoStepCount);
        Assert.True(file.HasPendingEdits);
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
    }

    [Fact]
    public async Task EditAfterOverwrite_UndoesToTheSavedText()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "110");
        string saved = file.CurrentText;
        new SaveService().OverwriteLoose(file);
        SetField(vm, "maxhealth", "120");

        Assert.Equal(2, file.UndoStepCount);
        Assert.True(vm.Undo());
        Assert.Equal(saved, file.CurrentText);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public async Task QuickEditsToDifferentRawBlocks_StayTwoSteps()
    {
        const string text = "BEGIN_CHAT_GROUPS\r\nDied\r\n{\r\n\tone\r\n}\r\nKilled\r\n{\r\n\ttwo\r\n}\r\n";
        var (vm, file) = await OpenSelectedAsync("a.jkb", text);
        var chat = vm.Form!.RawBlockLists.First(l => l.Blocks.Count >= 2);
        var blocks = chat.Blocks.TakeLast(2).ToList();
        blocks[0].Value = "\tfirst\r\n";
        vm.Form.Commit();
        string afterFirst = file.CurrentText;
        blocks[1].Value = "\tsecond\r\n";
        vm.Form.Commit();
        blocks[1].Value = "\tsecond again\r\n";
        vm.Form.Commit();

        Assert.Equal(2, file.UndoStepCount);
        Assert.True(vm.Undo());
        Assert.Equal(afterFirst, file.CurrentText);
    }

    [Fact]
    public async Task Redo_KeepsAPendingFormChange()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "120");
        Assert.True(vm.Undo());

        vm.Form!.Field("name").Value = "y";
        Assert.False(vm.Redo());
        Assert.Contains("\"y\"", file.CurrentText);
        Assert.Contains("maxhealth\t\t100", file.CurrentText);
        Assert.False(vm.CanRedo);
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
    }

    [Fact]
    public async Task NewEdit_DoesNotMoveRedoToAnotherFile()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", ClassText), WriteText("b.mbch", ClassText));
        EntryRowViewModel Row(string name) => vm.Rows.Single(r => r.Entry.File.FileName == name);
        var b = Row("b.mbch").Entry.File;
        await vm.TrySelectRowAsync(Row("b.mbch"));
        SetField(vm, "maxhealth", "220");
        Assert.True(vm.Undo());
        await vm.TrySelectRowAsync(Row("a.mbch"));
        SetField(vm, "maxhealth", "110");
        Assert.True(vm.Undo());
        Assert.True(vm.CanRedo);

        // Leaving the field commits it before a click on Redo arrives.
        SetField(vm, "maxhealth", "130");
        Assert.False(vm.CanRedo);
        Assert.Contains("Select b.mbch", vm.NextRedoText);
        Assert.False(vm.Redo());
        Assert.Equal(ClassText, b.CurrentText);

        await vm.TrySelectRowAsync(Row("b.mbch"));
        Assert.True(vm.Redo());
        Assert.Contains("220", b.CurrentText);
    }

    [Fact]
    public async Task UndoInAnotherFile_CanBeRedoneWithoutSelectingIt()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), []);
        vm.Open(WriteText("a.mbch", ClassText), WriteText("b.mbch", ClassText));
        EntryRowViewModel Row(string name) => vm.Rows.Single(r => r.Entry.File.FileName == name);
        var b = Row("b.mbch").Entry.File;
        await vm.TrySelectRowAsync(Row("b.mbch"));
        SetField(vm, "maxhealth", "220");
        await vm.TrySelectRowAsync(Row("a.mbch"));
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, b.CurrentText);
        Assert.True(vm.Redo());
        Assert.Contains("220", b.CurrentText);
    }

    [Fact]
    public async Task RejectedValue_IsDiscardedBeforeTheEditBeforeIt()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "120");
        string edited = file.CurrentText;
        vm.Form!.Field("name").Value = "say \"hi\"";

        Assert.True(vm.Undo());
        Assert.Equal(edited, file.CurrentText);
        Assert.Equal("x", vm.Form!.Field("name").Value);
        Assert.Contains("not accepted", vm.StatusText);

        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);

        vm.Form!.Field("name").Value = "say \"hi\"";
        Assert.False(vm.Redo());
        Assert.Equal("say \"hi\"", vm.Form!.Field("name").Value);
        Assert.Equal(ClassText, file.CurrentText);
    }

    [Fact]
    public async Task InvalidButWrittenValue_IsUndoneAsAnEdit()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "many");
        Assert.Contains("many", file.CurrentText);
        Assert.True(vm.Undo());
        Assert.Equal(ClassText, file.CurrentText);
    }

    [Fact]
    public async Task ChangedFilter_FollowsUndoAndRedo()
    {
        var (vm, file) = await OpenSelectedAsync("a.mbch", ClassText);
        SetField(vm, "maxhealth", "120");
        vm.ChangedOnlyFilter = true;
        Assert.Single(vm.Rows);

        Assert.True(vm.Undo());
        Assert.Empty(vm.Rows);
        Assert.True(vm.Redo());
        Assert.True(file.HasPendingEdits);
        Assert.Single(vm.Rows);
    }
}
