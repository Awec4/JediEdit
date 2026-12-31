using System.IO.Compression;
using System.Text;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class NewClassTests : TempFolderTests
{
    private const string Original = "ClassInfo\r\n{\r\n\tNaMe   \"Old\" // keep\r\n\tunknown  custom\n\thealth 100\r\n}\r\n";
    private readonly List<string> _messages = [];

    private MainViewModel Create(string? target) => TestApp.CreateViewModel(
        pickSaveTarget: (_, _, _) => Task.FromResult(target),
        confirm: (_, _) => Task.FromResult(true),
        notify: (title, message) =>
        {
            _messages.Add(title + " " + message);
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpensOnlyRenamedCopyPreservingSourceAndBom(bool archive)
    {
        string target = Path.Combine(_dir, "new.mbch");
        var vm = Create(target);
        var profile = vm.Open();
        var encoding = new UTF8Encoding(true);
        byte[] Encode(string text) => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
        string path = Path.Combine(_dir, archive ? "source.pk3" : "source.mbch");
        if (archive)
        {
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            using var stream = zip.CreateEntry("classes/source.mbch").Open();
            stream.Write(Encode(Original));
        }
        else File.WriteAllBytes(path, Encode(Original));
        byte[] baseline = File.ReadAllBytes(path);
        if (archive) await vm.OpenPathsAsync([path], []);
        else await vm.OpenPathsAsync([], [path]);
        var source = Assert.Single(profile.Files);
        string current = archive ? Original.Replace("100", "123") : Original;
        if (archive) source.ReplaceDocument(source.ParseText(current));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        int revision = source.Revision;
        vm.FilterText = vm.Rows[0].DisplayName;
        await vm.CreateClassAsync(message =>
        {
            Assert.Equal(archive, message.Contains("unsaved edits"));
            return Task.FromResult<string?>("New Class");
        });

        Assert.Empty(_messages);
        Assert.Equal(Encode(current.Replace("Old", "New Class")), File.ReadAllBytes(target));
        Assert.Equal(target, vm.SelectedRow?.Entry.File.LoosePath);
        Assert.Equal(current.Replace("Old", "New Class"), vm.Editor.Text);
        Assert.Equal(baseline, File.ReadAllBytes(path));
        Assert.Equal(Encode(Original), source.RawBytes);
        Assert.Equal(current, source.CurrentText);
        Assert.Equal(revision, source.Revision);
        Assert.Equal(archive, source.HasPendingEdits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidationCanCancelAndLateTargetCannotBeOverwritten(bool accept)
    {
        string target = Path.Combine(_dir, "new.mbch");
        bool prompted = false;
        var vm = TestApp.CreateViewModel(
            pickSaveTarget: (_, _, _) => Task.FromResult<string?>(target),
            confirm: (title, _) =>
            {
                Assert.Equal("Save anyway", title);
                prompted = true;
                if (accept) File.WriteAllText(target, "another writer");
                return Task.FromResult(accept);
            },
            notify: (title, _) =>
            {
                _messages.Add(title);
                return Task.CompletedTask;
            });
        var profile = vm.Open(WriteText("source.mbch", Original.Replace("health 100", "maxhealth abc")));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        await vm.CreateClassAsync(_ => Task.FromResult<string?>("New"));
        Assert.True(prompted);
        Assert.Single(profile.Files);
        if (accept)
        {
            Assert.Equal("Save failed", Assert.Single(_messages));
            Assert.Equal("another writer", File.ReadAllText(target));
        }
        else Assert.False(File.Exists(target));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Theory]
    [InlineData("OLD", "new.mbch", "conflicts")]
    [InlineData("other", "new.mbch", "conflicts")]
    [InlineData("New", "LEGACY.mbch", "conflicts")]
    [InlineData("New", "sub/SOURCE.mbch", "conflicts")]
    [InlineData("New", "existing.mbch", "already exist")]
    [InlineData("New", "new.scl", ".mbch")]
    [InlineData("New漢", "new.mbch", "Cannot save")]
    [InlineData("New", "missing/new.mbch", "Save failed")]
    [InlineData(null, "new.mbch", null)]
    [InlineData("New", null, null)]
    public async Task RejectionOrCancellationLeavesFilesAndSelectionIntact(string? name, string? file, string? error)
    {
        string? target = file == null ? null : Path.Combine(_dir, file);
        var vm = Create(target);
        string path = WriteText("source.mbch", Original);
        string existing = WriteText("existing.mbch", "untouched");
        var profile = vm.Open(path, WriteText("other.scl", "name Legacy\n"));
        var row = vm.Rows.Single(r => r.Entry.File.LoosePath == path);
        await vm.TrySelectRowAsync(row);
        var source = row.Entry.File;
        int revision = source.Revision;
        await vm.CreateClassAsync(_ => Task.FromResult(name));
        if (error == null) Assert.Empty(_messages);
        else Assert.Contains(error, Assert.Single(_messages));
        Assert.Equal(2, profile.Files.Count);
        Assert.Same(row, vm.SelectedRow);
        Assert.Equal(revision, source.Revision);
        Assert.False(source.HasPendingEdits);
        Assert.Equal(Encoding.ASCII.GetBytes(Original), source.RawBytes);
        Assert.Equal(source.RawBytes, File.ReadAllBytes(path));
        Assert.Equal("untouched", File.ReadAllText(existing));
        Assert.Equal(3, Directory.GetFiles(_dir).Length);
    }
}
