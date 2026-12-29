# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
This is a suggested order. Independent tasks can proceed in parallel.

## Now

| Task | Outcome |
| --- | --- |
| [SAVE-01](plans/save-integrity.md#save-validation-and-member-identity) | Save integrity complete (SAVE-01 to SAVE-08 done, including the Linux-verified SAVE-03): ordinary, close-time and mixed saves validate the same edits, member identity and external changes are checked before publication, and untouched bytes and empty directories are preserved. |
| [EDIT-01](plans/editor-improvements.md#grid-and-form-polish) to [EDIT-03](plans/editor-improvements.md#grid-and-form-polish) | Grid and form polish complete: resized grid widths persist per file type, diagnostics jump to their field or exact raw occurrence (Alt+Left returns), and section tabs hide while every field is hidden. |

## Next

| Task | Outcome |
| --- | --- |
| [EDIT-05](plans/editor-improvements.md#edit-05-sort-indicator) | Show the sort direction in the column header. |
| [EDIT-04](plans/editor-improvements.md#edit-04-field-and-file-state) | Show edited, error and unsaved states in words. |
| [FMT-01](plans/format-coverage.md#weapons-and-help) | Show inherited SWGL weapon values. |
| [HELP-01](plans/format-coverage.md#weapons-and-help) | Show longer help for the focused field. |
| [AUD-02](plans/platform-maintenance.md#aud-02-dynamic-field-rules), [AUD-23](plans/platform-maintenance.md#aud-23-template-checks) and [AUD-10](plans/platform-maintenance.md#aud-10-described-limits) | Make bundled templates stricter: the same rules everywhere, checked definitions and warnings for limits that are only described. |
| [TPL-01](plans/template-editing.md#overlay-loading-and-editing) | Load user format overrides with safe fallback. |
| [MENU-01](plans/menu-hud-editor.md#delivery-sequence) | Open standalone game menus losslessly from loose files and archives. |

## Later

- [Grid and form](plans/editor-improvements.md#grid-and-form-polish) work continues with column layouts and a section finder.
- [Editor workflows](plans/editor-improvements.md#authoring-workflows) include presets, new classes, nested folders, filters, similar entries, reference navigation and a randomizer.
- [Format coverage](plans/format-coverage.md) includes weapon power, attack definitions and glossary content.
- [Template editing](plans/template-editing.md) builds on file-based overrides with validation, reload and a visual editor.
- [Asset authoring](plans/asset-authoring.md) opens members in their own editors, reviews mixed saves, stages model edits and links maps to their files.
- [Menu editing](plans/menu-hud-editor.md#first-deliverable) reaches a movable HUD item before broader dialect support.
- [Renderer checks](plans/renderer-compatibility.md) compare matched game frames independently of the editor backend.
- [Platform maintenance](plans/platform-maintenance.md) covers the xUnit migration, [completed performance work](plans/platform-maintenance.md#performance-follow-ups) and [audit follow-ups](plans/platform-maintenance.md#suggested-order) such as undo, batch fixes and PK3 comparison.

## EmBeeMap integration

Start with the [linked workflow](plans/embeemap/01-linked-workflow.md).
Build a map with a custom character and team, package it and verify the spawn.
Use the [phase sequence](plans/embeemap/README.md#phase-sequence) to decide
whether to embed the editor. The [entity form](plans/embeemap/04-game-data-integration.md#map-entity-and-weather-files)
can proceed separately.

## Deferred

- [Point-buy UI, flag blocks, limits and encoding](plans/format-coverage.md#deferred-format-work)
- [Native Vulkan feasibility and conditional implementation](plans/renderer-compatibility.md#game-renderer-compatibility)
- [Optional tooling and theme chrome](plans/platform-maintenance.md#platform-decisions)

See [evidence and history](plans/README.md#evidence-and-history) for completed work.
