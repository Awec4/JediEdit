# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed tasks are cleared out below; their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

## Ready to progress

All 24 Ready tasks are listed here. Their prerequisites are satisfied.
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

[Unused asset review](plans/asset-authoring.md#asset-16-assets-with-zero-references)
(ASSET-16) is available in the asset browser.

| Task | Size | Outcome |
| --- | --- | --- |
| [ASSET-06](plans/asset-authoring.md#asset-06-files-used-by-a-map) | M | Show the teams and classes a map uses, for both team formats. |
| [ASSET-07](plans/asset-authoring.md#asset-07-map-entity-picker) | M | Suggest map entity names for `.siege` targets. |
| [ASSET-08](plans/asset-authoring.md#asset-08-image-view) | S | Show images in the inspector. |
| [ASSET-09](plans/asset-authoring.md#asset-09-inspector-page-cache) | S | Page backwards in the inspector without restarting decompression each time. |
| [ASSET-10](plans/asset-authoring.md#asset-10-duplicate-review) | M | Explain which duplicate wins and why, and jump to it. |
| [ASSET-18](plans/asset-authoring.md#selection-and-comparison) | S | Select statistics inputs by file list or filter and identify duplicate sources. |
| [ASSET-19](plans/asset-authoring.md#selection-and-comparison) | M | Measure file sizes and GLM and MD3 vertex and triangle counts. |
| [ASSET-32](plans/asset-authoring.md#asset-32-scan-resilience-and-coverage-reporting) | M | Report unused scan coverage, recover from unreadable inputs and retry failures. |

### Optional AI audio plugin

| Task | Size | Outcome |
| --- | --- | --- |
| [AIA-01](plans/ai-audio.md#aia-01-local-inference-benchmarks) | M | Test local sound variations and reference-based dialogue outside JediEdit. Record quality, resource use and licensing before choosing providers. |

### Game menus and HUDs

| Task | Size | Outcome |
| --- | --- | --- |
| [MENU-01](plans/menu-hud-editor.md#delivery-sequence) | S | Register `.menu` across loading, filters and selector; open a standalone loose file and a PK3 member losslessly. |

### Model, effect and shader previews

Start with the model inspector, effect timeline or shader stage controls.
Warning navigation benefits both effects and shaders. Model capture is available
in the [preview](user-guide.md#3d-preview) and the [screenshot tool](../tools/README.md#textured-glm-screenshots).

| Task | Size | Outcome |
| --- | --- | --- |
| [MV-01](plans/model-viewer-enhancements.md#model-inspection) | M | Search a model's surfaces, bones and attachment points and highlight the selection. |
| [MV-02](plans/model-viewer-enhancements.md#model-inspection) | S | Switch GLM detail levels without losing the current pose. |
| [MV-10](plans/model-viewer-enhancements.md#animation-and-events) | S | Step through exact poses with interpolation off and choose playback rates. |
| [MV-50](plans/model-viewer-enhancements.md#model-validation-and-revision-comparison) | M | Validate a GLM and its animation before rendering or exporting, with actionable diagnostics for bad offsets. |
| [MV-72](plans/player-model-workflow.md#automation-and-package-review) | M | Render a textured GLM pose over MCP using the existing screenshot renderer. |
| [MV-27](plans/model-viewer-enhancements.md#shared-preview-tools) | M | Open and pin a model in the separate preview window. |
| [MV-28](plans/model-viewer-enhancements.md#shared-preview-tools) | M | Jump from a warning to its shader stage or effect primitive. |
| [MV-29](plans/model-viewer-enhancements.md#effect-inspection) | M | See when each primitive spawns and step between effect events. |
| [MV-30](plans/model-viewer-enhancements.md#shader-inspection) | M | Inspect the composite through a shader stage or mute individual passes. |

### Platform and maintenance

Waves 0–2 are complete. The [audit follow-ups](plans/platform-maintenance.md#audit-follow-ups)
record the results for AUD-01 through AUD-23. Wave 2 delivered the
[field reference](user-guide.md#form-tab), [save table](user-guide.md#unsaved-changes-and-saving),
[conflict search](user-guide.md#conflict-search), [pinned winners](user-guide.md#pinned-winners)
and [diagnostic examples](user-guide.md#export-a-diagnostic-example).

## Not ready yet

### Blocked

- [Unused asset audits](plans/asset-authoring.md#unused-asset-audits) start with ASSET-32. ASSET-33–38 add reference explanations, export and comparison, source and binary scanning, custom exclusions, caching, then runtime verification and dependency chains.
- [Asset statistics](plans/asset-authoring.md#asset-17-asset-statistics) (ASSET-17) starts with ASSET-18 and ASSET-19. ASSET-20–31 build the comparisons, app, CLI, MCP, additional measurements, saved baselines and CI checks.
- [Model viewer follow-ups](plans/model-viewer-enhancements.md#delivery-order) MV-03–09, MV-11–22 and MV-24–26 depend on the viewer tasks listed in the plan.
- [Capture, comparison and picking](plans/model-viewer-enhancements.md#shared-preview-tools) MV-31–33 build on model inspection and window support.
- [Effect tools](plans/model-viewer-enhancements.md#effect-inspection) MV-34–37 need timeline or attachment support. MV-38 needs both MV-29 and [ASSET-11](plans/audio-support.md#asset-11-inspector-playback).
- [Audio inspection and playback](plans/audio-support.md#inspection-and-comparison) (AUDIO-01, AUDIO-02, AUDIO-04 and AUDIO-05) wait for the shared player.
- [AI audio integration](plans/ai-audio.md#first-integrated-release) (AIA-02, AIA-04–06, AIA-08–11) needs the benchmark decision or worker support. Comparing and staging candidates also needs ASSET-11, AUDIO-03 and AUDIO-04.
- [Shader tools](plans/model-viewer-enhancements.md#shader-inspection) MV-40–42 build on stage inspection and surface picking.
- [Player model checks](plans/model-viewer-enhancements.md#player-model-checks) MV-45–49 cover pose comparisons, UVs, bone weights, bolt axes and package validation. MV-45 needs [CAP-04](plans/renderer-compatibility.md#game-renderer-compatibility).
- [Model revision comparison](plans/model-viewer-enhancements.md#model-validation-and-revision-comparison) (MV-51) needs MV-50 and CAP-04. [Editable GLB export and verified PK3 rebuilds](plans/asset-authoring.md#player-model-authoring) (ASSET-13 and ASSET-15) need MV-50. Rebuilding also needs staged mesh editing.
- [Model interchange](plans/player-model-workflow.md#model-interchange) (MV-52, ASSET-40, MV-54) connects skeleton mapping, native GLM export and bolt editing.
- [Reference and pose checks](plans/player-model-workflow.md#reference-and-pose-checks) (MV-56, MV-57, MV-59, MV-61, MV-63, MV-64) need camera, animation or attachment controls.
- [UV tools and skin editing](plans/player-model-workflow.md#textures-and-skins) (MV-66–68, MV-70) build on texture inspection and skin mappings.
- [Player model automation](plans/player-model-workflow.md#automation-and-package-review) (MV-73, MV-74, MV-77) brings inspection, pose batches and verified packaging to tools. See [consolidated proposals](plans/player-model-workflow.md#consolidated-proposals) for measurements, synchronized views, contact sheets and validation reports.

- [FMT-02](plans/format-coverage.md#fmt-02-weapon-damage-estimate) (weapon damage estimate) waits for FMT-01.
- [AUD-24](plans/platform-maintenance.md#aud-24-unconfirmed-mb2-values) waits for values read from the MB2 .dlls.
- R7 in [renderer compatibility](plans/renderer-compatibility.md#game-renderer-compatibility) waits for the deferred R6 Vulkan prototype.

### Proposed

Scope or approach still needs review before these can become Ready:

- [Wind and paper motion](plans/model-viewer-enhancements.md#effect-inspection) (MV-39) and [synthetic lighting inputs](plans/model-viewer-enhancements.md#shader-inspection) (MV-43).

- [Menu and HUD sequence](plans/menu-hud-editor.md#delivery-sequence) from MENU-02 onward, reaching a movable HUD item.
- [Template editing](plans/template-editing.md#overlay-loading-and-editing) beyond file-based overrides: enum overlays, reload and a visual editor (TPL-02 to TPL-04).
- [Editor split-offs](plans/editor-improvements.md#split-off-work): weapon override import/export and applying a preset to several entries (EDIT-14, EDIT-15).
- [Audio support](plans/audio-support.md#delivery-order) starts with evaluating WAV and MP3 playback (ASSET-11). Conversion, reference search, audits, editing and contextual previews remain proposed (AUDIO-03 and AUDIO-06–13).
- [AI audio extensions](plans/ai-audio.md#optional-extensions) (AIA-03, AIA-07, AIA-12–14) cover installation, voice design, voice packs, editing and additional hardware or providers.
- [Asset renames](plans/asset-authoring.md#split-off-asset-work) (ASSET-12) need a coverage and review policy for updating references, including sounds.
- [Player mesh editing](plans/asset-authoring.md#player-model-authoring) (ASSET-14) needs decisions on vertex selection at UV seams and edits across detail levels.
- [GLB and glTF import, alignment and automatic LODs](plans/player-model-workflow.md#model-interchange) (ASSET-39, MV-53, MV-55) need import limits, transform rules and reduction tolerances.
- [Clipping checks](plans/player-model-workflow.md#reference-and-pose-checks) (MV-62), [team masks and portraits](plans/player-model-workflow.md#textures-and-skins) (MV-69, MV-71) and [automatic reload](plans/player-model-workflow.md#automation-and-package-review) (MV-76) need decisions on contact tolerances, output formats and edit conflicts.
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
