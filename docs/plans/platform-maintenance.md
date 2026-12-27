# Platform and maintenance

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

The [test project](../../JediEdit.Tests/JediEdit.Tests.csproj) targets .NET 10 and uses xUnit 2.9.3.
Keep the dependency migration separate from optional UI changes.

## Platform decisions

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| PLAT-01 | Proposed | M | — | Compare discovery counts and outcomes before and after migrating the test runner. Verify helper scripts and CI. |
| PLAT-02 | Deferred | S | — | Assess DevTools licensing and confirm a release build has no unintended diagnostics dependency. |
| PLAT-03 | Deferred | M | — | Test themed controls for keyboard focus, contrast and layout across supported scales. |
| PLAT-04 | Proposed | S | — | Add a link and task checker for these plans: missing dependencies, cycles, repeated IDs and orphan Ready tasks, distinguishing archived evidence from release requirements. Run it on a clean checkout in CI. |
| PLAT-05 | Proposed | M | — | Separate synthetic, corpus and manual verification in [testing](../testing.md). Document an isolated run for strict corpus exclusion, since the corpus attribute checks availability during discovery and a test filter alone is an incomplete isolation mechanism. Add Linux alongside Windows CI for physical path casing and slash behavior. |

- **xUnit v2 → xUnit v3** — check compatibility with the proposed
  runner 4.x, `Microsoft.NET.Test.Sdk` 18.x, and optionally MTP.
- **Avalonia DevTools** — `Avalonia.Diagnostics` was removed in Avalonia 12. The
  paid `AvaloniaUI.DiagnosticsSupport` package is optional and not currently used.
- **Theme chrome** — palette-level theming is complete. Per-theme control
  restyling (fonts/borders, art-deco/art-nouveau geometry) remains a stretch item.

## Performance follow-ups

