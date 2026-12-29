using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public partial class DatEditorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("// todo\r\n")]
    public async Task BlocklessDatFile_KeepsOneEditableRow(string body)
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", body));
        await vm.TrySelectRowAsync(Assert.Single(vm.Rows));
        Assert.True(vm.IsRawEditable);

        vm.ApplyEditorText(body + TwoItems);
        Assert.Equal(2, vm.Rows.Count);
        Assert.NotEmpty(vm.Form!.Sections);
    }

    [Theory]
    [InlineData("weapontype", "WP_BLASTER", "weaponclass\tweapon_x")]
    [InlineData("ammo", "AMMO_BLASTER", "ammomax\t300")]
    public async Task LeadingKey_IsInsertedFirstAndWarnedAboutWhenLate(string key, string value, string other)
    {
        string body = "{\r\n// note\r\n\t" + other + "\r\n}\r\n";
        var (vm, profile) = await LoadAsync(WriteFile("weapons.dat", body));
        await vm.TrySelectRowAsync(vm.Rows.Single());
        Field(vm, key).Value = value;
        vm.Form!.Commit();

        var file = profile.Files.Single();
        Assert.Equal("{\r\n// note\r\n\t" + key + "\t" + value + "\r\n\t" + other + "\r\n}\r\n",
            file.Document.Serialize());

        var templates = TestApp.Templates();
        var template = templates.FindForFile("weapons.dat")!;
        Assert.DoesNotContain(FileDiagnosticsService.Scan(file.Document, template, templates.Enums),
            i => i.Message.Contains("must be the first key"));
        var late = FaParser.Parse("{\n\t" + other + "\n\t" + key + "\t" + value + "\n}\n");
        var issue = Assert.Single(FileDiagnosticsService.Scan(late, template, templates.Enums),
            i => i.Message.Contains("must be the first key"));
        Assert.Equal(DiagnosticSeverity.Warning, issue.Severity);
    }

    [Theory]
    [InlineData("a.npc")]
    [InlineData("a.sab")]
    public void AnonymousBlocksInNamedFormats_DoNotBecomeRows(string name)
    {
        string path = WriteFile(name, "{\n}\nDA2\n{\n}\n");
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        new FileService().LoadLooseFiles(profile, [path]);

        var entry = Assert.Single(profile.BuildEntries(TestApp.Templates()));
        Assert.Equal("DA2", entry.BlockPath);
        Assert.Equal("DA2", entry.ResolveBlock()!.Key);
    }

    [Fact]
    public async Task CommentedBlockHeaders_AreNamedRowsAndEditInPlace()
    {
        const string body = "DA1 //saberstyle 1 blue\r\n{\r\n\thealth\t150\r\n}\r\n" +
                            "DA2\t// two\r\n\r\n// gap\r\n{\r\n\thealth\t150\r\n}\r\n";
        var (vm, profile) = await LoadAsync(WriteFile("horde.npc", body));
        Assert.Equal(["DA1", "DA2"], vm.Rows.Select(r => r.DisplayName).ToArray());
        Assert.Equal(body, profile.Files.Single().Document.Serialize());

        await vm.TrySelectRowAsync(vm.Rows[1]);
        Field(vm, "health").Value = "200";
        vm.Form!.Commit();
        int last = body.LastIndexOf("150");
        Assert.Equal(body[..last] + "200" + body[(last + 3)..], profile.Files.Single().Document.Serialize());
    }

    [Fact]
    public async Task ModelPreview_UsesTheSelectedAnonymousBlock()
    {
        var file = new GameFile(System.Text.Encoding.ASCII.GetBytes(
            "{\n\tworldmodel\tmodels/a.md3\n}\n{\n\tworldmodel\tmodels/b.md3\n}\n{\n\tcount\t1\n}\n"),
            "items.dat", null, null, 0);
        var profile = new GameProfile(new ProfileSettings { Name = "t" });
        var preview = new ModelPreviewViewModel((_, _, _) =>
            Task.FromException<JediEdit.Rendering.ModelPreviewScene>(new InvalidDataException())) { Active = true };

        foreach (var (index, expected) in new[] { (0, "models/a.md3"), (1, "models/b.md3"), (2, "") })
        {
            preview.SetContext(profile, new GameEntry(file) { BlockIndex = index });
            await preview.Loading;
            Assert.Equal(expected, preview.Path);
        }
    }

    [Fact]
    public async Task FormCommitLeavesUnrelatedPendingDiagnosticsToTheBackgroundPass()
    {
        var (vm, _) = await LoadAsync(WriteFile("items.dat", TwoItems));
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.BlockIndex == 0));
        var sibling = vm.Rows.Single(r => r.Entry.BlockIndex == 1);
        // Reproduce the interval between publishing columns and the first batch of diagnostics.
        sibling.NeedsChecks = true;
        int refreshes = 0;
        sibling.GridValues.PropertyChanged += (_, _) => refreshes++;

        Field(vm, "count").Value = "23";
        vm.Form!.Commit();

        Assert.True(sibling.IsModified);
        Assert.Equal(sibling.Entry.File.Revision, sibling.Revision);
        Assert.True(sibling.NeedsChecks);
        Assert.Equal(0, refreshes);
    }

    [Fact]
    public async Task IncrementalEditsMatchAllRowsOfFreshRebuild()
    {
        var (vm, profile) = await LoadAsync(WriteFile("items.dat", TwoItems));
        var file = Assert.Single(profile.Files);
        await vm.TrySelectRowAsync(vm.Rows.Single(r => r.Entry.BlockIndex == 0));
        var other = vm.Rows.Single(r => r.Entry.BlockIndex == 1);
        int refreshed = 0;
        other.GridValues.PropertyChanged += (_, _) => refreshed++;
        var target = other.Entry.ResolveBlock()!;
        int offset = file.Document.OffsetOf(target);

        void Compare()
        {
            var fresh = TestApp.CreateViewModel();
            fresh.SetActiveProfile(profile);
            static object[] Snapshot(MainViewModel model) => model.Rows.OrderBy(r => r.Entry.BlockIndex)
                .Select(r => (object)new { r.DisplayName, r.IsModified, r.DiagnosticsBadge, r.HasMajorIssue,
                    r.DuplicateDisplay, r.IsShadowed, r.MajorIssueTooltip, r.IssueSortKey,
                    Values = string.Join("|", model.ActiveGridColumns.Select(c => r.GridValues[c.Field])) }).ToArray();
            fresh.SelectedFileTypeTab = fresh.FileTypeTabs.Single(t => t.Id == "items.dat");
            vm.SelectedFileTypeTab = vm.FileTypeTabs.Single(t => t.Id == "items.dat");
            Assert.Equal(Snapshot(fresh), Snapshot(vm));
        }

        Field(vm, "count").Value = "100";
        vm.Form!.Commit();
        Assert.Equal(offset + 2, file.Document.OffsetOf(target));
        Assert.Equal(0, refreshed);
        Compare();
        Field(vm, "classname").Value = "item_medpak";
        vm.Form!.Commit();
        Assert.True(other.HasMajorIssue);
        Assert.Equal(1, refreshed);
        Compare();
        Field(vm, "classname").Value = "new_name";
        vm.Form!.Commit();
        Assert.False(other.HasMajorIssue);
        Assert.Equal(2, refreshed);
        Compare();
        vm.ApplyEditorText(file.CurrentText + "{\r\n\tclassname\tnew_name\r\n}\r\n");
        Assert.Equal(3, vm.Rows.Count);
        Compare();
        vm.RevertAllUnsavedChanges();
        Assert.Equal(2, vm.Rows.Count);
        Compare();
    }
}
