namespace JediEdit.Tests;

public sealed class PlanCheckerTests
{
    private static IReadOnlyList<string> Check(params (string Path, string Text)[] files)
    {
        var markdown = files.ToDictionary(f => f.Path, f => f.Text, StringComparer.Ordinal);
        return PlanChecker.Check(markdown, new HashSet<string>(markdown.Keys, StringComparer.Ordinal));
    }

    private static string Table(params string[] rows) => string.Join("\n",
        "| Task | Status | Size | Requires | Deliverable and acceptance check |",
        "| --- | --- | --- | --- | --- |",
        string.Join("\n", rows));

    private static string Row(string id, string status, string requires, string deliverable = "Do the thing.") =>
        $"| {id} | {status} | S | {requires} | {deliverable} |";

    [Fact]
    public void CleanPlan_HasNoProblems()
    {
        var problems = Check(
            ("docs/plans/a.md", "## Own Heading\n\n" + Table(
                Row("AAA-01", "Done", "—"),
                Row("AAA-02", "Ready", "AAA-01")) + "\n\n[Section](b.md#section-one) and [Self](#own-heading)\n"),
            ("docs/plans/b.md", "## Section One\n"));

        Assert.Empty(problems);
    }

    [Fact]
    public void DuplicateId_IsReported()
    {
        var problems = Check(
            ("docs/plans/a.md", Table(Row("AAA-01", "Ready", "—"))),
            ("docs/plans/b.md", Table(Row("AAA-01", "Done", "—"))));

        Assert.Contains(problems, p => p.Contains("Duplicate task ID AAA-01"));
    }

    [Fact]
    public void UnknownStatus_IsReported()
    {
        var problems = Check(("docs/plans/a.md", Table(Row("AAA-01", "Doing", "—"))));

        Assert.Contains(problems, p => p.Contains("Unknown status 'Doing' for AAA-01"));
    }

    [Fact]
    public void UnknownDependency_IsReported()
    {
        var problems = Check(("docs/plans/a.md", Table(Row("AAA-01", "Proposed", "ZZ-99"))));

        Assert.Contains(problems, p => p.Contains("Unknown dependency ZZ-99 of AAA-01"));
    }

    [Fact]
    public void ToRangeDependency_Expands()
    {
        var rows = new[]
        {
            Row("SAVE-01", "Done", "—"),
            Row("SAVE-02", "Done", "—"),
            Row("SAVE-03", "Done", "—"),
            Row("AAA-01", "Ready", "SAVE-01 to SAVE-03"),
        };

        Assert.Empty(Check(("docs/plans/a.md", Table(rows))));
    }

    [Fact]
    public void ToRangeDependency_MissingMiddle_IsReported()
    {
        var rows = new[]
        {
            Row("SAVE-01", "Done", "—"),
            Row("SAVE-03", "Done", "—"),
            Row("AAA-01", "Ready", "SAVE-01 to SAVE-03"),
        };

        var problems = Check(("docs/plans/a.md", Table(rows)));

        Assert.Contains(problems, p => p.Contains("Unknown dependency SAVE-02 of AAA-01"));
    }

    [Fact]
    public void ShortEnDashRange_ExpandsOnlyToPrefixedIds()
    {
        var problems = Check(("docs/plans/a.md", Table(
            Row("AAA-14", "Done", "—"),
            Row("AAA-16", "Done", "—"),
            Row("BBB-01", "Ready", "AAA-14–16"))));

        Assert.Contains("Unknown dependency AAA-15 of BBB-01", Assert.Single(problems));
    }

    [Theory]
    [InlineData("| AAA_01 | Doing | S | ZZ-99 | Do the thing. |", "AAA_01")]
    [InlineData("| AAA-01 | Ready |", "AAA-01")]
    public void UnreadableRow_IsReported(string row, string name)
    {
        var problem = Assert.Single(Check(("docs/plans/a.md", Table(row))));

        Assert.Contains($"Unreadable task row '{name}' in docs/plans/a.md:3", problem);
    }

    [Fact]
    public void EnDashRangesWithArchiveIds_AreAllowed()
    {
        var problems = Check(
            ("docs/plans/a.md", Table(Row("AAA-01", "Proposed", "10–13, C1–C3"))),
            ("docs/archive/model-viewer-plan.md",
                "### 10. Ten\n\n### 11. Eleven\n\n### 12. Twelve\n\n### 13. Thirteen\n\n" +
                "| C1 | a |\n| C2 | b |\n| C3 | c |\n"));

        Assert.Empty(problems);
    }

    [Fact]
    public void Cycle_IsReported()
    {
        var problems = Check(("docs/plans/a.md", Table(
            Row("AAA-01", "Proposed", "BBB-01"),
            Row("BBB-01", "Proposed", "AAA-01"))));

        var cycle = Assert.Single(problems);
        Assert.Contains("Dependency cycle", cycle);
        Assert.Contains("AAA-01", cycle);
        Assert.Contains("BBB-01", cycle);
    }

