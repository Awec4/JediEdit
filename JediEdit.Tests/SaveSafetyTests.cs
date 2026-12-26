using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Edits must reach the disk completely, or the user must be told why not.</summary>
public sealed class SaveSafetyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "jediedit-tests", Guid.NewGuid().ToString("N"));

    public SaveSafetyTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Write(string name, string text, Encoding? encoding = null)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, (encoding ?? Encoding.UTF8).GetBytes(text));
        return path;
    }

    private static GameFile FileOf(byte[] bytes) => new(bytes, "a.mbch", null, "a.mbch", 0);

    private sealed record Session(MainViewModel Vm, GameFile File, List<string> Notices, List<string> Confirms);

    private static async Task<Session> Open(string path, bool confirm = true, string? saveTarget = null)
    {
        var notices = new List<string>();
        var confirms = new List<string>();
        var vm = new MainViewModel(TestPaths.RepoRoot, new AppSettings { AutoLoadLastProfile = false }, [], _ => true,
            confirm: (_, message) => { confirms.Add(message); return Task.FromResult(confirm); },
            settingsSaver: _ => true,
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, _, _) => Task.FromResult(saveTarget));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadLooseFiles(profile, [path]);
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        return new(vm, profile.Files.Single(), notices, confirms);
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
        Assert.NotEmpty(FileComparison.CompareOriginal(file).Changes);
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
        await Overwrite(session.Vm);
        Assert.False(session.File.HasPendingEdits);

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
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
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
        Assert.True(session.File.HasPendingEdits);
    }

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
        Assert.NotEmpty(FileComparison.Create(entries[0], entries[1]).Changes);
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
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Delete))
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
}
