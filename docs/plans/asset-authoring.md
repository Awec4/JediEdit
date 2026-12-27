# Asset authoring

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Start by routing one supported member from the asset browser to its editor. Preserve export and replacement for unknown binaries. See the [menu plan](menu-hud-editor.md) for game UI files.

## Editing every asset

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-01 | Proposed | M | — | Dispatch a supported member and test fallback on ambiguous or corrupt input. |
| ASSET-02 | Proposed | M | SAVE-01 to SAVE-05 | Review mixed text and binary changes and confirm reference updates individually. Group staged operations and dirty text by source in the review, showing source, output, conflicts and the post-save dirty state; rows must reveal full paths by keyboard. Test 100 changes with identical basenames. |
| ASSET-03 | Proposed | M | ASSET-02 | Stage model edits and verify the projected output winner after reopening alongside the source. Prove one staged rename plus a dirty document can be reviewed, canceled, retried and reopened without touching an unrelated member. |

The goal is to find and replace any loose or PK3 member, then offer native
editing where the format is understood. A compiled asset may need rebuilding
from source. Keep the original available even when a decoder fails.

The [text allowlist](../../Models/Game/KnownFormats.cs) admits 19 extensions.
Only two `.dat` names opt into structured editing. [Loading](../../Services/FileService.cs)
indexes other archive paths without creating editable documents for them.
For example, one sampled MBII archive contains 178 skins and 93 compiled
scripts outside the allowlist. The [model editor](../user-guide.md#3d-preview)
already changes GLM tags and damage-region names, with a separate export.
These are gaps between discovery, preview and saving, even for known assets.

The [asset browser](../user-guide.md#asset-browser) now lists source, size,
entry identity and priority for every member. It supports original export,
staged replacement, loose copies and fresh PK3s with pending text edits.
[PK3 organization](../user-guide.md#organizing-a-pk3) covers adding, duplicating,
renaming, moving and deleting members, projected winners and revert by member
or source. The [asset inspector](../user-guide.md#inspecting-and-editing-an-asset)
offers paged hex viewing and explicit text editing for plausible text,
including unknown formats. It probes the first page and checks the complete
input on request without executing package content. Remaining work includes
the following.

1. **Connect native handlers.** Use profile, path, filename and bounded
   content probes to route supported assets to specialized editors.
2. **Review mixed changes.** Show text diffs, binary hashes and affected
   references alongside the archive change list. Offer reviewed reference
   updates for renamed paths. Extend the [asset save flow](../../Services/SaveService.Assets.cs)
   to include model editor changes and calculate priority for the proposed
   output filename and installation folder.
3. **Extend workflow tests.** Add a model edit and a reference update to the
   [mixed archive tests](../../JediEdit.Tests/AssetBrowserTests.cs). Reopen the
   result alongside the source, verify winners and check untouched bytes.
   Reuse this workflow for [external editors and builds](embeemap/README.md).

## Discovery and map links

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-04 | Proposed | M | — | Refresh a cached profile and compare lazy and full-scan suggestions for the same assets. |
| ASSET-05 | Proposed | M | — | Check loader support and flag a mismatched extension without blocking export. |
| ASSET-06 | Proposed | M | — | Select a map and verify the filtered class set against both team formats. |
| ASSET-07 | Proposed | M | — | Test sidecar precedence, BSP fallback, duplicates and missing map behavior. |
| ASSET-08 | Proposed | M | — | Verify image previews and audio controls with synthetic files and unsupported input. |
| ASSET-09 | Proposed | M | — | Cache a small window of recent inspector pages per source revision so backward reads on compressed streams do not reopen and skip from the beginning. Test previous/next near EOF, cancellation and invalidation after replacing a staged payload. |
| ASSET-10 | Proposed | M | — | Show duplicate review in one comparison: physical archive, member ordinal, virtual path, effective winner and reason. Let users navigate from a shadowed row to the exact winner. Test equal basenames from two archives plus duplicates inside one archive. |

- **Per-profile asset cache** — optional full scan of a game directory (all pk3s
  and loose folders) cached to `%AppData%/JediEdit/<profile>/asset-index.json`
  with refresh and a lazy/full-scan toggle.
- **Cached suggestions** — model/skin/shader/effect/sound fields already autocomplete from
  loaded assets. Extend this to the cached asset index while allowing free-form values for work in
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
  `.siege` filename, read `targetname` values from the sidecar `.ent` file, or
  from the compiled BSP entities lump when there is none (OpenJK ignores the lump
  when an `.ent` exists; verify this for MBII), pass map-scoped
  suggestions through nested team/objective form fields, label entries with
  classname/origin when useful, dedupe case-insensitively, and keep free-text entry
  when the map is unavailable. List entities with a non-empty `targetname`, since
  the engine resolves targets through `G_Find(FOFS(targetname))`.
- **Viewers and audio** — image viewer for game textures (TGA decoder; JPG/PNG via
  platform codecs), WAV/MP3 playback, and read-only image/skin thumbnails from
  fields and the asset index.

Reuse the existing [image decoder](../../Services/GameImageDecoder.cs) and field previews.

## Additional authoring work

These gaps come from sampled JA and mod files and the
[tool survey](../research/asset-tool-review.md). Extend the existing templates for FA
formats and give other grammars their own views over preserved source.

| Family | Next editable unit and verification |
| --- | --- |
| Character configuration | Add SWGL `_def.cfg` forms with model, equipment, team and saber checks. Dispatch `modeldata.cfg`, `holster*.cfg`, `saberauth.cfg` and `sounds.cfg` by filename. Verify each against the selected mod before enabling writes. |
| Maps and bots | Edit `.arena` blocks, `maps.info` lists and bot definitions and extend existing .jkb personality support. Resolve map, model and bot references. Keep generated navigation under the existing map proposal. |
| Model and motion | Pair the planned skin editor with `.surf` visibility, MD3 tags and surface/material reassignment. Edit `animation.cfg` ranges, FPS and loops alongside `animevents*.cfg` and `animsounds.cfg`. Compare, extract and assemble clips, check bone compatibility and remap events. Support `.car` and XSI builds to GLM/GLA and ROFF motion interchange. Reopen outputs in preview. |
| Scenes | Extend ICARUS work to `.icarus` and script `.txt` source, inspect compiled `.ibi` where supported and link build diagnostics to source. Scrub camera, actor, sound and effect tracks with explicit markers for unsimulated commands. |
| Images, fonts and sound | Beyond playback and conversion, edit alpha, crop and dimensions, trim and loop audio, and pair font glyph metrics with atlas textures and localization coverage. Validate output against the target loader. Support video/cinematic replacement and external transcoding after checking profile codecs. |
| Compiled and unfamiliar assets | Associate BSP, navigation, scripts and game modules with optional source/build recipes. Import verified outputs as staged replacements. Keep unknown binaries available for export and reimport without promising source recovery. |