    [Fact]
    public void ReadyWithUnfinishedDependency_IsReported()
    {
        var problems = Check(("docs/plans/a.md", Table(
            Row("AAA-01", "Ready", "BBB-01"),
            Row("BBB-01", "Proposed", "—"),
            Row("CCC-01", "Ready", "DDD-01"),
            Row("DDD-01", "Done", "—"))));

        Assert.Contains(problems, p => p.Contains("Ready task AAA-01 depends on BBB-01 which is Proposed"));
        Assert.DoesNotContain(problems, p => p.Contains("CCC-01"));
    }

    [Fact]
    public void ReadyPhaseWithOpenStep_IsReported()
    {
        var problems = Check(("docs/plans/a.md",
            "| Phase | Status | Requires |\n| --- | --- | --- |\n" +
            "| MAP-01 | In progress | — |\n| MAP-02 | Ready | MAP-01.01 and MAP-01.02 |\n\n" +
            "- [x] **MAP-01.01** Finished.\n- [ ] **MAP-01.02** Open.\n"));

        Assert.Contains("Ready task MAP-02 depends on MAP-01.02 which is not ticked", Assert.Single(problems));
    }

    [Fact]
    public void BlockedPhase_CanGiveItsReasonInRequires()
    {
        var problems = Check(("docs/plans/a.md",
            "| Phase | Status | Requires |\n| --- | --- | --- |\n" +
            "| MAP-01 | Blocked | Waits for baseline repositories |\n| MAP-02 | Blocked | — |\n"));

        Assert.Contains("Blocked task MAP-02", Assert.Single(problems));
    }

    [Fact]
    public void BlockedWithoutDependencyOrReason_IsReported()
    {
        var problems = Check(("docs/plans/a.md", Table(
            Row("AAA-01", "Done", "—"),
            Row("BBB-01", "Blocked", "—"),
            Row("CCC-01", "Blocked", "—", "Waits for external data."),
            Row("DDD-01", "Blocked", "AAA-01"))));

        var blocked = Assert.Single(problems, p => p.Contains("Blocked task"));
        Assert.Contains("BBB-01", blocked);
    }

    [Fact]
    public void BrokenLinkAndAnchor_AreReported()
    {
        var problems = Check(
            ("docs/plans/a.md", "[Missing](missing.md) [Bad](b.md#no-such-heading) [Good](b.md#real-heading)\n"),
            ("docs/plans/b.md", "## Real Heading\n"));

        Assert.Contains(problems, p => p.Contains("Broken link 'missing.md'"));
        Assert.Contains(problems, p => p.Contains("Broken anchor 'b.md#no-such-heading'"));
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void AnchorsOutsideDocs_AreChecked()
    {
        var docs = new Dictionary<string, string>
        {
            ["docs/plans/a.md"] = "[Good](../../AGENTS.md#invariants) [Bad](../../AGENTS.md#gone) [Unread](../../README.md#any)\n",
        };
        var linked = new Dictionary<string, string> { ["AGENTS.md"] = "## Invariants\n\n[Not checked](missing.md)\n" };

        var problems = PlanChecker.Check(docs, new HashSet<string> { "docs/plans/a.md", "AGENTS.md", "README.md" }, linked);

        Assert.Equal(2, problems.Count);
        Assert.Contains("Broken anchor '../../AGENTS.md#gone'", problems[0]);
        Assert.Contains("Unchecked anchor '../../README.md#any'", problems[1]);
    }

    [Fact]
    public void ArchiveAndResearchLinks_CheckFileExistenceOnly()
    {
        var problems = Check(
            ("docs/plans/a.md", "## Real Heading\n"),
            ("docs/archive/old.md", "[Stale anchor](../plans/a.md#bogus-anchor)\n"),
            ("docs/research/r.md", "[Gone](missing.md)\n"));

        var problem = Assert.Single(problems);
        Assert.Contains("docs/research/r.md", problem);
        Assert.Contains("missing.md", problem);
    }

    [Fact]
    public void RealPlans_HaveNoProblems()
    {
        string root = TestPaths.RepoRoot;
        var markdown = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            markdown[relative] = File.ReadAllText(file);
        }

        var existing = new HashSet<string>(markdown.Keys, StringComparer.Ordinal);
        var linked = new Dictionary<string, string>(StringComparer.Ordinal);
        var skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", "obj", "bin", "ExampleFiles" };
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Split('/').Any(skipped.Contains))
                continue;
            existing.Add(relative);
            if (relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !markdown.ContainsKey(relative))
                linked[relative] = File.ReadAllText(file);
        }

        var problems = PlanChecker.Check(markdown, existing, linked);

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
