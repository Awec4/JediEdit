# Roadmap

Use the [plan index](plans/README.md) for task status, acceptance checks,
[shared safeguards](plans/README.md#definition-of-done) and the
[reconciliation baseline](plans/README.md#reconciliation-baseline).
Completed and rejected tasks leave this queue. Their records stay in the owning
plans and [evidence and history](plans/README.md#evidence-and-history).
Independent tasks can proceed in parallel.

Run `./tools/test.ps1 PlanCheckerTests` to regenerate `obj/agent/dependencies.md`.
It ranks Ready tasks by the work each completion unlocks. See the
[verification ledger](verification.md) for build and platform coverage.

## Ready to progress

All 52 Ready tasks are listed here. Their prerequisites are satisfied.
No task is currently marked In progress.

For a focused editor change, start with [exact field navigation](plans/editor-improvements.md#edit-20-exact-reference-field).
For shared infrastructure, start with [asset references](plans/asset-authoring.md#asset-42-literal-asset-occurrences),
[staged history](plans/asset-authoring.md#asset-43-staged-asset-history) or
[the model tree](plans/model-viewer-enhancements.md#mv-01-model-tree).
The [audio trials](plans/audio-support.md#backend-trials) can proceed independently.
See [decisions and external checks](#decisions-and-external-checks) before integrating optional tools.

### Editor improvements

| Task | Size | Outcome |
| --- | --- | --- |
| [EDIT-15](plans/editor-improvements.md#edit-15-batch-presets) | M | Preview, apply and undo a preset across selected entries as one batch. |
| [EDIT-19](plans/editor-improvements.md#edit-19-profile-field-search) | M | Search field names and values across dirty, winning and shadowed files. |
| [EDIT-20](plans/editor-improvements.md#edit-20-exact-reference-field) | M | Jump from a reference to its exact form control with a Raw fallback. |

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

[Generation and field analysis](plans/editor-improvements.md#generation-and-field-analysis)
includes [generation presets](plans/editor-improvements.md#edit-31-generation-preset-editor),
[statistics reports](plans/editor-improvements.md#edit-33-statistics-reports),
[MBTC rosters](plans/editor-improvements.md#edit-26-mbtc-rosters),
[heuristic review](plans/editor-improvements.md#edit-29-heuristic-review),
[single-field auto-fill](plans/editor-improvements.md#edit-30-single-field-auto-fill),
[SCL power](plans/editor-improvements.md#edit-35-scl-power-heuristic) and
generation for [vehicles](plans/editor-improvements.md#edit-39-vehicle-generation)
and [weapons](plans/editor-improvements.md#edit-40-weapon-generation).

[TEAM rosters](plans/editor-improvements.md#edit-27-team-rosters),
[NPC power](plans/editor-improvements.md#edit-36-npc-power-heuristic),
[vehicle power](plans/editor-improvements.md#edit-37-veh-power-heuristic) and
[weapon power](plans/editor-improvements.md#edit-38-wpn-power-heuristic) are complete.

### Format coverage

[Inherited weapon values](plans/format-coverage.md#fmt-01-inherited-weapon-values)
and [main attack damage per second](plans/format-coverage.md#fmt-02-weapon-damage-estimate) are complete.

| Task | Size | Outcome |
| --- | --- | --- |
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
| [ASSET-42](plans/asset-authoring.md#asset-42-literal-asset-occurrences) | S | Track exact literal asset references, winners and coverage gaps. |
| [ASSET-43](plans/asset-authoring.md#asset-43-staged-asset-history) | M | Undo and redo staged asset changes independently per source. |

### Asset formats and tools

| Task | Size | Outcome |
| --- | --- | --- |
| [ASSET-45](plans/asset-authoring.md#asset-45-swgl-player-definitions) | M | Edit SWGL player definition fields and resolve their references. |
| [ASSET-46](plans/asset-authoring.md#asset-46-configuration-dispatch) | M | Dispatch modeldata.cfg by profile and filename. |
| [ASSET-47](plans/asset-authoring.md#asset-47-arena-maps) | M | Edit one map declaration in a multi-block .arena. |
| [ASSET-49](plans/asset-authoring.md#asset-49-animation-ranges) | M | Edit animation ranges, loop counts and rates in place. |
| [ASSET-51](plans/asset-authoring.md#asset-51-skeletal-build-feasibility) | M | Test a skeletal build toolchain on a two-bone fixture. |
| [ASSET-52](plans/asset-authoring.md#asset-52-script-source) | M | Edit ICARUS source with location diagnostics. |
| [ASSET-54](plans/asset-authoring.md#asset-54-font-atlas-inspection) | M | Check font metrics against a texture atlas. |
| [ASSET-55](plans/asset-authoring.md#asset-55-cinematic-compatibility) | S | Check cinematic headers against profile evidence. |
| [ASSET-56](plans/asset-authoring.md#asset-56-local-build-recipes) | M | Preview a map build recipe and reject stale output. |
| [ASSET-68](plans/asset-authoring.md#asset-68-camera-motion-interchange) | M | Round-trip a ROFF camera path with verified axes and timing. |

### Map files

| Task | Size | Outcome |
| --- | --- | --- |
| [ENT-01](plans/embeemap/04-game-data-integration.md#ent-01-standalone-entity-form) | M | Add ent.json with unknown-key preservation and reference tests independently of the embedded editor. |
| [MAP-08](plans/embeemap/README.md#map-08-fixture-and-manifest) | M | Create a relocatable two-team fixture and validate the versioned manifest. |
| [MAP-09](plans/embeemap/README.md#map-09-independent-core) | M | Extract and test the parser and core services without the map host. |

### Audio support

| Task | Size | Outcome |
| --- | --- | --- |
| [AUDIO-17](plans/audio-support.md#audio-17-playback-trial) | M | Trial playback and native deployment on Windows and Linux. |
| [AUDIO-18](plans/audio-support.md#audio-18-decoder-trial) | S | Measure WAV and MP3 decoding without an audio device. |
| [AUDIO-19](plans/audio-support.md#audio-19-encoder-trial) | S | Check encoder licensing, destination presets and failure handling. |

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

### Player model workflow

| Task | Size | Outcome |
| --- | --- | --- |
| [ASSET-39](plans/player-model-workflow.md#asset-39-embedded-mesh-inspection) | M | Inspect a bounded, embedded skinned GLB against a two-joint fixture. |
| [MV-71](plans/player-model-workflow.md#mv-71-skin-portraits) | S | Export a cropped skin portrait from the current textured preview. |
| [MV-81](plans/player-model-workflow.md#mv-81-run-note-validation) | S | Validate player run notes and evidence by build and integration mode. |

### Renderer and capture

| Task | Size | Outcome |
| --- | --- | --- |
| [CAP-03](plans/renderer-compatibility.md#cap-03-preview-status) | S | Show and copy the game target, actual backend and fallback reason. |
| [CAP-04](plans/renderer-compatibility.md#cap-04-local-view-presets) | M | Save named local views without changing game files. |
| [CAP-06](plans/renderer-compatibility.md#cap-06-offscreen-capture) | M | Extract a shared offscreen context for textured capture. |
| [CAP-07](plans/renderer-compatibility.md#cap-07-comparison-fixture) | M | Prepare repeatable reference scenes for game, renderer and pose checks. |

### Editor appearance

The [Phase 3 review](archive/editor-themes.md#phase-3-review) tightened
startup recovery, gallery focus, deletion checks and preview contrast.
The gallery includes seven Standard and nineteen Fun palettes. Users can
[edit and share local themes](user-guide.md#custom-themes). Advanced controls
remain a prototype. PLAT-03 tracks native checks. Generation filters belong to EDIT-32.

### Platform and maintenance

| Task | Size | Outcome |
| --- | --- | --- |
| [PLAT-06](plans/platform-maintenance.md#plat-06-hosted-test-discovery) | S | Compare hosted Windows and Linux test discovery with matching local runs. |
| [PLAT-07](plans/platform-maintenance.md#plat-07-live-screen-reader) | M | Record live Narrator speech, errors and focus return on Windows. |

Waves 0–2 are complete. The [audit follow-ups](plans/platform-maintenance.md#audit-follow-ups)
record the results for AUD-01 through AUD-23. Wave 2 delivered the
[field reference](user-guide.md#form-tab), [save table](user-guide.md#unsaved-changes-and-saving),
[conflict search](user-guide.md#conflict-search), [pinned winners](user-guide.md#pinned-winners)
and [diagnostic examples](user-guide.md#export-a-diagnostic-example).

## Decisions and external checks

The editor and the linked map workflow can proceed without these choices.

- **Managed AI installation.** The first release uses a manually configured local
  runtime. Before [AIA-15](plans/ai-audio.md#optional-extensions), decide whether
  JediEdit should also download and manage runtimes and models. Keep this off
  unless the distribution source and terms are approved.
- **Embedded map editor.** Keep linked mode as the default. Review the
  [host trial](plans/embeemap/README.md#host-decision) measurements before
  approving an embedded host for MAP-03.
- **Evidence.** Record actual device, host, game and renderer results separately
  in the [ledger](verification.md). A trial can rule out a candidate. Recheck
  the recorded outcome before starting an integration.

## Not ready yet

### Blocked

- [ASSET-07](plans/asset-authoring.md#asset-07-map-entity-picker) uses ASSET-41 for the BSP fallback.
- [ASSET-33–38](plans/asset-authoring.md#unused-asset-audits) extend ASSET-32 with explanations, comparison, deeper scans and runtime checks.
- [ASSET-17, ASSET-20–31](plans/asset-authoring.md#asset-17-asset-statistics) build on selection and measurements in ASSET-18 and ASSET-19.
- [ASSET-13, ASSET-15](plans/asset-authoring.md#player-model-authoring) need MV-50 for export and rebuilding. Rebuilding also requires ASSET-14.
- [MV-03–09, MV-11–22, MV-24–26](plans/model-viewer-enhancements.md#delivery-order) extend inspection, animation, equipment and scenes.
- [MV-31–33](plans/model-viewer-enhancements.md#shared-preview-tools) add capture, comparison and picking.
- [MV-34–38](plans/model-viewer-enhancements.md#effect-inspection) extend the timeline. MV-38 needs MV-29 and ASSET-11.
- [ASSET-11, AUDIO-01–16, AUDIO-20–25](plans/audio-support.md#delivery-order) cover playback, analysis, conversion, references, packs and timed events. Start with the three independent backend trials.
- [AIA-02–21](plans/ai-audio.md#first-integrated-release) build on local benchmarks, worker limits and the audio tools. Managed installation has a separate distribution decision.
- [MV-40–42](plans/model-viewer-enhancements.md#shader-inspection) build on stage inspection and picking.
- [CAP-05](plans/renderer-compatibility.md#game-renderer-compatibility) replays CAP-04 presets using MV-44.
- [MV-45–49, MV-51](plans/model-viewer-enhancements.md#player-model-checks) cover pose batches, UVs, weights, bolts, packages and revision comparisons. MV-45 and MV-51 need CAP-05.
- [MV-52, ASSET-40, MV-54](plans/player-model-workflow.md#model-interchange) start with ASSET-39 import. Native export needs skeleton mapping and MV-50. Bolt editing also needs MV-48 and ASSET-43.
- [MV-56–61, MV-63–68, MV-70](plans/player-model-workflow.md#reference-and-pose-checks) add reference views, measurements, pose checks, contact sheets, UV tools and skin editing.
- [MV-72–75, MV-77](plans/player-model-workflow.md#automation-and-package-review) cover MCP capture after CAP-06, inspection, pose batches, JSON diagnostics and verified packaging.
- [AUD-24](plans/platform-maintenance.md#aud-24-unconfirmed-mb2-values) waits for values read from the MB2 .dlls.
- [R7](plans/renderer-compatibility.md#game-renderer-compatibility) waits for the deferred Vulkan prototype R6.
- [TPL-02–07](plans/template-editing.md#overlay-loading-and-editing) extend format overrides to enums, live reload, recovery, fields, layout and exchange.
- [MENU-02–17](plans/menu-hud-editor.md#delivery-sequence) start with standalone ranges or manifest lookup. Coordinate history precedes keyboard moves. Creation uses staged history.
- [ASSET-12, ASSET-44](plans/asset-authoring.md#split-off-asset-work) extend literal occurrence tracking to reviewed renames and skin changes.
- [ASSET-14, ASSET-57–58](plans/asset-authoring.md#player-model-authoring) stage positions, surface attributes and weights with validation and undo.
- [ASSET-48, ASSET-50, ASSET-53, ASSET-59–67, ASSET-69–79](plans/asset-authoring.md#additional-authoring-work) extend configuration, animation, script, image, cinematic and build support.
- [MV-39, MV-43](plans/model-viewer-enhancements.md#effect-inspection) compare particle motion and synthetic lighting after the corresponding inspection tools.
- [MV-53, MV-55, MV-82–83](plans/player-model-workflow.md#model-interchange) cover alignment, local glTF resources and reduction trials before LOD publication.
- [MV-62, MV-69, MV-76, MV-78–80, MV-84](plans/player-model-workflow.md#reference-and-pose-checks) extend posed checks, textures, reload, sequences and class previews.
- [R5, CAP-01–02](plans/renderer-compatibility.md#game-renderer-compatibility) compare the CAP-07 scene with matched game and ModView captures.
- [PLAT-08](plans/platform-maintenance.md#plat-08-platform-graphics-checks) needs Linux and macOS graphical sessions for rendering and clipboard evidence.
- [MAP-01–07, MAP-10–15](plans/embeemap/README.md#phase-sequence) cover linked play, hosting, sessions, conversion, indexing, export, packaging and release.

### Proposed

No tasks are currently marked Proposed.

### Deferred

- [FMT-04–08](plans/format-coverage.md#deferred-format-work) cover point-buy UI, flags, limits, encoding and description checks.
- [R6](plans/renderer-compatibility.md#game-renderer-compatibility) explores native Vulkan feasibility.
- [PLAT-02–03](plans/platform-maintenance.md#platform-decisions) cover optional tooling and themed controls.

## EmBeeMap integration

Start the [fixture](plans/embeemap/README.md#map-08-fixture-and-manifest)
and [core extraction](plans/embeemap/README.md#map-09-independent-core)
independently. Use the [linked workflow](plans/embeemap/01-linked-workflow.md)
to build a map, package a custom class and verify the spawn. Embedded work
depends on the host decision. The [entity form](plans/embeemap/04-game-data-integration.md#ent-01-standalone-entity-form)
remains independent. ASSET-41 supplies BSP data for both ASSET-07 and MAP-13.

See [evidence and history](plans/README.md#evidence-and-history) for completed work.
