# Roadmap

This file consolidates the remaining work from the original project plan, the UX
overhaul plan, the milestone notes, and the dependency upgrade plan. Completed
milestones are not repeated here; see `CHANGELOG.md` for history.

Status: core engine (M1), `.mbch` editing (M2), the `.mbtc` team editor and
map/team linkage (M3), JA `.scl`/`.team`/`.siege` siege forms,
`items.dat`/`weapons.dat` and `.shader` forms, the UX overhaul (bug-fix passes, settings, themes, grid
overhaul, diagnostics, conditional fields, power profile), and the Avalonia 12 /
ReactiveUI 24 dependency upgrade are complete.

## Near-term polish

- **Column width persistence** — remember grid column widths per filetype.
- **Field-state legend** — show a small legend for edited/error/unmodified field
  colors in the status bar or form header.
- **Collapse fully-hidden form sections** — hide section tabs whose fields are all
  hidden by visibility rules or variant chaining.
- **Diagnostics click-to-focus** — selecting a diagnostic issue should focus the
  corresponding form field.
- **Grid sort glyph** — `DataGridColumn.SortDirection` is not public in the current
  Avalonia DataGrid API, so no header sort arrow is shown; revisit if the API
  exposes it or if a custom header indicator is worth adding.

## Power-user template editing

- **Template overlays** — load user templates from
  `%AppData%/JediEdit/templates/formats/*.json` after the app templates, with
  overlays winning by format id. Keep `Templates/` read-only and authoritative for
  generator tests.
- **Enum overlays** — load user enum data and descriptions from
  `%AppData%/JediEdit/templates/enums/*.json` after the app enums, so acceptable
  values can be edited without changing bundled files; malformed overlays fall
  back to app defaults.
- **Template editor window** — copy an app template to an overlay and edit format,
  extensions, entry type, header, entry-name field, fields (add/remove/reorder,
  type, enumRef, bounds, quoting, description), sections, grid columns, and dynamic
  field patterns. Include JSON preview, schema validation before save, reset to app
  default, and import/export.
- Apply saved templates immediately by rebuilding forms and grid columns.
- Tests: overlay precedence, malformed overlay fallback, validation errors listed
  instead of thrown.

## Authoring workflows

- **Form presets** — save, load and manage named weapon and force override
  presets and reusable field sets. Apply them across entries or use them as
  randomizer inputs. Consider `.mbwo` for importing and exporting weapon
  override presets. Apply imported values to inline `WeaponInfoN` blocks
  in `.mbch` files.
- **Generate entries from templates** — create a new `.mbch` or duplicate an
  existing entry from a template/class baseline, then edit it in the form.
- **Recursive folder loading** — optional recursive mode for **Open Folder** to
  load nested class directories, with duplicate resolution and progress reporting.

## Format coverage

Planned order; each format needs a template, validation, corpus round-trip tests,
and relevant grid/section definitions.

1. **Remaining JA formats** — extras such as `.ent`, `.weather` (load-only
   first). `items.dat` and `weapons.dat` are complete: filename-scoped anonymous
   block templates, OpenJK field/enum metadata, comment/whitespace preservation,
   unquoted vector fields, conditional weapon/ammo fields, and encoding fallback.
2. **SWGL weapons** — `.wpn` and `.itm` forms are complete. Still open are values inherited from the
   base weapon, a damage/rate power heuristic, and `attackDefinition` blocks in SWGL's
   `weapons.dat`.
3. **`.efx` and Rend2 `.mtr`** — structured editing through generic FA tokens and
   templates, including bracket lists. `.shader` forms are complete, with anonymous
   stages and repeated keys.
4. **Help library** — field tooltips from `Templates/definitions/*.md`, with an info
   panel for longer help. The glossary already covers enum values.
   JA and SWGL weapons, holdables, powerups and NPC classes still need descriptions.
5. **[Game menus and HUDs](ui-editing-plan.md)** — start with lossless source
   editing and a single movable HUD item. Expand to menu sets, interaction
   states, script diagnostics and profile-specific previews. The file loader
   currently excludes `.menu` even though the tokenizer can retain unknown text.

`entryType: "block"` grid rows are implemented and used by `.npc`, `.veh`, `.vwp`,
and `.sab`. The same mechanism handles anonymous top-level blocks in
`items.dat` and `weapons.dat`, with `FileNames` distinguishing templates
that share the `.dat` extension.

### Editing every asset

The goal is to find and replace any loose or PK3 member, then offer native
editing where the format is understood. A compiled asset may need rebuilding
from source. Keep the original available even when a decoder fails.

