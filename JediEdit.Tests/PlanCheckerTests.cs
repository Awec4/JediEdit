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
    public void RejectedTask_ReservesItsIdOutsideTheRoadmapAndRemainingWork()
    {
        var docs = new Dictionary<string, string>
        {
            ["docs/plans/a.md"] = Table(Row("AAA-01", "Rejected", "—", "Obsolete format."),
                Row("AAA-02", "Done", "—")),
            ["docs/ROADMAP.md"] = "## Ready to progress\n\nAll 0 Ready tasks are listed here."
        };
        Assert.Empty(PlanChecker.Check(docs, docs.Keys.ToHashSet(), null, out var report));
        Assert.Contains("1 Rejected", report);
        Assert.DoesNotContain("AAA-01", report);
    }

    [Theory]
    [InlineData("Blocked")]
    [InlineData("Ready")]
    public void OpenTask_CannotDependOnRejectedWork(string status)
    {
        var problems = Check(("docs/plans/a.md", Table(Row("AAA-01", "Rejected", "—"),
            Row("AAA-02", status, "AAA-01"))));
        Assert.Contains("AAA-02 depends on rejected task AAA-01", Assert.Single(problems));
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

        var dependency = Assert.Single(problems, p => p.StartsWith("Unknown dependency"));
        Assert.Contains("AAA-15 of BBB-01", dependency);
    }

    [Fact]
    public void FencedExample_DoesNotHideFollowingTaskTable()
    {
        string example = Table(Row("AAA-01", "Unknown", "—"));
        string actual = Table(Row("AAA-01", "Ready", "—"));
        var plan = $"```markdown\n{example}\n```\n{actual}\n";

        Assert.Empty(Check(("docs/plans/a.md", plan)));
    }

    [Fact]
    public void TaskNumbers_SpanPlansAndIgnoreExamples()
    {
        var problems = Check(
            ("docs/plans/a.md", Table(Row("AAA-01", "Done", "—")) +
                "\n\nSee **AAA-02** and BBB-09.\n```\nCCC-01\n```"),
            ("docs/plans/b.md", Table(Row("AAA-03", "Done", "—"))));

        Assert.Contains(problems, p => p.Contains("expected AAA-02"));
        Assert.Contains(problems, p => p.Contains("Undefined task AAA-02"));
        Assert.Contains(problems, p => p.Contains("Undefined task BBB-09"));
        Assert.Equal(3, problems.Count);
    }

    [Theory]
    [InlineData("Do AAA-01 before AAA-02.")]
    [InlineData("AAA-02 needs AAA-01.")]
    [InlineData("AAA-02 depends on AAA-01.")]
    [InlineData("AAA-02 after AAA-01")]
    [InlineData("### AAA-02 Next\n\nWaits for AAA-01.")]
    public void ExplicitDependencyInProse_MustBeInTable(string statement)
    {
        string Plan(string requires) => Table(Row("AAA-01", "Done", "—"),
            Row("AAA-02", "Ready", requires)) + "\n\n" + statement;

        Assert.Contains("AAA-02 omits AAA-01", Assert.Single(Check(("docs/plans/a.md", Plan("—")))));
        Assert.Empty(Check(("docs/plans/a.md", Plan("AAA-01"))));
    }

    [Fact]
    public void ProseList_ChecksEveryPrerequisite()
    {
        var plan = Table(Row("AAA-01", "Done", "—"), Row("AAA-02", "Done", "—"),
            Row("AAA-03", "Ready", "AAA-01")) + "\n\nAAA-03 requires AAA-01 and AAA-02.";
        Assert.Contains("AAA-03 omits AAA-02", Assert.Single(Check(("docs/plans/a.md", plan))));
    }

    [Fact]
    public void ArchivedTaskTables_KeepCompletedIdsAndRejectUnfinishedWork()
    {
        var problems = Check(("docs/archive/completed.md", Table(Row("AAA-01", "Done", "—"),
                Row("AAA-02", "Ready", "AAA-01"))),
            ("docs/plans/b.md", Table(Row("BBB-01", "Ready", "AAA-01"))));
        Assert.Contains("Archived task AAA-02 must be Done", Assert.Single(problems));
    }

    [Fact]
    public void ArchiveRow_CannotRedefineAnActiveTask()
    {
        var problems = Check(("docs/plans/a.md", Table(Row("R5", "Proposed", "—"))),
            ("docs/archive/model-viewer-plan.md", "| R5 | Old scope |"));

        Assert.Contains("Duplicate task ID R5", Assert.Single(problems));
    }

    [Fact]
    public void Roadmap_DistinguishesListedTasksFromPrerequisites()
    {
        var plan = Table(Row("AAA-01", "Ready", "—"), Row("AAA-02", "Blocked", "AAA-01"),
            Row("AAA-03", "Blocked", "AAA-01")) + "\n\n### AAA-01 Start\n\n## Group";
        var roadmap = """
            ## Ready to progress
            All 1 Ready tasks
            | [AAA-01](plans/a.md#aaa-01-start) | S | Start |
            ## Not ready yet
            ### Blocked
            - [AAA-02–03](plans/a.md#group) use AAA-01.
            """;
        IReadOnlyList<string> Review(string text) => Check(("docs/plans/a.md", plan), ("docs/ROADMAP.md", text));

        Assert.Empty(Review(roadmap));
        var problems = Review(roadmap.Replace("All 1", "All 2").Replace("| S |", "| M |")
            .Replace("aaa-01-start", "group").Replace("### Blocked", "### Proposed")
            .Replace("AAA-02–03", "AAA-02, AAA-02"));
        Assert.Contains(problems, p => p.Contains("report all 1 Ready"));
        Assert.Contains(problems, p => p.Contains("size for AAA-01"));
        Assert.Contains(problems, p => p.Contains("task heading"));
        Assert.Contains(problems, p => p.Contains("AAA-02 as Proposed"));
        Assert.Contains(problems, p => p.Contains("Repeated roadmap entry AAA-02"));
        Assert.Contains(problems, p => p.Contains("Missing Blocked task AAA-03"));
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
    public void DependencyReport_OnlyCountsNewlyEligibleBlockedTasks()
    {
        var plan = Table(
            Row("AAA-01", "Ready", "—"), Row("AAA-02", "Done", "—"),
            Row("AAA-03", "Blocked", "AAA-01–02, C1, MAP-01.01"),
            Row("AAA-04", "Blocked", "AAA-01, AAA-03"),
            Row("AAA-05", "Proposed", "AAA-01"), Row("AAA-06", "Deferred", "AAA-01"),
            Row("AAA-07", "Blocked", "AAA-01, MAP-01.02"),
            Row("AAA-08", "Blocked", "Waits for manual approval"),
            Row("AAA-09", "Blocked", "AAA-02"),
            Row("MAP-01", "Proposed", "—")) +
            "\n\n- [x] **MAP-01.01** Tested\n- [ ] **MAP-01.02** Open";
        var docs = new Dictionary<string, string>
        {
            ["docs/plans/a.md"] = plan,
            ["docs/archive/model-viewer-plan.md"] = "| C1 | Done |"
        };
        Assert.Empty(PlanChecker.Check(docs, docs.Keys.ToHashSet(), null, out var report));
        Assert.Contains("| [AAA-01](../../docs/plans/a.md) | S | 1 | [AAA-03]", report);
        Assert.Contains("[AAA-01](../../docs/plans/a.md), [AAA-03]", report);
        Assert.Contains("[AAA-01](../../docs/plans/a.md), MAP-01.02", report);
        Assert.Contains("External decision", report);
        Assert.Contains("Review status", report);
        docs["docs/plans/a.md"] = plan + "\n\n### AAA-01 Build the view\n";
        Assert.Empty(PlanChecker.Check(docs, docs.Keys.ToHashSet(), null, out var linked));
        Assert.Contains("[AAA-01 Build the view](../../docs/plans/a.md#aaa-01-build-the-view)", linked);

        docs["docs/plans/a.md"] = plan.Replace("AAA-01 | Ready", "AAA-01 | Done");
        Assert.Empty(PlanChecker.Check(docs, docs.Keys.ToHashSet(), null, out var updated));
        Assert.Contains("[AAA-03](../../docs/plans/a.md) | Blocked | Review status | [AAA-04]", updated);
        Assert.DoesNotContain("[AAA-01]", updated);
    }

    [Fact]
    public void Verification_SeparatesBuildsAndPlatformsAndRejectsUnscopedPasses()
    {
        const string header = """
            | Task | Build | Platform | Runtime or backend | Check | Result | Evidence | Follow-up |
            | --- | --- | --- | --- | --- | --- | --- | --- |
            """;
        const string row = "| AAA-01 | 123abcd | Windows | ANGLE | Capture | Passed | [Run](plans/a.md) | — |";
        IReadOnlyList<string> Review(params string[] entries) => Check(
            ("docs/plans/a.md", Table(Row("AAA-01", "Done", "—"))),
            ("docs/verification.md", header + "\n" + string.Join("\n", entries)));

        Assert.Empty(Review(row, row.Replace("Windows", "Linux"), row.Replace("123abcd", "abc1234")));
        Assert.Contains("Duplicate verification", Assert.Single(Review(row, row)));
        Assert.Contains("requires a commit", Assert.Single(Review(row.Replace("123abcd", "unknown"))));
        Assert.Contains("requires a commit", Assert.Single(Review(row.Replace("Windows", "unknown"))));
        Assert.Contains("Missing verification follow-up", Assert.Single(Review(row.Replace("Passed", "Skipped"))));
        Assert.Contains("Unknown verification task", Assert.Single(Review(row.Replace("AAA-01", "AAA-02"))));
        Assert.Contains("Missing evidence link", Assert.Single(Review(row.Replace("[Run](plans/a.md)", "none"))));
        Assert.Contains("Malformed verification record", Assert.Single(Review("| AAA-01 |")));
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

        Assert.Contains("docs/ROADMAP.md", markdown.Keys);
        Assert.Contains("docs/verification.md", markdown.Keys);
        var problems = PlanChecker.Check(markdown, existing, linked, out var report);

        Assert.True(problems.Count == 0, string.Join("\n", problems));
        var folder = Directory.CreateDirectory(Path.Combine(root, "obj", "agent"));
        string path = Path.Combine(folder.FullName, "dependencies.md");
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, report);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
