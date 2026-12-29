using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>AUD-03: pk3 saves report uncompressed progress and honor cancellation
/// until the finished file is moved into place.</summary>
public sealed class Pk3SaveProgressTests : TempFolderTests
{
    private sealed class Collector(Action<ArchiveProgress>? onReport = null) : IProgress<ArchiveProgress>
    {
        private readonly List<ArchiveProgress> _reports = [];
        public IReadOnlyList<ArchiveProgress> Reports
        {
            get { lock (_reports) return _reports.ToArray(); }
        }

        public void Report(ArchiveProgress value)
        {
            lock (_reports) _reports.Add(value);
            onReport?.Invoke(value);
        }
    }

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var stream = zip.CreateEntry(entry.Path).Open();
            stream.Write(entry.Data);
        }

        return path;
    }

    private static byte[] Blob(int length)
    {
        var data = new byte[length];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)(i * 31 + i / 251);
        return data;
    }

    private static byte[] ReadMember(string pk3, string entryName)
    {
        using var archive = ZipFile.OpenRead(pk3);
        using var stream = archive.GetEntry(entryName)!.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private (string Source, GameFile Editable) LoadEdited(string pk3)
    {
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3);
        var editable = profile.Files.Single(f => f.EntryPath == "one.mbch");
        editable.ReplaceDocument(editable.ParseText("name edited\n"));
        return (pk3, editable);
    }

    [Fact]
    public void ProgressCountsUncompressedBytesAndCompletes()
    {
        byte[] blob = Blob(300_000);
        string source = Pack("a.pk3", ("blob.bin", blob), ("one.mbch", Encoding.UTF8.GetBytes(ClassText("one"))));
        var (_, editable) = LoadEdited(source);
        var collector = new Collector();
        string target = Path.Combine(_dir, "out.pk3");

        SaveService.PrepareNewPk3(source, target, [editable], confirmedStamp: null,
            TestContext.Current.CancellationToken, collector)();

        long total = blob.Length + "name edited\n".Length;
        Assert.True(collector.Reports.Count > 2);
        Assert.Equal(0, collector.Reports[0].BytesDone);
        Assert.All(collector.Reports, r => Assert.Equal(total, r.BytesTotal));
        Assert.True(collector.Reports.Zip(collector.Reports.Skip(1)).All(p => p.Second.BytesDone >= p.First.BytesDone));
        Assert.Equal(total, collector.Reports[^1].BytesDone);
        Assert.Equal(blob, ReadMember(target, "blob.bin"));
        Assert.Equal("name edited\n", Encoding.UTF8.GetString(ReadMember(target, "one.mbch")));
    }

    [Fact]
    public void CancelAtStartLeavesNothingBehindAndRetrySaves()
    {
        string source = Pack("a.pk3", ("blob.bin", Blob(50_000)), ("one.mbch", Encoding.UTF8.GetBytes(ClassText("one"))));
        var (_, editable) = LoadEdited(source);
        string target = Path.Combine(_dir, "out.pk3");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            SaveService.PrepareNewPk3(source, target, [editable], null, canceled.Token, null)());
        Assert.False(File.Exists(target));
        Assert.Equal([source], Directory.GetFiles(_dir));
        Assert.True(editable.HasPendingEdits);

        SaveService.PrepareNewPk3(source, target, [editable], null,
            TestContext.Current.CancellationToken, null)();
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void CancelDuringLargeMemberDiscardsTempAndRetrySaves()
    {
        byte[] blob = Blob(500_000);
        string source = Pack("a.pk3", ("blob.bin", blob), ("one.mbch", Encoding.UTF8.GetBytes(ClassText("one"))));
        var (_, editable) = LoadEdited(source);
        string target = Path.Combine(_dir, "out.pk3");
        using var cts = new CancellationTokenSource();
        var collector = new Collector(p => { if (p.BytesDone > 0) cts.Cancel(); });

        Assert.Throws<OperationCanceledException>(() =>
            SaveService.PrepareNewPk3(source, target, [editable], null, cts.Token, collector)());
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp", SearchOption.AllDirectories));
        Assert.True(editable.HasPendingEdits);
        Assert.Equal([source], Directory.GetFiles(_dir));

        var retry = new Collector();
        SaveService.PrepareNewPk3(source, target, [editable], null,
            TestContext.Current.CancellationToken, retry)();
        Assert.Equal(blob, ReadMember(target, "blob.bin"));
        Assert.Equal(retry.Reports[^1].BytesTotal, retry.Reports[^1].BytesDone);
    }

    [Fact]
    public void CancelNearEndStillDiscardsTheFinishedTempArchive()
    {
        string source = Pack("a.pk3", ("one.mbch", Encoding.UTF8.GetBytes(ClassText("one"))), ("blob.bin", Blob(200_000)));
        var (_, editable) = LoadEdited(source);
        string target = Path.Combine(_dir, "out.pk3");
        using var cts = new CancellationTokenSource();
        var collector = new Collector(p => { if (p.BytesDone >= p.BytesTotal && p.BytesTotal > 0) cts.Cancel(); });

        Assert.Throws<OperationCanceledException>(() =>
            SaveService.PrepareNewPk3(source, target, [editable], null, cts.Token, collector)());
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp", SearchOption.AllDirectories));
        Assert.True(editable.HasPendingEdits);

        SaveService.PrepareNewPk3(source, target, [editable], null,
            TestContext.Current.CancellationToken, null)();
        Assert.True(File.Exists(target));
        Assert.Equal("name edited\n", Encoding.UTF8.GetString(ReadMember(target, "one.mbch")));
    }

    [Fact]
    public async Task AssetSaveCancelKeepsStagedChangesAndRetrySaves()
    {
        byte[] blob = Blob(200_000);
        string source = Pack("a.pk3", ("blob.bin", blob), ("notes.txt", "old\n"u8.ToArray()));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, source);
        string replacement = Path.Combine(_dir, "replacement.bin");
        File.WriteAllBytes(replacement, Blob(150_000));

        var browser = new AssetBrowserViewModel(profile);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        var row = browser.Rows.Single(r => r.GamePath == "blob.bin");
        browser.Selected = row;
        await browser.ReplaceAsync(replacement, TestContext.Current.CancellationToken);
        Assert.True(browser.HasChanges);

        string target = Path.Combine(_dir, "out.pk3");
        using var cts = new CancellationTokenSource();
        var collector = new Collector(p => { if (p.BytesDone > 0) cts.Cancel(); });
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => browser.SaveAsync(target, cts.Token, collector));
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp", SearchOption.AllDirectories));
        Assert.True(browser.HasChanges);
        Assert.NotNull(row.Change);

        var retry = new Collector();
        await browser.SaveAsync(target, TestContext.Current.CancellationToken, retry);
        Assert.False(browser.HasChanges);
        Assert.Equal(File.ReadAllBytes(replacement), ReadMember(target, "blob.bin"));
        Assert.Equal(retry.Reports[^1].BytesTotal, retry.Reports[^1].BytesDone);
        Assert.True(retry.Reports.Count > 2);
    }

    private static string ClassText(string name) => $"ClassInfo\n{{\n\tname \"{name}\"\n}}\n";

    private sealed record Session(MainViewModel Vm, GameFile File, List<string> Notices, string Target);

    private async Task<Session> OpenSavingVm(string pk3, string target, CloseChoice closeChoice = CloseChoice.Save)
    {
        var notices = new List<string>();
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false }, [], _ => true,
            confirm: (_, _) => Task.FromResult(true),
            settingsSaver: _ => true,
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(target),
            confirmClose: (_, _) => Task.FromResult(closeChoice));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3);
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.File.EntryPath == "one.mbch"));
        vm.ApplyEditorText(ClassText("edited"));
        return new(vm, vm.Rows.Single(r => r.Entry.File.EntryPath == "one.mbch").Entry.File, notices, target);
    }

    private static async Task Run(ReactiveUI.ReactiveCommand<ReactiveUI.Primitives.RxVoid, ReactiveUI.Primitives.RxVoid> command)
    {
        var done = new TaskCompletionSource();
        using var subscription = command.Execute().Subscribe(new Completion(done));
        await done.Task;
    }

    private sealed class Completion(TaskCompletionSource done) : IObserver<ReactiveUI.Primitives.RxVoid>
    {
        public void OnCompleted() => done.TrySetResult();
        public void OnError(Exception error) => done.TrySetException(error);
        public void OnNext(ReactiveUI.Primitives.RxVoid value) { }
    }

    [Fact]
    public async Task VmCancelDuringSaveKeepsEditsAndRetrySaves()
    {
        string source = Pack("a.pk3", ("blob.bin", Blob(200_000)), ("one.mbch", Encoding.UTF8.GetBytes(ClassText("one"))));
        string target = Path.Combine(_dir, "out.pk3");
        var session = await OpenSavingVm(source, target);
        session.Vm.SaveProgressForTests = p => { if (p.BytesDone > 0) session.Vm.CancelCurrentSave(); };

        await Run(session.Vm.SaveEntryCommand);

        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp", SearchOption.AllDirectories));
        Assert.True(session.File.HasPendingEdits);
        Assert.Contains("canceled", session.Vm.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(session.Notices);
        Assert.False(session.Vm.ShowSaveProgress);

        session.Vm.SaveProgressForTests = null;
        await Run(session.Vm.SaveEntryCommand);
        Assert.True(File.Exists(target));
        Assert.StartsWith("Saved", session.Vm.StatusText);
        Assert.Equal(ClassText("edited"), Encoding.UTF8.GetString(ReadMember(target, "one.mbch")));
    }

    [Fact]
    public async Task VmCancelDuringCloseSaveKeepsWindowOpenAndRetryCloses()
    {
        string source = Pack("a.pk3", ("blob.bin", Blob(200_000)), ("one.mbch", Encoding.UTF8.GetBytes(ClassText("one"))));
        string target = Path.Combine(_dir, "out.pk3");
        var session = await OpenSavingVm(source, target);
        session.Vm.SaveProgressForTests = p => { if (p.BytesDone > 0) session.Vm.CancelCurrentSave(); };

        Assert.False(await session.Vm.ConfirmCloseAsync());
        Assert.False(File.Exists(target));
        Assert.True(session.File.HasPendingEdits);
        Assert.Contains("canceled", session.Vm.StatusText, StringComparison.OrdinalIgnoreCase);

        session.Vm.SaveProgressForTests = null;
        Assert.True(await session.Vm.ConfirmCloseAsync());
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void OverlappingSaves_KeepTheirOwnProgressAndCancellation()
    {
        var vm = TestApp.CreateViewModel();
        var first = vm.BeginArchiveSave();
        first.Report(new ArchiveProgress(25, 100));
        var firstToken = first.Token;
        var second = vm.BeginArchiveSave();
        var secondToken = second.Token;

        Assert.False(firstToken.IsCancellationRequested);
        Assert.Equal(0, vm.SaveProgressPercent);
        second.Report(new ArchiveProgress(50, 100));
        first.Report(new ArchiveProgress(100, 100));
        Assert.Equal(50, vm.SaveProgressPercent);

        vm.EndArchiveSave(first, canceled: false);
        Assert.True(vm.ShowSaveProgress);
        Assert.True(vm.CanCancelSave);
        vm.CancelCurrentSave();
        Assert.True(secondToken.IsCancellationRequested);
        Assert.False(firstToken.IsCancellationRequested);
        vm.EndArchiveSave(second, canceled: true);
        Assert.False(vm.ShowSaveProgress);
        Assert.False(vm.CanCancelSave);
    }
}
