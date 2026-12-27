using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>Regression tests for the save-integrity findings B01-B04 (SAVE-01 to SAVE-04):
/// mixed saves validate like ordinary saves, ambiguous member names are refused, Save All
/// groups physical sources with the profile path comparer, and clean documents keep their
/// original bytes.</summary>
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
        await browser.LoadAsync(default);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        string target = Path.Combine(_dir, "output.pk3");
        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, default));
        Assert.Contains("numBlades", refused.Message);
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(sab.HasPendingEdits);

        sab.ReplaceDocument(sab.ParseText(Saber1.Replace("numBlades 1", "numBlades 2")));
        await browser.SaveAsync(target, default);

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
        await browser.LoadAsync(default);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        string target = Path.Combine(_dir, "output.pk3");
        await browser.SaveAsync(target, default);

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
        await browser.LoadAsync(default);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "other.bin");
        browser.RenameOrMove("new.bin");

        string target = Path.Combine(_dir, "output.pk3");
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, default));
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(file.HasPendingEdits);

        allow = true;
        await browser.SaveAsync(target, default);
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
        await browser.LoadAsync(default);
        browser.Selected = browser.Rows.Single(r => r.GamePath == "draft.txt");
        if (duplicate) browser.Duplicate("final.sab");
        else browser.RenameOrMove("final.sab");

        string target = Path.Combine(_dir, "output.pk3");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => browser.SaveAsync(target, default));
        Assert.Contains("final.sab", error.Message);
        Assert.Contains("numBlades", error.Message);
        Assert.False(File.Exists(target));
        Assert.True(browser.HasChanges);
        Assert.True(file.HasPendingEdits);

        file.ReplaceDocument(file.ParseText(Saber1));
        await browser.SaveAsync(target, default);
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
        await browser.LoadAsync(default);
        for (int i = 0; i < 10; i++)
        {
            browser.Selected = browser.Rows.Single(r => r.GamePath == $"draft{i}.txt");
            browser.RenameOrMove($"final{i}.mbch");
        }

        string target = Path.Combine(_dir, "output.pk3");
        await Assert.ThrowsAsync<InvalidOperationException>(() => browser.SaveAsync(target, default));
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
}
