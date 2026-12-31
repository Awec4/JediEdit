# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed tasks are cleared out below; their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

Run `./tools/test.ps1 PlanCheckerTests` to regenerate `obj/agent/dependencies.md`.
It ranks Ready tasks by the work each completion unlocks. See the
[verification ledger](verification.md) for build and platform coverage.

## Ready to progress

All 36 Ready tasks are listed here. Their prerequisites are satisfied.
No task is currently marked In progress.

### Editor improvements

[Reference navigation](plans/editor-improvements.md#edit-13-reference-occurrences) is complete.
The [class randomizer](plans/editor-improvements.md#edit-11-randomizer),
[combined filters](plans/editor-improvements.md#edit-10-combined-filters),
[sort indicator](plans/editor-improvements.md#edit-05-sort-indicator),
[section finder](plans/editor-improvements.md#edit-12-section-finder) and
[form presets](plans/editor-improvements.md#edit-07-form-presets) are complete.
Completed duplicate review work is recorded in the editor plan under
[EDIT-17](plans/editor-improvements.md#edit-17-structural-similarity),
[EDIT-16](plans/editor-improvements.md#edit-16-similar-entries) and
[EDIT-18](plans/editor-improvements.md#edit-18-near-duplicate-review).

Start with shared generation, preset sampling and field statistics. Theme
filters and MBCH scoring can proceed alongside them.

| Task | Size | Outcome |
| --- | --- | --- |
| [EDIT-21](plans/editor-improvements.md#edit-21-siege-class-generation) | M | Extract shared generation logic and randomize `.scl` classes. |
| [EDIT-22](plans/editor-improvements.md#edit-22-npc-generation) | M | Randomize one `.npc` definition and its optional equipment. |
| [EDIT-23](plans/editor-improvements.md#edit-23-bot-generation) | M | Generate `.jkb` personalities and legal Force combinations. |
| [EDIT-24](plans/editor-improvements.md#edit-24-vehicle-and-weapon-feasibility) | S | Prototype `.veh` and `.wpn` generation separately. |
| [EDIT-25](plans/editor-improvements.md#edit-25-weighted-generation) | M | Sample abilities and values using preset weights and numeric steps. |
| [EDIT-28](plans/editor-improvements.md#edit-28-field-statistics) | M | Compute reusable field distributions for selected entries. |
| [EDIT-32](plans/editor-improvements.md#edit-32-theme-filters) | M | Define overlapping themes with filters and membership overrides. |
| [EDIT-34](plans/editor-improvements.md#edit-34-mbch-power-heuristic) | M | Separate power profiles by format and preserve existing `.mbch` scoring. |

### Format coverage

| Task | Size | Outcome |
| --- | --- | --- |
| [FMT-01](plans/format-coverage.md#fmt-01-inherited-weapon-values) | M | Show inherited base weapon values without writing omitted values on browse. |
| [FMT-03](plans/format-coverage.md#fmt-03-attacks-in-weaponsdat) | S | Edit `attackDefinition` blocks in SWGL `weapons.dat` files through the form. |
| [HELP-01](plans/format-coverage.md#help-01-longer-field-help) | S | Show longer help for the focused field in an info panel. |
| [HELP-02](plans/format-coverage.md#help-02-value-descriptions) | M | Describe weapons, holdables, powerups and NPC classes for JA and SWGL. |

### Template editing

| Task | Size | Outcome |
| --- | --- | --- |
| [TPL-01](plans/template-editing.md#tpl-01-format-overrides) | M | Load user format overrides by ID with filename precedence, bundled fallback and safe handling of malformed overlays. |

### Asset authoring

[Unused asset review](plans/asset-authoring.md#asset-16-assets-with-zero-references)
(ASSET-16) is available in the asset browser.

| Task | Size | Outcome |
| --- | --- | --- |
| [ASSET-06](plans/asset-authoring.md#asset-06-files-used-by-a-map) | M | Show the teams and classes a map uses, for both team formats. |
| [ASSET-08](plans/asset-authoring.md#asset-08-image-view) | S | Show images in the inspector. |
| [ASSET-09](plans/asset-authoring.md#asset-09-inspector-page-cache) | S | Page backwards in the inspector without restarting decompression each time. |
| [ASSET-10](plans/asset-authoring.md#asset-10-duplicate-review) | M | Explain which duplicate wins and why, and jump to it. |
| [ASSET-18](plans/asset-authoring.md#asset-18-file-selection) | S | Select statistics inputs by file list or filter and identify duplicate sources. |
| [ASSET-19](plans/asset-authoring.md#asset-19-file-measurements) | M | Measure file sizes and GLM and MD3 vertex and triangle counts. |
| [ASSET-32](plans/asset-authoring.md#asset-32-scan-resilience-and-coverage-reporting) | M | Report unused scan coverage, recover from unreadable inputs and retry failures. |
| [ASSET-41](plans/asset-authoring.md#asset-41-bsp-entity-lump-reader) | S | Read a bounded BSP entity lump for the siege picker and export. |

### Map files

| Task | Size | Outcome |
| --- | --- | --- |
| [ENT-01](plans/embeemap/04-game-data-integration.md#ent-01-standalone-entity-form) | M | Add ent.json with unknown-key preservation and reference tests independently of the embedded editor. |

### Optional AI audio plugin

| Task | Size | Outcome |
| --- | --- | --- |
| [AIA-01](plans/ai-audio.md#aia-01-local-inference-benchmarks) | M | Test local sound variations and reference-based dialogue outside JediEdit. Record quality, resource use and licensing before choosing providers. |

### Game menus and HUDs

| Task | Size | Outcome |
| --- | --- | --- |
| [MENU-01](plans/menu-hud-editor.md#menu-01-register-menu-files) | S | Register `.menu` across loading, filters and selector; open a standalone loose file and a PK3 member losslessly. |

### Model, effect and shader previews

Start with the model inspector, effect timeline or shader stage controls.
Warning navigation benefits both effects and shaders. Model capture is available
in the [preview](user-guide.md#3d-preview) and the [screenshot tool](../tools/README.md#textured-glm-screenshots).

| Task | Size | Outcome |
| --- | --- | --- |
| [MV-01](plans/model-viewer-enhancements.md#mv-01-model-tree) | M | Search a model's surfaces, bones and attachment points and highlight the selection. |
| [MV-02](plans/model-viewer-enhancements.md#mv-02-detail-levels) | S | Switch GLM detail levels without losing the current pose. |
| [MV-10](plans/model-viewer-enhancements.md#mv-10-pose-stepping) | S | Step through exact poses with interpolation off and choose playback rates. |
| [MV-27](plans/model-viewer-enhancements.md#mv-27-detached-model-preview) | M | Open and pin a model in the separate preview window. |
| [MV-28](plans/model-viewer-enhancements.md#mv-28-warning-navigation) | M | Jump from a warning to its shader stage or effect primitive. |
| [MV-29](plans/model-viewer-enhancements.md#mv-29-effect-timeline) | M | See when each primitive spawns and step between effect events. |
| [MV-30](plans/model-viewer-enhancements.md#mv-30-stage-inspection) | M | Inspect the composite through a shader stage or mute individual passes. |
| [MV-50](plans/model-viewer-enhancements.md#mv-50-binary-validation) | M | Validate a GLM and its animation before rendering or exporting, with actionable diagnostics for bad offsets. |

### Renderer and capture

| Task | Size | Outcome |
| --- | --- | --- |
| [CAP-04](plans/renderer-compatibility.md#cap-04-local-view-presets) | M | Save named local views without changing game files. |
| [CAP-06](plans/renderer-compatibility.md#cap-06-offscreen-capture) | M | Extract a shared offscreen context for textured capture. |

### Editor appearance

The [theme catalogue](plans/editor-themes.md#phase-2-visual-identity) now
has seven Standard and nineteen Fun themes. The next steps are the gallery
and local theme files. Generation filters belong to EDIT-32.

| Task | Size | Outcome |
| --- | --- | --- |
| [THEME-31](plans/editor-themes.md#theme-31-gallery) | M | Browse the gallery by keyboard with live preview. |
| [THEME-32](plans/editor-themes.md#theme-32-local-theme-files) | M | Load and validate versioned local theme files. |

### Platform and maintenance

Waves 0–2 are complete. The [audit follow-ups](plans/platform-maintenance.md#audit-follow-ups)
record the results for AUD-01 through AUD-23. Wave 2 delivered the
[field reference](user-guide.md#form-tab), [save table](user-guide.md#unsaved-changes-and-saving),
[conflict search](user-guide.md#conflict-search), [pinned winners](user-guide.md#pinned-winners)
and [diagnostic examples](user-guide.md#export-a-diagnostic-example).

## Not ready yet

### Blocked

- [THEME-33–35](plans/editor-themes.md#phase-3-personalisation) add sharing, visual editing and recovery after local theme loading.
- [EDIT-31, EDIT-26–27](plans/editor-improvements.md#edit-31-generation-preset-editor) build the preset editor on EDIT-25, then generate MBTC and TEAM rosters. TEAM also uses SCL generation and scoring.
- [EDIT-33, EDIT-29–30](plans/editor-improvements.md#edit-33-statistics-reports) use EDIT-28 and EDIT-32 for reports, heuristic review and auto-fill. Only review requires the report UI.
- [EDIT-35–38](plans/editor-improvements.md#format-specific-power-estimates) extend EDIT-34 with SCL, NPC, VEH and WPN profiles. NPC, VEH and WPN use EDIT-29 for calibration. WPN also uses FMT-02.
- [ASSET-07](plans/asset-authoring.md#asset-07-map-entity-picker) uses ASSET-41 for the BSP fallback.
- [ASSET-33–38](plans/asset-authoring.md#unused-asset-audits) extend ASSET-32 with explanations, comparison, deeper scans and runtime checks.
- [ASSET-17, ASSET-20–31](plans/asset-authoring.md#asset-17-asset-statistics) build on selection and measurements in ASSET-18 and ASSET-19.
- [ASSET-13, ASSET-15](plans/asset-authoring.md#player-model-authoring) need MV-50 for export and rebuilding. Rebuilding also requires ASSET-14.
- [MV-03–09, MV-11–22, MV-24–26](plans/model-viewer-enhancements.md#delivery-order) extend inspection, animation, equipment and scenes.
- [MV-31–33](plans/model-viewer-enhancements.md#shared-preview-tools) add capture, comparison and picking.
- [MV-34–38](plans/model-viewer-enhancements.md#effect-inspection) extend the timeline. MV-38 needs MV-29 and ASSET-11.
- [AUDIO-01, AUDIO-02, AUDIO-04–05, AUDIO-15](plans/audio-support.md#inspection-and-comparison) separate waveform analysis on AUDIO-14 from playback on ASSET-11.
- [AIA-02, AIA-04–06, AIA-08–11](plans/ai-audio.md#first-integrated-release) depend on benchmark and worker decisions. Candidate review uses ASSET-11, AUDIO-03 and AUDIO-04. AIA-11 needs AUDIO-05 for sets.
- [MV-40–42](plans/model-viewer-enhancements.md#shader-inspection) build on stage inspection and picking.
- [CAP-05](plans/renderer-compatibility.md#game-renderer-compatibility) replays CAP-04 presets using MV-44.
- [MV-45–49, MV-51](plans/model-viewer-enhancements.md#player-model-checks) cover pose batches, UVs, weights, bolts, packages and revision comparisons. MV-45 and MV-51 need CAP-05.
- [MV-52, ASSET-40, MV-54](plans/player-model-workflow.md#model-interchange) start with ASSET-39 import. Native export needs skeleton mapping and MV-50. Bolt editing also needs MV-48 and ASSET-43.
- [MV-56–61, MV-63–68, MV-70](plans/player-model-workflow.md#reference-and-pose-checks) add reference views, measurements, pose checks, contact sheets, UV tools and skin editing.
- [MV-72–75, MV-77](plans/player-model-workflow.md#automation-and-package-review) cover MCP capture after CAP-06, inspection, pose batches, JSON diagnostics and verified packaging.
- [FMT-02](plans/format-coverage.md#fmt-02-weapon-damage-estimate) waits for FMT-01.
- [AUD-24](plans/platform-maintenance.md#aud-24-unconfirmed-mb2-values) waits for values read from the MB2 .dlls.
- [R7](plans/renderer-compatibility.md#game-renderer-compatibility) waits for the deferred Vulkan prototype R6.

### Proposed

- [THEME-36](plans/editor-themes.md#theme-36-advanced-styling) explores advanced controls for custom styling after the colour editor.
- [MV-39, MV-43](plans/model-viewer-enhancements.md#effect-inspection) explore wind, paper and synthetic lighting.
- [MENU-02–12](plans/menu-hud-editor.md#delivery-sequence) cover HUD movement with MENU-12 history, MENU-07 reopen checks and MENU-11 creation.
- [TPL-02–05](plans/template-editing.md#overlay-loading-and-editing) cover enums, reload, editing and recoverable migrations.
- [EDIT-14–15, EDIT-19–20](plans/editor-improvements.md#authoring-workflows) cover weapon imports, multi-entry presets, cross-file search and exact field navigation.
- [ASSET-11, AUDIO-03, AUDIO-06–14, AUDIO-16](plans/audio-support.md#delivery-order) cover playback, decoding, conversion, search, audits, editing and contextual sound.
- [AIA-03, AIA-07, AIA-12–14](plans/ai-audio.md#optional-extensions) extend installation, voices, packs, editing and providers.
- [ASSET-12, ASSET-42–44](plans/asset-authoring.md#split-off-asset-work) cover occurrence identity, rename review, staged undo and skin references.
- [ASSET-45–56](plans/asset-authoring.md#additional-authoring-work) cover configuration, motion, scripts, media and compiled assets.
- [ASSET-14](plans/asset-authoring.md#player-model-authoring) needs mesh selection and LOD rules.
- [ASSET-39, MV-53, MV-55](plans/player-model-workflow.md#model-interchange) need import limits, alignment rules and reduction tolerances.
- [MV-62, MV-69, MV-71, MV-76, MV-78–81](plans/player-model-workflow.md) cover clipping, variants, portraits, reload, motion capture, class previews, gameplay bounds and playtesting.
- [R5, CAP-01–03](plans/renderer-compatibility.md#game-renderer-compatibility) compare game targets and explain backend confidence.
- [PLAT-06–08](plans/platform-maintenance.md#platform-decisions) track hosted CI, live screen readers and non-Windows capture evidence.
- [MAP-01–07](plans/embeemap/README.md#phase-sequence) cover linked and embedded map workflows.

### Deferred

- [FMT-04–08](plans/format-coverage.md#deferred-format-work) cover point-buy UI, flags, limits, encoding and description checks.
- [R6](plans/renderer-compatibility.md#game-renderer-compatibility) explores native Vulkan feasibility.
- [PLAT-02–03](plans/platform-maintenance.md#platform-decisions) cover optional tooling and themed controls.

## EmBeeMap integration

All seven integration phases are Proposed. ENT-01 is independent of them.
Start with the [linked workflow](plans/embeemap/01-linked-workflow.md).
Build a map with a custom character and team, package it and verify the spawn.
Use the [phase sequence](plans/embeemap/README.md#phase-sequence) to decide
whether to embed the editor. The [entity form](plans/embeemap/04-game-data-integration.md#map-entity-and-weather-files)
can proceed separately as ENT-01. ASSET-41 supplies BSP data for ASSET-07.

See [evidence and history](plans/README.md#evidence-and-history) for completed work.
