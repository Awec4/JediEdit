using JediEdit.Services;
using JediEdit.ViewModels;

namespace JediEdit.Tests;

public sealed class LinkedClassDiagnosticsTests : TempFolderTests
{
    private readonly MainViewModel _vm = TestApp.CreateViewModel();

    private async Task SelectAsync(string path) =>
        Assert.True(await _vm.TrySelectRowAsync(_vm.Rows.Single(r => r.Entry.File.EntryPath == path)));

    [Theory]
    [InlineData("mbtc", "mbch")]
    [InlineData("team", "scl")]
    public async Task MapShowsTeamErrorsOnceAndOpensTheTeamForRepair(string teamType, string classType)
    {
        string teamPath = $"side.{teamType}";
        _vm.Open(
            WriteText("arena.siege", "Red\n{\n UseTeam heroes\n}\nBlue\n{\n UseTeam side\n}\n"),
            WriteText(teamPath, "name heroes\n"),
            WriteText($"unused.{teamType}", "name unused\n"),
            WriteText($"scout.{classType}", "ClassInfo\n{\n name scout\n weapons 0\n uishader portrait\n}\n"));
        await _vm.RebuildRowsAsync();

        var map = _vm.Rows.Single(r => r.Extension == ".siege");
        var team = _vm.Rows.Single(r => r.Entry.File.EntryPath == teamPath);
        var expected = RowIssues.From([.. map.StoredIssues, .. team.StoredIssues]);
        Assert.Equal(expected.Badge, map.DiagnosticsBadge);
        Assert.Equal(expected.SortKey, map.IssueSortKey);
        Assert.True(map.HasMajorIssue);
        Assert.Contains(teamPath, map.MajorIssueTooltip);

        await SelectAsync("arena.siege");
        var issue = Assert.Single(_vm.DiagnosticIssues, i => i.Related != null && i.IsMajor);
        Assert.Same(team.Entry, issue.Related);
        Assert.Contains(teamPath, issue.Location);
        Assert.Equal(DiagnosticFixKind.None, issue.FixKind);
        Assert.NotEqual(DiagnosticJumpKind.None, await _vm.NavigateToDiagnosticAsync(issue));
        Assert.Same(team, _vm.SelectedRow);
        _vm.ApplyEditorText("name heroes\nClasses\n{\n class1 scout\n}\n");
        Assert.False(map.HasMajorIssue);
        Assert.DoesNotContain(teamPath, map.MajorIssueTooltip);
        await SelectAsync("arena.siege");
        Assert.DoesNotContain(_vm.DiagnosticIssues, i => i.Related == team.Entry && i.IsMajor);
        Assert.Equal(RowIssues.From(_vm.DiagnosticIssues).Badge, map.DiagnosticsBadge);
    }

    [Theory]
    [InlineData("mbtc", "mbch")]
    [InlineData("team", "scl")]
    public async Task GridCountsLinkedErrorsOnceBeforeSelectionAndTracksEdits(string teamType, string classType)
    {
        string teamPath = $"side.{teamType}";
        string classPath = $"first.{classType}";
        const string broken = "ClassInfo\n{\n name scout\n maxhealth \"20\n}\n";
        _vm.Open(
            WriteText("arena.siege", "Red\n{\n UseTeam heroes\n}\nBlue\n{\n UseTeam allies\n}\n"),
            WriteText(teamPath, "name heroes\nClasses\n{\n class1 Scout\n class2 first\n}\n"),
            WriteText($"other.{teamType}", "name allies\nClasses\n{\n class1 first\n}\n"),
            WriteText(classPath, broken));
        await _vm.RebuildRowsAsync();

        EntryRowViewModel Row(string path) => _vm.Rows.Single(r => r.Entry.File.EntryPath == path);
        var map = Row("arena.siege");
        var team = Row(teamPath);
        var scout = Row(classPath);
        Assert.True(scout.HasMajorIssue);
        foreach (var parent in new[] { team, map })
        {
            var expected = RowIssues.From([.. parent.StoredIssues, .. scout.StoredIssues]);
            Assert.Equal(expected.Badge, parent.DiagnosticsBadge);
            Assert.Equal(expected.SortKey, parent.IssueSortKey);
            Assert.Contains(classPath, parent.MajorIssueTooltip);
            Assert.True(RowFilter.MajorIssues.Matches(parent));
            Assert.DoesNotContain(_vm.ProfileDiagnosticIssues, i => i.Row == parent && i.Issue.IsMajor);
        }

        await SelectAsync(classPath);
        _vm.ApplyEditorText("ClassInfo\n{\n name scout\n weapons 0\n uishader portrait\n maxhealth 20\n}\n");
        Assert.False(team.HasMajorIssue);
        Assert.False(map.HasMajorIssue);
        Assert.DoesNotContain(classPath, map.MajorIssueTooltip);
        _vm.ApplyEditorText(broken);
        Assert.True(map.HasMajorIssue);

        await SelectAsync(teamPath);
        _vm.ApplyEditorText("name heroes\nClasses\n{\n class1 Scout\n}\n");
        await SelectAsync(classPath);
        _vm.ApplyEditorText(broken.Replace("scout", "renamed"));
        Assert.False(team.HasMajorIssue);
        Assert.True(map.HasMajorIssue);
        _vm.ApplyEditorText(broken);
        Assert.True(team.HasMajorIssue);

        await SelectAsync(teamPath);
        _vm.ApplyEditorText("name heroes\nClasses\n{\n class1 absent\n}\n");
        Assert.False(team.HasMajorIssue);
        Assert.True(map.HasMajorIssue);
        await SelectAsync("arena.siege");
        _vm.ApplyEditorText("Red\n{\n UseTeam heroes\n}\n");
        Assert.False(map.HasMajorIssue);
        Assert.Equal(RowIssues.From(_vm.DiagnosticIssues).Badge, map.DiagnosticsBadge);
    }

