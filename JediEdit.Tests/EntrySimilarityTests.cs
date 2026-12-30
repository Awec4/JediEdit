using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using Xunit;

namespace JediEdit.Tests;

public sealed class EntrySimilarityTests
{
    private const string Body = "model storm\nhealth 100\narmor 50\nunknown a\nunknown b\n";
    private static GameEntry Entry(string name, string text) =>
        new(new GameFile(Encoding.UTF8.GetBytes(text), name, null, name, 0));

    [Fact]
    public void FormattingIsEquivalentAndCachedEditsUseFreshValues()
    {
        var a = Entry("a.mbch", Body);
        var b = Entry("other.mbch", "// note\r\n" + Body.Replace(" ", "\t").Replace("\n", "\r\n"));
        var engine = new EntrySimilarity();
        var matches = engine.Prepare([a, b, Entry("a.npc", Body)], 95, TestContext.Current.CancellationToken)();
        Assert.True(Assert.Single(matches[a]).Equivalent);
        Assert.False(b.File.HasPendingEdits);
        b.File.ReplaceDocument(b.File.ParseText(Body.Replace("100", "80") + "extra 3\n"));
        Assert.Empty(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken)());
        var match = Assert.Single(engine.Prepare([a, b], 60, TestContext.Current.CancellationToken)()[a]);
        Assert.Equal((4, 1, 1), (match.Matching, match.Changed, match.Unpaired));
        Assert.Equal(100d * 4 / 6, match.Percent, 5);
    }

    [Fact]
    public void RepeatedFieldsAndOrderedStagesKeepTheirPositions()
    {
        var a = Entry("a.shader", "m\n{\n{\nmap a\n}\n{\nmap b\n}\n}\n");
        var b = Entry("b.shader", "m\n{\n{\nmap b\n}\n{\nmap a\n}\n}\n");
        var engine = new EntrySimilarity();
        Assert.Empty(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken, a)());
        var c = Entry("a.mbch", Body);
        var d = Entry("b.mbch", Body.Replace("unknown a\nunknown b", "unknown b\nunknown a"));
        Assert.Equal(2, Assert.Single(engine.Prepare([c, d], 50, TestContext.Current.CancellationToken, c)()[c]).Changed);
    }

    [Fact]
    public async Task SimilarSearchRanksWinnersAndRestoresFilters()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        foreach (string name in new[] { "anchor", "variant", "copy", "copy", "other" })
            profile.AddFile(Entry(name + ".mbch", name switch
            {
                "variant" => Body.Replace("100", "99"),
                "other" => "different text",
                _ => Body
            }).File);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        var other = vm.Rows.Last();
        await vm.ShowSimilarAsync(other);
        Assert.False(vm.IsShowingRelated);
        vm.FilterText = "anchor";
        var anchor = Assert.Single(vm.Rows);
        await vm.TrySelectRowAsync(anchor);
        await vm.ShowSimilarAsync(anchor);
        Assert.Equal(3, vm.Rows.Count);
        Assert.True(vm.Rows[1].IsWinner);
        Assert.Equal("Equivalent", vm.Rows[1].DuplicateDisplay);
        Assert.Contains("1 changed", vm.Rows[2].DuplicateTooltip);
        await vm.ClearRelatedAsync();
        Assert.Same(anchor, Assert.Single(vm.Rows));
        Assert.Same(anchor, vm.SelectedRow);
    }

    [Fact]
    public async Task ProfileReviewSeparatesExactEquivalentAndNearAndRefreshesAfterEdits()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        foreach (var (name, body) in new[] { ("a", Body), ("b", Body), ("c", "// note\n" + Body),
                     ("d", Body.Replace("100", "90")) })
            profile.AddFile(Entry(name + ".cfg", body).File);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.SimilarityScan;
        vm.SelectedRowFilter = RowFilter.Equivalent;
        Assert.Equal(3, vm.Rows.Count);
        Assert.Single(vm.Rows[0].Similarities);
        vm.SelectedRowFilter = RowFilter.Near;
        Assert.Empty(vm.Rows);
        vm.SimilarityThreshold = 80;
        await vm.SimilarityScan;
        Assert.Equal(4, vm.Rows.Count);
        var variant = vm.Rows.Last();
        await vm.TrySelectRowAsync(variant);
        vm.DuplicatesActive = true;
        Assert.Equal(3, vm.DuplicateItems.Count);
        Assert.Contains("1 changed", vm.DuplicateItems[0].Relationship);
        Assert.False(variant.Entry.HasDuplicates);
        Assert.False(vm.CompareEntries(variant.Entry, vm.Rows[0].Entry, TestContext.Current.CancellationToken).CanRevert);
        vm.ApplyEditorText("other 0\n");
        await vm.SimilarityScan;
        Assert.Empty(vm.Rows);
        Assert.False(variant.HasDuplicates);
    }

    [Fact]
    public async Task DefaultThresholdFlagsRenamedVariantsWithoutChangingOverridePriority()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        var body = string.Concat(Enumerable.Range(0, 20).Select(i => $"field{i} value{i}\n"));
        profile.AddFile(Entry("actor.cfg", "completely different\n").File);
        profile.AddFile(Entry("actor.cfg", body).File);
        profile.AddFile(Entry("renamed.cfg", body.Replace("value0", "changed")).File);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.SimilarityScan;
        var shadowed = vm.Rows.Single(r => r.IsShadowed);
        Assert.Empty(shadowed.Similarities);
        var winner = vm.Rows.Single(r => r.IsWinner);
        Assert.True(winner.HasConflict);
        Assert.Equal(95, Assert.Single(winner.Similarities).Percent);
        await vm.ShowRelatedAsync(winner);
        Assert.Equal(3, vm.Rows.Count);
        await vm.ClearRelatedAsync();
        await vm.ShowSimilarAsync(winner);
        Assert.Equal(2, vm.Rows.Count);
        Assert.DoesNotContain(shadowed, vm.Rows);
        Assert.False(vm.HasUnsavedChanges);
    }

    [Fact]
    public void DefinitionMatchesCanSurviveDifferentFileAndBlockNames()
    {
        var a = GameEntry.ForBlocks(Entry("first.npc", $"alpha\n{{\n{Body}}}\n").File, false).Single();
        var b = GameEntry.ForBlocks(Entry("other.npc", $"beta\n{{\n{Body}}}\n").File, false).Single();
        var results = new EntrySimilarity().Prepare([a, b], 95, TestContext.Current.CancellationToken)();
        var match = Assert.Single(results[a]);
        Assert.Same(b, match.Entry);
        Assert.True(match.Equivalent);
        Assert.False(match.WholeFile);
    }

    [Fact]
    public async Task SearchLimitsTiesByPathAndDoesNotRankUnrelatedNames()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        profile.AddFile(Entry("selected.cfg", Body).File);
        foreach (int i in Enumerable.Range(1, 25).Reverse())
            profile.AddFile(Entry($"match{i:D2}.cfg", Body).File);
        profile.AddFile(Entry("selected2.cfg", "unrelated word").File);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.ShowSimilarAsync(vm.Rows[0]);
        Assert.Equal(21, vm.Rows.Count);
        Assert.Equal("match01.cfg", vm.Rows[1].Entry.DisplayName);
        Assert.Equal("match20.cfg", vm.Rows.Last().Entry.DisplayName);
    }

    [Fact]
    public void TinyAndBoilerplateMatchesRequireExplicitSearch()
    {
        var a = Entry("a.cfg", "a 0\nb 1\nc 1\nd 0\n");
        var b = Entry("b.cfg", a.File.CurrentText);
        var engine = new EntrySimilarity();
        Assert.Empty(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken)());
        Assert.True(Assert.Single(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken, a)()[a]).Equivalent);
    }

    [Fact]
    public void BareZeroAndOneValuesAreNotEvidence()
    {
        var a = Entry("a.shader", "m\n{\n0\n1\n0\n1\n}\n");
        var b = Entry("b.shader", a.File.CurrentText);
        var engine = new EntrySimilarity();
        Assert.Empty(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken)());
        Assert.True(Assert.Single(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken, a)()[a]).Equivalent);
    }

    [Fact]
    public void KeyCasingDoesNotAffectEquivalence()
    {
        var a = Entry("a.cfg", Body);
        var b = Entry("b.cfg", Body.Replace("model", "MODEL").Replace("health", "HEALTH"));
        var engine = new EntrySimilarity();
        var match = Assert.Single(engine.Prepare([a, b], 95, TestContext.Current.CancellationToken)()[a]);
        Assert.True(match.Equivalent);
    }

    [Fact]
    public async Task RebuildKeepsSimilaritiesRemappedToTheNewEntries()
    {
        var profile = new GameProfile(new ProfileSettings { Name = "test" });
        profile.AddFile(Entry("a.cfg", "// note\n" + Body).File);
        profile.AddFile(Entry("b.cfg", Body).File);
        var vm = TestApp.CreateViewModel();
        vm.SetActiveProfile(profile);
        await vm.SimilarityScan;
        var second = vm.Rows.Single(r => r.Entry.DisplayName == "b.cfg");
        Assert.True(Assert.Single(second.Similarities).Equivalent);

        // Edit a, then revert it synchronously. The revert rebuilds rows from the
        // previous ones (fresh GameEntry instances) and schedules a fresh scan
        // after a debounce; b's carried-over match must already point at a's new
        // entry, before that scan runs. (a's own row is not carried over: its
        // revision changed, so only b's match can be remapped.)
        var first = vm.Rows.Single(r => r.Entry.DisplayName == "a.cfg");
        await vm.TrySelectRowAsync(first);
        vm.ApplyEditorText(Body.Replace("100", "90"));
        vm.RevertAllUnsavedChanges();

        var rebuiltSecond = vm.Rows.Single(r => r.Entry.DisplayName == "b.cfg");
        Assert.NotSame(second.Entry, rebuiltSecond.Entry);
        var match = Assert.Single(rebuiltSecond.Similarities);
        Assert.Same(vm.Rows.Single(r => r.Entry.DisplayName == "a.cfg").Entry, match.Entry);
        Assert.True(match.Equivalent);
        await vm.SimilarityScan;
    }
}
