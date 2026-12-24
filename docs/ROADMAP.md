# Roadmap

This file consolidates the remaining work from the original project plan, the UX
overhaul plan, the milestone notes, and the dependency upgrade plan. Completed
milestones are not repeated here; see `CHANGELOG.md` for history.

Status: core engine (M1), `.mbch` editing (M2), the `.mbtc` team editor and
map/team linkage (M3), JA `.scl`/`.team`/`.siege` siege forms, the UX overhaul (bug-fix passes, settings, themes, grid
overhaul, diagnostics, conditional fields, power profile), and the Avalonia 12 /
ReactiveUI 24 dependency upgrade are complete.

## Near-term polish

- **Background parsing on load** — row construction and parsing still run on the
  UI thread and can block on large pk3 sets. Measure first; then move parsing behind
  a progress indicator or parse rows lazily.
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

- **Form presets** — save, load, and manage named weapon/force override presets
  (and reusable form field sets) for applying common builds across entries; also
  usable as inputs to the randomizer.
- **Generate entries from templates** — create a new `.mbch` or duplicate an
  existing entry from a template/class baseline, then edit it in the form.
- **Recursive folder loading** — optional recursive mode for **Open Folder** to
  load nested class directories, with duplicate resolution and progress reporting.

## Format coverage

Planned order; each format needs a template, validation, corpus round-trip tests,
and relevant grid/section definitions.

1. **Remaining JA formats** — `items.dat` / `weapons.dat` (multi-entry
   blocks, preserve comment headers, encoding fallback), and extras such as `.itm`,
   `.ent`, `.weather` (load-only first).
2. **SWGL `.wpn`** — field tables from `g_weaponLoad.cpp`, `attackDefinition` block
   list, refs from the asset index, and a damage/rate/clip power heuristic;
   integrate `.itm`/`.vwp`.
3. **`.efx`, `.shader` and Rend2 `.mtr`** — structured editing through generic FA tokens
   and templates, including bracket lists, anonymous stages and repeated keys.
4. **Help library** — field tooltips from `Templates/definitions/*.md` plus enum
   data overviews, with an info panel for longer help.
5. **`.menu` editing (parked)** — a script language, not key-value; preserved raw
   today, would need a dedicated parser/editor.

`entryType: "block"` grid rows are implemented and used by `.npc`, `.veh`, `.vwp`,
and `.sab`; multi-entry formats such as `.dat` can reuse the same template mechanism.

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
- **[Shared preview workspace](model-viewer-plan.md)** — extend first-frame MD3
  and bind-pose GLM previews with interpolation, skins, GLA playback,
  attachments, animated shaders and effect simulation.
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
- Add string and localization editing, ICARUS source editing and compiler
  integration, and a visual HUD layout tool alongside the parked menu work.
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

- **Target framework `net8.0` → `net10.0`** — .NET 8 reached end of support on
  2026-11-10; schedule a migration once .NET 10 SDK availability is confirmed for
  all build environments.
- **xunit v2 → xunit.v3** — xunit v2 is deprecated/security-only; migrate with the
  paired runner 4.x, `Microsoft.NET.Test.Sdk` 18.x, and optionally MTP.
- **Avalonia DevTools** — `Avalonia.Diagnostics` was removed in Avalonia 12; the
  paid `AvaloniaUI.DiagnosticsSupport` package is optional and not currently used.
- **Theme chrome** — palette-level theming is complete; per-theme control
  restyling (fonts/borders, art-deco/art-nouveau geometry) remains a stretch item.

## Standing risks

- Byte-identical round-trip remains the hard constraint: every new template,
  diagnostic fix, and editor path must leave unmodified tokens untouched.
- Validate template overlays and test that loading them leaves bundled templates intact.
- Conditional fields must never write or clear hidden values on browse/edit.
- Enum metadata must carry a source note; MB2/SWGL enums drift across releases.
- Power-estimate formulas stay in one place and remain labeled as estimates; any
  profile change must update the grid and the settings preview from one source.
