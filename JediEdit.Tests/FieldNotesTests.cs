using JediEdit.Services;

namespace JediEdit.Tests;

public sealed class FieldNotesTests : TempFolderTests
{
    [Fact]
    public async Task SwitchingNotes_RequiresDiscardOrSaveForNewAndExistingNotes()
    {
        var vm = TestApp.CreateViewModel();
        vm.Open(WriteText("test.mbch", "ClassInfo\n{\nname test\nmaxhealth 100\n}\n"));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var saved = vm.CreateFieldNotes(vm.Form!.Field("name"), _dir)!;
        saved.Reason = "Original";
        Assert.True(saved.Save());
        var notes = vm.CreateFieldNotes(vm.Form!.Field("maxhealth"), _dir)!;
        var row = Assert.Single(notes.Rows);
        notes.Reason = "New draft";
        notes.Selected = row;
        Assert.Null(notes.Selected);
        Assert.Equal("New draft", notes.Reason);
        notes.DiscardChanges();
        Assert.False(notes.HasChanges);
        Assert.Equal("100", notes.OldValue);
        notes.Selected = row;
        Assert.Equal("Original", notes.Reason);
        notes.NewValue = "Edited";
        notes.Selected = null;
        Assert.Same(row, notes.Selected);
        Assert.Equal("Edited", notes.NewValue);
        notes.DiscardChanges();
        notes.OldValue = "Previous";
        notes.Selected = null;
        Assert.Same(row, notes.Selected);
        Assert.True(notes.Save());
        Assert.Equal("Previous", vm.CreateFieldNotes(directory: _dir)!.OldValue);
    }

    [Fact]
    public async Task Notes_ChangedValueRenameAssignAndDeleteLeaveDocumentAndHistoryAlone()
    {
        var vm = TestApp.CreateViewModel();
        var profile = vm.Open(WriteText("test.mbch", "ClassInfo\n{\nname old\nmaxhealth 100\n}\n"));
        var file = profile.Files.Single();
        await vm.TrySelectRowAsync(vm.Rows.Single());
        var health = vm.Form!.Field("maxhealth");
        health.Value = "123";
        vm.Form!.Commit();
        var text = file.CurrentText;
        var undo = vm.NextUndoText;
        var notes = vm.CreateFieldNotes(health, _dir)!;
        Assert.Equal("100", notes.OldValue);
        Assert.Equal("123", notes.NewValue);
        notes.Reason = "Allow one more hit";
        Assert.True(notes.Save());
        Assert.Equal(text, file.CurrentText);
        Assert.Equal(undo, vm.NextUndoText);
        Assert.True(file.HasPendingEdits);

        health.Value = "150";
        vm.Form!.Commit();
        var edit = vm.CreateFieldNotes(health, _dir)!;
        Assert.Equal("123", edit.NewValue);
        Assert.False(edit.Selected!.Missing);
        edit.Reason = "Updated";
        Assert.True(edit.Save());
        vm.ApplyEditorText(file.CurrentText.Replace("name old", "name renamed"));
        text = file.CurrentText;
        var list = vm.CreateFieldNotes(directory: _dir)!;
        Assert.True(Assert.Single(list.Rows).Missing);
        Assert.False(list.CanAssign);
        var assign = vm.CreateFieldNotes(vm.Form!.Field("maxhealth"), _dir)!;
        Assert.Null(assign.Selected);
        assign.Selected = Assert.Single(assign.Rows);
        Assert.True(assign.CanAssign);
        Assert.True(assign.Save(assign: true));
        var assigned = vm.CreateFieldNotes(directory: _dir)!;
        Assert.False(assigned.Selected!.Missing);
        Assert.Equal("Updated", assigned.Reason);
        Assert.True(assigned.Delete());
        Assert.Empty(vm.CreateFieldNotes(directory: _dir)!.Rows);
        Assert.Equal(text, file.CurrentText);
        Assert.True(file.HasPendingEdits);
    }

    [Fact]
    public async Task SameNameInOneFile_HasDistinctNotesAndStaysClean()
    {
        const string text = "same\n{\nnumBlades 2\n}\nsame\n{\nnumBlades 3\n}\n";
        var vm = TestApp.CreateViewModel();
        var file = vm.Open(WriteText("both.sab", text)).Files.Single();
        foreach (var row in vm.Rows.ToList())
        {
            await vm.TrySelectRowAsync(row);
            var notes = vm.CreateFieldNotes(vm.Form!.Field("numBlades"), _dir)!;
            Assert.Null(notes.Selected);
            notes.Reason = $"Entry {row.Entry.BlockIndex}";
            Assert.True(notes.Save());
        }
        var all = vm.CreateFieldNotes(directory: _dir)!.Rows;
        Assert.Equal(2, all.Count);
        Assert.All(all, row => Assert.False(row.Missing));
        Assert.Equal(text, file.CurrentText);
        Assert.False(file.HasPendingEdits);
        Assert.Empty(new FieldNoteStore(Guid.NewGuid(), _dir).Notes);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[{}]")]
    public void DamagedStore_BackupAndRefusalToOverwrite(string damaged)
    {
        var id = Guid.NewGuid();
        string path = WriteText($"field-notes-{id:N}.json", damaged);
        var store = new FieldNoteStore(id, _dir);
        Assert.NotNull(store.Problem);
        Assert.False(store.Change(null, new FieldNote(new("x", "x", null, "x", -1, "x", "x", 0),
            "reason", "1", "2", DateTimeOffset.Now)));
        Assert.Equal(damaged, File.ReadAllText(path));
        Assert.Equal(damaged, File.ReadAllText(path + ".bad"));
    }
}
