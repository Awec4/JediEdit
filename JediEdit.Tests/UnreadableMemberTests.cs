using JediEdit.Services.Preview;
using JediEdit.Rendering;
using JediEdit.Models.Fa;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using ModelContextProtocol;
using Xunit;

namespace JediEdit.Tests;

/// <summary>AUD-07: a text member that cannot be read becomes an unavailable
/// placeholder instead of losing the whole archive.</summary>
public sealed class UnreadableMemberTests : TempFolderTests
{
    private string Pack(string name, params (string Path, string Text)[] entries)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry.Path).Open());
            writer.Write(entry.Text);
        }

        return path;
    }

    private static byte[] ReadMember(string pk3, string entryName)
    {
        using var archive = ZipFile.OpenRead(pk3);
        using var stream = archive.GetEntry(entryName)!.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static void CorruptCrc(string pk3, string entryName)
    {
        byte[] data = File.ReadAllBytes(pk3);
        // Find this entry's central-directory record by its file name.
        ReadOnlySpan<byte> name = Encoding.UTF8.GetBytes(entryName);
        int at = 0;
        while (true)
        {
            int directory = data.AsSpan(at).IndexOf("PK\u0001\u0002"u8);
            Assert.True(directory >= 0, "central directory entry not found");
            directory += at;
            int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(directory + 28));
            if (data.AsSpan(directory + 46, length).SequenceEqual(name))
            {
                uint crc = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(directory + 16));
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(directory + 16), crc ^ 0xFF);
                break;
            }

            at = directory + 46 + length;
        }

        File.WriteAllBytes(pk3, data);
    }

    [Fact]
    public void OversizedMember_LoadsOthersItStillWinsAndReportsTheFailure()
    {
        string big = new string('b', 200);
        string low = Pack("a.pk3", ("ext_data/big.mbch", "name low\n"), ("notes.txt", "n\n"));
        string high = Pack("z.pk3", ("ext_data/big.mbch", big));
        var profile = new GameProfile(new ProfileSettings());
        var files = new FileService();
        files.LoadPk3(profile, low, 64, FileService.MaxArchiveTextBytes);
        var result = files.LoadPk3(profile, high, 64, FileService.MaxArchiveTextBytes);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("ext_data/big.mbch", failure);
        Assert.Contains("exceeds the 64 byte text limit", failure);

        var placeholder = Assert.Single(profile.Files, f => f.IsUnavailable);
        Assert.Equal(big.Length, placeholder.DeclaredSize);
        Assert.Equal("ext_data/big.mbch", placeholder.EntryPath);
        Assert.Contains("notes.txt", profile.Files.Select(f => f.EntryPath));

        var entries = profile.BuildEntries(TestApp.Templates()).ToList();
        var winner = entries.Single(e => e.IsDuplicateWinner);
        Assert.Same(placeholder, winner.File);
        Assert.Contains("text not loaded", winner.DuplicateSummary);
        var shadowed = entries.Single(e => e.IsShadowed);
        Assert.Equal(low, shadowed.File.SourcePk3Path);
        Assert.Contains("text not loaded", shadowed.DuplicateSummary);

        var row = EntryRowViewModel.Create(winner, TestApp.Templates(), TestApp.Enums());
        var issue = Assert.Single(row.StoredIssues);
        Assert.Equal(DiagnosticCodes.MemberNotLoaded, issue.Code);
        Assert.Equal(DiagnosticSeverity.Error, issue.Severity);
        Assert.Equal("1!", row.DiagnosticsBadge);
    }

    [Fact]
    public async Task UnavailableFileWithoutTemplate_StillShowsLoadFailure()
    {
        // .txt has no template to scan; the placeholder must still surface JE5014
        // in the grid badge, the profile diagnostics and the selected-file pane.
        Assert.Null(TestApp.Templates().FindForFile("notes.txt"));
        string pk3 = Pack("a.pk3", ("notes.txt", new string('n', 200)));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3, 64, FileService.MaxArchiveTextBytes);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);

        var row = vm.Rows.Single(r => r.Entry.File.EntryPath == "notes.txt");
        Assert.Equal("1!", row.DiagnosticsBadge);
        Assert.Equal(DiagnosticCodes.MemberNotLoaded, Assert.Single(row.StoredIssues).Code);
        Assert.Contains(vm.ProfileDiagnosticIssues,
            p => p.File.FileName == "notes.txt" && p.Issue.Code == DiagnosticCodes.MemberNotLoaded);

        await vm.TrySelectRowAsync(row);
        Assert.Equal(DiagnosticCodes.MemberNotLoaded, Assert.Single(vm.DiagnosticIssues).Code);
    }

    [Fact]
    public async Task UnavailableRow_HasNoFormAndRawIsNotEditable()
    {
        string path = WriteText("big.mbch", new string('b', 200));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadLooseFiles(profile, [path], new List<string>(), null, 64);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);

        var row = vm.Rows.Single(r => r.Entry.File.IsUnavailable);
        await vm.TrySelectRowAsync(row);

        Assert.Null(vm.Form);
        Assert.False(vm.IsRawEditable);
        Assert.Contains("Text not loaded", vm.EditorEmptyHint);
        vm.ApplyEditorText("name edited\n");
        Assert.False(row.Entry.File.HasPendingEdits);
    }

    [Fact]
    public async Task UnusedScanReportsUnavailableProfileMembers()
    {
        var token = TestContext.Current.CancellationToken;
        string pk3 = Pack("broken.pk3", ("bad.npc", "model gfx/free"), ("gfx/free.png", ""));
        CorruptCrc(pk3, "bad.npc");
        var profile = new GameProfile(new ProfileSettings());
        Assert.Single(new FileService().LoadPk3(profile, pk3).Failures);
        var browser = new AssetBrowserViewModel(profile);
        await browser.LoadAsync(token);
        await browser.FindUnusedAsync(token);
        Assert.Contains("Incomplete scan. Skipped 1", browser.Status);
        Assert.Equal("gfx/free.png", Assert.Single(browser.Rows).GamePath);
    }

    [Fact]
    public void DamagedMember_OthersLoadAndSavingCopiesNothing()
    {
        string pk3 = Pack("a.pk3",
            ("one.mbch", "name one\n"), ("two.mbch", "name two\n"), ("three.mbch", "name three\n"));
        CorruptCrc(pk3, "two.mbch");
        var profile = new GameProfile(new ProfileSettings());
        var result = new FileService().LoadPk3(profile, pk3);

        var failure = Assert.Single(result.Failures);
        Assert.Contains("two.mbch", failure);
        Assert.Contains("cannot be read", failure);
        Assert.Equal(3, profile.Files.Count);
        Assert.Single(profile.Files, f => f.IsUnavailable);
        Assert.Contains("one.mbch", profile.Files.Select(f => f.EntryPath));
        Assert.Contains("three.mbch", profile.Files.Select(f => f.EntryPath));

        var editable = profile.Files.Single(f => f.EntryPath == "one.mbch");
        editable.ReplaceDocument(editable.ParseText("name edited\n"));
        string target = Path.Combine(_dir, "out.pk3");
        var error = Assert.Throws<InvalidDataException>(
            () => new SaveService().SaveToNewPk3(pk3, target, [editable]));
        Assert.Contains("two.mbch", error.Message);
        Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        Assert.True(editable.HasPendingEdits);
    }

    [Fact]
    public void OversizedMember_CopiesUnchangedWhenSavingAnotherEdit()
    {
        string big = new string('b', 200);
        string pk3 = Pack("a.pk3", ("big.mbch", big), ("small.mbch", "name small\n"));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3, 64, FileService.MaxArchiveTextBytes);
        var editable = profile.Files.Single(f => f.EntryPath == "small.mbch");
        editable.ReplaceDocument(editable.ParseText("name edited\n"));

        string target = Path.Combine(_dir, "out.pk3");
        new SaveService().SaveToNewPk3(pk3, target, [editable]);

        Assert.Equal(Encoding.UTF8.GetBytes(big), ReadMember(target, "big.mbch"));
        Assert.Equal("name edited\n", Encoding.UTF8.GetString(ReadMember(target, "small.mbch")));
    }

    [Fact]
    public void ArchiveTextBudget_StopsReadingAndListsWhatWasLeftOut()
    {
        string pk3 = Pack("a.pk3",
            ("a.mbch", new string('a', 100)), ("b.mbch", new string('b', 100)),
            ("c.mbch", new string('c', 100)), ("d.mbch", "d\n"));
        var profile = new GameProfile(new ProfileSettings());
        var result = new FileService().LoadPk3(profile, pk3, 1000, 250);

        Assert.Equal(2, result.Failures.Count);
        Assert.Contains(result.Failures, f => f.StartsWith("c.mbch:"));
        Assert.Contains(result.Failures, f => f.StartsWith("d.mbch:"));
        Assert.Contains(result.Failures, f => f.Contains("budget"));
        Assert.Equal(["a.mbch", "b.mbch"], profile.Files.Where(f => !f.IsUnavailable).Select(f => f.FileName).Order().ToArray());
        Assert.Equal(2, profile.Files.Count(f => f.IsUnavailable));
    }

    [Fact]
    public void OversizedLooseFile_LoadsAsPlaceholderAndReloadsAfterRepair()
    {
        string big = WriteText("big.mbch", new string('b', 200));
        string small = WriteText("small.mbch", "name small\n");
        var profile = new GameProfile(new ProfileSettings());
        var failures = new List<string>();
        var loaded = new FileService().LoadLooseFiles(profile, [big, small], failures, null, 64);

        Assert.Contains(failures, f => f.StartsWith("big.mbch:") && f.Contains("exceeds"));
        Assert.Equal(2, loaded.Count);
        Assert.Single(loaded, f => f.IsUnavailable);

        var placeholder = loaded.Single(f => f.IsUnavailable);
        string target = Path.Combine(_dir, "copy.mbch");
        Assert.Contains("not loaded", Assert.Throws<InvalidOperationException>(
            () => new SaveService().SaveLooseAsCopy(placeholder, target)).Message);
        Assert.False(File.Exists(target));
        Assert.Contains("not loaded", Assert.Throws<InvalidOperationException>(
            () => new SaveService().OverwriteLoose(placeholder)).Message);

        File.WriteAllText(big, "name fixed\n");
        var repairedFailures = new List<string>();
        var reloaded = new FileService().LoadLooseFiles(profile, [big, small], repairedFailures, null, 64);
        Assert.Empty(repairedFailures);
        var repaired = Assert.Single(reloaded, f => f.FileName == "big.mbch");
        Assert.False(repaired.IsUnavailable);
        Assert.Equal("name fixed\n", repaired.CurrentText);
        Assert.DoesNotContain(profile.Files, f => f.IsUnavailable);
    }

    [Fact]
    public void EditingAPlaceholderInPk3Save_IsRefused()
    {
        string pk3 = Pack("a.pk3", ("big.mbch", new string('b', 200)));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3, 64, FileService.MaxArchiveTextBytes);
        var placeholder = Assert.Single(profile.Files);
        placeholder.ReplaceDocument(placeholder.ParseText("name x\n"));

        Assert.Contains("not loaded", Assert.Throws<InvalidOperationException>(
            () => new SaveService().SaveToNewPk3(pk3, Path.Combine(_dir, "out.pk3"), [placeholder])).Message);
        Assert.False(File.Exists(Path.Combine(_dir, "out.pk3")));
    }

    [Fact]
    public async Task AssetBrowser_ShowsTheMemberAsNotLoaded()
    {
        string pk3 = Pack("a.pk3", ("big.mbch", new string('b', 200)), ("small.mbch", "name s\n"));
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3, 64, FileService.MaxArchiveTextBytes);
        var browser = new AssetBrowserViewModel(profile);

        await browser.LoadAsync(TestContext.Current.CancellationToken);

        var row = browser.Rows.Single(r => r.GamePath == "big.mbch");
        Assert.Equal("Not loaded", row.State);
        Assert.Contains("exceeds", row.LoadError);
        Assert.Contains("Not loaded", row.Details);
        Assert.Equal("Only copy", row.Priority);
    }

    [Fact]
    public void McpReadFailures_DoNotExposeExceptionPaths()
    {
        var file = new GameFile([], "a.mbch", null, "a.mbch", 0)
        {
            UnavailableReason = $"cannot be read: access denied to {Path.Combine(_dir, "private.pk3")}"
        };
        var member = new AssetMember("source.pk3", default, "a.mbch", 10, 0, 0, 0);
        Assert.Equal("cannot be read", new McpCatalog.Item(member, file).UnavailableReason);
    }

    [Fact]
    public void McpSearchAndPreview_SurfaceTheUnavailableMember()
    {
        string pk3 = Pack("a.pk3", ("big.mbch", "name big\n"));
        CorruptCrc(pk3, "big.mbch");
        var settings = new ProfileSettings { Kind = GameKind.MB2 };
        settings.Pk3Paths.Add(pk3);
        var tools = new McpTools(settings, TestApp.Templates(), _dir);

        using var result = JsonDocument.Parse(tools.Search("big.mbch", contents: true));
        var root = result.RootElement;
        Assert.Contains(root.GetProperty("Failures").EnumerateArray(), f => f.GetString()!.Contains("big.mbch"));
        var match = Assert.Single(root.GetProperty("Matches").EnumerateArray());
        Assert.Contains("checksum", match.GetProperty("UnavailableReason").GetString());
        int id = match.GetProperty("id").GetInt32();
        var error = Assert.Throws<McpException>(() => tools.Preview(id));
        Assert.Contains("not loaded", error.Message);
        Assert.Contains("big.mbch", error.Message);
        Assert.Contains("checksum", error.Message);
        Assert.DoesNotContain(_dir, error.Message);
    }

    [Fact]
    public void OversizedMember_DoesNotUseUpTheArchiveBudget()
    {
        string pk3 = Pack("a.pk3", ("big.mbch", new string('b', 400)), ("small.mbch", "name s\n"));
        var profile = new GameProfile(new ProfileSettings());
        var result = new FileService().LoadPk3(profile, pk3, 64, 250);

        Assert.Contains("exceeds the 64 byte text limit", Assert.Single(result.Failures));
        Assert.False(profile.Files.Single(f => f.FileName == "small.mbch").IsUnavailable);
    }

    [Fact]
    public void UnavailableFiles_AreNeverIdenticalToAnything()
    {
        string first = Pack("a.pk3", ("one.mbch", new string('a', 100)), ("empty.mbch", ""));
        string second = Pack("b.pk3", ("two.mbch", new string('b', 200)));
        var profile = new GameProfile(new ProfileSettings());
        var files = new FileService();
        files.LoadPk3(profile, first, 64, 10_000);
        files.LoadPk3(profile, second, 64, 10_000);

        var entries = profile.BuildEntries(TestApp.Templates()).ToList();
        Assert.Equal(3, entries.Count);
        Assert.All(entries, e => Assert.Equal(1, e.IdenticalFileCount));

        var one = entries.Single(e => e.File.FileName == "one.mbch");
        var two = entries.Single(e => e.File.FileName == "two.mbch");
        var vm = TestApp.CreateViewModel();
        foreach (var comparison in new[]
                 {
                     vm.CompareEntries(one, two, TestContext.Current.CancellationToken),
                     vm.CompareChanges(one.File, TestContext.Current.CancellationToken)
                 })
        {
            Assert.Contains("Text not loaded", comparison.Summary);
            Assert.Null(comparison.Fields);
            Assert.False(comparison.CanRevert);
            Assert.Contains("100 bytes", comparison.Left.Metadata);
        }
    }

    [Fact]
    public void LooseFileThatCannotBeOpened_DoesNotStopTheOthers()
    {
        string blocked = WriteText("blocked.dat", new string('b', 200));
        string small = WriteText("small.mbch", "name small\n");
        if (OperatingSystem.IsWindows())
        {
            var info = new FileInfo(blocked);
            var security = info.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
                FileSystemRights.ReadData, AccessControlType.Deny));
            info.SetAccessControl(security);
        }
        else
        {
            File.SetUnixFileMode(blocked, UnixFileMode.None);
            Assert.SkipWhen(Environment.UserName == "root", "root can read every file");
        }

        var profile = new GameProfile(new ProfileSettings());
        var failures = new List<string>();
        new FileService().LoadLooseFiles(profile, [blocked, small], failures, null, 64);

        Assert.StartsWith("blocked.dat:", Assert.Single(failures));
        Assert.Equal("small.mbch", Assert.Single(profile.Files).FileName);
    }

    [Fact]
    public void UnavailableShader_IsRankedAsTheWinner()
    {
        string text = "gfx/a { { map $whiteimage } }\n";
        string low = Pack("a.pk3", ("shaders/test.shader", text));
        string high = Pack("z.pk3", ("shaders/test.shader", text));
        CorruptCrc(high, "shaders/test.shader");
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, low);
        new FileService().LoadPk3(profile, high);

        var entries = profile.BuildEntries(TestApp.Templates()).ToList();
        var placeholder = entries.Single(e => e.File.IsUnavailable);
        Assert.True(placeholder.IsDuplicateWinner);
        Assert.Equal(2, placeholder.DuplicateCount);
        Assert.Contains("text not loaded", placeholder.DuplicateSummary);
        var other = entries.Single(e => !e.File.IsUnavailable);
        Assert.True(other.IsShadowed);
        Assert.True(placeholder.IsRelatedTo(other));
    }

    [Fact]
    public void UnavailableMtr_StillReplacesTheShaderInRend2()
    {
        string pk3 = Pack("a.pk3", ("shaders/test.shader", "gfx/a { { map $whiteimage } }\n"),
            ("shaders/test.mtr", "gfx/a { { map $whiteimage } }\n"));
        CorruptCrc(pk3, "shaders/test.mtr");
        var profile = new GameProfile(new ProfileSettings());
        new FileService().LoadPk3(profile, pk3);

        Assert.NotNull(profile.Shaders.Resolve("gfx/a"));
        Assert.Null(profile.Shaders.Resolve("gfx/a", GameRenderer.Rend2));
        var shader = profile.BuildEntries(TestApp.Templates()).Single(e => e.Extension == ".shader");
        var note = Assert.Single(shader.RendererNotes);
        Assert.True(note.IsWarning);
        Assert.Contains("text was not loaded", note.Message);
        var (material, _) = ModelMaterialResolver.Compile(profile, "gfx/a", GameRenderer.Rend2);
        Assert.Contains(material.Diagnostics, d => d.Contains("text was not loaded"));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void UnavailableItemsDat_CountsAsNotLoaded(bool readable, int expected)
    {
        string pk3 = Pack("a.pk3", ("ext_data/items.dat", "{\n\titemname ITM_UNRELATED\n}\n"));
        if (!readable) CorruptCrc(pk3, "ext_data/items.dat");
        var profile = new GameProfile(new ProfileSettings { Kind = GameKind.SWGL });
        new FileService().LoadPk3(profile, pk3);
        var enums = TestApp.Enums().ForGame(GameKind.SWGL);
        var weapon = Assert.IsType<FaBlockToken>(FaParser.Parse(
            "x\n{\n\tweaponclass weapon_concussion_rifle\n}\n").Tokens.First(t => t is FaBlockToken));

        Assert.Equal(expected, new WeaponItems(profile.Files, enums).Scan(weapon, enums).Count());
    }
}
