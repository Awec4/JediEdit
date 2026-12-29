# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed tasks are cleared out below; their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

## Ready to progress

All 46 tasks whose plan status is Ready are listed here. Each was checked
against its plan table: 43 have no prerequisite task and EDIT-12, EDIT-13
and AUD-01 depend only on tasks already marked Done. No task is currently
marked In progress. Sequencing notes in the plans still apply: start the
editor work with EDIT-05 and EDIT-04, follow the
[audit suggested order](plans/platform-maintenance.md#suggested-order)
(AUD-02 first, AUD-16 before AUD-01, AUD-06 and AUD-08 where possible),
and do AUD-02 before TPL-01.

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
| [AUD-02](plans/platform-maintenance.md#aud-02-dynamic-field-rules) | S | Use the same rules for dynamic fields in the form and in validation. |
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
| [AUD-23](plans/platform-maintenance.md#aud-23-template-checks) | S | Reject unknown template properties and dangling references in tests. |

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
