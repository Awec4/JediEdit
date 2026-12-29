using System.Text;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class ComparisonRevertTests
{
    private static GameFile FileOf(string original, string edited, string name = "test.mbch")
    {
        var file = new GameFile(Encoding.UTF8.GetBytes(original), name, "assets.pk3", null, 0);
        file.ReplaceDocument(file.ParseText(edited));
        return file;
    }

    private static MainViewModel Open(params GameFile[] files)
    {
        var profile = new GameProfile(new ProfileSettings());
        foreach (var file in files) profile.AddFile(file);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        return vm;
    }

    [Fact]
    public async Task SummaryRevertsOnlyOneValueAndKeepsIndependentRawEdits()
    {
        const string original = "ClassInfo\r\n{\r\n\tname  \"old\" // note\r\n\tmaxhealth 100\r\n\tunknown a\r\n}\r\n";
        const string current = "ClassInfo\r\n{\r\n\tname  \"new\" // revised\r\n\tmaxhealth 120\r\n\tunknown b\r\n}\r\n";
        var file = FileOf(original, current);
        var vm = Open(file);
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var diff = vm.CompareChanges(file, TestContext.Current.CancellationToken);
        Assert.Equal(2, diff.Fields!.Count);
        var name = diff.Fields.Single(f => f.Before == "old");
        Assert.Equal("ClassInfo", name.Scope);
        Assert.Equal("new", name.After);
        await vm.ApplyComparisonRevertAsync(diff, diff.RevertField(name));
        Assert.Equal(current.Replace("new", "old"), file.CurrentText);
        Assert.Equal(file.CurrentText, vm.Editor.Text);
        Assert.NotNull(vm.Form);
        Assert.True(vm.SelectedRow!.IsModified);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.ApplyComparisonRevertAsync(diff));
        var remaining = vm.CompareChanges(file, TestContext.Current.CancellationToken);
        await vm.ApplyComparisonRevertAsync(remaining, remaining.RevertField(remaining.Fields!.Single()));
        Assert.Empty(vm.CompareChanges(file, TestContext.Current.CancellationToken).Fields!);
        Assert.True(file.HasPendingEdits);
    }

    [Fact]
    public async Task AddedRemovedAndNestedFieldsRoundTripWithoutRewritingUnknownText()
    {
        const string before = "ClassInfo\n{\n name \"hero\"\n model old\n}\nWeaponInfo0\n{\n clipSize 3\n}\n";
        var file = FileOf(before, before.Replace(" model old", " maxhealth 85").Replace("clipSize 3", "clipSize 5"));
        var vm = Open(file);
        foreach (string kind in new[] { "Added", "Removed", "Modified" })
        {
            var diff = vm.CompareChanges(file, TestContext.Current.CancellationToken);
            var field = diff.Fields!.Single(f => f.Kind == kind);
            if (kind == "Modified") Assert.Equal("WeaponInfo0", field.Scope);
            await vm.ApplyComparisonRevertAsync(diff, diff.RevertField(field));
        }
        Assert.Equal(before, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.False(vm.Rows.Single().IsModified);
    }

    [Fact]
    public async Task ShaderStageRevertsOneOccurrenceAndRebuildsRelatedEntries()
    {
        const string old = "gfx/a\n{\n {\n map a\n }\n {\n map b\n tcMod scale 1 1\n tcMod scroll 1 1\n }\n}\n";
        var file = FileOf(old, old.Replace("scroll 1", "scroll 2"), "a.shader");
        var other = FileOf(old, old, "b.shader");
        var vm = Open(file, other);
        await vm.TrySelectRowAsync(vm.Rows.First(r => r.Entry.File == file));
        var diff = vm.CompareChanges(file, TestContext.Current.CancellationToken);
        var field = Assert.Single(diff.Fields!);
        Assert.Contains("Stage [2]", field.Scope);
        Assert.Contains("[2]", field.Name);
        await vm.ApplyComparisonRevertAsync(diff, diff.RevertField(field));
        Assert.Equal(old, vm.Editor.Text);
        Assert.All(vm.Rows, r => Assert.Equal(2, r.Entry.IdenticalFileCount));
        Assert.False(file.HasPendingEdits);
        Assert.True(other.HasPendingEdits);
    }

    [Fact]
    public async Task RawLineAndGroupUseExactTextAndRestoreOnlyTargetFile()
    {
        const string original = "\uFEFFone \r\ntwo\r\nsame\nold";
        var file = FileOf(original, "one\nsecond\nsame\nnew", "a.cfg");
        var other = FileOf("foo", "bar", "b.cfg");
        var vm = Open(file, other);
        vm.ChangedOnlyFilter = true;
        await vm.TrySelectRowAsync(vm.Rows.First());
        var diff = vm.CompareChanges(file, TestContext.Current.CancellationToken);
        Assert.Null(diff.Fields);
        Assert.Equal("one \r\nsecond\nsame\nnew", diff.RevertRaw(0, false));
        await vm.ApplyComparisonRevertAsync(diff, diff.RevertRaw(1, true));
        Assert.Equal("one \r\ntwo\r\nsame\nnew", vm.Editor.Text);
        await vm.ApplyComparisonRevertAsync(vm.CompareChanges(file, TestContext.Current.CancellationToken));
        Assert.Equal(Encoding.UTF8.GetBytes(original), file.ToBytes());
        Assert.False(file.HasPendingEdits);
        Assert.Same(other, Assert.Single(vm.Rows).Entry.File);
        Assert.Equal("bar", other.CurrentText);
        Assert.Null(vm.SelectedRow);
    }

    [Theory]
    [InlineData("a\nz\n", "a\nb\nz\n")]
    [InlineData("a\nb\nz\n", "a\nz\n")]
    [InlineData("", "new")]
    [InlineData("old", "")]
    [InlineData("a", "a\nb")]
    public void RevertRawGroupRestoresInsertionsAndDeletions(string old, string edited)
    {
        var diff = FileComparison.CompareOriginal(FileOf(old, edited, "a.txt"), TestContext.Current.CancellationToken);
        Assert.Equal(old, diff.RevertRaw(Assert.Single(diff.Changes), true));
    }

    [Fact]
    public void MissingBlockRestoresOnlyTheSelectedField()
    {
        var file = FileOf("ClassInfo\n{\n name \"hero\"\n maxhealth 100\n unknown raw\n}\n", "// keep\n");
        var diff = Open(file).CompareChanges(file, TestContext.Current.CancellationToken);
        Assert.Equal(2, diff.Fields!.Count);
        var text = diff.RevertField(diff.Fields.Single(f => f.Before == "100"));
        Assert.Equal("ClassInfo\n{\n maxhealth 100\n}\n// keep\n", text);
    }

    [Fact]
    public void RemovedRepeatedFieldDoesNotChangeSubsequentOccurrence()
    {
        const string old = "npc\n{\n weapon a\n weapon b\n weapon c\n}\n";
        var file = FileOf(old, old.Replace(" weapon b\n", ""), "test.npc");
        var diff = Open(file).CompareChanges(file, TestContext.Current.CancellationToken);
        var field = Assert.Single(diff.Fields!);
        Assert.Equal("Removed", field.Kind);
        Assert.Equal("b", field.Before);
        Assert.Equal(old, diff.RevertField(field));
    }

    [Theory]
    [InlineData("first", "other\r\nlast", 0)]
    [InlineData("first\r\nlast", "first", 1)]
    public void RevertingSingleLineAtEndPreservesLineBoundary(string old, string current, int line)
    {
        var diff = FileComparison.CompareOriginal(FileOf(old, current), TestContext.Current.CancellationToken);
        Assert.Equal("first\r\nlast", diff.RevertRaw(line, false));
    }

    [Fact]
    public void GroupRevertStopsAtUnchangedLinesEvenWhenOffsetsShift()
    {
        var file = FileOf("a\nmiddle\nb\n", "longer\nmiddle\nalso changed\n");
        var diff = FileComparison.CompareOriginal(file, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 0, 2 }, diff.Changes);
        Assert.Equal("a\nmiddle\nalso changed\n", diff.RevertRaw(0, true));
        Assert.Equal("longer\nmiddle\nb\n", diff.RevertRaw(2, true));
    }

    [Fact]
    public void DuplicateComparisonProvidesReadOnlySummary()
    {
        var a = FileOf("", "ClassInfo\n{\n name \"one\"\n}\n");
        var b = FileOf("", "ClassInfo\n{\n name \"two\"\n}\n");
        var vm = Open(a, b);
        var diff = vm.CompareEntries(new(a), new(b), TestContext.Current.CancellationToken);
        var field = Assert.Single(diff.Fields!);
        Assert.False(diff.CanRevert);
        Assert.Throws<InvalidOperationException>(() => diff.RevertField(field));
        Assert.Throws<InvalidOperationException>(() => diff.RevertRaw(2, false));
    }
}
