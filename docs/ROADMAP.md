# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed tasks are cleared out below; their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

## Ready to progress

All 33 tasks whose plan status is Ready are listed here. Of these, 30
have no prerequisite task and EDIT-12, EDIT-13
and AUD-12 depend only on tasks already marked Done. No task is currently
marked In progress. Sequencing notes in the plans still apply: start the
editor work with EDIT-05 and EDIT-04, and follow the
[audit suggested order](plans/platform-maintenance.md#suggested-order).
Chunks A, B, C, D and E are Done (AUD-23, AUD-02, AUD-10, AUD-21, AUD-22, AUD-16, AUD-01,
AUD-06, AUD-07, AUD-03, AUD-19, AUD-20 and AUD-18), so AUD-02 no longer gates TPL-01 and
AUD-12 is unblocked.

### Editor improvements

| Task | Size | Outcome |
| --- | --- | --- |
| [EDIT-04](plans/editor-improvements.md#edit-04-field-and-file-state) | S | Show edited, error and unsaved states in words in the form. |
| [EDIT-05](plans/editor-improvements.md#edit-05-sort-indicator) | S | Show the sort direction in the column header. |
| [EDIT-06](plans/editor-improvements.md#edit-06-column-layout) | M | Save column visibility and order per profile and file type. |
| [EDIT-12](plans/editor-improvements.md#edit-12-section-finder) | M | Give dense forms a section finder with counts for changed, invalid and hidden fields. |
| [EDIT-07](plans/editor-improvements.md#edit-07-form-presets) | M | Save selected fields as a named preset and apply it to another entry. |
| [EDIT-08](plans/editor-improvements.md#edit-08-new-class-from-an-existing-one) | M | Create a class from a loaded one with a unique identity; the source stays unchanged. |
| [EDIT-09](plans/editor-improvements.md#edit-09-recursive-folders) | M | Open nested folders with progress and cancellation, verifying duplicate winners. |
| [EDIT-10](plans/editor-improvements.md#edit-10-combined-filters) | M | Combine filters for class, model, origin and map. |
| [EDIT-11](plans/editor-improvements.md#edit-11-randomizer) | M | Preview random class values under a power cap; cancel without changes. |
| [EDIT-13](plans/editor-improvements.md#edit-13-reference-occurrences) | M | Step through every occurrence of a reference, including two in one block. |

Completed duplicate review work is recorded in the editor plan under
[EDIT-17](plans/editor-improvements.md#edit-17-structural-similarity),
[EDIT-16](plans/editor-improvements.md#edit-16-similar-entries) and
[EDIT-18](plans/editor-improvements.md#edit-18-near-duplicate-review).

### Format coverage

| Task | Size | Outcome |
| --- | --- | --- |
| [FMT-01](plans/format-coverage.md#weapons-and-help) | M | Show inherited base weapon values without writing omitted values on browse. |
| [FMT-03](plans/format-coverage.md#fmt-03-attacks-in-weaponsdat) | S | Edit `attackDefinition` blocks in SWGL `weapons.dat` files through the form. |
| [HELP-01](plans/format-coverage.md#help-01-longer-field-help) | S | Show longer help for the focused field in an info panel. |
| [HELP-02](plans/format-coverage.md#help-02-value-descriptions) | M | Describe weapons, holdables, powerups and NPC classes for JA and SWGL. |

### Template editing

| Task | Size | Outcome |
| --- | --- | --- |
| [TPL-01](plans/template-editing.md#overlay-loading-and-editing) | M | Load user format overrides by ID with filename precedence, bundled fallback and safe handling of malformed overlays (AUD-02 first). |

### Asset authoring

| Task | Size | Outcome |
| --- | --- | --- |
| [ASSET-04](plans/asset-authoring.md#asset-04-game-folder-suggestions) | M | Suggest assets from the whole game folder, not only from opened files. |
| [ASSET-05](plans/asset-authoring.md#asset-05-image-and-sound-checks) | M | Flag images and sounds that the game's loader would reject, without blocking export. |
| [ASSET-06](plans/asset-authoring.md#asset-06-files-used-by-a-map) | M | Show the teams and classes a map uses, for both team formats. |
| [ASSET-07](plans/asset-authoring.md#asset-07-map-entity-picker) | M | Suggest map entity names for `.siege` targets. |
| [ASSET-08](plans/asset-authoring.md#asset-08-image-view) | S | Show images in the inspector. |
| [ASSET-09](plans/asset-authoring.md#asset-09-inspector-page-cache) | S | Page backwards in the inspector without restarting decompression each time. |
| [ASSET-10](plans/asset-authoring.md#asset-10-duplicate-review) | M | Explain which duplicate wins and why, and jump to it. |

### Game menus and HUDs

| Task | Size | Outcome |
| --- | --- | --- |
| [MENU-01](plans/menu-hud-editor.md#delivery-sequence) | S | Register `.menu` across loading, filters and selector; open a standalone loose file and a PK3 member losslessly. |

### Platform and maintenance

| Task | Size | Outcome |
| --- | --- | --- |
| [AUD-04](plans/platform-maintenance.md#aud-04-skill-table) | M | Edit point-buy skills in a table. |
| [AUD-05](plans/platform-maintenance.md#aud-05-generated-field-reference) | M | Generate a field reference and check that it is current. |
| [AUD-08](plans/platform-maintenance.md#aud-08-command-line-checks) | M | Check files and list winners from the command line. |
| [AUD-09](plans/platform-maintenance.md#aud-09-mcp-references-and-winners) | M | Let MCP clients find references and see why a file wins. |
| [AUD-11](plans/platform-maintenance.md#aud-11-conflict-search) | M | Find the package behind a conflict by testing subsets. |
| [AUD-12](plans/platform-maintenance.md#aud-12-issue-example) | S | Turn a diagnostic into a small example without game content. |
| [AUD-13](plans/platform-maintenance.md#aud-13-pinned-winners) | M | Pin the expected winners of chosen assets and check them again. |
| [AUD-14](plans/platform-maintenance.md#aud-14-field-notes) | M | Attach local balance notes to fields. |
| [AUD-15](plans/platform-maintenance.md#aud-15-mcp-edit-preview) | M | Let MCP clients preview field edits. |
| [AUD-17](plans/platform-maintenance.md#aud-17-save-behavior-table) | S | Add a table of save behavior to the guide. |

#### Platform chunks and waves

The 10 Ready AUD tasks above (23 counting AUD-16, AUD-02, AUD-23, AUD-10, AUD-21, AUD-22, AUD-01, AUD-06, AUD-07, AUD-03, AUD-19, AUD-20 and AUD-18, now Done) are
formally independent (the remaining prerequisites are already Done), but they
share hotspot files, so they are grouped into loosely connected chunks. Work
inside a chunk is sequential where it touches one file; chunks in the same
wave can proceed in parallel.

| Chunk | Tasks | Shared surface and internal order |
| --- | --- | --- |
| A — Template truth | AUD-10, AUD-21, AUD-22 (AUD-23, AUD-02 Done) | Done 2026-12-29. One owner for `FieldTemplate`, template JSON and fingerprints: AUD-23 named text-only limits with reviewed exceptions, AUD-02 made dynamic fields copy the whole field, AUD-10 turned described limits into warnings (warning bounds, number lists, 63-byte NPC names, blade-colour hues), AUD-21 named the numeric `typeCharge`/`MBSpecialWeapon` values without rewriting unknown numbers, and AUD-22 added template relations shown as connected-field notes with jump-to links. |
| B — Diagnostic codes | AUD-16 | Done 2026-12-29. One catalog (`DiagnosticCodes`, JE1001–JE5013) owns every code in five groups; both issue records require `Code`, so the compiler finds missing ones and the API is frozen. Codes are shown in Diagnostics, the form summary, the save preflight and MCP results, and [the documented list](diagnostic-codes.md) is kept in step by test. |
| C — Diagnostics UX and batch fixes | AUD-01, AUD-06 | Done 2026-12-29. Row checks keep their issues (capped at 10,000) in the profile diagnostics window with severity/text filters and per-file grouping; jumping re-scans the target file. Safe fixes preview by file with old/new text, apply one at a time with a re-scan after each, skip stale items, stay unsaved and undo from per-batch snapshots (batch-local, so Chunk E's general undo is still separate). |
| D — Archive load/save/compare | AUD-07, AUD-03, AUD-19 | Done 2026-12-29. Unreadable text members load as placeholders that keep winning duplicates (JE5014, 16 MiB per member, 512 MiB per archive), untouched members copy with checksum checks while damaged ones refuse the save, pk3 and asset saves report uncompressed progress with cancellation, and two archives can be compared member by member. |
| E — Editing integrity | AUD-20, AUD-18 | Done 2026-12-30. Seeded random edit sequences (AUD-20, test-only) check every step round-trips with untouched tokens byte-identical and a final revert byte-exact; per-file undo and redo (AUD-18) record form, raw, fix, block and revert edits in `GameFile`, restore through the raw-edit path, join quick same-field commits, and answer to Ctrl+Z/Ctrl+Y outside text boxes with the ribbon saying what will be undone. |
| F — Headless interfaces | AUD-08, AUD-09, AUD-15 | AUD-08 CLI dispatch in `Program.cs`; AUD-09 → AUD-15 share `McpTools.cs`. Both need the shared winner-reason core and AUD-16 codes. |
| G — Winner and conflict analysis | AUD-11, AUD-13 | Temporary profiles and pinned winners; consumes duplicate-winner logic from D/F. Rare cases, so last. |
| H — Isolated features and docs | AUD-04, AUD-14, AUD-05, AUD-17 | AUD-04/AUD-14 touch only form UI and the JSON store. AUD-05 waits for A's schema; AUD-17 is finalised after D. |

Waves:

1. **Wave 0 — foundations, merge first:** Chunk A, Chunk B, Chunk C, Chunk D and Chunk E (all Done).
2. **Wave 1 — parallel:** Chunk F, and AUD-04/AUD-14 from Chunk H.
3. **Wave 2:** AUD-05 (after A), AUD-17 (after D), then Chunk G. AUD-12 is Ready now that AUD-16 is Done.

Freeze points between chunks: `DiagnosticIssue.Code` (B), the
copy-the-whole-field dynamic rule (A), the per-member load-failure result (D),
the undo record/restore API (E), and the single winner-reason function (F,
shared with ASSET-10). Chunks A, B, C and D are Done (2026-12-29) and Chunk E is Done
(2026-12-30); AUD-05 no longer waits on its schema.

## Not ready yet

### Blocked

- [FMT-02](plans/format-coverage.md#fmt-02-weapon-damage-estimate) (weapon damage estimate) waits for FMT-01.
- [AUD-24](plans/platform-maintenance.md#aud-24-unconfirmed-mb2-values) waits for values read from the MB2 .dlls.
- R7 in [renderer compatibility](plans/renderer-compatibility.md#game-renderer-compatibility) waits for the deferred R6 Vulkan prototype.

### Proposed

Scope or approach still needs review before these can become Ready:

- [Menu and HUD sequence](plans/menu-hud-editor.md#delivery-sequence) from MENU-02 onward, reaching a movable HUD item.
- [Template editing](plans/template-editing.md#overlay-loading-and-editing) beyond file-based overrides: enum overlays, reload and a visual editor (TPL-02 to TPL-04).
- [Editor split-offs](plans/editor-improvements.md#split-off-work): weapon override import/export and applying a preset to several entries (EDIT-14, EDIT-15).
- [Asset split-offs](plans/asset-authoring.md#split-off-asset-work): audio playback and updating references to a renamed asset (ASSET-11, ASSET-12).
- [Renderer comparisons](plans/renderer-compatibility.md#game-renderer-compatibility) against matched game frames (R5, CAP-01 to CAP-04).
- EmBeeMap phases MAP-01 to MAP-07; see [below](#embeemap-integration).

### Deferred

- [FMT-04 to FMT-08: point-buy UI, flag blocks, limits and encoding](plans/format-coverage.md#deferred-format-work)
- [R6: native Vulkan feasibility prototype](plans/renderer-compatibility.md#game-renderer-compatibility)
- [PLAT-02 and PLAT-03: optional tooling and themed-control checks](plans/platform-maintenance.md#platform-decisions)

## EmBeeMap integration

All seven phases are Proposed, so none appears in the Ready list yet.
Start with the [linked workflow](plans/embeemap/01-linked-workflow.md).
Build a map with a custom character and team, package it and verify the spawn.
Use the [phase sequence](plans/embeemap/README.md#phase-sequence) to decide
whether to embed the editor. The [entity form](plans/embeemap/04-game-data-integration.md#map-entity-and-weather-files)
can proceed separately; ASSET-07 above is the related Ready picker work.

See [evidence and history](plans/README.md#evidence-and-history) for completed work.