The [text allowlist](../Models/Game/KnownFormats.cs) admits 18 extensions.
Only two `.dat` names opt into editing. [Loading](../Services/FileService.cs)
indexes other archive paths without creating editable documents for them.
For example, one sampled MBII archive contains 178 skins and 93 compiled
scripts outside the allowlist. The [model editor](user-guide.md#3d-preview)
already changes GLM tags and damage-region names, with a separate export.
These are gaps between discovery, preview and saving, even for known assets.

The [asset browser](user-guide.md#asset-browser) now lists source, size,
entry identity and priority for every member. It supports original export,
staged replacement, loose copies and fresh PK3s with pending text edits.
[PK3 organization](user-guide.md#organizing-a-pk3) covers adding, duplicating,
renaming, moving and deleting members, projected winners and revert by member
or source. The [asset inspector](user-guide.md#inspecting-and-editing-an-asset)
offers paged hex viewing and explicit text editing for plausible text,
including unknown formats. It probes the first page and checks the complete
input on request without executing package content. Remaining work includes
the following.

1. **Connect native handlers.** Use profile, path, filename and bounded
   content probes to route supported assets to specialized editors.
2. **Review mixed changes.** Show text diffs, binary hashes and affected
   references alongside the archive change list. Offer reviewed reference
   updates for renamed paths. Extend the [asset save flow](../Services/SaveService.Assets.cs)
   to include model editor changes and calculate priority for the proposed
   output filename and installation folder.
3. **Extend workflow tests.** Add a model edit and a reference update to the
   [mixed archive tests](../JediEdit.Tests/AssetBrowserTests.cs). Reopen the
   result alongside the source, verify winners and check untouched bytes.
   Reuse this workflow for [external editors and builds](#embeemap-integration).

### Additional authoring work

These gaps come from sampled JA and mod files and the
[tool survey](asset-tool-review.md). Extend the existing templates for FA
formats and give other grammars their own views over preserved source.

| Family | Next editable unit and verification |
| --- | --- |
| Character configuration | Add SWGL `_def.cfg` forms with model, equipment, team and saber checks. Dispatch `modeldata.cfg`, `holster*.cfg`, `saberauth.cfg` and `sounds.cfg` by filename. Verify each against the selected mod before enabling writes. |
| Maps and bots | Edit `.arena` blocks, `maps.info` lists and bot definitions/personality files. Resolve map, model and bot references. Keep generated navigation under the existing map proposal. |
| Model and motion | Pair the planned skin editor with `.surf` visibility, MD3 tags and surface/material reassignment. Edit `animation.cfg` ranges, FPS and loops alongside `animevents*.cfg` and `animsounds.cfg`. Compare, extract and assemble clips, check bone compatibility and remap events. Support `.car` and XSI builds to GLM/GLA and ROFF motion interchange. Reopen outputs in preview. |
| Scenes | Extend ICARUS work to `.icarus` and script `.txt` source, inspect compiled `.ibi` where supported and link build diagnostics to source. Scrub camera, actor, sound and effect tracks with explicit markers for unsimulated commands. |
| Images, fonts and sound | Beyond playback and conversion, edit alpha, crop and dimensions, trim and loop audio, and pair font glyph metrics with atlas textures and localization coverage. Validate output against the target loader. Support video/cinematic replacement and external transcoding after checking profile codecs. |
| Compiled and unfamiliar assets | Associate BSP, navigation, scripts and game modules with optional source/build recipes. Import verified outputs as staged replacements. Keep unknown binaries available for export and reimport without promising source recovery. |

### Other `.dat` files referenced by OpenJK

Searched the OpenJK JA/MB2 code trees (`code/`, `codemp/`, `codeJK2/`) for `.dat`
literals and extension defines. Assessment of the remaining ones:

- **`ext_data/items.dat`, `ext_data/weapons.dat`** — implemented above; flat
  key-value blocks in `{ ... }` with comment headers. **Form + raw editing**
  (now supported).
- **`ext_data/dms.dat`** (client `snd_music.cpp`) — human-readable nested brace
  groups: named music sets containing `entry` blocks and repeated `exit` blocks,
  with numbered `markerN` / `timeNN` keys and `nextfile`/`nextmark` references.
  **Suitable for raw/text editing** (generic FA tokens preserve ordering and
  whitespace), but a form needs custom nested/repeated-group UI and is lower
  priority than flat templates.
- **`ext_data/vehicles.dat`** (legacy `bg_vehicleLoad.cpp` comment) — loader path
  is commented out; current vehicles come from `ext_data/vehicles/*.veh` and
  `.vwp`. **Not worth form support**; raw/text only if a legacy mod file is found.
- **`ext_data/objectives.dat`** (`g_objectives.cpp` header comment only) — no
  active loader in OpenJK JA/MB2; stale comment from the original engine.
  **Not a current authoring format**; no editor needed.
- **`fonts/tha_codes.dat`, `fonts/tha_widths.dat`** (rd-common `tr_font.cpp`) —
  binary arrays of little-endian 32-bit glyph codes/widths (equal length; 9872
  bytes each in the base assets). **Not suitable for form/text editing**;
  binary inspector only if Thai font work is ever requested.
- **`serverbans.dat`** (default `sv_banFile`, server `sv_ccmds.cpp`) — plain text
  lines of `exception_flag address subnet` written and parsed by the dedicated
  server. **Suitable for raw/text editing**; a small line-list form could be added
  later, but it is server state outside pk3 authoring. The separate
  **`ipwhitelist.dat`** (server `sv_main.cpp`) is a binary array of 32-bit IPs and
  is **not suitable** for text/form editing.
- **Engine runtime files** — `journal.dat` / `journaldata.dat` (qcommon
  `common.cpp`), `servercache.dat` (client `cl_lan.cpp`), and the `.index.dat`
  sidecar written beside AVI captures (client `cl_avi.cpp`). Generated binary or
  runtime state, not shipped authoring assets. **Skip.**
- **Outside OpenJK** — Movie Battles III's `tutorial.dat` (`ui_local.h`,
  `ui_main.c`, behind `TUTORIAL_STUFF`) stores tutorial progress as a raw binary
  `tutorial_data_t` struct. Runtime state, **not suitable for form/text editing**.

## Assets, filters, and previews

- **Per-profile asset cache** — optional full scan of a game directory (all pk3s
  and loose folders) cached to `%AppData%/JediEdit/<profile>/asset-index.json`
  with refresh and a lazy/full-scan toggle.
- **Picker restriction** — model/skin/shader/effect/sound fields autocomplete from
  the loaded/cached asset index while still allowing free-form values for work in
  progress.
- **Asset format validation** — research the game's image and sound loaders and
  flag mismatched image/sound files in the asset index with a warning badge.
- **Map and linkage UI** — browse maps (`.bsp` + `.siege`) with linked
  `.team`/`.mbtc`/`.scl`/`.mbch` and a "show only classes used on this map" filter.
  The `.siege` `UseTeam` → `.mbtc`/`.team` → `.scl`/`.mbch` graph and the form's
  "Used by maps" line are in place (M3); map browsing and filtering remain.
- **Map entity picker for `.siege` targets** — make objective `target`,
  `roundbegin_target`, `roundover_target`, and HelpIcon `end0`/`end1` filterable
  dropdowns populated from the associated map's entities. Resolve the map from the
  `.siege` filename, read `targetname` values from sidecar `.ent` files and the
  compiled BSP entities lump (preferring the BSP when both exist), pass map-scoped
  suggestions through nested team/objective form fields, label entries with
  classname/origin when useful, dedupe case-insensitively, and keep free-text entry
  when the map is unavailable. List entities with a non-empty `targetname`, since
  the engine resolves targets through `G_Find(FOFS(targetname))`.
- **Advanced filters** — by class, model, origin pk3, format, and map link, in
  addition to the current extension/name/modified filters.
- **Configurable grid** — column visibility and order in settings, saved per
  profile; named/exportable layout presets remain a follow-up.
- **Similar-entry autocomplete** — side panel suggesting entries with shared class,
  model, weapons, or attributes, plus fuzzy name matching.
- **Randomizer** — generate form values from template constraints and presets
  (force powers only, grenade bias, sniper theme) with a power-estimate cap;
  preview before applying.
- **Viewers and audio** — image viewer for game textures (TGA decoder; JPG/PNG via
  platform codecs), WAV/MP3 playback, and read-only image/skin thumbnails from
  fields and the asset index.
- **[Shared preview workspace](model-viewer-plan.md)** — extend textured MD3
  and GLM previews with editor field integration, interpolation, GLA playback,
  attachments and effect simulation.
  Compare Classic, Rend2 and Vulkan game targets. Assess native Vulkan
  presentation separately in the [renderer plan](model-viewer-plan.md#game-renderer-compatibility).
  See the [planned screens](ui-design.md#planned-preview-workspace).

## EmBeeMap integration

Proposed sequence in the [implementation plan](embeemap-integration-plan.md).
The first milestone is a playable MBII map with a custom class and roster
packaged together from a shared project.

- **Linked projects** — open existing EmBeeMap projects, share project assets
  and profiles, detect conflicting edits and retain single-file editing.
- **[Map workspace](ui-design.md#planned-map-workspace)** — bring EmBeeMap's
  geometry, terrain, face painting, entity placement, objectives and scenario
  audio into a JediEdit tab. Preserve standalone, CLI and MCP workflows.
- **Connected authoring** — use the existing siege map support and team
  editor from the map. Create and balance a character from a roster. Open,
  duplicate or edit an NPC definition and its equipment from the viewport,
  find all instances and refresh them together.
- **Project dependencies** — extend map linkage to scripts and binary assets.
  Show missing references, stock versus custom origins, rename impact and
  potentially unused files. Navigate between issues, entities and fields.
- **Build and play** — validate, compile with external q3map2, review custom
  dependencies, produce a fresh PK3, deploy to a selected profile, launch a
  playtest and remove the test installation.

### Longer-term authoring proposals

These are separate from the first playable milestone. Reuse the existing
[format work](#format-coverage) and [preview plan](model-viewer-plan.md)
for shaders, effects, models, animation, saber blades and audio playback.

- Add texture conversion, editable skin mappings and vehicle configuration
  with a synchronized 3D preview.
- Add string and localization editing and ICARUS source editing and compiler
  integration. Share resources with the [menu and HUD editor](ui-editing-plan.md).
- Configure external model, image and audio editors with change detection
  and reload prompts for conflicting edits.
- Investigate bot navigation tools and compiled BSP inspection or partial
  reconstruction. Document which source details cannot be recovered.
- Explore opening engine and gameplay source projects in an external IDE
  and integrating their build and launch commands.

## Deferred format-specific work

- Full point-buy slot editor UX (archetype tabs, cost lists, points/budget
  selector, in-editor simulation); `c_att_*` and `mbPoints` fields are editable
  through the form today.
- `WP_*Flags` block-list binding (currently only key-value dynamic fields).
- `.jkb` 131072-byte size limit surfacing (the `.mbch` 16384-byte limit is already
  surfaced).
- Per-file encoding override for unusual `.dat` files (detection exists; an explicit
  override is not implemented).
- Validate description-generator output against a broader sample of real files and
  keep a manual override path.

## Platform and dependency follow-ups

- **xunit v2 → xunit.v3** — xunit v2 is deprecated/security-only; migrate with the
  paired runner 4.x, `Microsoft.NET.Test.Sdk` 18.x, and optionally MTP.
- **Avalonia DevTools** — `Avalonia.Diagnostics` was removed in Avalonia 12; the
  paid `AvaloniaUI.DiagnosticsSupport` package is optional and not currently used.
- **Theme chrome** — palette-level theming is complete; per-theme control
  restyling (fonts/borders, art-deco/art-nouveau geometry) remains a stretch item.

## Known issues

### A form build can overlap edits to the same file

Found by reading the code on 26 December 2026. Not reproduced.

- **Cause:** `BuildFormForSelectionAsync` and `ReplaceRowsAsync` in `MainViewModel` build the
  form on a worker, which reads the live `GameFile.Document` of the selected file. Selecting
  another row discards the outdated result but does not stop its worker.
- **When:** select file A, leave it, return and edit it before the first build of A has finished.
  The window is short, since a build usually takes milliseconds.
- **Possible effects:** the outdated build can fail because a token list changed while it was
  read. `Document` is also parsed on first use without a lock. After a revert, two threads can
  each parse a copy, and a form could then hold blocks that are not in the file's document.
- **Not affected:** links to other files. Workers get those from `GameProfile.MapLinks`, read on
  the UI thread.

Options, simplest first:

1. **Wait for the outdated build.** Run one build at a time and enable editing only when no
   worker still reads that file. Parse `Document` on the UI thread before the worker starts.
   Fast browsing may wait for a build that is no longer needed, unless builds can be canceled.
2. **Build forms on the UI thread.** This removes the overlap. Measure large `.mbch` files first,
   because the worker is there to keep selection responsive.
3. **Read a snapshot on the worker, then create the form on the UI thread.** `ParseCopy` alone is
   not enough: the form keeps a reference to its block and commits into the live document, so the
   block must be found again there. This is the largest change.

Start with option 1, and add a test that holds a build open while the file is edited.

## Standing risks

- Byte-identical round-trip remains the hard constraint: every new template,
  diagnostic fix, and editor path must leave unmodified tokens untouched.
- Validate template overlays and test that loading them leaves bundled templates intact.
- Conditional fields must never write or clear hidden values on browse/edit.
- Enum metadata must carry a source note; MB2/SWGL enums drift across releases.
- Power-estimate formulas stay in one place and remain labeled as estimates; any
  profile change must update the grid and the settings preview from one source.
