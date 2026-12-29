using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class FileComparisonTests
{
    private static GameFile FileOf(string text, string path = "models/a.cfg", string archive = "a.pk3") =>
        new(Encoding.UTF8.GetBytes(text), path, archive, null, 0);

    private static FileComparison Compare(string left, string right) =>
        FileComparison.Create(new GameEntry(FileOf(left)), new GameEntry(FileOf(right)));

    [Fact]
    public void AlignsAdditionsChangesAndDeletionsWithOriginalLineNumbers()
    {
        var result = Compare("start\nold\nmiddle\nremoved\nend\n", "added\nstart\nnew\nmiddle\nend\n");
        Assert.Equal(new[] { 0, 2, 4 }, result.Changes);
        Assert.Equal(new int?[] { null, 1, 2, 3, 4, 5 }, result.Left.Lines.Select(l => l.Number));
        Assert.Equal(new int?[] { 1, 2, 3, 4, null, 5 }, result.Right.Lines.Select(l => l.Number));
        Assert.Equal("+", result.Right.Lines[0].Marker);
        Assert.Equal("~", result.Right.Lines[2].Marker);
        Assert.Equal("−", result.Left.Lines[4].Marker);
        Assert.False(result.Left.Lines[5].Changed);
    }

    [Fact]
    public void DistinguishesLineEndingsWhitespaceAndEncodedBytes()
    {
        var result = Compare("a\r\nb \nc", "a\nb\nc\n");
        Assert.Single(result.Changes);
        Assert.Contains("CRLF", result.Left.Lines[0].Text);
        Assert.Contains("·", result.Left.Lines[1].Text);
        Assert.Contains("EOF", result.Left.Lines[2].Text);
        var bom = Compare("\uFEFFsame", "same");
        Assert.Empty(bom.Changes);
        Assert.Contains("bytes differ", bom.Summary);
        Assert.Contains("no BOM", bom.Right.Metadata);
        Assert.Equal("Identical contents", Compare("", "").Summary);
        Assert.True(Compare("", "one").Left.Lines.Single().Missing);
        Assert.Empty(Compare("\0", "text").Right.Lines);
    }

    [Fact]
    public void UsesCurrentBytesAndNeverChangesDirtyState()
    {
        var left = FileOf("flags wp_one | wp_two\r\n");
        var right = FileOf("// edited");
        var before = left.RawBytes.ToArray();
        Assert.NotEmpty(FileComparison.Create(new(left), new(right), TestContext.Current.CancellationToken).Changes);
        Assert.False(left.HasPendingEdits);
        Assert.Equal(before, left.RawBytes);
        left.ReplaceDocument(left.ParseText("// edited"));
        Assert.Empty(FileComparison.Create(new(left), new(right), TestContext.Current.CancellationToken).Changes);
        Assert.True(left.HasPendingEdits);
        Assert.Equal(before, left.RawBytes);
    }

    [Fact]
    public async Task CompareOriginal_IncludesPendingRawEditsOnUniqueFiles()
    {
        var profile = new GameProfile(new ProfileSettings());
        var file = FileOf("\uFEFF// old\r\n// keep\r\n");
        var loaded = file.RawBytes.ToArray();
        profile.AddFile(file);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.False(vm.ShowDuplicatesTab);
        vm.Editor.Text = "// new\r\n// keep\r\n";
        vm.CommitPendingEditorEdits();
        var result = FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken);
        Assert.Equal("// old", result.Left.Lines[0].Text);
        Assert.Equal("// new", result.Right.Lines[0].Text);
        Assert.Contains("· BOM ·", result.Left.Metadata);
        Assert.Equal(0, Assert.Single(result.Changes));
        Assert.True(file.HasPendingEdits);
        Assert.Equal(loaded, file.RawBytes);
        vm.RevertAllUnsavedChanges();
        Assert.Empty(FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken).Changes);
        Assert.False(file.HasPendingEdits);
    }

    [Fact]
    public void CompareOriginal_UsesWholeFileAndStartsFromTheLastOverwrite()
    {
        var file = FileOf("one { }\ntwo { }\n", "a.shader");
        Assert.Empty(FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken).Changes);
        Assert.False(file.HasPendingEdits);
        file.ReplaceDocument(file.ParseText("one { }\nsecond { }\n"));
        Assert.Equal("second { }", FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken).Right.Lines[1].Text);
        file.MarkSaved(file.ToBytes());
        Assert.Empty(FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken).Changes);
        file.ReplaceDocument(file.ParseText("first { }\nsecond { }\n"));
        var diff = FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "one { }", "second { }" }, diff.Left.Lines.Select(l => l.Text));
        Assert.Equal(new[] { "first { }", "second { }" }, diff.Right.Lines.Select(l => l.Text));
        Assert.True(file.HasPendingEdits);
    }

    [Fact]
    public void LargeRewriteKeepsBothSequencesAndSupportsCancellation()
    {
        var lines = Enumerable.Range(0, 3000).Select(i => $"line {i}").ToArray();
        var other = lines.Skip(1).Append("last").ToArray();
        var result = Compare(string.Join('\n', lines) + "\n", string.Join('\n', other) + "\n");
        Assert.Equal(lines, result.Left.Lines.Where(l => !l.Missing).Select(l => l.Text));
        Assert.Equal(other, result.Right.Lines.Where(l => !l.Missing).Select(l => l.Text));
        Assert.Equal(2, result.Changes.Count);
        Assert.Throws<OperationCanceledException>(() =>
            FileComparison.Create(new(FileOf("x")), new(FileOf("y")), new CancellationToken(true)));
    }

    [Fact]
    public async Task DetailsAreLazyIgnoreFiltersAndRefreshOnEdit()
    {
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(FileOf("// first"));
        profile.AddFile(FileOf("// second", archive: "z.pk3"));
        profile.AddFile(FileOf("// first", "renamed.txt"));
        profile.AddFile(FileOf("// unrelated", "other/a.cfg"));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        vm.SelectedRowFilter = RowFilter.Shadowed;
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Assert.True(vm.ShowDuplicatesTab);
        Assert.Empty(vm.DuplicateItems);
        vm.DuplicatesActive = true;
        Assert.Equal(2, vm.DuplicateItems.Count);
        Assert.Contains("z.pk3", vm.DuplicateItems[0].Location);
        Assert.Equal("Identical contents", vm.DuplicateItems[1].Relationship);
        Assert.Single(vm.Rows);
        vm.ApplyEditorText("// more edits");
        var item = Assert.Single(vm.DuplicateItems);
        Assert.True(await vm.OpenEntryAsync(item.Row));
        Assert.Same(item.Row, vm.SelectedRow);
        Assert.True(vm.DuplicateItems.Single().Modified);
        vm.DuplicatesActive = false;
        Assert.Empty(vm.DuplicateItems);
    }

    [Fact]
    public async Task RepeatedShaderDefinitionsCompareTheirOwnBlocks()
    {
        var profile = new GameProfile(new ProfileSettings());
        profile.AddFile(FileOf("gfx/a\n{\n surfaceparm sky\n}\ngfx/a\n{\n surfaceparm fog\n}\n", "a.shader"));
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.TrySelectRowAsync(vm.Rows.First());
        vm.DuplicatesActive = true;
        var item = Assert.Single(vm.DuplicateItems);
        var comparison = FileComparison.Create(vm.SelectedRow!.Entry, item.Row.Entry, TestContext.Current.CancellationToken);
        Assert.NotEmpty(comparison.Changes);
        Assert.Contains(comparison.Left.Lines, l => l.Text.Contains("sky"));
        Assert.Contains(comparison.Right.Lines, l => l.Text.Contains("fog"));
        Assert.True(await vm.OpenEntryAsync(item.Row));
        Assert.Equal(1, vm.SelectedRow!.Entry.BlockIndex);
    }
}