    [Fact]
    public async Task MapAndTeamShowEachClassOnceAndJumpToTheOriginalIssue()
    {
        _vm.Open(
            WriteText("arena.siege", "Red\n{\n UseTeam Heroes\n}\nBlue\n{\n UseTeam allies\n}\n"),
            WriteText("side.mbtc", "name heroes\nClasses\n{\n class1 Scout\n}\nSubclassesForClass1\n{\n subclass1 guard\n}\n"),
            WriteText("allies.mbtc", "name allies\nClasses\n{\n class1 first\n}\n"),
            WriteText("first.mbch", "ClassInfo\n{\n name scout\n healt 20\n}\n"),
            WriteText("guard.mbch", "ClassInfo\n{\n name guard\n health \"20\n}\n"),
            WriteText("unused.mbch", "ClassInfo\n{\n name unused\n healt 10\n}\n"));

        foreach (string path in new[] { "side.mbtc", "arena.siege" })
        {
            await SelectAsync(path);
            Assert.Contains("guard.mbch", _vm.SelectedRow!.MajorIssueTooltip);
            var linked = _vm.DiagnosticIssues.Where(i => i.Related != null).ToList();
            Assert.True(_vm.ShowDiagnosticsTab);
            Assert.Contains(linked, i => i.Location.Contains("guard.mbch") && i.IsMajor);
            Assert.DoesNotContain(linked, i => i.Location.Contains("unused.mbch"));
            Assert.All(linked, i => Assert.Equal(DiagnosticFixKind.None, i.FixKind));
            Assert.Single(linked, i => i.Code == DiagnosticCodes.UnknownKey && i.Location.Contains("first.mbch"));
        }

        Assert.False(_vm.HasUnsavedChanges);
        var issue = _vm.DiagnosticIssues.Single(i => i.Related?.File.EntryPath == "first.mbch" &&
            i.Code == DiagnosticCodes.UnknownKey);
        Assert.NotEqual(DiagnosticJumpKind.None, await _vm.NavigateToDiagnosticAsync(issue));
        Assert.Null(_vm.DiagnosticReturnProfileIssue);
        Assert.Equal("first.mbch", _vm.SelectedRow?.Entry.File.EntryPath);
        Assert.Contains(_vm.DiagnosticIssues, i => i.Code == issue.Code && i.FixKind != DiagnosticFixKind.None);
        _vm.ApplyEditorText("ClassInfo\n{\n name scout\n maxhealth 20\n}\n");
        await SelectAsync("arena.siege");
        Assert.DoesNotContain(_vm.DiagnosticIssues, i => i.Related?.File.EntryPath == "first.mbch" &&
            i.Code == DiagnosticCodes.UnknownKey);
    }

    [Fact]
    public async Task AcademyTeamUsesSclAndMapIdentifiesMissingReferences()
    {
        _vm.Open(
            WriteText("map.siege", "Red\n{\n UseTeam side\n}\nBlue\n{\n UseTeam absent\n}\n"),
            WriteText("side.team", "name red\nClasses\n{\n class1 Scout\n class2 lost\n}\n"),
            WriteText("one.scl", "ClassInfo\n{\n name scout\n bogus 1\n}\n"),
            WriteText("scout.mbch", "ClassInfo\n{\n name scout\n bogus 2\n}\n"));

        foreach (string path in new[] { "side.team", "map.siege" })
        {
            await SelectAsync(path);
            Assert.Contains(_vm.DiagnosticIssues, i => i.Related?.File.EntryPath == "one.scl" &&
                i.Code == DiagnosticCodes.UnknownKey);
            Assert.DoesNotContain(_vm.DiagnosticIssues, i => i.Related?.File.EntryPath == "scout.mbch");
            Assert.Contains(_vm.DiagnosticIssues, i => i.Location.Contains("side.team") &&
                i.Code == DiagnosticCodes.MissingAsset && i.Message.Contains("lost"));
        }
        Assert.Contains(_vm.DiagnosticIssues, i => i.Code == DiagnosticCodes.MissingAsset && i.Message.Contains("absent"));
    }
}
