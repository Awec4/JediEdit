using JediEdit.Models.Fa;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class FormBuildConcurrencyTests : TempFolderTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectionOrRowRebuild_WaitsForPausedSelectionAndUsesCurrentDocument(bool rebuildRows)
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(
            WriteText("a.npc", "guard\r\n{\r\n\thealth\t100\r\n}\r\n"),
            WriteText("b.npc", "rider\r\n{\r\n\thealth\t150\r\n}\r\n"));
        var file = profile.Files.Single(f => f.FileName == "a.npc");
        var row = vm.Rows.Single(r => r.Entry.File == file);
        var pause = new PausedBuild(vm);

        var first = vm.TrySelectRowAsync(row);
        await pause.Entered.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        var queued = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool>? middle = null;
        Task last;
        try
        {
            if (!rebuildRows)
            {
                middle = vm.TrySelectRowAsync(vm.Rows.Single(r => r != row));
            }

            vm.FormBuildWaitForTests = wait => queued.TrySetResult(wait);
            last = rebuildRows ? vm.RebuildRowsAsync() : vm.TrySelectRowAsync(row);
            // Observe the actual semaphore wait, even when row creation is asynchronous.
            var wait = await queued.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
            Assert.False(wait.IsCompleted);
            file.ReplaceDocument(file.ParseText("guard\r\n{\r\n\thealth\t120\r\n}\r\n"));
            file.RevertToOriginal();
        }
        finally
        {
            pause.Release();
        }

        Assert.False(await first.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        if (middle != null) Assert.False(await middle.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        await last.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        if (last is Task<bool> selection) Assert.True(await selection);
        Assert.Equal(2, pause.Builds);
        var form = Assert.IsType<EntryFormViewModel>(vm.Form);
        Assert.Contains(form.TargetBlock, file.Document.Tokens);
        form.Field("health").Value = "175";
        form.Commit();
        Assert.Contains("health\t175", file.CurrentText);
        Assert.True(file.HasPendingEdits);
    }

    [Fact]
    public async Task FocusLossCommitDuringRowRebuild_RetriesWithoutSelectionChange()
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("a.npc", "guard\r\n{\r\n\thealth\t100\r\n}\r\n")).Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var previous = Assert.IsType<EntryFormViewModel>(vm.Form);
        var pause = new PausedBuild(vm);

        var rebuild = vm.RebuildRowsAsync();
        await pause.Entered.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        try
        {
            previous.Field("health").Value = "125";
            previous.Commit();
        }
        finally
        {
            pause.Release();
        }

        await rebuild.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal(2, pause.Builds);
        Assert.Equal("125", vm.Form!.Field("health").Value);
        Assert.Contains("health\t125", file.CurrentText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinkSourceChanges_RefreshQueuedSelectionOrInFlightRowRebuild(bool rebuildRows)
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(
            WriteText("linked_map.siege", "@T\r\n{\r\n\tUseTeam \"linked_team\"\r\n}\r\n"),
            WriteText("linked_team.mbtc", "name \"linked_team\"\r\nClasses\r\n{\r\n\tclass1 \"other\"\r\n}\r\n"),
            WriteText("hero.mbch", "ClassInfo\r\n{\r\n\tname \"hero\"\r\n}\r\n"));
        var team = profile.Files.Single(f => f.Extension == ".mbtc");
        var hero = vm.Rows.Single(r => r.Extension == ".mbch");
        if (rebuildRows) await vm.TrySelectRowAsync(hero);

        var pause = new PausedBuild(vm);

        Task first = rebuildRows ? vm.RebuildRowsAsync() :
            vm.TrySelectRowAsync(vm.Rows.Single(r => r.Extension == ".siege"));
        await pause.Entered.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Task last;
        try
        {
            last = rebuildRows ? first : vm.TrySelectRowAsync(hero);
            team.ReplaceDocument(team.ParseText(team.CurrentText.Replace("other", "hero")));
        }
        finally
        {
            pause.Release();
        }

        await Task.WhenAll(first, last).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal("linked_map", vm.Form!.UsedByMaps);
        Assert.Equal(2, pause.Builds);
    }

    [Fact]
    public async Task WorkerAndSynchronousConstructionAndFieldCommit_HoldTheSameDocumentLock()
    {
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("a.npc", "guard\r\n{\r\n\thealth\t100\r\n}\r\n")).Files.Single();
        int constructions = 0;
        vm.FormConstructionForTests = building =>
        {
            Assert.Same(file, building);
            Assert.True(file.DocumentLock.IsHeldByCurrentThread);
            constructions++;
        };

        Assert.True(await vm.TrySelectRowAsync(vm.Rows.Single()).WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.NotNull(vm.BuildForm(file));
        Assert.Equal(2, constructions);

        var form = Assert.IsType<EntryFormViewModel>(vm.Form);
        bool committed = false;
        form.Sections.First().Fields.Add(new CommitProbe(() =>
        {
            Assert.True(file.DocumentLock.IsHeldByCurrentThread);
            committed = true;
        }));
        form.Field("health").Value = "135";
        form.Commit();
        Assert.True(committed);
        Assert.Contains("health\t135", file.CurrentText);
    }

    private sealed class CommitProbe(Action check) : FieldViewModel(new FieldTemplate(), "", false, () => { })
    {
        public override string EditorKind => "text";

        public override bool Commit(FaDocument document, string? blockKey, EnumDataService enums, FaBlockToken? targetBlock)
        {
            check();
            return false;
        }
    }

    private sealed class PausedBuild
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _builds;

        public PausedBuild(MainViewModel vm)
        {
            vm.FormBuildHookForTests = async _ =>
            {
                if (Interlocked.Increment(ref _builds) != 1) return;
                _entered.SetResult();
                await _release.Task.WaitAsync(Timeout);
            };
        }

        public Task Entered => _entered.Task;
        public int Builds => _builds;
        public void Release() => _release.TrySetResult();
    }
}
