# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed tasks are cleared out below; their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

## Ready to progress

All 22 Ready tasks are listed here. Twenty have no prerequisite task.
EDIT-12 and EDIT-13 depend only on completed tasks. No task is currently
marked In progress. Start editor work with EDIT-05.

### Editor improvements

| Task | Size | Outcome |
| --- | --- | --- |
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

Waves 0–2 are complete. The [audit follow-ups](plans/platform-maintenance.md#audit-follow-ups)
record the results for AUD-01 through AUD-23. Wave 2 delivered the
[field reference](user-guide.md#form-tab), [save table](user-guide.md#unsaved-changes-and-saving),
[conflict search](user-guide.md#conflict-search), [pinned winners](user-guide.md#pinned-winners)
and [diagnostic examples](user-guide.md#export-a-diagnostic-example).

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