Measurements in the [code and plan review](../research/code-and-plans-audit-2026-12-27.md#performance)
are single-process Debug allocations on the calling thread, not end-to-end UI
latency. Repeat in Release before setting CI budgets.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| PERF-01 | Proposed | M | — | Reduce per-member allocation in bounded archive reads: pass the validated entry size, read directly into bounded output with an extra-bytes check and pool scratch space for unknown lengths. Compare 5,000 tiny entries and a near-limit entry, retaining cancellation and overflow tests. |
| PERF-02 | Proposed | M | — | Index serialized block offsets in one pass per revision instead of rebuilding preceding text per lookup. Invalidate after raw edits, inserts, form commits and revert. Require near-linear growth over the sweep and exact selection after a CRLF edit. |
| PERF-03 | Proposed | S | EDIT-01 | Bound grid measurement: stop measuring a column at the maximum, skip persisted widths and bound the static width cache by font and view. Measure warm and cold rebuilds and inspect retained strings after ten profile switches. |
| PERF-04 | Proposed | M | — | Coalesce searches: stop allocating a replacement array per asset-filter change and cancel obsolete queued reference searches instead of discarding results afterward, reusing valid per-file scans. Test final selection and p95 input latency on 50,000 synthetic members. |
| PERF-05 | Proposed | S | — | Profile backward effect scrubbing: coalesce pointer events first, since a reverse seek can replay thousands of steps. Consider bounded checkpoints only if measured frame time still exceeds budget. Compare particles and nested events at fixed seeds against full replay. |

## Audit follow-ups

All AUD items are Proposed. Each row links to the original scope and examples.

The [December audit](../archive/audit-2026-12-25.md) records B1–B23 as fixed
with qualifications. Its measurements and line numbers describe the audited
revision. These proposals need a fresh scope check before promotion to Ready.
AUD-11 to AUD-14 come from the [27 December code and plan review](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans),
which also refreshes the scope of AUD-02, AUD-03, AUD-05, AUD-07, AUD-08,
AUD-09 and AUD-10 below.

| ID | Remaining decision or test | Original detail |
| --- | --- | --- |
| AUD-01 | Extend EDIT-02 to profile-wide problems. Check field search, contrast and save labels against current screens. | [UI](../archive/audit-2026-12-25.md#1-ui-design) |
| AUD-02 | Review remaining coupling after the view model splits, SaveCoordinator and ProfileLoader. Test document edits without UI dependencies. Split by ownership with characterization tests before moving code, starting from the review's [code structure](../research/code-and-plans-audit-2026-12-27.md#code-structure) table: a save-session coordinator in MainViewModel, typed range/vector, flags/levels and repeatable-block editors in EntryFormPane, schema/enum/file-dispatch separation plus one effective-field resolver in TemplateService, cursor and trivia extraction in FaParser, scalar/scope/limits separation in MbchValidator (including SAVE-06 and SAVE-07), and a pure staged change set in AssetBrowserViewModel. | [Structure](../archive/audit-2026-12-25.md#2-code-structure) |
| AUD-03 | Measure ordinary archive save progress and cancellation separately from [asset operations](../../Services/SaveService.Assets.cs), which accept cancellation. Benchmark row refresh, links and allocations. Workload-specific follow-ups from the later review are PERF-01 to PERF-05 above. | [Performance](../archive/audit-2026-12-25.md#3-performance) |
| AUD-04 | Reconsider point-buy priority with FMT-04, after the save-integrity priorities in [SAVE-01 to SAVE-08](save-integrity.md#save-validation-and-member-identity). Use the linked trial decision and TPL-01 before larger UI investments. | [Priorities](../archive/audit-2026-12-25.md#4-planned-features) |
| AUD-05 | Evaluate generated references, shared parser notes and guide navigation. Verify examples against actual templates. Add a save behavior matrix to the [guide](../user-guide.md#unsaved-changes-and-saving) covering loose copy, overwrite, new PK3, mixed assets and model export, including external changes, validation, retained dirty state and source identity; until SAVE-01 is fixed, state the narrower mixed-save protection explicitly. Generate a field reference from composed templates (game, source fragment, aliases, effective occurrence, enum, conditions, units), cross-link it from HELP-01 and fail CI on stale examples or unresolved enum links. | [Documentation](../archive/audit-2026-12-25.md#5-documentation) |
| AUD-06 | Scope safe batch fixes, cross-editor undo, loose projects, bulk edits and archive comparison. Require previews and round trips. | [Workflows](../archive/audit-2026-12-25.md#6-implemented-features) |
| AUD-07 | Check grammar metadata, isolated load failures, source tiers and stage insertion. Generate random edit sequences and reparse. From the later review's [loading and parsing](../research/code-and-plans-audit-2026-12-27.md#file-loading-and-parsing) section: align loose and archive read budgets with a defined stop rule that keeps an oversized member browsable and reports why; make partial loading explicit with a labeled read-only partial view, per-member failures, the previous complete profile preserved on failed reload and no repacking from an incomplete inventory; extend losslessness tests from text identity to seeded edit sequences (changed span, token shape on reparse, dirty state); and carry one decoding result (BOM, encoding, lossless status, first invalid offset) across loading, raw editing and the inspector. | [Parsing](../archive/audit-2026-12-25.md#7-file-loading-and-parsing) |
| AUD-08 | Coordinate a stable API and read-only CLI with [MAP-02](embeemap/02-shared-core.md). Test output against the desktop resolver. Split core extraction from the map session and add the no-Avalonia console smoke test in MAP-02.05. Start from the inspector and reference index: `list_entries`, `describe_field` and `explain_winner` return stable IDs, game, revision, effective and shadowed values and authored/inferred/absent provenance, with pagination. | [Core](../archive/audit-2026-12-25.md#8-core-library-and-cli) |
| AUD-09 | After AUD-08 assess local read-only tools, schemas and reviewable proposals. Test profile boundaries and response limits. Trace and validate with structured severity, rule ID, file ID, span, revision and incomplete-scan indicators. A `propose_edits` request carries document ID, expected revision, block occurrence, field, old token and proposed value, returns a patch preview with affected references and byte impact, keeps approval in JediEdit, rechecks revisions before applying and rejects stale proposals and ambiguous repeated keys. Default to explicit profile scope, read-only tools and bounded responses; treat game text as data, exclude host paths and binary payloads by default, and keep the standalone editor usable without any AI service. | [MCP](../archive/audit-2026-12-25.md#9-ai-usability-and-mcp) |
| AUD-10 | Compare outstanding type, relation and validation suggestions to current template data and lint coverage. Test one family at a time. From the later review's [template rules](../research/code-and-plans-audit-2026-12-27.md#templates): connected-field explanations for WeaponInfo custom animation, the vehicle splash pair, saber2 color and rank fallback slots; explicit representations for bounds stated only in descriptions (HandShader 0–255 as advisory bounds, siege rect/mappos as four components, rank lists as three slots, NPC reference 63-character truncation, blade color's fixed-index versus decimal-hue distinction); and enum/flag candidates (WeaponInfo.typeCharge numeric enum, an MB2-specific NPC class table, named vehicle-mode flags, an open MBSpecialWeapon lookup). Suggestions already shipped (isCustomBuild, primFireEnabled, meleeMoves, spawnerNPC/roundNPC metadata) become regression coverage; verify HandShader picker behavior before changing its string type. | [Templates](../archive/audit-2026-12-25.md#10-templates) |
| AUD-11 | Build a profile conflict bisector: given a known-good profile and a failing override, build temporary subsets of optional packages and classify each preview, preserving dependency groups and load order and leaving installed files untouched. Demonstrate one bad package among eight and a two-package interaction without claiming a single culprit. | [Additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans) |
| AUD-12 | Build a portable issue fixture from a diagnostic: minimal synthetic example with the relevant keys, quoting, encoding and expected rule ID, previewed with redacted paths and no original assets. Verify the example reproduces the same issue before export. | [Additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans) |
| AUD-13 | Extend the pinned regression scenes in CAP-04 with a repeatable project check that reruns the scene collection after a package change and highlights changed winners or new fallback rendering. | [Additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans) |
| AUD-14 | Build a field impact notebook: rationale and before/after observations for a class balance change in a separate local file, keyed by profile, source, entry and field. Show unresolved notes after a rename and verify adding a note changes no game bytes. | [Additional features](../research/code-and-plans-audit-2026-12-27.md#additional-features-outside-the-active-plans) |
