# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
This is a suggested order. Independent tasks can proceed in parallel.

## Now

| Task | Outcome |
| --- | --- |
| [SAVE-01](plans/save-integrity.md#save-validation-and-member-identity) | Mixed saves now run the same load-error validation as ordinary Save (SAVE-01, SAVE-02 and SAVE-04 done). SAVE-03 awaits a case-sensitive-volume run; see [SAVE-02 to SAVE-08](plans/save-integrity.md#save-validation-and-member-identity) for member identity, lossless bytes and external changes. |
| [FIX-01](plans/editor-improvements.md#fix-01-concurrent-form-builds) | Investigate a possible edit during a background form build. Reproduce before changing concurrency. |
| [EDIT-01](plans/editor-improvements.md#grid-and-form-polish) | Remember grid column widths by file type. |
| [EDIT-02](plans/editor-improvements.md#grid-and-form-polish) | Navigate from a diagnostic to its field. |
| [EDIT-03](plans/editor-improvements.md#grid-and-form-polish) | Hide empty form sections as field visibility changes. |

## Next

| Task | Outcome |
| --- | --- |
| [FMT-01](plans/format-coverage.md#weapons-and-help) | Show inherited SWGL weapon values. |
| [HELP-01](plans/format-coverage.md#weapons-and-help) | Show short and extended field help. |
| [TPL-01](plans/template-editing.md#overlay-loading-and-editing) | Load user format overrides with safe fallback. |
| [MENU-01](plans/menu-hud-editor.md#delivery-sequence) | Open standalone game menus losslessly from loose files and archives. |

## Later

- [Editor workflows](plans/editor-improvements.md#authoring-workflows) include presets, entry generation, folders, filters and a randomizer.
- [Format coverage](plans/format-coverage.md) includes weapon power, attack definitions and glossary content.
- [Template editing](plans/template-editing.md) builds on file-based overrides with validation, reload and a visual editor.
- [Asset authoring](plans/asset-authoring.md) connects native editors, mixed saves and map links.
- [Menu editing](plans/menu-hud-editor.md#first-deliverable) reaches a movable HUD item before broader dialect support.
- [Renderer checks](plans/renderer-compatibility.md) compare matched game frames independently of the editor backend.
- [Platform maintenance](plans/platform-maintenance.md) covers xUnit migration, performance follow-ups and audit proposals.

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
