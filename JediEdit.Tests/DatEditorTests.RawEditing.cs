using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class DatEditorTests
{
    [Fact]
    public async Task RawEdit_DeletingSelectedBlock_RebuildsRows()
    {
        var (vm, profile) = await LoadAsync(WriteFile("items.dat", TwoItems));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));

        vm.ApplyEditorText(TwoItems[..TwoItems.LastIndexOf('{')]);

        var row = Assert.Single(vm.Rows);
        Assert.Equal("ITM_BATTERY_PICKUP", row.DisplayName);
        Assert.Same(row, vm.SelectedRow);
        Assert.Equal("item_battery", Field(vm, "classname").Value);
        Assert.Single(profile.Files.Single().Document.Tokens.OfType<FaBlockToken>());
    }

    [Fact]
    public async Task RawEdit_InsertingBlockAbove_KeepsSelectedItem()
    {
        var (vm, profile) = await LoadAsync(WriteFile("items.dat", TwoItems));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));

        vm.ApplyEditorText("{\r\n\titemname\tITM_MELEE\r\n\tclassname\tnew_item\r\n}\r\n" + TwoItems);

        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("ITM_MEDPAK_PICKUP", vm.SelectedRow!.DisplayName);
        Field(vm, "count").Value = "77";
        vm.Form!.Commit();
        var blocks = profile.Files.Single().Document.Tokens.OfType<FaBlockToken>().ToList();
        Assert.DoesNotContain("77", blocks[0].RawText);
        Assert.DoesNotContain("77", blocks[1].RawText);
        Assert.Contains("\tcount\t77\r\n", blocks[2].RawText);
    }

    [Fact]
    public async Task RawEdit_RebuildIgnoresSelectionWritesFromBoundControls()
    {
        var (vm, _) = await LoadAsync(WriteFile("dms.dat", "x\r\n"), WriteFile("items.dat", TwoItems));
        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "items.dat");
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        // The tab strip and the grid do this while their lists are replaced.
        vm.FileTypeTabs.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
                vm.SelectedFileTypeTab = null;
        };
        vm.Rows.CollectionChanged += (_, _) => _ = vm.TrySelectRowAsync(vm.Rows.FirstOrDefault());

        vm.ApplyEditorText("{\r\n\titemname\tITM_MELEE\r\n\tclassname\tnew_item\r\n}\r\n" + TwoItems);

        Assert.Equal("items.dat", vm.SelectedFileTypeTab?.Id);
        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal("ITM_MEDPAK_PICKUP", vm.SelectedRow!.DisplayName);
        Assert.Equal("10", Field(vm, "count").Value);
    }

    [Fact]
    public async Task RawEdit_NotifiesGridCellsThatValuesChanged()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        var row = vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP");
        await vm.TrySelectRowAsync(row);
        var names = new List<string?>();
        row.GridValues.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.ApplyEditorText(TwoItems.Replace("ITM_MEDPAK_PICKUP", "ITM_MELEE"));

        // Avalonia indexer bindings re-read only for this exact name.
        Assert.Contains("Item", names);
        Assert.Equal("Melee", row.GridValues["itemname"]);
    }

    [Fact]
    public async Task EditingOneFileWithManyRows_CountsOneUnsavedFile()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems), WriteFile("weapons.dat", WeaponAndAmmo));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));

        vm.ApplyEditorText(TwoItems.Replace("item_medpak", "item_other"));

        Assert.Equal(2, vm.Rows.Count(r => r.IsModified));
        Assert.Equal("You have 1 unsaved file", vm.UnsavedIndicator);
        Assert.Contains("Modified: 1", vm.StatusText);

        await vm.TrySelectRowAsync(vm.Rows.First(r => r.FileTypeId == "weapons.dat"));
        vm.ApplyEditorText("// note\r\n" + vm.Editor.Text);
        Assert.Equal("You have 2 unsaved files", vm.UnsavedIndicator);
    }

    [Fact]
    public async Task SelectingRow_PointsRawViewAtItsBlock()
    {
        const string npc = "// a\r\nfirst\r\n{\r\n\thealth 1\r\n}\r\n\r\n  second //note\r\n{\r\n\thealth 2\r\n}\r\n";
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems), WriteFile("a.npc", npc), WriteFile("dms.dat", "x"));

        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        Assert.Equal(TwoItems.LastIndexOf('{'), vm.SelectedRawOffset);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP"));
        Assert.Equal(TwoItems.IndexOf('{'), vm.SelectedRawOffset);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "second"));
        Assert.Equal(npc.IndexOf("second"), vm.SelectedRawOffset);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "dms.dat"));
        Assert.Equal(0, vm.SelectedRawOffset);
    }

    [Fact]
    public async Task RawEdit_DoesNotAskRawViewToScroll()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        int before = vm.Editor.SelectionVersion;
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP"));
        Assert.Equal(before + 1, vm.Editor.SelectionVersion);
        int replacing = 0;
        vm.RowsReplacing += () => replacing++;

        vm.ApplyEditorText("{\r\n\titemname\tITM_MELEE\r\n}\r\n" + TwoItems);

        Assert.Equal(before + 1, vm.Editor.SelectionVersion);
        Assert.Equal(1, replacing);
    }

    [Theory]
    [InlineData("ITM_BATTERY_PICKUP")]
    [InlineData("ITM_MEDPAK_PICKUP")]
    [InlineData("other")]
    public async Task ClickAfterRawEdit_FollowsClickedRowThroughRebuild(string name)
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems),
            WriteFile("a.npc", "first\r\n{\r\n}\r\nother\r\n{\r\n}\r\n"));
        var clicked = vm.Rows.Single(r => r.DisplayName == name);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP"));
        // Added between the two items, so only the second one moves.
        vm.Editor.Text = TwoItems.Insert(TwoItems.LastIndexOf('{'), "{\r\n\titemname\tITM_MELEE\r\n}\r\n");

        var row = vm.ApplyEditorTextBeforeClick(clicked);

        Assert.NotSame(clicked, row);
        Assert.Equal(name, row!.DisplayName);
        Assert.Contains(row, vm.Rows);
        Assert.True(await vm.TrySelectRowAsync(row));
        Assert.Same(row, vm.SelectedRow);
        Assert.Contains(vm.Rows, r => r.DisplayName == "ITM_MELEE");
    }

    [Fact]
    public async Task ClickWithoutNewBlocks_KeepsTheClickedRow()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        var clicked = vm.Rows.Single(r => r.DisplayName == "ITM_MEDPAK_PICKUP");
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.DisplayName == "ITM_BATTERY_PICKUP"));

        Assert.Same(clicked, vm.ApplyEditorTextBeforeClick(clicked));
        Assert.False(vm.HasUnsavedChanges);

        vm.Editor.Text = TwoItems.Replace("item_medpak", "item_other");
        Assert.Same(clicked, vm.ApplyEditorTextBeforeClick(clicked));
        Assert.True(vm.HasUnsavedChanges);
    }

    [Fact]
    public void Form_ForMissingAnonymousBlock_DoesNotFallBackToFirst()
    {
        var file = new GameFile(System.Text.Encoding.ASCII.GetBytes(TwoItems), "items.dat", null, null, 0);
        var templates = TestApp.Templates();
        var profile = new GameProfile(new ProfileSettings { Name = "t" });

        var form = new EntryFormViewModel(file, templates.FindForFile("items.dat")!, templates.Enums,
            profile.Assets, () => { }, profile: profile, blockIndex: 5);

        Assert.Empty(form.Sections);
    }

    [Fact]
    public async Task StructuredDatFiles_HaveOwnTabsWithTemplateColumns()
    {
        var (vm, _) = await LoadAsync(WriteFile("Items.dat", TwoItems),
            WriteFile("weapons.dat", WeaponAndAmmo), WriteFile("dms.dat", "x\r\n"));

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "items.dat");
        Assert.Contains(vm.ActiveGridColumns, c => c.Field == "itemname");
        Assert.Equal(2, vm.Rows.Count);

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "weapons.dat");
        Assert.Contains(vm.ActiveGridColumns, c => c.Field == "ammomax");
        Assert.All(vm.Rows, r => Assert.Equal("weapons.dat", r.Entry.File.FileName));

        vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == ".dat");
        Assert.Empty(vm.ActiveGridColumns);
        Assert.Equal("dms.dat", Assert.Single(vm.Rows).Entry.File.FileName);
    }
}
