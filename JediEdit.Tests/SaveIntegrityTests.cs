using System.IO.Compression;
using System.Text;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Regression tests for the save-integrity findings B01-B08 (SAVE-01 to SAVE-08):
/// mixed saves validate like ordinary saves, ambiguous member names are refused, Save All
/// groups physical sources with the profile path comparer, clean documents keep their
/// original bytes, external changes are detected before publication, a warning never hides
/// a worse error, byte-unit length limits count encoded bytes, and explicit empty archive
/// directories survive a save.</summary>
public sealed class SaveIntegrityTests : TempFolderTests
{
    private readonly GameProfile _profile = new(new ProfileSettings());

    private string Pack(string name, params (string Path, byte[] Data)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var output = zip.CreateEntry(entry.Path).Open();
            output.Write(entry.Data);
        }

        return path;
    }

    private static byte[] Read(ZipArchive archive, string name)
    {
        using var bytes = new MemoryStream();
        foreach (var entry in archive.Entries.Where(e => e.FullName.Equals(name, StringComparison.Ordinal)))
        {
            using var stream = entry.Open();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }

        throw new InvalidOperationException($"Entry not found: {name}");
    }

    private static int CountEntries(ZipArchive archive, string name) =>
        archive.Entries.Count(e => e.FullName.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ---- SAVE-01: mixed saves run the same validation as ordinary Save ----

    private const string Saber1 = "test\n{\n\tsaberModel hilt.glm\n\tnumBlades 1\n}\n";
    private const string Saber9 = "test\n{\n\tsaberModel hilt.glm\n\tnumBlades 9\n}\n";

    [Fact]
    public async Task MixedSave_RefusesLoadBlockingTextEdit_AndRetainsStagedRenameAndDirtyText()
    {
        string source = Pack("mixed.pk3", ("x.sab", Saber1u8()), ("other.bin", [1, 2, 3]));
        byte[] sourceBytes = File.ReadAllBytes(source);
        var sab = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        sab.ReplaceDocument(sab.ParseText(Saber9));

        var templates = TestApp.Templates();
        Assert.Contains(LoadErrorCheck.Find(sab.Document, templates.FindForFile("x.sab")!),
            issue => issue.Field.Contains("numBlades"));

        var browser = new AssetBrowserViewModel(_profile, templates: templates);
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        string target = Path.Combine(_dir, "output.pk3");
        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.Contains("numBlades", refused.Message);
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(sab.HasPendingEdits);

        sab.ReplaceDocument(sab.ParseText(Saber1.Replace("numBlades 1", "numBlades 2")));
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);

        Assert.False(browser.HasChanges);
        Assert.True(sab.HasPendingEdits, "writing a copy leaves the editor document dirty");
        Assert.Equal(sourceBytes, File.ReadAllBytes(source));
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(new byte[] { 1, 2, 3 }, Read(archive, "new.bin"));
        Assert.Null(archive.Entries.SingleOrDefault(e => e.FullName == "other.bin"));
        Assert.Contains("numBlades 2", Encoding.UTF8.GetString(Read(archive, "x.sab")));
    }

    [Fact]
    public async Task MixedSave_CopiesCleanBrokenMemberVerbatim()
    {
        // A clean member that was already broken on disk is not a pending editor
        // document: the mixed save copies its bytes without validating it.
        string source = Pack("mixed.pk3", ("x.sab", Saber9u8()), ("other.bin", [7]));
        var sab = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        Assert.False(sab.HasPendingEdits);

        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);

        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(Saber9u8(), Read(archive, "x.sab"));
        Assert.Equal(new byte[] { 7 }, Read(archive, "new.bin"));
    }

    [Fact]
    public async Task MixedSave_OrdinaryError_RequiresExplicitOverride()
    {
        const string text = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string source = Pack("mixed.pk3", ("a.mbch", Encoding.UTF8.GetBytes(text)), ("other.bin", [1]));
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        file.ReplaceDocument(file.ParseText(text.Replace("}", "\tmaxhealth abc\n}")));

        var templates = TestApp.Templates();
        var enums = TestApp.Enums();
        int CountErrors(GameFile f) => templates.FindForFile(f.EntryPath) is { } template
            ? FileDiagnosticsService.Scan(f.Document, template, enums)
                .Count(i => i.Severity == DiagnosticSeverity.Error)
            : 0;
        Assert.True(CountErrors(file) > 0);

        bool allow = false;
        var browser = new AssetBrowserViewModel(_profile, templates: templates, countErrors: CountErrors,
            confirm: (_, _) => Task.FromResult(allow));
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        string target = Path.Combine(_dir, "output.pk3");
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(file.HasPendingEdits);

        allow = true;
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(target);
        Assert.Contains("maxhealth abc", Encoding.UTF8.GetString(Read(archive, "a.mbch")));
        Assert.Equal(new byte[] { 1 }, Read(archive, "new.bin"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedSave_ChecksSaberDestinationOfDirtyText(bool duplicate)
    {
        string source = Pack("mixed.pk3", ("draft.txt", Saber1u8()));
        var file = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        file.ReplaceDocument(file.ParseText(Saber9));
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "draft.txt");
        if (duplicate) browser.Duplicate("final.sab");
        else browser.RenameOrMove("final.sab");

        string target = Path.Combine(_dir, "output.pk3");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.Contains("final.sab", error.Message);
        Assert.Contains("numBlades", error.Message);
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(file.HasPendingEdits);

        file.ReplaceDocument(file.ParseText(Saber1));
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(Saber1u8(), Read(archive, "final.sab"));
        Assert.Equal(duplicate, archive.GetEntry("draft.txt") != null);
    }

    [Fact]
    public async Task MixedSave_ConfirmsErrorsForRenamedFilesAndLimitsSummary()
    {
        string source = Pack("mixed.pk3", Enumerable.Range(0, 10)
            .Select(i => ($"draft{i}.txt", "draft"u8.ToArray())).ToArray());
        new FileService().LoadPk3(_profile, source);
        string? message = null;
        var vm = TestApp.CreateViewModel(confirm: (_, text) =>
        {
            message = text;
            return Task.FromResult(false);
        });
        vm.SetActiveProfile(_profile);
        foreach (var file in _profile.Files)
            file.ReplaceDocument(file.ParseText("ClassInfo\n{\n\tname a\n\tmaxhealth abc\n}\n"));
        var browser = vm.CreateAssetBrowser();
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        for (int i = 0; i < 10; i++)
        {
            browser.Selected = browser.Rows.Single(r => r.GamePath == $"draft{i}.txt");
            browser.RenameOrMove($"final{i}.mbch");
        }

        string target = Path.Combine(_dir, "output.pk3");
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.NotNull(message);
        Assert.Equal(8, message.Split('\n').Count(line => line.Contains(".mbch:")));
        Assert.Contains("...and 2 more.", message);
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
    }

    private static byte[] Saber1u8() => Encoding.UTF8.GetBytes(Saber1);
    private static byte[] Saber9u8() => Encoding.UTF8.GetBytes(Saber9);

    // ---- SAVE-02: one text edit never replaces multiple members ----

    [Fact]
    public void OneEditToCaseDuplicateMember_IsRefusedAndLeavesSourceIntact()
    {
        string source = Pack("dup.pk3", ("A.txt", "first"u8.ToArray()), ("a.txt", "second"u8.ToArray()));
        byte[] original = File.ReadAllBytes(source);
        var files = new FileService().LoadPk3(_profile, source).TextFiles;
        var first = files.Single(f => f.EntryPath == "A.txt");
        first.ReplaceDocument(first.ParseText("edited"));

        string target = Path.Combine(_dir, "out.pk3");
        var refused = Assert.Throws<InvalidDataException>(
            () => new SaveService().SaveToNewPk3(source, target, [first]));

        Assert.Contains("duplicate", refused.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
        Assert.Equal(original, File.ReadAllBytes(source));
        Assert.True(first.HasPendingEdits);
    }

    [Fact]
    public void OneEditToExactDuplicateMember_IsRefused()
    {
        string source = Pack("dup.pk3", ("a.txt", "first"u8.ToArray()), ("a.txt", "second"u8.ToArray()));
        var files = new FileService().LoadPk3(_profile, source).TextFiles;
        Assert.Equal(2, files.Count);
        files[0].ReplaceDocument(files[0].ParseText("edited"));

        string target = Path.Combine(_dir, "out.pk3");
        Assert.Throws<InvalidDataException>(() => new SaveService().SaveToNewPk3(source, target, [files[0]]));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void TwoEditsToCaseDuplicateMembers_AreRefused()
    {
        string source = Pack("dup.pk3", ("A.txt", "first"u8.ToArray()), ("a.txt", "second"u8.ToArray()));
        var files = new FileService().LoadPk3(_profile, source).TextFiles;
        foreach (var file in files) file.ReplaceDocument(file.ParseText("edited " + file.EntryPath));

        string target = Path.Combine(_dir, "out.pk3");
        var refused = Assert.Throws<InvalidOperationException>(
            () => new SaveService().SaveToNewPk3(source, target, files));

        Assert.Contains("overlapping", refused.Message);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void SlashNormalizedDuplicateInputs_AreRefused()
    {
        string source = Pack("slash.pk3", ("dir/a.txt", "first"u8.ToArray()));
        var one = new GameFile("first"u8.ToArray(), "dir/a.txt", source, null, 0);
        var two = new GameFile("second"u8.ToArray(), @"dir\a.txt", source, null, 1);
        one.ReplaceDocument(one.ParseText("one"));
        two.ReplaceDocument(two.ParseText("two"));

        string target = Path.Combine(_dir, "out.pk3");
        Assert.Throws<InvalidOperationException>(
            () => new SaveService().SaveToNewPk3(source, target, [one, two]));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void CleanDuplicatesBesideUnrelatedEdit_ArePreservedByteForByte()
    {
        string source = Pack("dup.pk3", ("A.txt", "first\r\n"u8.ToArray()),
            ("a.txt", "second\r\n"u8.ToArray()), ("other.txt", "old"u8.ToArray()));
        var files = new FileService().LoadPk3(_profile, source).TextFiles;
        var other = files.Single(f => f.EntryPath == "other.txt");
        other.ReplaceDocument(other.ParseText("new"));

        string target = Path.Combine(_dir, "out.pk3");
        new SaveService().SaveToNewPk3(source, target, [other]);

        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(2, CountEntries(archive, "a.txt"));
        Assert.Equal("first\r\n"u8.ToArray(),
            archive.Entries.Where(e => e.FullName == "A.txt").Select(e => ReadEntry(e)).Single());
        Assert.Equal("second\r\n"u8.ToArray(),
            archive.Entries.Where(e => e.FullName == "a.txt").Select(e => ReadEntry(e)).Single());
        Assert.Equal("new"u8.ToArray(), Read(archive, "other.txt"));
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var bytes = new MemoryStream();
        using var stream = entry.Open();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    // ---- SAVE-03: physical sources grouped with the profile path comparer ----

    [Fact]
    public void SaveRepresentatives_UsesProfilePathComparer_AndKeepsLooseSeparate()
    {
        GameFile Pk3(string path, string entry) => new("x"u8.ToArray(), entry, path, null, 0);
        var a1 = Pk3(@"Mods\A.pk3", "a.txt");
        var a2 = Pk3(@"Mods\A.pk3", "b.txt");
        var otherCase = Pk3(@"Mods\a.pk3", "a.txt");
        var loose1 = new GameFile("x"u8.ToArray(), "l1.txt", null, @"Mods\l1.txt", 0);
        var loose2 = new GameFile("x"u8.ToArray(), "l2.txt", null, @"Mods\l2.txt", 0);

        var representatives = SaveCoordinator.SaveRepresentatives([a1, a2, otherCase, loose1, loose2]);

        bool caseSensitive = !OperatingSystem.IsWindows();
        Assert.Equal(caseSensitive ? 4 : 3, representatives.Count);
        Assert.Contains(a1, representatives);
        Assert.DoesNotContain(a2, representatives);
        Assert.Equal(caseSensitive, representatives.Contains(otherCase));
        Assert.Contains(loose1, representatives);
        Assert.Contains(loose2, representatives);
    }

    [Fact]
    public async Task SaveOnClose_PromptsOncePerDistinctArchive_AndCancelKeepsWindowOpen()
    {
        string mods = Path.Combine(_dir, "Mods");
        Directory.CreateDirectory(mods);
        string pk3A = Path.Combine(mods, "A.pk3");
        string pk3B = Path.Combine(mods, "a.pk3");
        void PackOne(string path, string text)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            using var writer = new StreamWriter(zip.CreateEntry("x.txt").Open());
            writer.Write(text);
        }

        PackOne(pk3A, "from A\n");
        // Probe the test directory before creating a second archive. The profile
        // must also distinguish the paths for both sources to be loaded.
        bool distinct = !File.Exists(pk3B) && !ProfileSettings.PathComparer.Equals(pk3A, pk3B);
        if (distinct) PackOne(pk3B, "from b\n");

        var answers = new Queue<string?>();
        var picks = new List<string>();
        var vm = TestApp.CreateViewModel(
            confirm: (_, _) => Task.FromResult(true),
            notify: (_, _) => Task.CompletedTask,
            pickSaveTarget: (_, suggested, _) =>
            {
                picks.Add(suggested);
                return Task.FromResult(answers.Dequeue());
            },
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        var profile = new GameProfile(new ProfileSettings());
        var loader = new FileService();
        loader.LoadPk3(profile, pk3A);
        if (distinct) loader.LoadPk3(profile, pk3B);
        vm.SetActiveProfile(profile);
        foreach (var file in profile.Files)
            file.ReplaceDocument(file.ParseText(file.CurrentText.ToUpperInvariant()));

        string targetA = Path.Combine(_dir, "outA.pk3");
        string targetB = Path.Combine(_dir, "outB.pk3");
        if (distinct) answers.Enqueue(targetA);
        answers.Enqueue(null);

        Assert.False(await vm.ConfirmCloseAsync(), "canceling a save keeps the window open");
        string[] expected = distinct ? ["A_edited.pk3", "a_edited.pk3"] : ["A_edited.pk3"];
        Assert.Equal(expected, picks);
        Assert.Equal(distinct, File.Exists(targetA));
        Assert.False(File.Exists(targetB));

        string targetA2 = Path.Combine(_dir, "outA2.pk3");
        answers.Enqueue(targetA2);
        if (distinct) answers.Enqueue(targetB);
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(expected.Concat(expected), picks);

        using (var archive = ZipFile.OpenRead(targetA2))
            Assert.Equal("FROM A\n", Encoding.UTF8.GetString(Read(archive, "x.txt")));
        if (distinct)
        {
            using var archive = ZipFile.OpenRead(targetB);
            Assert.Equal("FROM B\n", Encoding.UTF8.GetString(Read(archive, "x.txt")));
        }
    }

    // ---- SAVE-04: clean documents keep original bytes; edits require lossless decoding ----

    [Theory]
    [InlineData("EFBBBF41FF42")] // UTF-8 BOM, invalid 0xFF
    [InlineData("FFFE410042")] // UTF-16LE BOM, odd trailing byte
    [InlineData("FEFF004100")] // UTF-16BE BOM, odd trailing byte
    public void CleanMalformedBomText_CopiesOriginalBytes(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        var file = new GameFile(bytes, "x.txt", null, Path.Combine(_dir, "x.txt"), 0);

        Assert.False(file.HasPendingEdits);
        Assert.Equal(bytes, file.ToBytes());
    }

    [Theory]
    [InlineData("EFBBBF41FF42")]
    [InlineData("FFFE410042")]
    [InlineData("FEFF004100")]
    public void EditedMalformedBomText_IsRefused(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        var file = new GameFile(bytes, "x.txt", null, Path.Combine(_dir, "x.txt"), 0);
        file.ReplaceDocument(file.ParseText(file.CurrentText + "edited\n"));

        var refused = Assert.Throws<UnsupportedCharacterException>(() => file.ToBytes());
        Assert.Contains("not valid", refused.Message);
        Assert.Contains("Export the original", refused.Message);
        Assert.NotNull(file.UnsupportedCharacter());
        Assert.Equal(bytes, file.RawBytes);
    }

    [Fact]
    public void UnrelatedFieldEditInMalformedFile_IsRefused()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "name a\n"u8, 0xFF, (byte)'\n'];
        var file = new GameFile(bytes, "x.mbch", null, Path.Combine(_dir, "x.mbch"), 0);
        file.ReplaceDocument(file.ParseText(file.CurrentText.Replace("name a", "name b")));

        Assert.Throws<UnsupportedCharacterException>(() => file.ToBytes());
        Assert.Equal(bytes, file.RawBytes);
    }

    [Fact]
    public void EditRestoringDecodedText_ReturnsOriginalBytes()
    {
        byte[] bytes = Convert.FromHexString("EFBBBF41FF42");
        var file = new GameFile(bytes, "x.txt", null, Path.Combine(_dir, "x.txt"), 0);
        file.ReplaceDocument(file.ParseText(file.CurrentText));

        Assert.True(file.HasPendingEdits);
        Assert.Equal(bytes, file.ToBytes());
    }

    [Fact]
    public void CleanMalformedMember_InNewPk3_KeepsOriginalBytes()
    {
        byte[] malformed = Convert.FromHexString("EFBBBF41FF42");
        string source = Pack("bad.pk3", ("x.txt", malformed), ("y.txt", "y"u8.ToArray()));
        var file = new FileService().LoadPk3(_profile, source).TextFiles
            .Single(f => f.EntryPath == "x.txt");
        Assert.False(file.HasPendingEdits);

        string target = Path.Combine(_dir, "out.pk3");
        new SaveService().SaveToNewPk3(source, target, [file]);

        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(malformed, Read(archive, "x.txt"));
    }

    [Fact]
    public void RealReplacementCharacter_SurvivesEdit()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("\uFEFFA\uFFFDB\n");
        var file = new GameFile(bytes, "x.txt", null, Path.Combine(_dir, "x.txt"), 0);
        file.ReplaceDocument(file.ParseText(file.CurrentText.Replace("B", "C")));

        Assert.Equal(Encoding.UTF8.GetBytes("\uFEFFA\uFFFDC\n"), file.ToBytes());
    }

    [Fact]
    public void Windows1252Accent_SurvivesEdit()
    {
        byte[] bytes = [99, 97, 102, 0xE9, 10]; // café\n in Windows-1252
        var file = new GameFile(bytes, "x.txt", null, Path.Combine(_dir, "x.txt"), 0);
        Assert.Equal("windows-1252", file.Encoding.WebName);

        file.ReplaceDocument(file.ParseText(file.CurrentText + "x\n"));

        Assert.Equal(new byte[] { 99, 97, 102, 0xE9, 10, 120, 10 }, file.ToBytes());
    }

    [Fact]
    public void ValidUtf16Bom_SurvivesEdit()
    {
        byte[] bytes = Encoding.Unicode.GetBytes("\uFEFFvalue old\n");
        var file = new GameFile(bytes, "x.txt", null, Path.Combine(_dir, "x.txt"), 0);
        file.ReplaceDocument(file.ParseText(file.CurrentText.Replace("old", "new")));

        Assert.Equal(Encoding.Unicode.GetBytes("\uFEFFvalue new\n"), file.ToBytes());
    }

    // ---- SAVE-08: explicit empty archive directories survive a save ----

    [Fact]
    public void SaveToNewPk3_PreservesExplicitEmptyAndNonemptyDirectories()
    {
        string source = Pack("dirs.pk3", ("a.txt", "old"u8.ToArray()), ("empty/", []),
            ("nonempty/", []), ("nonempty/b.txt", "keep\n"u8.ToArray()),
            // Malformed but seen: a directory entry carrying payload bytes keeps them.
            ("payload/", "data"u8.ToArray()));
        var file = new FileService().LoadPk3(_profile, source).TextFiles
            .Single(f => f.EntryPath == "a.txt");
        file.ReplaceDocument(file.ParseText("new"));

        string target = Path.Combine(_dir, "out.pk3");
        new SaveService().SaveToNewPk3(source, target, [file]);

        using var archive = ZipFile.OpenRead(target);
        var empty = Assert.Single(archive.Entries, e => e.FullName == "empty/");
        Assert.Equal(0, empty.Length);
        Assert.Contains(archive.Entries, e => e.FullName == "nonempty/");
        Assert.Equal("data"u8.ToArray(), Read(archive, "payload/"));
        Assert.Equal("keep\n"u8.ToArray(), Read(archive, "nonempty/b.txt"));
        Assert.Equal("new"u8.ToArray(), Read(archive, "a.txt"));
        Assert.Equal(2, archive.Entries.Count(e => !e.FullName.EndsWith('/')));
    }

    [Fact]
    public async Task MixedSave_PreservesExplicitEmptyDirectories()
    {
        string source = Pack("dirs.pk3", ("a.txt", "old"u8.ToArray()), ("empty/", []),
            ("dir/", []), ("dir/b.bin", [7]));
        new FileService().LoadPk3(_profile, source);
        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "a.txt");
        browser.RenameOrMove("c.txt");

        string target = Path.Combine(_dir, "out.pk3");
        await browser.SaveAsync(target, TestContext.Current.CancellationToken);

        using var archive = ZipFile.OpenRead(target);
        Assert.Contains(archive.Entries, e => e.FullName == "empty/");
        Assert.Contains(archive.Entries, e => e.FullName == "dir/");
        Assert.Equal(new byte[] { 7 }, Read(archive, "dir/b.bin"));
        Assert.Equal("old"u8.ToArray(), Read(archive, "c.txt"));
    }

    // ---- SAVE-06: a warning never hides a harder error ----

    [Fact]
    public void Homing_SuffixWarningNeverHidesRangeError()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("x.vwp")!;
        var field = MbchValidator.FindField(template, "homing")!;
        var enums = templates.Enums;

        var warningOnly = MbchValidator.ValidateValues("homing", "0.5f", field, enums, false);
        var warning = Assert.Single(warningOnly);
        Assert.False(warning.IsError);
        Assert.Contains("ignores the 'f'", warning.Message);
        Assert.False(MbchValidator.ValidateValue("homing", "0.5f", field, enums)!.IsError);

        var both = MbchValidator.ValidateValues("homing", "2f", field, enums, false);
        Assert.Equal(2, both.Count);
        Assert.Contains(both, i => !i.IsError && i.Message.Contains("ignores the 'f'"));
        Assert.Contains(both, i => i.IsError && i.Message.Contains("above maximum"));
        var selected = MbchValidator.ValidateValue("homing", "2f", field, enums);
        Assert.NotNull(selected);
        Assert.True(selected.IsError);
        Assert.Contains("above maximum", selected.Message);

        var plain = MbchValidator.ValidateValue("homing", "2", field, enums);
        Assert.NotNull(plain);
        Assert.True(plain.IsError);

        // Selection order is major, then error, then warning.
        var synthetic = new FieldTemplate { Field = "x", Type = "float", Min = 0, Max = 1, MaxLength = 3 };
        var major = MbchValidator.ValidateValue("x", "100f", synthetic, enums);
        Assert.NotNull(major);
        Assert.True(major.IsMajor);
    }

    [Fact]
    public async Task Homing_ErrorAgreesAcrossLiveFeedbackGridDiagnosticsAndSaveConfirmation()
    {
        const string text = "test_vwp\n{\n\tname test_vwp\n\thoming 0.5\n}\n";
        string path = WriteText("test.vwp", text);
        var profile = new GameProfile(new ProfileSettings());
        var file = new FileService().LoadLooseFiles(profile, [path]).Single();
        var templates = TestApp.Templates();
        var template = templates.FindForFile("test.vwp")!;

        // Live form feedback shows the range error, not the suffix warning.
        var form = TestApp.CreateForm(profile, file);
        var homing = form.Field("homing");
        homing.Value = "2f";
        form.Commit();
        Assert.Contains("above maximum", homing.Error);
        Assert.DoesNotContain("ignores the 'f'", homing.Error);

        // Diagnostics reports both issues.
        var diagnostics = FileDiagnosticsService.Scan(file.Document, template, templates.Enums)
            .Where(i => i.Key == "homing").ToList();
        Assert.Contains(diagnostics, i => i.Severity == DiagnosticSeverity.Warning &&
                                          i.Message.Contains("ignores the 'f'"));
        Assert.Contains(diagnostics, i => i.Severity == DiagnosticSeverity.Error &&
                                          i.Message.Contains("above maximum"));

        var confirms = new List<string>();
        var picks = new List<string>();
        string target = Path.Combine(_dir, "copy.vwp");
        var vm = TestApp.CreateViewModel(
            confirm: (_, message) => { confirms.Add(message); return Task.FromResult(false); },
            notify: (_, _) => Task.CompletedTask,
            pickSaveTarget: (_, suggested, _) => { picks.Add(suggested); return Task.FromResult<string?>(target); },
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);
        vm.RebuildRows();
        await vm.RowChecks;

        // The grid badge counts the error.
        Assert.Equal("1!", vm.Rows.Single().DiagnosticsBadge);

        // Save confirmation is asked because of the error; declining saves nothing.
        Assert.False(await vm.ConfirmCloseAsync());
        Assert.Contains("validation error", Assert.Single(confirms));
        Assert.Empty(picks);
        Assert.False(File.Exists(target));
        Assert.True(file.HasPendingEdits);

        // With only the suffix warning left, the grid shows a warning and saving proceeds.
        file.ReplaceDocument(file.ParseText(text.Replace("homing 0.5", "homing 0.5f")));
        vm.RebuildRows();
        await vm.RowChecks;
        Assert.Equal("!", vm.Rows.Single().DiagnosticsBadge);
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Single(confirms);
        Assert.Contains("homing 0.5f", File.ReadAllText(target));
    }

    // ---- SAVE-07: byte-unit length limits count encoded bytes ----

    private static string WeaponBlock(string weaponClass, bool quoted = false) =>
        "{\n\tweapontype\tWP_BLASTER\n\tweaponclass\t" + (quoted ? $"\"{weaponClass}\"" : weaponClass) + "\n}\n";

    [Fact]
    public void WeaponClassLength_CountsUtf8BytesNotUtf16Units()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var field = MbchValidator.FindField(template, "weaponclass")!;
        Assert.Equal("bytes", field.LengthUnit);
        const string e = "\u00e9"; // 1 UTF-16 unit, 2 UTF-8 bytes

        Assert.Empty(LoadErrorCheck.Find(FaParser.Parse(WeaponBlock(new string('a', 31))), template));
        var overflow = Assert.Single(LoadErrorCheck.Find(FaParser.Parse(WeaponBlock(new string('a', 32))), template));
        Assert.Contains("32 bytes", overflow.Message);
        Assert.Contains("32-byte allocation", overflow.Message);

        // "weapon_" + 12 accented letters: 19 UTF-16 units, exactly 31 UTF-8 bytes.
        string atLimit = "weapon_" + string.Concat(Enumerable.Repeat(e, 12));
        Assert.Equal(31, Encoding.UTF8.GetByteCount(atLimit));
        Assert.Empty(LoadErrorCheck.Find(FaParser.Parse(WeaponBlock(atLimit)), template));

        // One more: 20 UTF-16 units but 33 UTF-8 bytes, over the 31-byte field.
        string overLimit = "weapon_" + string.Concat(Enumerable.Repeat(e, 13));
        var issue = Assert.Single(LoadErrorCheck.Find(FaParser.Parse(WeaponBlock(overLimit)), template));
        Assert.Contains("33 bytes", issue.Message);
    }

    [Fact]
    public void WeaponClassLength_CountsQuotedSpacesAndSingleByteEncoding()
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var field = MbchValidator.FindField(template, "weaponclass")!;

        // Spaces inside quotes are part of the value the game copies into the buffer.
        string atLimit = "  " + new string('a', 27) + "  ";
        Assert.Empty(LoadErrorCheck.Find(FaParser.Parse(WeaponBlock(atLimit, quoted: true)), template));
        string overLimit = "  " + new string('a', 28) + "  ";
        Assert.Single(LoadErrorCheck.Find(FaParser.Parse(WeaponBlock(overLimit, quoted: true)), template));

        // The same text in a single-byte encoding occupies fewer bytes and fits.
        byte[] bytes = [.."{\n\tweapontype\tWP_BLASTER\n\tweaponclass\tweapon_"u8,
            ..Enumerable.Repeat((byte)0xE9, 13), .."\n}\n"u8];
        var file = new GameFile(bytes, "weapons.dat", null, Path.Combine(_dir, "weapons.dat"), 0);
        Assert.Equal("windows-1252", file.Encoding.WebName);
        Assert.Empty(LoadErrorCheck.Find(file.Document, template));
        Assert.Null(MbchValidator.LengthIssue("weaponclass", "weapon_" + string.Concat(Enumerable.Repeat("\u00e9", 13)),
            field, file.Encoding));
        var utf8 = MbchValidator.LengthIssue("weaponclass", "weapon_" + string.Concat(Enumerable.Repeat("\u00e9", 13)),
            field, Encoding.UTF8);
        Assert.NotNull(utf8);
        Assert.True(utf8.IsMajor);
        Assert.Contains("33 bytes", utf8.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WeaponClassLength_Utf16CountsCharactersAndWarnsAboutTheEncoding(bool bigEndian)
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: true);
        GameFile FileWith(int length) => new(
            [.. encoding.GetPreamble(), .. encoding.GetBytes(WeaponBlock(new string('a', length)))],
            "weapons.dat", null, Path.Combine(_dir, "weapons.dat"), 0);

        var fits = FileWith(31);
        Assert.Empty(LoadErrorCheck.Find(fits.Document, template));
        Assert.Contains("32 characters", Assert.Single(LoadErrorCheck.Find(FileWith(32).Document, template)).Message);

        var warning = Assert.Single(FileDiagnosticsService.Scan(fits.Document, template, templates.Enums),
            i => i.Message.Contains("UTF-16"));
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.DoesNotContain(
            FileDiagnosticsService.Scan(FaParser.Parse(WeaponBlock("weapon_a")), template, templates.Enums),
            i => i.Message.Contains("UTF-16"));
    }

    [Theory]
    [InlineData("WP_NONE", "")]
    [InlineData("WP_BLASTER", "\tweaponclass\tweapon_x\n")]
    public void WeaponClassLength_CountsQuotedValuesOfOnlySpaces(string type, string laterLine)
    {
        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        FaDocument Weapon(int spaces) => FaParser.Parse(
            $"{{\n\tweapontype\t{type}\n\tweaponclass\t\"{new string(' ', spaces)}\"\n{laterLine}}}\n");

        Assert.Empty(LoadErrorCheck.Find(Weapon(31), template));
        Assert.Contains("32 bytes", Assert.Single(LoadErrorCheck.Find(Weapon(32), template)).Message);

        // The form shows the same problem.
        var field = MbchValidator.FindField(template, "weaponclass")!;
        Assert.True(MbchValidator.ValidateValue("weaponclass", new string(' ', 32), field, templates.Enums)?.IsMajor);
    }

    // ---- SAVE-05: external changes are detected before publication ----

    private static void BumpMtime(string path) =>
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));

    [Fact]
    public void Pk3Save_RefusesEditWhoseMemberChangedOnDisk()
    {
        string source = Pack("ext.pk3", ("a.txt", "first"u8.ToArray()));
        var file = new FileService().LoadPk3(_profile, source).TextFiles.Single();
        file.ReplaceDocument(file.ParseText("edited"));
        File.Delete(source);
        Pack("ext.pk3", ("a.txt", "external"u8.ToArray()));
        BumpMtime(source);

        string target = Path.Combine(_dir, "out.pk3");
        var refused = Assert.Throws<InvalidDataException>(
            () => new SaveService().SaveToNewPk3(source, target, [file]));

        Assert.Contains("changed on disk", refused.Message);
        Assert.False(File.Exists(target));
        Assert.True(file.HasPendingEdits);
        using var archive = ZipFile.OpenRead(source);
        Assert.Equal("external"u8.ToArray(), Read(archive, "a.txt"));
    }

    [Fact]
    public void Pk3Save_ServiceCopiesUnrelatedExternalChangeAfterConfirmedBaseline()
    {
        // At the service level the confirmed baseline is captured at preparation, so an
        // unrelated external change already on disk is copied; the coordinator prompts
        // about it before reaching this point (tested below).
        string source = Pack("ext.pk3", ("a.txt", "first"u8.ToArray()), ("other.bin", [1]));
        var file = new FileService().LoadPk3(_profile, source).TextFiles
            .Single(f => f.EntryPath == "a.txt");
        file.ReplaceDocument(file.ParseText("edited"));
        File.Delete(source);
        Pack("ext.pk3", ("a.txt", "first"u8.ToArray()), ("other.bin", [9, 9]));
        BumpMtime(source);

        string target = Path.Combine(_dir, "out.pk3");
        new SaveService().SaveToNewPk3(source, target, [file]);

        using var archive = ZipFile.OpenRead(target);
        Assert.Equal("edited"u8.ToArray(), Read(archive, "a.txt"));
        Assert.Equal(new byte[] { 9, 9 }, Read(archive, "other.bin"));
    }

    [Fact]
    public async Task Pk3CloseSave_RefusesEditedMemberChangedOnDiskWithoutPickingATarget()
    {
        string source = Pack("ext.pk3", ("a.txt", "first\n"u8.ToArray()), ("other.bin", [1]));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, source);
        var file = profile.Files.Single(f => f.EntryPath == "a.txt");
        file.ReplaceDocument(file.ParseText("edited\n"));
        File.Delete(source);
        Pack("ext.pk3", ("a.txt", "external\n"u8.ToArray()), ("other.bin", [1]));
        BumpMtime(source);

        var notices = new List<string>();
        var picks = new List<string>();
        var vm = TestApp.CreateViewModel(
            confirm: (_, _) => Task.FromResult(true),
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, suggested, _) => { picks.Add(suggested); return Task.FromResult<string?>(Path.Combine(_dir, "out.pk3")); },
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);

        Assert.False(await vm.ConfirmCloseAsync(), "a refused save keeps the window open");
        Assert.Empty(picks);
        Assert.Contains("changed on disk", Assert.Single(notices));
        Assert.Contains("a.txt", Assert.Single(notices));
        Assert.True(file.HasPendingEdits);
        Assert.False(File.Exists(Path.Combine(_dir, "out.pk3")));
    }

    [Fact]
    public async Task Pk3CloseSave_UnrelatedExternalChangeNeedsExplicitAcceptanceThenRetries()
    {
        string source = Pack("ext.pk3", ("a.txt", "first\n"u8.ToArray()), ("other.bin", [1]));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, source);
        var file = profile.Files.Single(f => f.EntryPath == "a.txt");
        file.ReplaceDocument(file.ParseText("edited\n"));
        File.Delete(source);
        Pack("ext.pk3", ("a.txt", "first\n"u8.ToArray()), ("other.bin", [9, 9]));
        BumpMtime(source);

        var answers = new Queue<bool>([false, true]);
        var confirms = new List<string>();
        string target = Path.Combine(_dir, "out.pk3");
        var vm = TestApp.CreateViewModel(
            confirm: (_, message) => { confirms.Add(message); return Task.FromResult(answers.Dequeue()); },
            notify: (_, _) => Task.CompletedTask,
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(target),
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);

        Assert.False(await vm.ConfirmCloseAsync(), "declining the external change keeps the window open");
        Assert.Contains("changed on disk", Assert.Single(confirms));
        Assert.False(File.Exists(target));
        Assert.True(file.HasPendingEdits);

        Assert.True(await vm.ConfirmCloseAsync(), "accepting on retry saves");
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal("edited\n"u8.ToArray(), Read(archive, "a.txt"));
        Assert.Equal(new byte[] { 9, 9 }, Read(archive, "other.bin"));
    }

    [Fact]
    public async Task LooseOverwrite_ChangeMadeDuringConfirmationIsRefusedThenRetrySucceeds()
    {
        const string original = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = WriteText("a.mbch", original);
        var profile = new GameProfile(new ProfileSettings());
        var file = new FileService().LoadLooseFiles(profile, [path]).Single();
        file.ReplaceDocument(file.ParseText(original.Replace("\"a\"", "\"b\"")));

        bool mutate = true;
        var notices = new List<string>();
        var vm = TestApp.CreateViewModel(
            confirm: (_, _) =>
            {
                if (mutate) File.WriteAllText(path, "sneaky external change\n");
                mutate = false;
                return Task.FromResult(true);
            },
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(path),
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);

        Assert.False(await vm.ConfirmCloseAsync(), "a change during confirmation refuses the save");
        Assert.Contains("changed on disk after you confirmed", Assert.Single(notices));
        Assert.Equal("sneaky external change\n", File.ReadAllText(path));
        Assert.True(file.HasPendingEdits);

        Assert.True(await vm.ConfirmCloseAsync(), "retrying against the confirmed contents saves");
        Assert.Equal(original.Replace("\"a\"", "\"b\""), File.ReadAllText(path));
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public async Task MixedSave_RefusesWhenTheSourceArchiveChangedOnDisk()
    {
        string source = Pack("mixed.pk3", ("x.sab", Saber1u8()), ("other.bin", [1, 2, 3]));
        var sab = Assert.Single(new FileService().LoadPk3(_profile, source).TextFiles);
        sab.ReplaceDocument(sab.ParseText(Saber1.Replace("numBlades 1", "numBlades 2")));

        var browser = new AssetBrowserViewModel(_profile, templates: TestApp.Templates());
        await browser.LoadAsync(TestContext.Current.CancellationToken);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        File.Delete(source);
        Pack("mixed.pk3", ("x.sab", Saber1u8()), ("other.bin", [9]));
        BumpMtime(source);

        string target = Path.Combine(_dir, "output.pk3");
        var refused = await Assert.ThrowsAnyAsync<IOException>(() => browser.SaveAsync(target, TestContext.Current.CancellationToken));
        Assert.Contains("changed", refused.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(sab.HasPendingEdits);
    }

    /// <summary>A pk3 with a.txt, b.txt and other.bin whose b.txt is edited.</summary>
    private (string Source, GameProfile Profile, GameFile Clean, GameFile Edited) EditedPack()
    {
        string source = Pack("ext.pk3", ("a.txt", "first\n"u8.ToArray()), ("b.txt", "second\n"u8.ToArray()),
            ("other.bin", [1]));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, source);
        var edited = profile.Files.Single(f => f.EntryPath == "b.txt");
        edited.ReplaceDocument(edited.ParseText("edited\n"));
        return (source, profile, profile.Files.Single(f => f.EntryPath == "a.txt"), edited);
    }

    [Fact]
    public async Task Pk3CloseSave_RefusesUnrelatedChangeMadeWhileThePickerIsOpen()
    {
        var (source, profile, _, edited) = EditedPack();
        string target = Path.Combine(_dir, "out.pk3");
        var notices = new List<string>();
        var vm = TestApp.CreateViewModel(
            confirm: (_, _) => Task.FromResult(true),
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, _, _) =>
            {
                File.Delete(source);
                Pack("ext.pk3", ("a.txt", "first\n"u8.ToArray()), ("b.txt", "second\n"u8.ToArray()),
                    ("other.bin", [9, 9]));
                BumpMtime(source);
                return Task.FromResult<string?>(target);
            },
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);

        Assert.False(await vm.ConfirmCloseAsync());
        Assert.Contains("File changed", Assert.Single(notices));
        Assert.False(File.Exists(target));
        Assert.True(edited.HasPendingEdits);
    }

    [Fact]
    public async Task Pk3CloseSave_ReportsALockedSourceInADialog()
    {
        var (source, profile, _, edited) = EditedPack();
        var notices = new List<string>();
        var picks = new List<string>();
        var vm = TestApp.CreateViewModel(
            confirm: (_, _) => Task.FromResult(true),
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, suggested, _) => { picks.Add(suggested); return Task.FromResult<string?>(null); },
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);

        using (new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(await vm.ConfirmCloseAsync());
        }

        Assert.Contains("could not be read", Assert.Single(notices));
        Assert.Empty(picks);
        Assert.True(edited.HasPendingEdits);
    }

    [Fact]
    public async Task Pk3Save_UneditedSelectedFileChangedOnDiskIsCopiedAfterConfirmation()
    {
        var (source, profile, clean, _) = EditedPack();
        File.Delete(source);
        Pack("ext.pk3", ("a.txt", "external\n"u8.ToArray()), ("b.txt", "second\n"u8.ToArray()), ("other.bin", [1]));
        BumpMtime(source);

        string target = Path.Combine(_dir, "out.pk3");
        var confirms = new List<string>();
        var notices = new List<string>();
        var saves = new SaveCoordinator(
            TestApp.Templates(),
            (_, message) => { confirms.Add(message); return Task.FromResult(true); },
            (_, message) => { notices.Add(message); return Task.CompletedTask; },
            (_, _, _) => Task.FromResult<string?>(target),
            _ => 0,
            (work, _) => work(),
            () => Task.CompletedTask);

        Assert.NotNull(await saves.SaveAsync(clean, profile.Files));

        Assert.Empty(notices);
        Assert.Contains("changed on disk", Assert.Single(confirms));
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal("external\n"u8.ToArray(), Read(archive, "a.txt"));
        Assert.Equal("edited\n"u8.ToArray(), Read(archive, "b.txt"));
    }

    [Fact]
    public async Task LooseOverwrite_UnreadableFileCreatedAfterMissingWasConfirmedIsRefused()
    {
        const string original = "ClassInfo\n{\n\tname \"a\"\n}\n";
        string path = WriteText("a.mbch", original);
        var profile = new GameProfile(new ProfileSettings());
        var file = new FileService().LoadLooseFiles(profile, [path]).Single();
        file.ReplaceDocument(file.ParseText(original.Replace("\"a\"", "\"b\"")));
        File.Delete(path);

        FileStream? blocker = null;
        var notices = new List<string>();
        var vm = TestApp.CreateViewModel(
            confirm: (_, message) =>
            {
                Assert.Contains("no longer exists", message);
                blocker = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                blocker.Write("new"u8);
                blocker.Flush();
                return Task.FromResult(true);
            },
            notify: (_, message) => { notices.Add(message); return Task.CompletedTask; },
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(path),
            confirmClose: (_, _) => Task.FromResult(CloseChoice.Save));
        vm.SetActiveProfile(profile);

        try
        {
            Assert.False(await vm.ConfirmCloseAsync());
        }
        finally
        {
            blocker?.Dispose();
        }

        Assert.Contains("changed on disk after you confirmed", Assert.Single(notices));
        Assert.Equal("new", File.ReadAllText(path));
        Assert.True(file.HasPendingEdits);
    }
}
