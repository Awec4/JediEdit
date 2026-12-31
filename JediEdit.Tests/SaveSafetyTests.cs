using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Edits must reach the disk completely, or the user must be told why not.</summary>
public sealed class SaveSafetyTests : TempFolderTests
{
    /// <summary>Makes a file neither readable nor replaceable until disposed. An open handle does both
    /// on Windows. Elsewhere replacing a file only needs its folder, so that becomes read-only too.</summary>
    private sealed class FileLock : IDisposable
    {
        private readonly FileStream _handle;
        private readonly string _folder;
        private readonly UnixFileMode _mode;

        public FileLock(string path)
        {
            _handle = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            _folder = Path.GetDirectoryName(path)!;
            if (OperatingSystem.IsWindows()) return;
            _mode = File.GetUnixFileMode(_folder);
            File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        public void Dispose()
        {
            _handle.Dispose();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_folder, _mode);
        }
    }

    private string Write(string name, string text, Encoding? encoding = null)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, (encoding ?? Encoding.UTF8).GetBytes(text));
        return path;
    }

    private static GameFile FileOf(byte[] bytes) => new(bytes, "a.mbch", null, "a.mbch", 0);

    private sealed record Session(MainViewModel Vm, GameFile File, List<string> Notices, List<string> Confirms,
        List<string> Events);

    private static async Task<Session> Open(string path, bool confirm = true, string? saveTarget = null)
    {
        var notices = new List<string>();
        var confirms = new List<string>();
        var events = new List<string>();
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false }, [], _ => true,
            confirm: (_, message) => { confirms.Add(message); return Task.FromResult(confirm); },
            settingsSaver: _ => true,
            notify: (_, message) => { notices.Add(message); events.Add("notice"); return Task.CompletedTask; },
            pickSaveTarget: (title, suggested, _) =>
            {
                events.Add($"pick {title}: {suggested}");
                return Task.FromResult(saveTarget);
            });
        var profile = new GameProfile(new ProfileSettings());
        if (path.EndsWith(".pk3", StringComparison.Ordinal)) new FileService().LoadPk3(profile, path);
        else new FileService().LoadLooseFiles(profile, [path]);
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows[0]);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsBusy)) events.Add(vm.IsBusy ? "busy" : "idle");
        };
        return new(vm, vm.Rows[0].Entry.File, notices, confirms, events);
    }

    [Fact]
    public async Task SelectedFilesShareOneSnapshotAcrossPackageAndLooseExports()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(Write("one.efx", "// one\r\n"), Write("other.efx", "// skip\n"));
        var loose = profile.Files.Single(f => f.FileName == "one.efx");
        var archived = new GameFile("// two\n"u8.ToArray(), "effects/nested/two.efx", "source.pk3", null, 0);
        profile.AddFile(archived);
        archived.ReplaceDocument(archived.ParseText("// changed\n"));
        var plan = await vm.PreviewPackageAsync([(loose, vm.PackagePath(loose)), (archived, vm.PackagePath(archived))],
            false, TestContext.Current.CancellationToken);
        archived.ReplaceDocument(archived.ParseText("// later\n"));
        string target = Path.Combine(_dir, "selected.pk3");
        plan.Save(target, TestContext.Current.CancellationToken);
        using var zip = ZipFile.OpenRead(target);
        Assert.Equal(2, zip.Entries.Count);
        string folder = Path.Combine(_dir, "export");
        plan.SaveFolder(folder);
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            Assert.Equal(bytes.ToArray(), File.ReadAllBytes(Path.Combine(folder, entry.FullName)));
        }
        Assert.Equal("// changed\n", File.ReadAllText(Path.Combine(folder, archived.EntryPath)));
        Assert.True(archived.HasPendingEdits);
        Assert.Equal("// one\r\n", File.ReadAllText(loose.LoosePath!));
    }

    [Fact]
    public async Task LooseExportChecksEveryPathBeforeWriting()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(Write("a.efx", "// a"), Write("b.efx", "// b"));
        var a = profile.Files.Single(f => f.FileName == "a.efx");
        var b = profile.Files.Single(f => f.FileName == "b.efx");
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            vm.PreviewPackageAsync([(a, "effects/a.efx"), (a, "EFFECTS/a.efx")], false, token));
        var plan = await vm.PreviewPackageAsync([(a, "nested/a.efx"), (b, "b.efx")], false, token);
        Assert.Throws<IOException>(() => plan.SaveFolder(_dir));
        Assert.False(Directory.Exists(Path.Combine(_dir, "nested")));
        Assert.Equal("// b", File.ReadAllText(b.LoosePath!));
    }

    private static Task Overwrite(MainViewModel vm) => Run(vm.OverwriteLooseCommand);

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
    public void AddedAccent_IsOneByteInAnAsciiFile()
    {
        var file = FileOf("name x\n"u8.ToArray());
        file.ReplaceDocument(file.ParseText("name é\n"));
        Assert.Equal([.. "name "u8, 0xE9, (byte)'\n'], file.ToBytes());
    }

    [Theory]
    [InlineData("name x\n", "name y\nicon 日\n", "Line 2", "U+65E5")]
    [InlineData("name x\n", "name 😀\n", "Line 1", "U+1F600")]
    // Windows-1252 would otherwise quietly store a plain "a".
    [InlineData("name x\n", "name ā\n", "Line 1", "U+0101")]
    public void UnsupportedCharacter_IsNamedInsteadOfReplaced(string original, string edited, string line, string code)
    {
        var file = FileOf(Encoding.ASCII.GetBytes(original));
        file.ReplaceDocument(file.ParseText(edited));

        string message = Assert.Throws<UnsupportedCharacterException>(() => file.ToBytes()).Message;
        Assert.Contains(line, message);
        Assert.Contains(code, message);
        // Comparing runs on every edit, so it must still work.
        Assert.NotEmpty(FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken).Changes);
    }

    [Fact]
    public void EveryWindows1252Byte_SurvivesAnEdit()
    {
        byte[] bytes = [.. "// "u8, .. Enumerable.Range(0x80, 0x80).Select(i => (byte)i), (byte)'\n'];
        var file = FileOf(bytes);
        file.ReplaceDocument(file.ParseText(file.CurrentText + "name x\n"));
        Assert.Equal([.. bytes, .. "name x\n"u8], file.ToBytes());
    }

    [Fact]
    public async Task Overwrite_IsRefusedWhenACharacterWouldBeLost()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = Write("a.mbch", text);
        var session = await Open(path);
        session.Vm.ApplyEditorText(text.Replace("\"a\"", "\"日\""));

        await Overwrite(session.Vm);

        Assert.Contains("U+65E5", Assert.Single(session.Notices));
        Assert.Empty(session.Confirms);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.True(session.File.HasPendingEdits);
    }

    [Fact]
    public async Task Overwrite_StartsANewBaseline()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string saved = text.Replace("\"a\"", "\"b\"");
        string path = Write("a.mbch", text);
        var session = await Open(path);
        session.Vm.ApplyEditorText(saved);
        Assert.Equal("Unsaved changes", session.Vm.Form!.FileState);
        await Overwrite(session.Vm);
        Assert.False(session.File.HasPendingEdits);
        Assert.Equal("No unsaved changes", session.Vm.Form!.FileState);

        session.Vm.ApplyEditorText(text.Replace("\"a\"", "\"c\""));
        Assert.True(session.File.HasPendingEdits);
        session.File.RevertToOriginal();

        Assert.Equal(saved, session.File.CurrentText);
        Assert.Equal(File.ReadAllBytes(path), session.File.ToBytes());
        Assert.DoesNotContain("Another program", Assert.Single(session.Confirms));
    }

    [Fact]
    public async Task Overwrite_WarnsWhenAnotherProgramChangedTheFile()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = Write("a.mbch", text);
        var session = await Open(path);
        session.Vm.ApplyEditorText(text.Replace("\"a\"", "\"b\""));
        File.WriteAllText(path, text + "// added elsewhere\n");

        await Overwrite(session.Vm);

        Assert.Contains("Another program", Assert.Single(session.Confirms));
    }

    [Fact]
    public async Task Overwrite_WarnsWhenTheFileWasDeleted()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = Write("a.mbch", text);
        var session = await Open(path, confirm: false);
        session.Vm.ApplyEditorText(text.Replace("\"a\"", "\"b\""));
        File.Delete(path);

        await Overwrite(session.Vm);

        Assert.Contains("no longer exists", Assert.Single(session.Confirms));
        Assert.False(File.Exists(path));
        Assert.True(session.File.HasPendingEdits);
    }

    [Fact]
    public async Task Overwrite_OfALockedFile_WarnsAndThenReportsTheFailure()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = Write("a.mbch", text);
        var session = await Open(path);
        session.Vm.ApplyEditorText(text.Replace("\"a\"", "\"b\""));
        using (new FileLock(path))
        {
            await Overwrite(session.Vm);
        }

        Assert.Contains("could not be read", Assert.Single(session.Confirms));
        Assert.Single(session.Notices);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.True(session.File.HasPendingEdits);
        Assert.False(session.Vm.IsBusy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsCopyOverTheOriginal_BehavesLikeOverwrite(bool changedElsewhere)
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string saved = text.Replace("\"a\"", "\"b\"");
        string path = Write("a.mbch", text);
        var session = await Open(path, saveTarget: path);
        session.Vm.ApplyEditorText(saved);
        Assert.True(session.Vm.Rows.Single().IsModified);
        if (changedElsewhere) File.WriteAllText(path, text + "// added elsewhere\n");

        await Run(session.Vm.SaveEntryCommand);

        Assert.Equal(changedElsewhere, session.Confirms[^1].Contains("Another program"));
        Assert.Contains("verwrit", session.Confirms[^1]);
        Assert.Equal(saved, File.ReadAllText(path));
        Assert.False(session.File.HasPendingEdits);
        Assert.False(session.Vm.Rows.Single().IsModified);
        Assert.False(session.Vm.HasUnsavedChanges);
    }

    [Fact]
    public async Task SaveAsCopyElsewhere_KeepsTheEditPending()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = Write("a.mbch", text);
        string copy = Path.Combine(_dir, "copy.mbch");
        var session = await Open(path, saveTarget: copy);
        session.Vm.ApplyEditorText(text.Replace("\"a\"", "\"b\""));

        await Run(session.Vm.SaveEntryCommand);

        Assert.Equal(text, File.ReadAllText(path));
        Assert.Contains("\"b\"", File.ReadAllText(copy));
        Assert.Equal(_dir, session.Vm.ActiveProfileSettings!.LastExportFolder);
        Assert.True(session.File.HasPendingEdits);
        Assert.Equal("Unsaved changes", session.Vm.Form!.FileState);
    }

    private static string ClassText(string name) => $"ClassInfo\n{{\n\tname \"{name}\"\n}}\n";

    private string WritePk3(params string[] names)
    {
        string path = Path.Combine(_dir, "source.pk3");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (string name in names)
        {
            using var writer = new StreamWriter(zip.CreateEntry($"ext_data/mb2/character/{name}.mbch").Open());
            writer.Write(ClassText(name));
        }

        return path;
    }

    private static string ReadEntry(string pk3, string name)
    {
        using var zip = ZipFile.OpenRead(pk3);
        using var reader = new StreamReader(zip.GetEntry($"ext_data/mb2/character/{name}.mbch")!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public async Task MergeAddsAndReplacesReviewedFilesWithoutChangingTheBase()
    {
        string source = WritePk3("one", "two");
        using (var archive = ZipFile.Open(source, ZipArchiveMode.Update))
        {
            archive.CreateEntry("misc/");
            archive.CreateEntry("misc/");
            archive.CreateEntry("misc/old. /note.");
        }
        byte[] original = File.ReadAllBytes(source);
        var session = await Open(Write("one.mbch", ClassText("loose")));
        session.Vm.ApplyEditorText(ClassText("edited"));
        var other = new GameFile(Encoding.UTF8.GetBytes(ClassText("new")), "extra.mbch", null, "extra.mbch", 0);
        const string folder = "ext_data/mb2/character/";
        var bundle = await session.Vm.PreviewPackageAsync(
            [(session.File, folder + "ONE.mbch"), (other, folder + "extra.mbch")], false, TestContext.Current.CancellationToken);
        var merge = PackageMerge.Preview(source, bundle, TestContext.Current.CancellationToken);
        Assert.Equal(folder + "ONE.mbch", Assert.Single(merge.Replacements));
        string target = Path.Combine(_dir, "merged.pk3");
        Assert.True(await session.Vm.SaveFilesAsync(new(SaveMode.Merge, [session.File, other], bundle, target, merge)));
        Assert.Equal(original, File.ReadAllBytes(source));
        Assert.Equal(ClassText("edited"), ReadEntry(target, "one"));
        Assert.Equal(ClassText("two"), ReadEntry(target, "two"));
        Assert.Equal(ClassText("new"), ReadEntry(target, "extra"));
        using (var output = ZipFile.OpenRead(target))
        {
            Assert.Equal(2, output.Entries.Count(e => e.FullName == "misc/"));
            Assert.NotNull(output.GetEntry("misc/old. /note."));
        }
        Assert.True(session.File.HasPendingEdits);
        Assert.Equal(_dir, session.Vm.ActiveProfileSettings!.LastExportFolder);
        Assert.Throws<InvalidOperationException>(() => bundle.SaveMerged(merge, source, TestContext.Current.CancellationToken));
        Assert.Equal(original, File.ReadAllBytes(source));
    }

    [Fact]
    public async Task ExportPackageRemembersThePickedFolder()
    {
        var session = await Open(Write("one.mbch", ClassText("loose")), saveTarget: Path.Combine(_dir, "new.pk3"));
        var bundle = await session.Vm.PreviewPackageAsync(session.File, "one.mbch", false, TestContext.Current.CancellationToken);
        await session.Vm.ExportPackageAsync(bundle);
        Assert.Equal(_dir, session.Vm.ActiveProfileSettings!.LastExportFolder);
    }

    [Theory]
    [InlineData("one.mbch. ")]
    [InlineData("one.mbch/")]
    [InlineData("misc/..")]
    [InlineData("../junk")]
    public async Task MergeRejectsAliasesAndUnsafePaths(string name)
    {
        var session = await Open(Write("one.mbch", ClassText("loose")));
        var bundle = await session.Vm.PreviewPackageAsync(session.File, "one.mbch", false, TestContext.Current.CancellationToken);
        string source = WritePk3("other");
        using (var archive = ZipFile.Open(source, ZipArchiveMode.Update)) archive.CreateEntry(name);
        Assert.Throws<InvalidDataException>(() => PackageMerge.Preview(source, bundle, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MergeRejectsAmbiguousOrChangedBasesAndDiscardsTemporaryOutput()
    {
        var session = await Open(Write("one.mbch", ClassText("loose")));
        var bundle = await session.Vm.PreviewPackageAsync(session.File, "ext_data/mb2/character/one.mbch",
            false, TestContext.Current.CancellationToken);
        string source = WritePk3("one");
        var merge = PackageMerge.Preview(source, bundle, TestContext.Current.CancellationToken);
        using (var archive = ZipFile.Open(source, ZipArchiveMode.Update))
            archive.CreateEntry("EXT_DATA/mb2/character/ONE.mbch");
        string target = Path.Combine(_dir, "merged.pk3");
        Assert.Throws<IOException>(() => bundle.SaveMerged(merge, target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.Throws<InvalidDataException>(() => PackageMerge.Preview(source, bundle, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LooseCopyRefusesAFileCreatedAfterTheDestinationCheck()
    {
        var session = await Open(Write("one.mbch", ClassText("one")));
        string target = Write("copy.mbch", "keep");
        Assert.False(await session.Vm.SaveFilesAsync(new(SaveMode.Copy, [session.File], null, target)));
        Assert.Equal("keep", File.ReadAllText(target));
        Assert.Single(session.Notices);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task Pk3Save_WritesEveryEditedFileIntoANewArchive()
    {
        string pk3 = WritePk3("one", "two", "three");
        byte[] source = File.ReadAllBytes(pk3);
        string target = Path.Combine(_dir, "new.pk3");
        var session = await Open(pk3, saveTarget: target);
        foreach (string name in new[] { "one", "two" })
        {
            await session.Vm.TrySelectRowAsync(session.Vm.Rows.Single(r => r.Entry.File.FileName == name + ".mbch"));
            session.Vm.ApplyEditorText(ClassText(name + "_edited"));
        }

        await Run(session.Vm.SaveEntryCommand);

        Assert.Equal(["pick Save into new pk3: source_edited.pk3"], session.Events);
        Assert.Equal(ClassText("one_edited"), ReadEntry(target, "one"));
        Assert.Equal(ClassText("two_edited"), ReadEntry(target, "two"));
        Assert.Equal(ClassText("three"), ReadEntry(target, "three"));
        Assert.Equal(source, File.ReadAllBytes(pk3));
        Assert.Equal($"Saved new pk3: {target}", session.Vm.StatusText);
        Assert.Equal(2, session.Vm.Rows.Count(r => r.IsModified));
        Assert.Empty(session.Notices);
    }

    [Fact]
    public async Task FullArchiveOptionAppliesOnlySelectedEdits()
    {
        string target = Path.Combine(_dir, "selected.pk3");
        var session = await Open(WritePk3("one", "two"), saveTarget: target);
        var files = session.Vm.GridProfile!.Files;
        foreach (var file in files)
            file.ReplaceDocument(file.ParseText(ClassText("edited")));

        await session.Vm.SaveFilesAsync(new SaveRequest(SaveMode.Archive,
            [files.Single(f => f.FileName == "one.mbch")], null));

        Assert.Equal(ClassText("edited"), ReadEntry(target, "one"));
        Assert.Equal(ClassText("two"), ReadEntry(target, "two"));
        Assert.All(files, file => Assert.True(file.HasPendingEdits));
    }

    [Fact]
    public async Task Pk3Save_OntoAnExistingFile_ReportsTheFailure()
    {
        string pk3 = WritePk3("one");
        string target = Write("existing.pk3", "keep");
        var session = await Open(pk3, saveTarget: target);
        session.Vm.ApplyEditorText(ClassText("edited"));

        await Run(session.Vm.SaveEntryCommand);

        Assert.Single(session.Notices);
        Assert.Equal("keep", File.ReadAllText(target));
        Assert.DoesNotContain("Saved", session.Vm.StatusText);
        Assert.Null(session.Vm.ActiveProfileSettings!.LastExportFolder);
        Assert.True(session.File.HasPendingEdits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_CancelledInTheFilePicker_ChangesNothing(bool archive)
    {
        string path = archive ? WritePk3("one") : Write("one.mbch", ClassText("one"));
        byte[] source = File.ReadAllBytes(path);
        var session = await Open(path);
        session.Vm.ApplyEditorText(ClassText("edited"));
        string status = session.Vm.StatusText;

        await Run(session.Vm.SaveEntryCommand);

        Assert.StartsWith("pick ", Assert.Single(session.Events));
        Assert.Equal(source, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(_dir));
        Assert.Equal(status, session.Vm.StatusText);
        Assert.True(session.File.HasPendingEdits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_AsksBeforeWritingAFileWithErrors(bool saveAnyway)
    {
        string path = Write("a.mbch", ClassText("a"));
        string copy = Path.Combine(_dir, "copy.mbch");
        var session = await Open(path, confirm: saveAnyway, saveTarget: copy);
        session.Vm.ApplyEditorText("ClassInfo\n{\n\tname \"a\"\n\tmaxhealth abc\n}\n");
        Assert.Contains(session.Vm.DiagnosticIssues, i => i.Severity == DiagnosticSeverity.Error);

        await Run(session.Vm.SaveEntryCommand);

        Assert.Contains("1 validation error(s)", Assert.Single(session.Confirms));
        Assert.Equal(saveAnyway, File.Exists(copy));
        Assert.Equal(saveAnyway ? ["pick Save as copy: a_edited.mbch"] : [], session.Events);
        Assert.Empty(session.Notices);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Overwrite_StaysBusyUntilRowsOrFailureAreShown(bool locked)
    {
        string path = Write("a.mbch", ClassText("a"));
        var session = await Open(path);
        session.Vm.ApplyEditorText(ClassText("b"));
        session.Vm.RowsReplaced += () => session.Events.Add("rows");
        using (var hold = locked ? new FileLock(path) : null)
        {
            await Overwrite(session.Vm);
        }

        Assert.Equal(["busy", locked ? "notice" : "rows", "idle"], session.Events);
        Assert.Equal(!locked, session.Vm.StatusText == $"Overwritten: {path}");
    }

    [Fact]
    public async Task Pk3Save_AsksAboutErrorsInEveryFileItWrites()
    {
        string pk3 = WritePk3("bad", "good", "untouched");
        string target = Path.Combine(_dir, "new.pk3");
        var session = await Open(pk3, confirm: false, saveTarget: target);
        foreach (string name in new[] { "bad", "good" })
        {
            await session.Vm.TrySelectRowAsync(session.Vm.Rows.Single(r => r.Entry.File.FileName == name + ".mbch"));
            session.Vm.ApplyEditorText(ClassText(name).Replace("}", name == "bad" ? "\tmaxhealth abc\n}" : "\tmaxhealth 5\n}"));
        }

        Assert.DoesNotContain(session.Vm.DiagnosticIssues, i => i.Severity == DiagnosticSeverity.Error);
        await Run(session.Vm.SaveEntryCommand);

        string question = Assert.Single(session.Confirms);
        Assert.Contains("bad.mbch: 1", question);
        Assert.DoesNotContain("good.mbch", question);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task Save_AsksAboutErrorsInOtherBlocksOfTheFile()
    {
        const string block = "{\n\tweapontype\tWP_BLASTER\n\tweaponclass\tweapon_blaster\n\tfiretime\t100\n}\n";
        string path = Write("weapons.dat", block + block.Replace("BLASTER", "BOWCASTER").Replace("blaster", "bowcaster").Replace("100", "abc"));
        var session = await Open(path, confirm: false, saveTarget: Path.Combine(_dir, "copy.dat"));
        Assert.Equal(2, session.Vm.Rows.Count);
        Assert.DoesNotContain(session.Vm.DiagnosticIssues, i => i.Severity == DiagnosticSeverity.Error);

        await Run(session.Vm.SaveEntryCommand);

        Assert.Contains("1 validation error(s)", Assert.Single(session.Confirms));
    }

    [Theory]
    [InlineData("missing/copy.mbch")]
    [InlineData("folder")]
    public async Task SaveAsCopy_ReportsAFailureInADialog(string target)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "folder"));
        target = Path.Combine(_dir, target);
        var session = await Open(Write("a.mbch", ClassText("a")), saveTarget: target);

        await Run(session.Vm.SaveEntryCommand);

        Assert.Contains(target, Assert.Single(session.Notices));
        Assert.DoesNotContain("Saved", session.Vm.StatusText);
        Assert.Null(session.Vm.ActiveProfileSettings!.LastExportFolder);
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Pk3Save_ReportsDeniedAccessInADialog()
    {
        string pk3 = WritePk3("one");
        string target = Path.Combine(_dir, "new.pk3");
        var session = await Open(pk3, saveTarget: target);
        // Reading a folder as a file is denied on every platform.
        File.Delete(pk3);
        Directory.CreateDirectory(pk3);

        await Run(session.Vm.SaveEntryCommand);

        // The external-change check refuses before a target is picked, naming the source.
        Assert.Contains(pk3, Assert.Single(session.Notices));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_WritesInTheBackgroundWhatWasThereWhenItStarted(bool archive) => ProfileLoadingTests.OnUiThread(async () =>
    {
        string path = archive ? WritePk3("one") : Write("one.mbch", ClassText("one"));
        string target = Path.Combine(_dir, archive ? "new.pk3" : "copy.mbch");
        var session = await Open(path, saveTarget: target);
        session.Vm.ApplyEditorText(ClassText("edited"));

        var save = Run(session.Vm.SaveEntryCommand);
        Assert.False(save.IsCompleted);
        Assert.Contains("Saving", session.Vm.StatusText);
        session.Vm.ApplyEditorText(ClassText("later"));
        await save;

        Assert.Equal(ClassText("edited"), archive ? ReadEntry(target, "one") : File.ReadAllText(target));
        Assert.StartsWith("Saved", session.Vm.StatusText);
        Assert.Equal(ClassText("later"), session.File.CurrentText);
        // The panes stay enabled, so the editor keeps the keyboard focus.
        Assert.DoesNotContain("busy", session.Events);
    });

    [Theory]
    [InlineData("name x\rname 日\r", "Line 2")]
    [InlineData("name x\r\nname y\r\nname 日\r\n", "Line 3")]
    [InlineData("name x\r\r\nname y\nname 日", "Line 4")]
    public void UnsupportedCharacter_LineIsRightForEveryLineEnding(string text, string line)
    {
        var file = FileOf("name x\n"u8.ToArray());
        file.ReplaceDocument(file.ParseText(text));
        Assert.Contains(line + " ", Assert.Throws<UnsupportedCharacterException>(() => file.ToBytes()).Message);
    }

    [Theory]
    [InlineData("name 日\n", "name 本\n")]
    [InlineData("name ā\n", "name a\n")]
    [InlineData("name 日\n", "name ?\n")]
    public void UnsupportedCharacters_DoNotMakeDifferentFilesLookIdentical(string first, string second)
    {
        var profile = new GameProfile(new ProfileSettings());
        var files = new FileService().LoadLooseFiles(profile, [Write("a.txt", "name x\n"), Write("b.txt", "name y\n")]);
        files[0].ReplaceDocument(files[0].ParseText(first));
        files[1].ReplaceDocument(files[1].ParseText(second));
        var entries = files.Select(f => new GameEntry(f)).ToList();
        Assert.NotEmpty(FileComparison.Create(entries[0], entries[1], TestContext.Current.CancellationToken).Changes);
    }

    [Fact]
    public void SavingACopyOverTheOriginal_IsAnOverwrite()
    {
        string path = Write("a.mbch", "name x\n");
        var profile = new GameProfile(new ProfileSettings());
        var file = new FileService().LoadLooseFiles(profile, [path]).Single();
        file.ReplaceDocument(file.ParseText("name y\n"));
        var save = new SaveService();

        save.SaveLooseAsCopy(file, Path.Combine(_dir, "copy.mbch"));
        Assert.True(file.HasPendingEdits);

        save.SaveLooseAsCopy(file, path);
        Assert.False(file.HasPendingEdits);
        Assert.Equal(OriginalFileState.Unchanged, save.CheckOriginal(file));
    }

    [Fact]
    public void Pk3Save_FailsWhenTheSourceNoLongerHasTheEditedEntry()
    {
        string source = Path.Combine(_dir, "source.pk3");
        void Create(string entry)
        {
            using var zip = ZipFile.Open(source, ZipArchiveMode.Create);
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write("name x\n");
        }

        Create("ext_data/a.mbch");
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, source);
        var file = profile.Files.Single();
        file.ReplaceDocument(file.ParseText("name y\n"));
        File.Delete(source);
        Create("ext_data/b.mbch");

        string target = Path.Combine(_dir, "target.pk3");
        var error = Assert.Throws<InvalidDataException>(() => new SaveService().SaveToNewPk3(source, target, [file]));

        Assert.Contains("ext_data/a.mbch", error.Message);
        Assert.Equal([source], Directory.GetFiles(_dir));
    }

    [Fact]
    public void LockedLooseFile_DoesNotBlockTheOthers()
    {
        string first = Write("a.mbch", "name a\n");
        string locked = Write("b.mbch", "name b\n");
        string last = Write("c.mbch", "name c\n");
        using var hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
        var failures = new List<string>();

        var loaded = new FileService().LoadLooseFiles(new GameProfile(new ProfileSettings()), [first, locked, last], failures);

        Assert.Equal([first, last], loaded.Select(f => f.LoosePath));
        Assert.StartsWith("b.mbch: ", Assert.Single(failures));
    }

    [Fact]
    public void CorruptStore_IsKeptBeforeItIsReplaced()
    {
        string path = Write("profiles.json", "[ { \"Name\": \"mine\", ");

        Assert.Null(JsonStore.Load<List<ProfileSettings>>(path, out string? problem));
        Assert.Contains("profiles.json.bad", problem);
        Assert.True(JsonStore.Save(path, new List<ProfileSettings> { new() { Name = "new" } }));

        Assert.Equal("[ { \"Name\": \"mine\", ", File.ReadAllText(path + ".bad"));
        Assert.Equal("new", JsonStore.Load<List<ProfileSettings>>(path, out problem)!.Single().Name);
        Assert.Null(problem);
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }

    [Fact]
    public void StoreContainingOnlyNull_IsKeptBeforeItIsReplaced()
    {
        string path = Write("settings.json", "null");

        Assert.Null(JsonStore.Load<AppSettings>(path, out string? problem));
        Assert.Contains("settings.json.bad", problem);
        Assert.True(JsonStore.Save(path, new AppSettings()));

        Assert.Equal("null", File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void UnreadableStoreThatCannotBeCopied_IsNotOverwritten()
    {
        string path = Write("settings.json", "{}");
        // The file must stay replaceable, so that only the store itself protects it. Windows needs
        // FileShare.Delete for that. Elsewhere an exclusive handle blocks reading but not replacing.
        using (new FileStream(path, FileMode.Open, FileAccess.Read,
                   OperatingSystem.IsWindows() ? FileShare.Delete : FileShare.None))
        {
            Assert.Null(JsonStore.Load<AppSettings>(path, out string? problem));
            Assert.NotNull(problem);
            Assert.False(JsonStore.Save(path, new AppSettings()));
        }

        Assert.Equal("{}", File.ReadAllText(path));
        Assert.True(JsonStore.Save(path, new AppSettings()));
        Assert.Equal("{}", File.ReadAllText(path + ".bad"));
    }

    [Fact]
    public void MissingStore_IsNotAProblem()
    {
        Assert.Null(JsonStore.Load<AppSettings>(Path.Combine(_dir, "none.json"), out string? problem));
        Assert.Null(problem);
    }

    private MainViewModel ClosingViewModel(string sourcePk3, string[] loose, Func<string, string?> target,
        List<string> picks)
    {
        var vm = TestApp.CreateViewModel(confirm: (_, _) => Task.FromResult(true),
            notify: (_, _) => Task.CompletedTask,
            pickSaveTarget: (_, suggested, _) => { picks.Add(suggested); return Task.FromResult(target(suggested)); },
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        var profile = new GameProfile(new ProfileSettings());
        var files = new FileService();
        files.LoadPk3(profile, sourcePk3);
        files.LoadLooseFiles(profile, loose);
        vm.SetActiveProfile(profile);
        foreach (var file in profile.Files)
            file.ReplaceDocument(file.ParseText(file.CurrentText + "// edited\n"));
        return vm;
    }

    [Fact]
    public async Task SaveOnClose_SavesEachLooseFileAndEachPk3Once()
    {
        string pk3 = WritePk3("one.mbch", "two.mbch");
        string a = Write("a.mbch", ClassText("a"));
        string b = Write("b.mbch", ClassText("b"));
        var picks = new List<string>();
        var vm = ClosingViewModel(pk3, [a, b], suggested => suggested.StartsWith('a') ? a : Path.Combine(_dir, suggested), picks);

        Assert.True(await vm.ConfirmCloseAsync());

        Assert.Equal(["a_edited.mbch", "b_edited.mbch", "source_edited.pk3"], picks.Order(StringComparer.Ordinal));
        Assert.EndsWith("// edited\n", File.ReadAllText(a));
        Assert.Equal(ClassText("b"), File.ReadAllText(b));
        Assert.EndsWith("// edited\n", File.ReadAllText(Path.Combine(_dir, "b_edited.mbch")));
        using var zip = ZipFile.OpenRead(Path.Combine(_dir, "source_edited.pk3"));
        Assert.All(zip.Entries, entry =>
        {
            using var reader = new StreamReader(entry.Open());
            Assert.EndsWith("// edited\n", reader.ReadToEnd());
        });
    }

    [Fact]
    public async Task SaveOnClose_KeepsTheWindowOpenWhenASaveIsCanceled()
    {
        string pk3 = WritePk3("one.mbch");
        string a = Write("a.mbch", ClassText("a"));
        var vm = ClosingViewModel(pk3, [a], _ => null, []);

        Assert.False(await vm.ConfirmCloseAsync());

        Assert.True(vm.HasUnsavedChanges);
        Assert.True(vm.ChangedOnlyFilter);
    }

    [Fact]
    public async Task SaveOnClose_KeepsTheWindowOpenWhenAFileIsEditedMeanwhile()
    {
        string pk3 = WritePk3("one.mbch");
        string a = Write("a.mbch", ClassText("a"));
        MainViewModel? vm = null;
        GameFile? first = null;
        vm = ClosingViewModel(pk3, [a], suggested =>
        {
            // The second save's picker stands in for typing while the first one is written.
            if (suggested.StartsWith('a')) first!.ReplaceDocument(first.ParseText(first.CurrentText + "// later\n"));
            return Path.Combine(_dir, suggested);
        }, []);
        first = vm.Rows.Select(r => r.Entry.File).Single(f => f.SourcePk3Path != null);

        Assert.False(await vm.ConfirmCloseAsync());
        Assert.Contains("// later", first.CurrentText);
    }
}
