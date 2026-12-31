# Platform and maintenance

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

The [test project](../../JediEdit.Tests/JediEdit.Tests.csproj) targets .NET 10, is an executable and uses xUnit v3.
Keep the dependency migration separate from optional UI changes.

## Platform decisions

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| PLAT-01 | Done | M | — | Move to xUnit v3 with the same tests and outcomes. See [details](#plat-01-xunit-v3). |
| PLAT-02 | Deferred | S | — | Assess DevTools licensing and confirm a release build has no unintended diagnostics dependency. |
| PLAT-03 | Deferred | M | — | Test themed controls for keyboard focus, contrast and layout across supported scales. |
| PLAT-04 | Done | S | — | Check links, task IDs and dependencies in these plans. See [details](#plat-04-plan-checker). |
| PLAT-05 | Done | M | — | Run the suite on Linux and offer a run without game files. See [details](#plat-05-test-environments). |
| PLAT-06 | Ready | S | PLAT-01, PLAT-05 | Reconcile migrated suite discovery and results with hosted Windows and Linux jobs at the same revision. |
| PLAT-07 | Ready | M | EDIT-02, EDIT-04, EDIT-05, EDIT-06 | Check navigation and focus announcements with Windows Narrator and record actual speech. |
| PLAT-08 | Blocked | M | MV-23, MV-44, pending Linux and macOS graphics sessions | Verify offscreen capture and native clipboard separately on each host. Record unsupported paths and missing environments. |

- **Avalonia DevTools** — `Avalonia.Diagnostics` was removed in Avalonia 12. The
  paid `AvaloniaUI.DiagnosticsSupport` package is optional and not currently used.
- **Theme chrome** — the [editor theme plan](../archive/editor-themes.md) records per-theme
  styling and checks for changed controls. PLAT-03 retains the broader audit
  across scales, including controls unaffected by those changes.

### PLAT-06 Hosted test discovery

Use the [CI workflow](../../.github/workflows/ci.yml) and the
[run records](../../tools/README.md#verification-history). Match revision,
configuration, selection, SDK and OS before comparing totals and test names.
Link one hosted run per job in the [ledger](../verification.md). Explain
corpus skips separately. Investigate a missing test even when CI is green.
If artifacts or logs are unavailable, leave that check open.

### PLAT-07 Live screen reader

Use Narrator on Windows with a synthetic two-entry profile, a repeated
reference and an invalid value. Navigate by keyboard from the grid to Raw,
sort, select a different row, trigger validation and close a dialog. Record
reader and OS versions, expected and observed speech for name, state and
error, and where focus returns. Repeat a missed announcement using keyboard
only. Keep headless assertions separate from the live result.

### PLAT-08 Platform graphics checks

Use the [two-joint capture](renderer-compatibility.md#cap-06-offscreen-capture)
and an asymmetric alpha corner. Check PNG orientation, pose and transparency,
then paste into a native application on each host. Test unavailable GL and
record driver, display server, backend, success or precise limitation per
operation. Repeat after context extraction when available. Preserve the
existing Windows clipboard follow-up as a separate observation.

### PLAT-01 xUnit v3

Done on 29 December 2026. The packages are `xunit.v3.mtp-off` 4.0.4,
`xunit.runner.visualstudio` 4.0.2 and `Microsoft.NET.Test.Sdk` 18.13.0, and the test
project is an executable. The plain `xunit.v3` 4.0.4 package pulls in Microsoft Testing
Platform v2 targets that reject the VSTest target on the .NET 10 SDK, so the `mtp-off`
variant of the same version is used and VSTest stays the `dotnet test` path. Only
[CorpusFactAttribute](../../JediEdit.Tests/Support/CorpusFactAttribute.cs) used the v2
extension interfaces; it now returns the `Category=Corpus` trait through
`Xunit.v3.ITraitAttribute.GetTraits()`, with no discoverer class. The headless tests start
Avalonia themselves, so no adapter is needed.

- [x] Record the test count, skips and failures of a full v2 run, with and without game files:
  1,889 passed with game files; 1,881 passed and 8 skipped without.
- [x] Replace the packages, make the test project an executable and return the
  `Category=Corpus` trait through the v3 interface.
- [x] Keep VSTest, so that `--filter`, `.trx` logs and [test.ps1](../../tools/test.ps1) work as before.
- [x] Review new analyzer warnings. Do not silence them for the whole project. The 317 new
  xUnit1051 call sites now pass `TestContext.Current.CancellationToken` (analyzer code-fix,
  plus manual fixes where it has none); xUnit3003 on `CorpusFactAttribute` is fixed with the
  source-information constructor, and two CS8602 dereferences gained `!`. The test and
  solution builds report 0 warnings.
- [x] Compare counts and outcomes, run `./tools/check-tools.ps1` and check CI. The v3 runs
  match the v2 baseline exactly (1,889 passed with game files; 1,881 passed and 8 skipped
  without), and the method-and-outcome sets are identical; only theory display-name
  truncation differs. `Category=Corpus` still selects the 8 corpus tests, the executable
  runs through its native runner, and a Release build and test run pass locally.
  `check-tools.ps1` passes in Windows PowerShell 5.1 and PowerShell 7; reaching that took
  three helper updates: the probe allowlist in `check-regressions.ps1` now keeps
  `xunit.v3.mtp-off`, its host-exit case accepts the v3 adapter's `FATAL ERROR` text, and
  `screenshot.ps1` no longer lets native stderr terminate it under 5.1.

Excluded: Microsoft Testing Platform. The helpers read VSTest reports.

At acceptance the hosted job was unverified. PLAT-06 tracks that evidence.

### PLAT-04 Plan checker

Done on 29 December 2026. [PlanChecker](../../JediEdit.Tests/Support/PlanChecker.cs) runs as
[PlanCheckerTests](../../JediEdit.Tests/PlanCheckerTests.cs) in the normal suite, locally and
in CI, without another tool. Synthetic tests cover each report, and one test runs the
checker over the real `docs` and requires no problems. Blocked tasks without a dependency
need a reason in their Requires or deliverable text (a "wait", "because" or "pending" marker,
as in AUD-24). Rows that cannot be read are reported. A Ready phase cannot depend on an
unticked sub-step, and anchors into Markdown files outside `docs` are checked too.

- [x] Read the task tables in `docs/plans`. Report repeated IDs, unknown statuses, unknown
  dependencies and cycles. Expand ranges such as "SAVE-01 to SAVE-05".
- [x] Report a Ready task with an unfinished dependency, and a Blocked one without a
  named dependency or reason.
- [x] Check relative links and heading anchors in `docs`. In `docs/archive` and
  `docs/research`, check only that linked files exist.
- [x] Allow references to finished IDs in the archived viewer plan, such as R3 and C1–C3.
  The same allowance covers its numbered steps, such as `10–13` in CAP-02, and EmBeeMap
  sub-steps such as MAP-01.01.
- [x] Test each report with a small synthetic plan, then the real plans. The real plans
  passed unchanged at the original PLAT-04 review with 112 tasks, no repeated IDs, unknown statuses or dependencies, cycles,
  Ready tasks with unfinished dependencies, Blocked tasks without a reason, or broken
  links or anchors.

The [roadmap checks](../../JediEdit.Tests/Support/PlanChecker.Roadmap.cs)
also reconcile active status lists, Ready counts, sizes, owners and headings.
They flag numbering gaps, undefined mentions, direct prose dependencies and
reused viewer archive IDs. See [authoring conventions](README.md#keeping-the-roadmap-in-sync).

At the 31 December 2026 review, 278 rows reconciled with 26 Ready tasks.
All 29 checker tests and the full 2,402-test suite passed locally with no
skips. Regression cases include a repeated ID inside one roadmap link and
an example ending at the final line, which previously stalled table scanning.

Reviewers still judge whether acceptance evidence supports Done. For each
platform record the tested build, operating system, runtime or backend,
fixture, expected and observed result and any follow-up ID. A skipped
check provides no positive evidence for that platform.

The [dependency report](README.md#keeping-the-roadmap-in-sync) and
[verification ledger](../verification.md) were checked on a modified
checkout based on `7e0396b` on Windows 10 x64 with SDK 10.0.405.
The Debug suite passed 2,404 tests with zero skips. Release passed the
31 plan checks with corpus discovery disabled. Helper probes covered
skips, crashes, missing reports and build filtering. The generated report
ranked MV-01 first with six direct dependents across 288 task rows.
These local runs leave hosted verification open under PLAT-06. Compare the
Windows and Linux [run records](../../tools/README.md#verification-history)
for the same commit and check the skip counts before closing it.

The planning pass on a modified checkout based on `367f270` retained all
80 proposal IDs. Of those, 20 became Ready, 59 became Blocked and EDIT-14
was rejected. The 58 additional tasks include seven Ready steps. The checker
counts rejected IDs separately, excludes them from active work and rejects
open dependencies on them. The [roadmap](../ROADMAP.md) reconciled with
52 Ready tasks across 392 rows. On Windows 10 x64 with SDK 10.0.405, all
35 plan tests and the full Debug suite of 2,529 tests passed with zero skips.
These local results leave hosted and live platform checks open.

### PLAT-05 Test environments

Done on 29 December 2026. The first Linux run of `43c0f14` had 5 failures. One was an app bug: .NET
splits paths at a backslash only on Windows, so archive members stored that way lost their file name.
The others assumed a `C:\` path or that an open handle stops a file from being replaced.

- [x] `JEDIEDIT_NO_CORPUS=1` stops the search for game files. `test.ps1 -Fast` and CI set it.
  Verified in `CorpusTests.Disabled_LooksForNothing`.
- [x] [EntryPaths](../../Models/Game/EntryPaths.cs) reads names from archive paths with either slash, for
  file names, formats, templates and map links. Verified in `EntryPathTests` and
  `DuplicateDetectionTests.SeveralMembersAtOnePath_LastOneWins`.
- [x] The profile dialog test and the three save failure tests work on both systems. None is skipped.
- [x] CI runs the whole solution on Linux instead of one class.
- [x] [testing.md](../testing.md) separates synthetic, corpus and manual checks and describes the runs
  without game files and in WSL.

| Run | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Windows 10, synthetic | 1,823 | 0 | 0 |
| Windows 10, corpus | 8 | 0 | 0 |
| Ubuntu 26.04 in WSL 2, without game files | 1,823 | 0 | 8 |

At acceptance the hosted job was unverified (PLAT-06). The real window and GPU were not
checked on Linux.

## Performance follow-ups

The [December review](../research/code-and-plans-audit-2026-12-27.md#performance)
used Debug builds. The comparisons below use Release on Windows with .NET 10,
synthetic inputs and the same machine. Timings use 20 samples after a warm-up.
Allocation counts are for the calling thread and exclude fixture setup.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| PERF-01 | Done | S | — | Read archive members without a scratch buffer per member. See [details](#perf-01-archive-reads). |
| PERF-02 | Done | S | — | Find block positions in one pass per revision. See [details](#perf-02-block-positions). |
| PERF-03 | Done | S | EDIT-01 | Measure only the grid text that can change a width. See [details](#perf-03-grid-measurement). |
| PERF-04 | Done | M | — | Skip obsolete asset filters and reference searches. See [details](#perf-04-searches). |
| PERF-05 | Done | S | — | Measure backward effect scrubbing and fix it only if it is too slow. See [details](#perf-05-backward-scrubbing). |
| PERF-06 | Done | M | — | Refresh only the edited block's row. Split from AUD-03. See [details](#perf-06-row-refresh). |

Regression tests check results, allocations and call counts. Timing numbers describe
the local run and can vary across machines. The full Release suite passed all 1,860
tests with none skipped. Headless Avalonia tests exercised profile changes, column
sizing and Enter in the asset filter. No manual desktop or GPU check was run.

### PERF-01 Archive reads

[FileService](../../Services/FileService.cs) allocated 421,160,000 bytes before
and 5,880,000 after for 5,000 stored 1 KiB members (5,120,000 payload bytes).
[ArchiveReadTests](../../JediEdit.Tests/ArchiveReadTests.cs) also corrupts the
central directory in both directions for stored and deflated members. ZIP streams
can stop at an understated length, so the reader also checks the member CRC.
Cancellation during the final read discards the result, including for pooled reads.

- [x] For ZIP entries, read straight into an array of the declared length, then try one
  more byte. Report a length that is too small or too large.
- [x] For streams of unknown length, rent the scratch buffer from the shared pool.
- [x] Never allocate the declared length before checking it against the limit.
- [x] Test 5,000 small members, one at the limit, one byte over, a wrong declared length and
  cancellation. Allocation must stay close to the size of the contents.

### PERF-02 Block positions

[OffsetOf](../../Models/Fa/FaDocument.cs) now indexes tokens once for all jumps,
including [EDIT-13](editor-improvements.md#edit-13-reference-occurrences)
queries. Looking up every block allocated 49,900,088 → 166,328 bytes for 500 blocks,
199,800,088 → 343,752 for 1,000 and 799,600,088 → 471,752 for 2,000.
[TokenOffsetTests](../../JediEdit.Tests/TokenOffsetTests.cs) compares serialized
prefixes, including nested tokens and an unclosed block. It also checks direct
pair and list edits, directive insertion, raw block replacement and line removal
before the file revision changes. Shared tokens retain their first matching position.
[MbtcEditorTests](../../JediEdit.Tests/MbtcEditorTests.Classes.cs) checks offsets
during class and subclass removal notifications.

- [x] Build a map from token to offset in one pass and keep it until the document changes.
- [x] Clear it in every method that changes tokens, and when a raw edit or revert replaces
  the document. Read it under the document lock.
- [x] Compare the map with serialized prefixes for every token of the synthetic fixtures.
- [x] Test a CRLF file with a BOM, an insert before the target, a form commit, a raw edit and
  a revert. Allocation for 500, 1,000 and 2,000 blocks must grow about linearly.

### PERF-03 Grid measurement

[EntryGrid](../../Views/EntryGrid.axaml.cs) previously measured three distinct
strings in a cold Model column with two different values. The
[headless grid test](../../JediEdit.Tests/KeyboardAccessTests.Grid.cs) counts zero
with a saved width and one (the header) when the first value has 500 wide ASCII
letters. The automatic width is still 300 px. Switching to a profile with just the
short value measures two strings. Switching back drops that value from the cache,
even when both profile instances use the same settings object. The grid test also
interrupts a rebuild and checks that later tab changes update the columns.

- [x] Do not measure a column with a saved width.
- [x] Stop at the first value that reaches the maximum.
- [x] Keep the cache per grid and clear it on a profile switch. Skip measuring text that is
  certain to exceed the maximum.
- [x] Count measured strings in a test: a saved width, a long first value and ten profile
  switches. Automatic widths must stay the same.

### PERF-04 Searches

With 50,000 stored members, p95 time in the [filter setter](../../ViewModels/AssetBrowserViewModel.cs)
fell from 4.64 ms to 0.004 ms. This measures handling a keystroke. The 150 ms
pause and the final filter run are separate. [AssetBrowserTests](../../JediEdit.Tests/AssetBrowserTests.cs)
checks one update for five quick changes. [AssetReferenceTests](../../JediEdit.Tests/AssetReferenceTests.cs)
checks one scan per file across cancellation and retry for 100 files, cancellation
while queued, and a profile change. Canceled queued searches never enumerate
the files. Selections without reference targets skip the scan. Delayed filter errors
appear in the browser status, and the next filter can still run.

The original cancellation test blocked scan workers and gave the first
scan five seconds to start. Under full-suite load it could time out before
testing cancellation. Separate tests now cancel a queued search during
the active search's enumeration and cancel a running search from its
first completed scan. Neither needs a worker to wait for the test runner.

The queued test exposed a race under load. A semaphore release could let
a canceled waiter reach the first file before the loop checked its token.
[ReferenceIndex](../../Services/ReferenceIndex.cs) now checks again as
soon as it acquires the gate and releases the gate on every exit.

Before the gate check, all 17 focused tests passed but the queued
search enumerated its input in the full run. On Windows 10 x64 with
.NET 10 Debug (SDK 10.0.405, working tree based on `7ed01e8`), the
fix passed two consecutive full runs with the default thread pool.
Both runs passed all 2,526 tests with no skips.

A separate 100-sample Release run measured 0.002 ms at p95 for typing and
5.28 ms at p95 to apply the final filter to all 50,000 members (111 matches).
These are view model timings and exclude layout and painting.

- [x] Wait briefly after typing before filtering, and run only the last filter. Keep the
  selected row when it still matches. **Enter** applies the filter at once.
- [x] Pass a cancellation token to `FindAsync`. Cancel while waiting and between files.
- [x] Keep files that were already scanned when a search is canceled.
- [x] Test the final rows and selection after fast typing, a canceled search followed by a new
  one, and a profile switch. Count scans, so that no unchanged file is read twice.
- [x] Measure typing with 50,000 synthetic members. The 95th percentile should stay below 50 ms.

### PERF-05 Backward scrubbing

A seek from 30 s to 29.99 s with 1,000 live copies, repeat delay 100 ms and
seed 42 had p95 times of 69.92 → 10.31 ms for particles, 59.66 → 11.30 ms
for tails and 62.64 → 10.73 ms for nested effects. Timings include advancing the
last 10 ms before each rewind. [EffectNestedTests](../../JediEdit.Tests/EffectNestedTests.cs)
compares all 29 checkpoints and the first second against continuous playback for
seeds 5 and 42, including delayed starts and ground interactions. Each second is
checked at the boundary and 70 ms later.

One repeat of the short particle benchmark reached 16.28 ms at p95. A longer
100-sample run measured 10.31 ms for particles, 2.04 ms for tails and 2.05 ms
for nested effects. These numbers cover simulation only, excluding rendering.

- [x] Measure one backward seek near the 30-second limit in Release, for many particles,
  trails and nested effects.
- [x] Check the original 95th percentile against the 16 ms threshold. All three exceeded it.
- [x] Save the simulator state every second, with a fixed limit, and restart from
  the closest one. Clear the states when the effect, seed or ground changes.
- [x] Compare every restored state with a full replay at fixed seeds.

### PERF-06 Row refresh

Changing a stage map in the middle of 1,200 one-stage materials took
84.00 → 4.30 ms at the median and 320.00 → 12.93 ms at p95, including the form
commit and raw editor update. [DatEditorTests](../../JediEdit.Tests/DatEditorTests.Blocks.cs)
compares every row with a rebuild and counts refreshes of a sibling, including
the creation and removal of a duplicate classname. Pending sibling checks stay
on the background pass.

In a 100-sample Release rerun, commits took 5.23 ms at p95 for the original
fixture and 7.47 ms for a stage edit with 1,200 matching definitions in each
of a shader and a material file. [Rend2MaterialTests](../../JediEdit.Tests/Rend2MaterialTests.cs)
verifies that both renderers show the new difference and unrelated definitions
retain their previous comparison results. [LoadErrorTests](../../JediEdit.Tests/LoadErrorTests.cs)
checks that indexed and single-pass diagnostics give the same labels for unclosed
blocks, including the absolute block number when checking one anonymous block.

- [x] Measure again first, because the code has changed since. Stop if a commit in
  1,200 blocks takes less than 30 ms.
- [x] Work out the block list, names and unique keys once per commit.
- [x] Recalculate the edited block's row, plus rows whose name, uniqueness or duplicate state
  changed. A raw edit may still refresh the whole file.
- [x] Compare every row with a full rebuild after an edit, a rename that creates or removes a
  duplicate, an added block and a revert.

## Audit follow-ups

Each task links to its origin in the [December audit](../archive/audit-2026-12-25.md) or the
[27 December review](../research/code-and-plans-audit-2026-12-27.md). Every item was checked
against `43c0f14` on 29 December 2026 by reading the code. The wide items were split into
single results and keep their ID for the first one. Chunk A (AUD-02, AUD-23, AUD-10, AUD-21 and AUD-22),
Chunk B (AUD-16), Chunk C (AUD-01, AUD-06) and Chunk D (AUD-07, AUD-03, AUD-19) are Done
(29 December 2026). Chunks E and F plus AUD-04 and AUD-14 are Done (30 December 2026).

Wave 2 verification on 30 December 2026 passed all 2,256 tests with no skips.
A second Inspector run reproduced all 16 pages byte for byte. Headless checks
covered trial previews, local pins, Shift+Enter, Escape and long-list Tab order.
No manual game or GPU comparison was performed.

Wave 0 verification on 30 December 2026 at `a51805c` covered all five chunks.
The baseline full suite passed 2,216 tests, including 191 cases across template
checks, dynamic fields, described limits, numeric enums, connected fields,
diagnostic codes, profile diagnostics, batch fixes, unreadable members, PK3
progress and comparison, random edits and undo/redo. The comparison dialog now
guards the editor reference in its parameterless constructor path. This check
used automated UI coverage and did not repeat manual desktop checks.

Wave 1 verification on 30 December 2026 passed all 2,236 tests with no skips.
The 111 headless keyboard tests include skill cell navigation and saving a local
note. A 1280 × 800 headless render of Custom Build showed a combined slot, a
separate slot, the mixed-slot warning and the exclusive-group price of 8 for
rows costing 5 and 8. MCP coverage used synthetic profiles and server tool
registration. No external MCP client or live game was required.

Wave 1 review on 30 December 2026 added regression checks for packed skill
separators, preserving incomplete edits when switching notes, and initial
keyboard focus in the field menu. MCP tests check every result in a three-copy
group, including each losing copy's count. A damaged member reports a checksum
failure while an unknown I/O error keeps its host path private.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUD-01 | Done | M | EDIT-02 | List problems of the whole profile and jump to each. See [details](#aud-01-profile-wide-problems). |
| AUD-02 | Done | S | — | Use the same rules for dynamic fields in the form and in validation. See [details](#aud-02-dynamic-field-rules). |
| AUD-03 | Done | M | — | Show progress and allow canceling when saving a PK3. See [details](#aud-03-pk3-save-progress). |
| AUD-04 | Done | M | — | Edit point-buy skills in a table. See [details](#aud-04-skill-table). |
| AUD-05 | Done | M | — | Generate a field reference and check that it is current. See [details](#aud-05-generated-field-reference). |
| AUD-06 | Done | M | — | Preview and apply safe fixes across files. See [details](#aud-06-batch-fixes). |
| AUD-07 | Done | M | — | Keep loading a PK3 when one member cannot be read. See [details](#aud-07-unreadable-members). |
| AUD-08 | Done | M | AUD-16 | Check files and list winners from the command line. See [details](#aud-08-command-line-checks). |
| AUD-09 | Done | M | — | Let MCP clients find references and see why a file wins. See [details](#aud-09-mcp-references-and-winners). |
| AUD-10 | Done | M | — | Check limits that are only described in text. See [details](#aud-10-described-limits). |
| AUD-11 | Done | M | — | Find the package behind a conflict by testing subsets. See [details](#aud-11-conflict-search). |
| AUD-12 | Done | S | AUD-16 | Turn a diagnostic into a small example without game content. See [details](#aud-12-issue-example). |
| AUD-13 | Done | M | — | Pin the expected winners of chosen assets and check them again. See [details](#aud-13-pinned-winners). |
| AUD-14 | Done | M | — | Attach local balance notes to fields. See [details](#aud-14-field-notes). |
| AUD-15 | Done | M | — | Let MCP clients preview field edits. Split from AUD-09. See [details](#aud-15-mcp-edit-preview). |
| AUD-16 | Done | M | — | Give every diagnostic a stable code. Split from AUD-06. See [details](#aud-16-diagnostic-codes). |
| AUD-17 | Done | S | — | Add a table of save behavior to the guide. Split from AUD-05. See [details](#aud-17-save-behavior-table). |
| AUD-18 | Done | M | — | Undo and redo across form and raw edits. Split from AUD-06. See [details](#aud-18-undo-and-redo). |
| AUD-19 | Done | M | — | Compare two PK3 files. Split from AUD-06. See [details](#aud-19-pk3-comparison). |
| AUD-20 | Done | M | — | Test random edit sequences for lost or changed bytes. Split from AUD-07. See [details](#aud-20-random-edit-tests). |
| AUD-21 | Done | S | — | Offer named values for two numeric fields. Split from AUD-10. See [details](#aud-21-named-numeric-values). |
| AUD-22 | Done | M | — | Explain fields that other fields switch off or replace. Split from AUD-10. See [details](#aud-22-connected-fields). |
| AUD-23 | Done | S | — | Reject unknown template properties and dangling references in tests. Split from AUD-10. See [details](#aud-23-template-checks). |
| AUD-24 | Blocked | S | — | Confirm MB2 vehicle mode bits and NPC class numbers. Waits for values read from the MB2 .dlls. See [details](#aud-24-unconfirmed-mb2-values). |

### Suggested order

1. AUD-02, AUD-23, AUD-10, AUD-21 and AUD-22 make templates stricter and more
   informative. AUD-02 also prepares [TPL-01](template-editing.md#overlay-loading-and-editing).
   Chunks A and B are Done (29 December 2026).
2. AUD-07 and AUD-20 protect loading and editing. AUD-03 removes a long wait. Chunk D
   (AUD-07, AUD-03, AUD-19) is Done (29 December 2026). Chunk E (AUD-20, AUD-18) is
   Done (30 December 2026).
3. AUD-16 is Done, so AUD-08 and AUD-12 can use its codes. Chunk C (AUD-01, AUD-06) is Done
   (29 December 2026); its batch undo is per-batch snapshots, so AUD-06 did not have to wait
   for the general undo history in AUD-18.
4. Waves 1 and 2 are Done. AUD-05 and AUD-17 completed Chunk H. AUD-11 and AUD-13
   completed Chunk G. AUD-12 uses the AUD-16 diagnostic codes.

### AUD-01 Profile-wide problems

[RowChecks](../../ViewModels/MainViewModel.RowChecks.cs) already checks every row, but the
diagnostics list covers the selected file only.
Origin: [UI](../archive/audit-2026-12-25.md#1-ui-design).

- [x] Keep the issues found by the background checks instead of only their counts, with a
  limit on stored issues and a note when it is reached.
- [x] Add a scope switch to **Diagnostics**: selected file or whole profile (later replaced
  by a separate window, see below). Filter by
  severity and text. Group by file.
- [x] Reuse the jump and return from EDIT-02. Check the file again before jumping when it
  changed.
- [x] Say while the checks are still running that the list is incomplete.
- [x] Test two files with the same key, a filtered-out row, an edit that removes a problem, a
  profile switch during the checks, and use by keyboard only.

Done on 29 December 2026. `RowIssues` keeps the issues of the last check per row, and the
pane aggregates them (deduplicated, profile order, capped at 10,000 with a note) behind the
scope switch, severity and text filters. The Diagnostics tab stays shown while the profile
has problems, so the switch is reachable from a clean file. Jumping to a profile issue
opens its entry, re-scans its file and jumps to the freshest matching issue (or reports
that it is no longer reported); Alt+Left returns to that file's row. Showing the tab
rebuilds its rows, which also drops button containers made while a jump command was
executing. [ProfileDiagnosticsTests](../../JediEdit.Tests/ProfileDiagnosticsTests.cs) and
the profile case in [KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.Diagnostics.cs)
cover the acceptance checks, including the cap and a profile switch during checks.

Changed on 29 December 2026: the scope switch is gone, because the editor should show
only what belongs to the selected file. The **Diagnostics** tab lists the selected file and
is hidden when that file is clean. The whole-profile list, with the batch fixes of
AUD-06, moved to its own [window](../../Views/ProfileDiagnosticsWindow.axaml), opened with
**Diagnostics…** on the ribbon. It stays open beside the editor and has its own filters.
A jump activates the main window, and Alt+Left returns to the row, reopening the window
if needed. This replaces the scope switch and tab visibility described above.

Excluded: field search (EDIT-12), state texts and header contrast (EDIT-04), other
contrast (PLAT-03) and new names for the save buttons.

### AUD-02 Dynamic field rules

[FindDynamicField](../../Services/TemplateService.cs) copied chosen properties and left out
`Min`, `Max`, `Regex`, lengths and others. The [validator](../../Services/MbchValidator.cs) used
the original. No shipped template is known to be affected. Origin:
[structure](../research/code-and-plans-audit-2026-12-27.md#code-structure).

Done on 29 December 2026. `TemplateService.FindDynamicFieldFor` is the one lookup: it copies
every writable `FieldTemplate` property by reflection, then sets the key and label, and
`MbchValidator.FindDynamic` delegates to it, so the form, validator, comparison and MCP
tools share the whole field.

- [x] Copy the whole field, then set the key and label. Use this one method in the form,
  validator, comparison and MCP tools.
- [x] Add a test that fails when a new template property is not copied.
- [x] Test a synthetic dynamic field with limits, pattern, length and default in the form,
  scan and save check.

The other splits in the review have no user-visible result, so they are not tasks. Split a
class when a feature needs it: ASSET-02 separates the asset review, EDIT-04 and EDIT-12
touch the form controls. `SaveCoordinator` already holds the save prompts.

### AUD-03 PK3 save progress

[WriteArchive](../../Services/SaveService.cs) runs in the background without progress and
passes no cancellation token. The [asset save](../../Services/SaveService.Assets.cs) already
accepts one. A 392 MB archive took 21.5 s in the audit. Origin:
[performance](../archive/audit-2026-12-25.md#3-performance).

- [x] Pass a token and a progress report through `PrepareNewPk3`, `WriteArchive` and the asset
  save. Count uncompressed bytes.
- [x] Show progress and **Cancel** while saving. Announce the start, the end and a cancel, not
  every step.
- [x] After canceling, delete the temporary file. Keep edits, staged changes and an open close
  request as they were.
- [x] Do not allow canceling once the finished file is being moved into place.
- [x] Test cancel at the start, in a large member and near the end, a retry, and saving on close.

Done on 29 December 2026. `ArchiveProgress` counts uncompressed bytes through
`PrepareNewPk3`/`WriteArchive`, mixed asset saves and package export; the status bar and
the Assets dialog show it with a cancel button, announced only at start, end and cancel.
Cancellation is honored only while writing (including a final check before the temp
archive is finished); the atomic move into place cannot be canceled. [Pk3SaveProgressTests](../../JediEdit.Tests/Pk3SaveProgressTests.cs)
covers cancel at the start, in a large member and at the end, retry, asset-save cancel and
cancel during save-on-close.

Excluded: copying members without compressing them again. .NET has no public API for
that. PERF-06 covers row refresh.

### AUD-04 Skill table

Decision: a table brings most of the value without the simulation in
[FMT-04](format-coverage.md#deferred-format-work), which stays Deferred. The price rules exist in
[PowerEstimate](../../Services/PowerEstimate.cs) and the slot reader in
[ClassInfoValues](../../Services/ClassInfoValues.cs). Origin:
[priorities](../archive/audit-2026-12-25.md#4-planned-features).

Done on 30 December 2026. The [skill table](../user-guide.md#point-buy-skills)
adapts existing form fields and uses the configured power profile.
[SkillTableTests](../../JediEdit.Tests/SkillTableTests.cs) verify both representations,
mixed and empty slots, owned and free ranks, exclusive prices, raw refresh and
keyboard movement with a committed edit.

- [x] Show the 45 slots with skill, title, cost per rank, total and description. Show empty
  slots on request.
- [x] Edit both ways of writing a slot, one `c_att_N` line or four separate keys, and keep the
  one in the file. Mark a slot that uses both.
- [x] Commit through the existing fields, so that untouched slots keep their bytes.
- [x] Show points, highest price and slots used from `ComputeBudget`.
- [x] Test both styles, a mixed slot, `-1` and `MB_ATT_INVALID`, a free rank, exclusive groups,
  a raw edit and use by keyboard.

Excluded: buying skills as a player would, and changing slot order.

### AUD-05 Generated field reference

Origin: [documentation](../archive/audit-2026-12-25.md#5-documentation).

- [x] Extend the [inspector](../../tools/Inspector/Program.cs) to write one Markdown page per
  format to `docs/reference/`: key, aliases, type, games, limits, default, enum, conditions,
  repetition and description.
- [x] State per format whether the first or last repeated key counts, and where numbering starts.
- [x] Keep the order stable and use one line ending, so that the output is the same on Windows
  and Linux.
- [x] Add a test that compares the pages with fresh output and names the command to update them.
- [x] Check enum links and that every template example in the schema README still parses.

Excluded: a separate parser rules page, since these rules are in the generated pages and
`LineLayout`. Splitting the user guide is also excluded.

Verified 30 December 2026. The Inspector generated [16 format pages](../user-guide.md#form-tab) from composed templates.
[FieldReferenceTests](../../JediEdit.Tests/FieldReferenceTests.cs) compare LF output and
check enum links and the JSON examples. They also verify flag separators, standalone
values, enum storage, field relations and cleanup of obsolete generated pages.

### AUD-06 Batch fixes

[ApplyFix](../../Services/FileDiagnosticsService.Fixes.cs) applies one fix to one file. Origin:
[workflows](../archive/audit-2026-12-25.md#6-implemented-features).

- [x] Mark fix kinds as safe only when they have one possible result that does not depend on
  a guess. Leave spelling suggestions and removals of differing values out.
- [x] List the safe fixes of the chosen files by file, with old and new text. All can be
  unticked one by one.
- [x] Apply them one at a time and scan again after each, because a fix can change other
  issues. Skip and report a fix that no longer applies.
- [x] Leave the files unsaved and offer to undo the whole batch.
- [x] Test two fixes in one block, a file edited while the preview is open, cancel and undo.
  Text outside the fixes must stay the same.

Done on 29 December 2026. `IsSafeBatchFix` admits blank and unknown key removals, duplicate
removals only when every value (or block) is identical, casing-only canonical values, line
splits and comment separation; renames and nearest-name values stay single fixes. The
preview dialog lists old and new text per file with a checkbox per fix. Applying re-scans
the file after each fix, re-checks safety and skips stale items with a reason; files stay
unsaved. Undo restores per-file pre-batch snapshots through the raw-edit path (skipping
files changed since), which is batch-local and does not replace AUD-18.
[BatchFixTests](../../JediEdit.Tests/BatchFixTests.cs) covers classification, preview,
two fixes in one block, a stale fix after an edit while the preview is open, cancel, undo
and unticking in the dialog.

Excluded: bulk edits (EDIT-15) and opening nested folders (EDIT-09).

### AUD-07 Unreadable members

[LoadPk3](../../Services/FileService.cs) stops at the first text member that is over 16 MiB or
damaged, and the whole archive is missing. Loose files have no size limit. Origin:
[parsing](../research/code-and-plans-audit-2026-12-27.md#file-loading-and-parsing).

- [x] Catch size and read errors per member. Keep the member in the asset list with the reason,
  and load the others.
- [x] Use the same 16 MiB limit for loose text files. Stop reading text after 512 MiB per
  archive and list what was left out.
- [x] Show the failures in the load message, in the asset browser and in MCP responses.
- [x] When saving, copy an oversized member unchanged. Refuse to save when a member cannot be
  copied. Never leave one out.
- [x] A skipped member must still win over copies in other archives. Show that its text is not
  available instead of showing the next copy as the winner.
- [x] Test one oversized member, a damaged one, many small ones over the total, an oversized
  loose file, and reload after the file is repaired.

Done on 29 December 2026. Unreadable members become `GameFile` placeholders
(`UnavailableReason`, diagnostic JE5014) that keep their place in duplicate resolution,
are never indexed or edited, and surface in the load message, the Assets browser
(“Not loaded”) and MCP search/preview. Untouched members copy through the checked CRC
copy, so a damaged member refuses the save while an oversized one copies unchanged.
[UnreadableMemberTests](../../JediEdit.Tests/UnreadableMemberTests.cs) covers the
oversized, damaged, over-budget, loose-repair, browser and MCP cases.

Already done: loose files fail one by one, base and mod folders have an order, and
numbering starts are template data.

### AUD-08 Command-line checks

The [MCP host](../../Services/McpHost.cs) shows that the app can run without a window, so this
does not wait for the core library in [MAP-02](embeemap/02-shared-core.md). That plan keeps the
library split and its smoke test. Origin: [core](../archive/audit-2026-12-25.md#8-core-library-and-cli).

- [x] Add `--check <files or folder> --game <id>` for diagnostics and `--list <profile>` for
  entries with winner and shadowed copies.
- [x] Print text by default and versioned JSON with `--json`. Return 0 without errors, 1 with
  errors and 2 for wrong use or unreadable input.
- [x] Use the same checks as the save path. Do not start Avalonia, change settings or write files.
- [x] The app is built as a Windows GUI program. Document `dotnet JediEdit.dll`, as for MCP, and
  verify output and exit code in PowerShell and a Linux shell.
- [x] Compare the results with the grid for a synthetic profile with duplicates.

Done on 30 December 2026. [CommandLine](../../Services/CommandLine.cs) uses
the grid entry builder, the save diagnostic scan and the blocking preflight.
[CommandLineTests](../../JediEdit.Tests/CommandLineTests.cs) compare the winner
and shadowed loose copies with the grid, check mixed readable and missing inputs,
and verify that a broken store produces no recovery files. PowerShell and Ubuntu
under WSL both returned JSON version 1 and exit codes 0 for a clean text file,
1 for a blank class name (JE5004), and 2 for a missing file. See the
[command guide](../user-guide.md#command-line-checks).

Excluded: commands that write, SARIF and a public API.

### AUD-09 MCP references and winners

The [MCP server](../mcp.md) searches one profile and returns bounded answers.
This task added reference lookup and explanations of path winners.
Origin: [MCP](../research/code-and-plans-audit-2026-12-27.md#ai-usability-and-mcp).

Done on 30 December 2026. Search and reference pages use session IDs and
source names. The path priority comparison exposes its reason for ASSET-10.
[MCP tests](../../JediEdit.Tests/McpTests.Read.cs) cover two team copies, a
missing source, paging, empty results and an ID from another session.

- [x] Add `find_references` for a search result, using the
  [reference index](../../Services/ReferenceIndex.cs). Return file, field and a page of results.
- [x] Say which kinds of files were searched, and when some sources failed to load.
- [x] Add the shadowed copies and the reason for the winner to search results. Share the reason
  with [ASSET-10](asset-authoring.md#asset-10-duplicate-review). Whichever comes first adds it.
- [x] Never return host paths. Keep the existing size limits.
- [x] Test a class used by two teams, one of them shadowed, no matches, paging and an ID from
  another session.

### AUD-10 Described limits

Some limits exist only as text. The game accepts other values, so these checks are
warnings. `Min` and `Max` always give errors. Origin:
[template rules](../research/code-and-plans-audit-2026-12-27.md#rules-present-in-descriptions).

Done on 29 December 2026. `WarningMin`/`WarningMax` warn outside the described range
(HandShader colours 0–255; custom tints deliberately keep none because shipped files author
values above 1); the number-list rule (count, separator,
`WholeNumbers`, omitted slots allowed) covers siege `rect`/`mappos`, the `rank*` fields and
the jetpack lists; `spawnerNPC`/`roundNPC` warn above 63 bytes; blade colours warn only for
decimal hues outside 0–1 and keep `1` distinct from `1.0`. Limits appear in the help text
and the MCP field details. [DescribedLimitsTests](../../JediEdit.Tests/DescribedLimitsTests.cs)
(26 cases) covers edges, −1, missing middle slots, extra spaces, wrong text and two names
equal in the first 63 bytes, and browsing leaves the document byte-identical.
`TemplateRangeExceptions.txt` now lists the remaining deliberately unlimited fields
(custom tints included). The `.mbch` and `.vwp` fingerprints were updated for the reviewed
template changes.

- [x] Add `WarningMin` and `WarningMax`. Use 0 to 255 for the six `HandShader` color fields.
- [x] Add a number list rule to text fields: count, separator, whole numbers or not, and whether
  a value may be left out. A wrong count or text gives a warning and is never rewritten.
- [x] Use it for siege `rect` and `mappos` (four, spaces), the `rank*` fields (three, commas, may be
  left out) and the jetpack offsets and angles (three, commas).
- [x] Set a warning length of 63 bytes for `spawnerNPC` and `roundNPC`.
- [x] For blade colors, explain a whole number and a decimal separately. Warn about a decimal
  outside 0 to 1. `1` and `1.0` must stay different.
- [x] Mention the limits in the help text and in the MCP field description.
- [x] Test the edges, −1, missing middle values, extra spaces, wrong text, and two NPC names that
  are equal in the first 63 bytes. Browsing changes nothing. Update the fingerprints.

Already done: `isCustomBuild`, `primFireEnabled`, `meleeMoves` and the reference data of
`spawnerNPC` and `roundNPC`. Add regression checks where they are missing. `HandShader`
stays a string.

### AUD-11 Conflict search

JediEdit cannot run the game, so the user decides whether a subset is good or bad. Origin:
[additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans).

- [x] Let the user mark packages as always loaded, optional, or belonging together.
- [x] Suggest subsets with delta debugging and keep the load order. Remember answers, so
  no subset is asked twice. Offer **Good**, **Bad**, **Cannot tell** and **Back**.
- [x] Load each subset as a temporary profile that is never saved, and show the chosen asset in
  the preview. List the packages for a test in the game.
- [x] End with the smallest failing set found. Call it a set, not a culprit, when it has more
  than one package.
- [x] Refuse to start while files have unsaved edits.
- [x] Test the search without UI: one bad package among eight, two that fail only together,
  a group, "Cannot tell" and contradicting answers. No installed file may change.

Excluded: moving or renaming installed packages.

Verified 30 December 2026. [Conflict search](../user-guide.md#conflict-search) uses isolated profiles and cached subset
answers. [Search tests](../../JediEdit.Tests/WaveTwoTests.cs) cover one package, a pair,
case-insensitive grouping, corrections, unknown answers, unchanged archive bytes and dirty refusal.
[Keyboard checks](../../JediEdit.Tests/KeyboardAccessTests.AssetChecks.cs) exercise effect
and model previews, ratings, Back and refusal before committing pending form or raw
edits. In-game ratings remain a user decision.

### AUD-12 Issue example

Uses the AUD-16 codes, because comparing messages would break whenever their wording changes.
Origin: [additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans).

- [x] Start from the block with the issue. Remove keys while the same code is still reported for
  the same key. Keep quoting, line endings and encoding.
- [x] Replace names, paths and descriptions with neutral ones. Keep the value that causes the
  issue, and point it out in the preview.
- [x] Show the example and its expected code. Export only after scanning it once more.
- [x] Offer it only for issues found in one file. Explain why others are not supported.
- [x] Test an unknown key, a wrong enum, a missing brace, a length limit in bytes and a missing
  reference, which must be refused.

Verified 30 December 2026. [Examples](../user-guide.md#export-a-diagnostic-example) reduce a private parse and
verify exported bytes. [Tests](../../JediEdit.Tests/WaveTwoTests.cs) cover unknown keys,
invalid enum values, missing braces, multibyte limits, BOM, CRLF, existing destinations
and refusal of reference, vehicle, unknown text, list and whole-file size checks.
Reduction preserves required conditions and diagnostic block names while testing
comment removal separately. The headless dialog test checks the preview before export.

### AUD-13 Pinned winners

The first version checks which file wins and which references are missing. It needs no
renderer, so it does not wait for [CAP-04](renderer-compatibility.md). Origin:
[additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans).

- [x] Let the user pin entries, models, materials and effects. Store game path, winning archive
  name, content hash and missing references per profile in a local file.
- [x] Add **Check pinned assets**. Report a changed winner, changed content, a new missing
  reference and a removed asset separately.
- [x] Accept a new state per asset or for all.
- [x] Get missing references from the package planner, so that results match export.
- [x] Test a new package that wins, a changed file with the same winner, a removed texture and a
  renamed profile. Checking marks no file as edited.

Excluded: camera, frame and images, which stay in CAP-04.

Verified 30 December 2026. [Pinned winners](../user-guide.md#pinned-winners) use profile IDs and package planning.
[Tests](../../JediEdit.Tests/WaveTwoTests.cs) cover profile rename, archive precedence,
changed root bytes, unchanged pins after texture-only replacements, lost textures,
skeleton dependencies and removal. A headless dialog test
pins a loose entry in a temporary store without changing edit flags.

### AUD-14 Field notes

Origin: [additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans).

Done on 30 December 2026. [Profile field notes](../user-guide.md#profile-field-notes)
open from the field menu, the keyboard and Help. [FieldNotesTests](../../JediEdit.Tests/FieldNotesTests.cs)
verify changed values, duplicate entry names, a rename, manual assignment,
deletion, profile isolation, damaged data and unchanged game-file state.
The headless dialog test saves by keyboard.

- [x] Store notes in one JSON file per profile beside the settings, written with the existing
  [JSON store](../../Services/JsonStore.cs). Never write to game files.
- [x] Key a note by game path, entry, block and field. Save the reason, the old and new value
  and the date.
- [x] Add and edit notes from the field menu, and list all notes of the profile.
- [x] After a rename, list notes without a target and let the user assign or delete them. Do not
  guess.
- [x] Test a changed value, a renamed entry, two entries with the same name and a damaged notes
  file. The document text and unsaved state must not change.

### AUD-15 MCP edit preview

`save_pk3` needs complete file texts. The preview tool returns the edited
text and writes nothing. Saving still goes through `save_pk3`,
where the user approves it in the client. The server and the open app are separate
processes, so sending edits to the app is excluded.

Done on 30 December 2026. [MCP edit previews](../mcp.md#try-it) edit an isolated
parse and return the complete text, changed lines and diagnostic differences.
[MCP tests](../../JediEdit.Tests/McpTests.Read.cs) verify flags, comments, CRLF,
hash and old-value mismatches, repeated fields and blocks, non-UTF-8 input
and unchanged source bytes.

- [x] Add `preview_edits` with a result ID, a content hash and a list of block occurrence, field,
  old value and new value.
- [x] Return the content hash from `preview_asset`, and refuse a different one.
- [x] Refuse a wrong old value and an unclear repeated key. Apply all edits or none.
- [x] Return the changed lines, new issues, removed issues and the full text within the existing
  size limit.
- [x] Test a flag list, a repeated key, a value with a comment, CRLF, and a file that is not
  UTF-8, which `save_pk3` cannot store and which must be refused.

### AUD-16 Diagnostic codes

[DiagnosticIssue](../../Services/FileDiagnosticsService.cs) and `ValidationIssue` have no
identifier. Other tasks and tests would have to compare messages.

Done on 29 December 2026. [DiagnosticCodes](../../Services/DiagnosticCodes.cs) lists 101 codes
(`JE1001`–`JE5014`) grouped by syntax, structure, value, reference and load error, and both issue
records require a `Code`, so the compiler finds missing ones. The code is shown in the
**Diagnostics** pane, the form validation summary and the major-issue tooltip, in the save
preflight message, and in MCP validation results (in parentheses after the location); messages
are unchanged. [Diagnostic codes](../diagnostic-codes.md) lists every code with a short
explanation. [DiagnosticCodeTests](../../JediEdit.Tests/DiagnosticCodeTests.cs) checks
that the codes are unique and grouped, that every issued number is active or retired, that the constants and the catalog agree,
that every code is used outside the catalog, that the documented list matches, that a blank
required `name` gives `JE5004` through the form, the scan, the save check and MCP validation, and
that the form and the scan give the same codes for line layout problems.

- [x] Add codes such as `JE1003` in one list, grouped by syntax, structure, value, reference and
  load error. Never reuse a removed code.
- [x] Require a code when an issue is created, so that the compiler finds missing ones.
- [x] Show the code in **Diagnostics** and return it from MCP validation. Keep the messages.
- [x] List all codes with a short explanation in the docs. Test that the list and code match.
- [x] Test that the form, the scan and the save check give the same code for the same problem.

### AUD-17 Save behavior table

The [guide](../user-guide.md#unsaved-changes-and-saving) describes every save in long lists.
Origin: [documentation](../research/code-and-plans-audit-2026-12-27.md#documentation).

- [x] Add a table for saving a loose copy, **Overwrite**, a new PK3, a mixed asset save, a model
  export and **Export PK3…**.
- [x] For each, state what is written, which checks run, what happens when the source changed,
  and whether edits stay unsaved.
- [x] Check each cell against the code or an existing test, and shorten the lists it replaces.

Verified 30 December 2026. Checked the [save table](../user-guide.md#unsaved-changes-and-saving) against
`SaveCoordinator`, `SaveService`, `VehicleModelEdit`, `VehicleEditorWindow`, `PackageBundle`, the Assets review
and [SaveIntegrityTests](../../JediEdit.Tests/SaveIntegrityTests.cs). Direct Overwrite
has its own confirmation and is the only action here that clears text edits.
Checked that `SaveModel` writes a new single-member PK3 for a loose GLM.

### AUD-18 Undo and redo

Form commits have no undo. The raw editor only has its own while text is being typed.
The batch undo of AUD-06 only restores applied batches; it is not this history.

- [x] Keep a history per file with the text before and after, the entry and the time. Limit it
  to 100 steps and 16 MiB per file, and drop the oldest.
- [x] Record form commits, raw edits, fixes, added and removed blocks and reverts. Join quick
  changes to the same field.
- [x] Restore through the raw edit path, so that forms, grid and diagnostics are rebuilt.
  Undoing everything must restore the original bytes and clear the unsaved state.
- [x] Use Ctrl+Z and Ctrl+Y. While a text box has focus, its own undo comes first. Show what will
  be undone.
- [x] Clear the history on reload. Keep it after a save copy, which does not change the file.
- [x] Test form, raw, form in turn, two files, redo after a new edit, the limits, and a file
  with a BOM and mixed line endings.

Done on 30 December 2026. The history lives in
[GameFile.Undo](../../Models/Game/GameFile.Undo.cs): every edit path already ends in
`MarkEdited()` (or `RevertToOriginal()` for a revert), so recording there captures form
commits, raw edits, fixes, block and stage changes, batch fixes (recorded once per file
when the batch ends, beside the batch undo) and reverts with the label the caller sets;
quick commits of one field of one entry share a coalesce key and join into one step. [MainViewModel.Undo](../../ViewModels/MainViewModel.Undo.cs)
picks the selected file (else the newest remaining edit), restores the recorded text
through the raw-edit path so form, grid and diagnostics rebuild, and drives the ribbon
Undo/Redo buttons, whose tooltips and accessible names say what will be undone; the
status bar confirms each step. Ctrl+Z/Ctrl+Y are window shortcuts that a focused text
box keeps first. Pending edits commit before Undo/Redo (a redo that the pending edit
replaces is refused with a status note, never silently lost), and a value the commit
refused is discarded by the first Undo instead of undoing the accepted edit before it;
an edit made after undoing another file ends that file's redo while it stays selected.
Reloading replaces the `GameFile`, so the history clears with it; a save
copy leaves the file (and its history) untouched, and an overwrite keeps the chain because
the recorded texts stay valid against the new baseline. [UndoRedoTests](../../JediEdit.Tests/UndoRedoTests.cs)
and the headless keyboard tests cover the steps above, and the batch undo of AUD-06 stays
beside this history.

Excluded: undo for staged asset changes.

### AUD-19 PK3 comparison

- [x] Choose two archives and list added, removed and changed members by game path. Use size and
  checksum first, and compare the bytes when both match only for text.
- [x] Open a changed text file in the existing [comparison](../../Services/FileComparison.cs), read
  only. Show size and hash for other files.
- [x] Show several members at one path in order and mark the one the game uses.
- [x] Read in the background with cancel. Do not add either archive to the profile.
- [x] Test equal archives, a changed order, a change of case only, duplicates, a damaged member
  and an archive that is replaced while open.

Done on 29 December 2026. [Pk3Comparison](../../Services/Pk3Comparison.cs) groups members
by normalized game path, compares the winning members by size and CRC first, reads the
bytes of same-size text members (bounded by the text limit, which also reports damaged
members), and verifies both archive stamps so a replaced archive is refused. The
Compare PK3 dialog runs it in the background with cancel and opens changed text in the
existing read-only comparison. [Pk3ComparisonTests](../../JediEdit.Tests/Pk3ComparisonTests.cs)
covers equal archives, added/removed/changed, case-only paths, duplicates with changed
order, a damaged member and replacement while open.

Excluded: merging and detecting renamed files.

### AUD-20 Random edit tests

A review already found 25,000 random texts unchanged after parsing and writing. Edits have not
been tested this way. Origin:
[parsing](../research/code-and-plans-audit-2026-12-27.md#file-loading-and-parsing).

- [x] Generate valid documents from a fixed seed: nested and one-line blocks, comments, quotes,
  empty values, missing final newline, mixed line endings and several encodings.
- [x] Apply random edits: set, clear, add and remove keys and blocks, add a shader stage, revert.
- [x] After each step, parse the text again and compare the values. Everything outside the edited
  part must be unchanged. After reverting, the bytes must equal the original.
- [x] Print the seed and steps of a failure, and keep fixed failures as ordinary tests.
- [x] Keep the default run below five seconds and allow a longer one by environment variable.

Done on 30 December 2026. [RandomEditTests](../../JediEdit.Tests/RandomEditTests.cs) generates
`.mbch` and `.shader` documents from a fixed seed (nested and one-line blocks, comments,
quoted and empty values, missing final newline, mixed line endings, UTF-8 with and without
BOM, UTF-16 LE/BE and Windows-1252) and applies random document edits — set, clear, add and
remove keys and blocks, add a shader stage, revert. After each step it reparse-compares the
whole token tree, checks that every token outside the edited part (and its ancestors) kept
its raw text — only a neighbour of the edit may borrow the lent line ending or indent —
and at the end asserts the reverted bytes equal the original. A failure reports the seed
and the step log so it can be replayed as a fixed case. The longer run found one product
bug, now pinned in `AnonymousStageTests`: adding a stage to an emptied one-line material
put the indent on the stage instead of the parent's `BraceTrailing`, so the edited tokens
differed from their reparse while the text matched; `FaBlockToken.InsertChild` now folds
same-line first-child whitespace into `BraceTrailing` as the parser segments it. The
default 25 seeds × 40 steps runs in about a second of test time;
`JEDIEDIT_RANDOM_EDIT_SEEDS` and `JEDIEDIT_RANDOM_EDIT_STEPS` extend it (verified at
120 × 60). Two generator rules mirror real commits: values that are empty or contain spaces
are quoted, and a pair sharing its line is set quoted, because the paired parser reads the
rest of the line as one value (form commits likewise quote values that need it and preserve
authored quoting).

### AUD-21 Named numeric values

Done on 29 December 2026. `typeCharge` (0 None, 1 Start, 2 Continue) and `MBSpecialWeapon`
(1 droideka shield discharge) are `int` fields with `NumericEnum` and the new
`weapon_charge_types` / `mb_special_weapons` enums. The form offers the named numbers;
unknown numbers (7) and `01` keep their authored token, `typeCharge` warns on unknown
numbers while `MBSpecialWeapon` stays silent, and no canonical fix is offered. A missing
`typeCharge` shows the inherited-from-base note (AUD-22).
[NumericEnumTests](../../JediEdit.Tests/NumericEnumTests.cs) (12 cases) plus the two new
enum fingerprints cover this.

- [x] Give `typeCharge` the values 0 None, 1 Start and 2 Continue. They come from its current
  description. Show a missing value as inherited from the base weapon.
- [x] Give `MBSpecialWeapon` the known value 1, droideka shield discharge. Keep other numbers
  allowed without a warning, because the list is not complete.
- [x] Unknown `typeCharge` numbers give a warning, not an error, and stay editable.
- [x] Test 0, 1, 2, a missing value, 7 and `01`. Browsing changes nothing. Update the fingerprints.

### AUD-22 Connected fields

The form already has a [note](../../ViewModels/Form/Fields/FieldViewModel.cs) below a field. Use it
for relations that are not errors. Origin:
[connected fields](../research/code-and-plans-audit-2026-12-27.md#connected-fields).

Done on 29 December 2026. Relations are template data (`Relations`: condition, message,
jump target, optional `FallsBackTo`) shown as field notes scoped to the field's own
section, block or block-list instance, with a **Go to** link that switches tab and focuses
the target. Covered: WeaponInfo animation fields while `hasAnimOverrides` is off (per
instance), the `.vwp` splash pair (explicit zero only), `saber2color`/`saber2color_{i}`
without their saber, and `rank*` fallbacks naming the missing slots and the base field's
live value. Notes now render in block and block-list rows too.
[ConnectedFieldTests](../../JediEdit.Tests/ConnectedFieldTests.cs) (18 cases) toggles each
relation on, off and on again and after a raw edit; relations write no values.

- [x] Add relations as template data: a condition, a message and the field to jump to.
- [x] `WeaponInfo`: animation fields have no effect while `hasAnimOverrides` is off.
- [x] Vehicle weapons: a positive `splashDamage` with an explicit `splashRadius` of 0, or the
  reverse. A missing value gives no note.
- [x] Sabers: `saber2color` without `saber2`.
- [x] Rank values: show the value used for each missing rank, and update it when the base value
  changes.
- [x] Test each relation on, off and on again, with a missing and an explicit zero value, and
  after a raw edit. No value may be written or removed.

### AUD-23 Template checks

Templates already fail on broken fragments and conditions. An unknown JSON property is ignored,
so a typo such as `Maxx` has no effect.

Done on 29 December 2026. Test-only [TemplateChecks](../../JediEdit.Tests/Support/TemplateChecks.cs)
walks the raw shipped JSON per object type (allowed names derived by reflection from the
schema types, plus the composer directives) and validates the composed templates; the
[exceptions list](../../JediEdit.Tests/TemplateRangeExceptions.txt) carries a reason per
range-without-limit field for AUD-10. A shipped template with `Maxx` still loads in production.

- [x] In the tests, load all shipped templates and enums and report unknown properties. Users'
  own files must not fail because of this.
- [x] Report a missing enum, a condition on a field that does not exist for the same game, and a
  condition that no allowed value can meet.
- [x] Report `Min` above `Max`, a default outside the limits and an invalid pattern.
- [x] List descriptions with a number range but no limit. Keep reviewed exceptions in a file with
  a reason, and use the list for AUD-10.
- [x] Test each report with a small broken template.

### AUD-24 Unconfirmed MB2 values

These need values from the MB2 .dlls. Do not guess them from similar lists. Until then the fields
stay plain numbers.

- [ ] `MBFstopaltfiring`, `MBFstopprimaryfiring` and `MBFdisableshields`: the meaning of each
  vehicle mode bit.
- [ ] `.npc` `MBClass`: which class each number from 1 to 14 selects. The order of the
  `.mbch` class list is not proof.
- [ ] Record the evidence, then use the existing `bitmask` type and a numeric enum. Keep unknown
  bits and numbers. Test 0, one bit, several bits, an unknown bit and class 0, 1, 14 and 15.
