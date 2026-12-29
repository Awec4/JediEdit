# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed tasks are cleared out below; their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

## Ready to progress

All 44 tasks whose plan status is Ready are listed here. Each was checked
against its plan table: 41 have no prerequisite task and EDIT-12, EDIT-13
and AUD-01 depend only on tasks already marked Done. No task is currently
marked In progress. Sequencing notes in the plans still apply: start the
editor work with EDIT-05 and EDIT-04, and follow the
[audit suggested order](plans/platform-maintenance.md#suggested-order)
(AUD-16 before AUD-01, AUD-06 and AUD-08 where possible). Chunk A foundations
AUD-23 and AUD-02 are Done, so AUD-02 no longer gates TPL-01.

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
| [EDIT-16](plans/editor-improvements.md#edit-16-similar-entries) | S | List entries similar to the selected one, best match first. |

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
| [AUD-01](plans/platform-maintenance.md#aud-01-profile-wide-problems) | M | List problems of the whole profile and jump to each. |
| [AUD-03](plans/platform-maintenance.md#aud-03-pk3-save-progress) | M | Show progress and allow canceling when saving a PK3. |
| [AUD-04](plans/platform-maintenance.md#aud-04-skill-table) | M | Edit point-buy skills in a table. |
| [AUD-05](plans/platform-maintenance.md#aud-05-generated-field-reference) | M | Generate a field reference and check that it is current. |
| [AUD-06](plans/platform-maintenance.md#aud-06-batch-fixes) | M | Preview and apply safe fixes across files. |
| [AUD-07](plans/platform-maintenance.md#aud-07-unreadable-members) | M | Keep loading a PK3 when one member cannot be read. |
| [AUD-08](plans/platform-maintenance.md#aud-08-command-line-checks) | M | Check files and list winners from the command line. |
| [AUD-09](plans/platform-maintenance.md#aud-09-mcp-references-and-winners) | M | Let MCP clients find references and see why a file wins. |
| [AUD-10](plans/platform-maintenance.md#aud-10-described-limits) | M | Check limits that are only described in text. |
| [AUD-11](plans/platform-maintenance.md#aud-11-conflict-search) | M | Find the package behind a conflict by testing subsets. |
| [AUD-13](plans/platform-maintenance.md#aud-13-pinned-winners) | M | Pin the expected winners of chosen assets and check them again. |
| [AUD-14](plans/platform-maintenance.md#aud-14-field-notes) | M | Attach local balance notes to fields. |
| [AUD-15](plans/platform-maintenance.md#aud-15-mcp-edit-preview) | M | Let MCP clients preview field edits. |
| [AUD-16](plans/platform-maintenance.md#aud-16-diagnostic-codes) | M | Give every diagnostic a stable code. |
| [AUD-17](plans/platform-maintenance.md#aud-17-save-behavior-table) | S | Add a table of save behavior to the guide. |
| [AUD-18](plans/platform-maintenance.md#aud-18-undo-and-redo) | M | Undo and redo across form and raw edits. |
| [AUD-19](plans/platform-maintenance.md#aud-19-pk3-comparison) | M | Compare two PK3 files. |
| [AUD-20](plans/platform-maintenance.md#aud-20-random-edit-tests) | M | Test random edit sequences for lost or changed bytes. |
| [AUD-21](plans/platform-maintenance.md#aud-21-named-numeric-values) | S | Offer named values for two numeric fields. |
| [AUD-22](plans/platform-maintenance.md#aud-22-connected-fields) | M | Explain fields that other fields switch off or replace. |

#### Platform chunks and waves

The 20 Ready AUD tasks above (22 counting AUD-02 and AUD-23, now Done) are
formally independent (only AUD-01 requires EDIT-02, already Done), but they
share hotspot files, so they are grouped into loosely connected chunks. Work
inside a chunk is sequential where it touches one file; chunks in the same
wave can proceed in parallel.

| Chunk | Tasks | Shared surface and internal order |
| --- | --- | --- |
| A — Template truth | AUD-10, AUD-21, AUD-22 (AUD-23, AUD-02 Done) | One owner for `FieldTemplate`, template JSON and fingerprints. AUD-23 → AUD-02 → AUD-10/21/22: AUD-23's range-without-limit list feeds AUD-10, and AUD-02's copy-the-whole-field test must land before AUD-10 adds new properties. |
| B — Diagnostic codes | AUD-16 | All `DiagnosticIssue`/`ValidationIssue` construction sites; the compiler-required `Code` freezes the API. Parallel to A except `MbchValidator.cs`, which one owner should take first. |
| C — Diagnostics UX and batch fixes | AUD-01, AUD-06 | `MainViewModel.Diagnostics.cs` / RowChecks, then `FileDiagnosticsService.Fixes.cs`. AUD-06's batch undo needs Chunk E. |
| D — Archive load/save/compare | AUD-07, AUD-03, AUD-19 | AUD-07's per-member load failures and skipped-winner semantics freeze before AUD-03 threads progress/cancellation through `WriteArchive`; AUD-19 reuses the reader. |
| E — Editing integrity | AUD-20, AUD-18 | AUD-20 (random edit tests, test-only) is the safety net; AUD-18 adds per-file undo through the raw-edit path. |
| F — Headless interfaces | AUD-08, AUD-09, AUD-15 | AUD-08 CLI dispatch in `Program.cs`; AUD-09 → AUD-15 share `McpTools.cs`. Both need the shared winner-reason core and AUD-16 codes. |
| G — Winner and conflict analysis | AUD-11, AUD-13 | Temporary profiles and pinned winners; consumes duplicate-winner logic from D/F. Rare cases, so last. |
| H — Isolated features and docs | AUD-04, AUD-14, AUD-05, AUD-17 | AUD-04/AUD-14 touch only form UI and the JSON store. AUD-05 waits for A's schema; AUD-17 is finalised after D. |

Waves:

1. **Wave 0 — foundations, merge first:** Chunk A and Chunk B.
2. **Wave 1 — parallel:** Chunk D, Chunk E, Chunk F, AUD-01, and AUD-04/AUD-14 from Chunk H.
3. **Wave 2:** AUD-06 (after B and E), AUD-05 (after A), AUD-17 (after D), then Chunk G. AUD-12 becomes Ready when AUD-16 lands.

Freeze points between chunks: `DiagnosticIssue.Code` (B), the
copy-the-whole-field dynamic rule (A), the per-member load-failure result (D),
the undo record/restore API (E), and the single winner-reason function (F,
shared with ASSET-10). Chunk A started: AUD-23 and AUD-02 are Done; AUD-10,
AUD-21 and AUD-22 remain.

## Not ready yet

### Blocked

- [FMT-02](plans/format-coverage.md#fmt-02-weapon-damage-estimate) (weapon damage estimate) waits for FMT-01.
- [AUD-12](plans/platform-maintenance.md#aud-12-issue-example) (issue example from a diagnostic) waits for AUD-16.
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
