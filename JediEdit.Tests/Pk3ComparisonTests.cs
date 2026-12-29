using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

/// <summary>AUD-19: pk3 comparison by game path, winner-based, without loading
/// either archive into a profile.</summary>
public sealed class Pk3ComparisonTests : TempFolderTests
{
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

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    private static void CorruptCrc(string pk3, string entryName)
    {
        byte[] data = File.ReadAllBytes(pk3);
        ReadOnlySpan<byte> name = Encoding.UTF8.GetBytes(entryName);
        int at = 0;
        while (true)
        {
            int directory = data.AsSpan(at).IndexOf("PK\u0001\u0002"u8);
            Assert.True(directory >= 0);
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
    public void EqualArchives_HaveNoDifferences()
    {
        string left = Pack("left.pk3",
            ("maps/one.mbch", Text("name one\n")), ("blob.bin", [1, 2, 3, 4]), ("models/x.skin", Text("s\n")));
        string right = Pack("right.pk3",
            ("models/x.skin", Text("s\n")), ("maps/one.mbch", Text("name one\n")), ("blob.bin", [1, 2, 3, 4]));

        var result = Pk3Comparison.Compare(left, right, TestContext.Current.CancellationToken);

        Assert.Equal(3, result.Paths.Count);
        Assert.All(result.Paths, p => Assert.Null(p.Change));
    }

    [Fact]
    public void AddedRemovedAndChanged_AreListedByGamePath()
    {
        string left = Pack("left.pk3",
            ("keep.mbch", Text("same\n")), ("gone.mbch", Text("gone\n")),
            ("changed.mbch", Text("before\n")), ("blob.bin", new byte[] { 1, 2, 3 }));
        string right = Pack("right.pk3",
            ("keep.mbch", Text("same\n")), ("new.mbch", Text("new\n")),
            ("changed.mbch", Text("after!\n")), ("blob.bin", new byte[] { 1, 2, 4 }));

        var result = Pk3Comparison.Compare(left, right, TestContext.Current.CancellationToken);
        var byPath = result.Paths.ToDictionary(p => p.NormalizedPath);

        Assert.Null(byPath["keep.mbch"].Change);
        Assert.Equal(Pk3MemberChange.Removed, byPath["gone.mbch"].Change);
        Assert.Equal(Pk3MemberChange.Added, byPath["new.mbch"].Change);
        Assert.Equal(Pk3MemberChange.Changed, byPath["changed.mbch"].Change);
        Assert.Equal(Pk3MemberChange.Changed, byPath["blob.bin"].Change);
        Assert.Equal(7, byPath["changed.mbch"].LeftSize);
        Assert.Equal(7, byPath["changed.mbch"].RightSize);
        Assert.NotNull(byPath["changed.mbch"].LeftSha256);
        Assert.NotEqual(byPath["changed.mbch"].LeftSha256, byPath["changed.mbch"].RightSha256);
    }

    [Fact]
    public void NamesDifferOnlyByCaseOrSlash_GroupsAsOnePath()
    {
        string left = Pack("left.pk3", ("Maps/One.mbch", Text("name one\n")));
        string right = Pack("right.pk3", ("maps/one.mbch", Text("name one\n")));

        var result = Pk3Comparison.Compare(left, right, TestContext.Current.CancellationToken);

        var only = Assert.Single(result.Paths);
        Assert.Equal("maps/one.mbch", only.NormalizedPath);
        Assert.True(only.NamesDifferOnlyByCaseOrSlash);
        Assert.Null(only.Change);
    }

    [Fact]
    public void SlashDirectionDifference_GroupsAsOnePath()
    {
        string left = Pack("left.pk3", ("maps/one.mbch", Text("name one\n")));
        string right = Pack("right.pk3", ("maps/one.mbch", Text("name one\n")));
        // ZipFile writes '/' itself; rewrite the name bytes (local and central
        // headers, same length) to the backslash form other tools produce.
        byte[] data = File.ReadAllBytes(right);
        byte[] name = Encoding.UTF8.GetBytes("maps/one.mbch");
        int at = 0;
        while (data.AsSpan(at).IndexOf(name) is var found && found >= 0)
        {
            at += found;
            data[at + 4] = (byte)'\\';
            at += name.Length;
        }

        File.WriteAllBytes(right, data);

        var result = Pk3Comparison.Compare(left, right, TestContext.Current.CancellationToken);

        var only = Assert.Single(result.Paths);
        Assert.Equal("maps/one.mbch", only.NormalizedPath);
        Assert.True(only.NamesDifferOnlyByCaseOrSlash);
        Assert.Null(only.Change);
    }

    [Fact]
    public void Duplicates_AreListedInOrderWithTheWinnerMarkedAndOrderDecides()
    {
        string left = Pack("left.pk3",
            ("maps/one.mbch", Text("first\n")), ("maps/two.mbch", Text("other\n")), ("Maps/ONE.mbch", Text("last\n")));
        string right = Pack("right.pk3",
            ("maps/one.mbch", Text("last\n")), ("maps/two.mbch", Text("other\n")), ("maps/one.mbch", Text("first\n")));

        var result = Pk3Comparison.Compare(left, right, TestContext.Current.CancellationToken);
        var path = result.Paths.Single(p => p.NormalizedPath == "maps/one.mbch");

        Assert.Equal(2, path.LeftMembers.Count);
        Assert.Equal([false, true], path.LeftMembers.Select(m => m.IsWinner).ToArray());
        Assert.Equal([0, 2], path.LeftMembers.Select(m => m.Index).ToArray());
        Assert.True(path.RightMembers[^1].IsWinner);
        // The winners changed because the order changed.
        Assert.Equal(Pk3MemberChange.Changed, path.Change);
        Assert.Equal("last\n".Length, path.LeftSize);
        Assert.Equal("first\n".Length, path.RightSize);
    }

    [Fact]
    public void DamagedTextMember_IsReportedAndOthersStillCompare()
    {
        string left = Pack("left.pk3",
            ("bad.mbch", Text("name bad\n")), ("good.mbch", Text("name good\n")));
        string right = Pack("right.pk3",
            ("bad.mbch", Text("name bad\n")), ("good.mbch", Text("name good\n")));
        CorruptCrc(right, "bad.mbch");

        var result = Pk3Comparison.Compare(left, right, TestContext.Current.CancellationToken);
        var byPath = result.Paths.ToDictionary(p => p.NormalizedPath);

        Assert.Null(byPath["good.mbch"].Change);
        Assert.Equal(Pk3MemberChange.Changed, byPath["bad.mbch"].Change);
        Assert.Contains("Right member cannot be read", byPath["bad.mbch"].Error);
    }

    [Fact]
    public void ArchiveReplacedWhileOpen_IsRefused()
    {
        string left = Pack("left.pk3", ("a.mbch", Text("name a\n")));
        string right = Pack("right.pk3", ("a.mbch", Text("name a\n")));

        var error = Assert.Throws<IOException>(() => Pk3Comparison.Compare(left, right,
            TestContext.Current.CancellationToken, null,
            () =>
            {
                File.Delete(right);
                Pack("right.pk3", ("a.mbch", Text("name replaced with more text\n")));
            }));
        Assert.Contains("changed", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CanceledComparison_ThrowsAndReportsNoResult()
    {
        string left = Pack("left.pk3", ("a.mbch", Text("name a\n")));
        string right = Pack("right.pk3", ("a.mbch", Text("name b\n")));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            Pk3Comparison.Compare(left, right, cts.Token));
    }

    [Fact]
    public async Task ViewModel_ListsDifferencesAndOpensChangedTextForComparison()
    {
        string left = Pack("left.pk3",
            ("changed.mbch", Text("name before\n")), ("blob.bin", new byte[] { 1, 2 }), ("keep.mbch", Text("same\n")));
        string right = Pack("right.pk3",
            ("changed.mbch", Text("name after!\n")), ("blob.bin", new byte[] { 1, 3 }), ("keep.mbch", Text("same\n")));
        var vm = new Pk3ComparisonViewModel { LeftPath = left, RightPath = right };

        await vm.CompareAsync(TestContext.Current.CancellationToken);

        Assert.Equal("0 added · 0 removed · 2 changed · 1 unchanged", vm.Summary);
        Assert.Equal(2, vm.Rows.Count);
        Assert.Contains(vm.Rows, r => r.State == "Changed" && r.GamePath == "changed.mbch");
        Assert.Contains(vm.Rows, r => r.State == "Changed" && r.GamePath == "blob.bin");
        Assert.DoesNotContain(vm.Rows, r => r.GamePath == "keep.mbch");

        vm.ShowUnchanged = true;
        Assert.Equal(3, vm.Rows.Count);

        var changed = vm.Rows.Single(r => r.GamePath == "changed.mbch");
        Assert.True(changed.CanOpenText);
        Assert.Contains("the game uses this one", changed.Details);
        var (leftEntry, rightEntry) = vm.CreateTextEntries(changed, TestContext.Current.CancellationToken);
        Assert.Equal("changed.mbch", leftEntry.File.EntryPath);
        Assert.Equal("name before\n", leftEntry.File.CurrentText);
        Assert.Equal("name after!\n", rightEntry.File.CurrentText);
        var comparison = FileComparison.Create(leftEntry, rightEntry, TestContext.Current.CancellationToken);
        Assert.NotEmpty(comparison.Changes);
        Assert.Null(comparison.Target);

        var blob = vm.Rows.Single(r => r.GamePath == "blob.bin");
        Assert.False(blob.CanOpenText);
        Assert.Contains("size and checksum", Assert.Throws<InvalidOperationException>(
            () => vm.CreateTextEntries(blob, TestContext.Current.CancellationToken)).Message);
    }

    [Fact]
    public async Task OpeningTextAfterAnArchiveChanged_IsRefused()
    {
        string left = Pack("left.pk3", ("a.bin", [1]), ("changed.mbch", Text("name before\n")));
        string right = Pack("right.pk3", ("a.bin", [1]), ("changed.mbch", Text("name after\n")));
        var vm = new Pk3ComparisonViewModel { LeftPath = left, RightPath = right };
        await vm.CompareAsync(TestContext.Current.CancellationToken);
        var row = Assert.Single(vm.Rows);

        // The member's old index is now out of range.
        File.Delete(right);
        Pack("right.pk3", ("changed.mbch", Text("name after\n")));

        var error = Assert.Throws<IOException>(() => vm.CreateTextEntries(row, TestContext.Current.CancellationToken));
        Assert.Contains("changed", error.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedOrCanceledComparison_DropsThePreviousRows(bool cancel)
    {
        string left = Pack("left.pk3", ("a.mbch", Text("name a\n")));
        string right = Pack("right.pk3", ("a.mbch", Text("name b\n")));
        var vm = new Pk3ComparisonViewModel { LeftPath = left, RightPath = right };
        await vm.CompareAsync(TestContext.Current.CancellationToken);
        Assert.Single(vm.Rows);

        if (cancel)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vm.CompareAsync(new CancellationToken(true)));
        }
        else
        {
            vm.RightPath = WriteText("broken.pk3", "not a zip");
            await vm.CompareAsync(TestContext.Current.CancellationToken);
        }

        vm.ShowUnchanged = true;
        Assert.Empty(vm.Rows);
        Assert.Empty(vm.Summary);
        Assert.Null(vm.Selected);
    }
}
