# Asset authoring

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

ASSET-01 to ASSET-05 are done. ASSET-09 is small and independent. Export and replacement must keep working for unknown binaries. See the [menu plan](menu-hud-editor.md) for game UI files.

Task details were checked on 28 December 2026 by reading the code at `fee6d51` and
OpenJK's public multiplayer source. Loader rules are OpenJK's. MBII and SWGL may differ and
were not checked. Only the steps marked done have been implemented.

## Editing every asset

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-01 | Done | M | — | Open a member from the asset browser in the form, the 3D preview or the inspector. Unsupported, corrupt and ambiguous members still reach the inspector. See [details](#asset-01-open-in-the-right-editor). |
| ASSET-02 | Done | M | SAVE-01 to SAVE-05 | Review staged operations and unsaved text by source, with output path, conflicts and projected winners. Test 100 changes with identical basenames. See [details](#asset-02-change-review). |
| ASSET-03 | Done | M | SAVE-01 to SAVE-05 | Stage model edits in the asset browser. A staged rename, a model edit and unsaved text can be reviewed, canceled, retried and reopened without touching another member. See [details](#asset-03-staged-model-edits). |
| ASSET-12 | Proposed | M | ASSET-02, EDIT-13 | Update references to a renamed asset, confirming each one. Split from ASSET-02. See [open questions](#split-off-asset-work). |

The goal is to find and replace any loose or PK3 member, then offer native
editing where the format is understood. A compiled asset may need rebuilding
from source. Keep the original available even when a decoder fails.

The [asset browser](../user-guide.md#asset-browser) already lists every member and
supports export, replacement, adding, renaming, deleting and saving to a new PK3 with
pending text edits. The [inspector](../user-guide.md#inspecting-and-editing-an-asset) offers
hex pages and text editing for any plausible text. The
[text allowlist](../../Models/Game/KnownFormats.cs) admits 19 extensions. Other members have
no document. Vehicle [model edits](../user-guide.md#editing-a-vehicle-model-in-place) can be staged with them.

### Player model authoring

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-13 | Blocked | M | [MV-50](model-viewer-enhancements.md#model-validation-and-revision-comparison) | Export an editable, skinned GLB from the selected GLM and skin. Use decoded vertices, UVs, normals, triangle winding, joint weights, hierarchy and inverse bind matrices. Embed resolved textures and list omitted surfaces or unsupported shader stages. Reopen a synthetic export independently and compare its bind pose and a posed vertex with JediEdit, including a hidden helmet and a mirrored axis. |
| ASSET-14 | Proposed | L | ASSET-03, [MV-50](model-viewer-enhancements.md#model-validation-and-revision-comparison), MV-46, MV-47 | Stage player mesh edits with undo, redo and revert. Start with selected vertex positions, normals, UVs and existing bone weights on one LOD. Preview the result across poses. Test a shoulder following the arm, a beard root moved closer to the face and a corrected forehead UV. Verify normalized packed weights, unchanged bolts and byte-identical untouched regions. |
| ASSET-15 | Blocked | M | ASSET-03, ASSET-14, [MV-50](model-viewer-enhancements.md#model-validation-and-revision-comparison) | Rebuild a player PK3 from reviewed staged edits through the existing asset save workflow. Validate the generated GLM, write a fresh temporary archive, reopen it and verify the intended member and all unchanged payloads before publishing atomically to a new path. Test duplicate names, a changed source, invalid offsets, cancellation and retry. Preserve the original and pending edits on failure. |

Use the same decoded model and staged revision for preview, export and save.
Keep binary layout knowledge in the model reader and writer so each workflow
can run without a separate script, interpreter environment or temporary build.
For ASSET-13, document units, axis conversion and treatment of attachment
points. Confirm replacements and write GLBs atomically.

Before promoting ASSET-14, decide how users select vertices across UV seams
and how edits to one LOD affect the others. Keep topology changes and GLB
import outside the first editing pass. ASSET-15 should offer the verified
output to [MV-51](model-viewer-enhancements.md#model-validation-and-revision-comparison)
when available, without changing the active profile.

### ASSET-01 Open in the right editor

The [browser](../../Views/AssetBrowserDialog.axaml.cs) is a modal window that loses its
staged changes when closed. Opening a member in the main window therefore has to close it.

- [x] Add **Open in editor** beside **Inspect…**. Choose the target in one testable method that
  returns it with a reason, from the row, its loaded `GameFile` and the profile.
- [x] Text: find the `GameFile` by source and `ArchiveIndex`, close the browser and select
  exactly that file through `OpenEntryAsync`. `OpenFileInFormAsync` can fall back to
  another file with the same path, so do not use it here. A file without a form opens in **Raw**.
- [x] GLM and MD3: open the 3D preview through `SelectionPreview.OpenModel`. It takes a path and
  shows the winning copy, so offer it only for the winner or the only copy.
- [x] Everything else opens the inspector. This includes shadowed models, ambiguous names, text
  that was not loaded and models whose header does not match the extension.
- [x] While any change is staged, do not close the browser. Say "Save or revert staged changes first."
  For a source opened only for this session, say that it must be opened in the profile first.
- [x] Test each target, a shadowed text copy, two members with one name, a truncated GLM, a
  staged row, keyboard use and focus after closing. Browsing must not change any bytes.

Excluded: keeping the browser open beside the editor, and adding a session source to the profile.

**Evidence.** `AssetTarget.Choose` with `AssetTargetTests` for each target, shadowed text and models, ambiguous names,
a truncated GLM, a wrong extension, staged rows and session sources. A copy in the game folder that is not listed can also win,
so the target is checked against `AssetResolver`. `KeyboardAccessTests.Assets_*` covers keyboard use, the shown tab and focus.

### ASSET-02 Change review

Before this task, `AssetBrowserViewModel.Review()` returned one text block for the selected
source, shown before the output file was chosen, and could not say whether the output would
win. It now returns data, after the output file is chosen, and projects the winner for that
name and folder. The suggested `name_edited.pk3` sorts after its source and wins, but any
other name may not.

- [x] Suggest `_edited`, as the other save paths do. Verified in
  `AssetBrowserTests.SuggestedPk3NameWinsOverItsSource`.
- [x] Build the review as data, separate from the dialog: source, output, and one row per change
  with operation, old and new path, sizes, replacement SHA-256 and conflicts. Include unsaved
  text of the same source.
- [x] Choose the output file first, then review and confirm. Project winners with the output's real
  name and folder among the loaded sources. Label the result as a projection.
- [x] Group by source. Only the chosen source is saved. List the others as still staged.
- [x] For unsaved text, open the existing [comparison](../../Services/FileComparison.cs) with the
  original. For binary data, show size and hash only.
- [x] State what happens after saving: staged changes are cleared and text edits stay unsaved
  in the editor.
- [x] Use a virtualized list. Full paths must be readable by keyboard and screen reader, not
  only in a tooltip.
- [x] Test 100 changes with the same basename in different folders, two sources with the same
  file name, a removed winner, an output that loses, cancellation and retry.

Excluded: rewriting references (ASSET-12). The review keeps the notice that references are not changed.

**Evidence.** `AssetBrowserViewModel.Review`, `AssetReviewDialog` and `AssetReviewTests`. The source counts as
loaded in the projection. When it wins, the row also names the winner without it. Archive-path, disk-change,
encoding and load-blocking preflight conflicts block **Save**; the writer still revalidates at write time.
`KeyboardAccessTests.AssetReview_*` covers the virtualized list, full paths, comparison, cancel and retry.

### ASSET-03 Staged model edits

[VehicleModelEdit](../../Services/Preview/VehicleModelEdit.cs) originally found its model by path and wrote
its own PK3 through `SaveService.SaveModel`; the mixed save then knew file and text replacements only.
It now also knows `ModelReplacement`, so staged model edits save together with other changes. The
separate export from the 3D preview is unchanged.

- [x] Add a replacement type for bytes in memory. Handle it in `WriteReplacement`, the
  inspector and the row's state text, shown as "Edit model".
- [x] Let `VehicleModelEdit` start from given bytes and a game path. Read the member by index with
  `SaveService.CheckMember`, or take the staged replacement when there is one.
- [x] Add **Edit model…** for GLM rows that can be replaced. Use the preview's vehicle rule: a
  `*exhaust1` tag, or a model that a loaded `.veh` names. Without a profile the editor uses the bind pose.
- [x] In this mode the editor's button reads **Stage model** and returns the bytes to the row. Refuse
  if the row changed meanwhile, as the inspector does. The separate export stays available
  from the 3D preview.
- [x] Extend the [mixed archive tests](../../JediEdit.Tests/AssetBrowserTests.cs): stage a rename, a
  model edit and unsaved text, cancel, retry and save. Reopen the output beside the source.
  Check the winner, the edited model and every untouched member byte for byte.
- [x] Also test editing a model twice, reverting it, a renamed model, a loose GLM and a source
  that changed on disk.

Excluded: MD3 and character models. Reuse this path for
[external editors and builds](embeemap/README.md) later.

**Evidence.** `ModelReplacement`, `AssetBrowserViewModel.EditModelAsync` and `StagedModelTests`, which compare every
untouched member byte for byte and reopen the output beside the source. The staged editor starts in the flight pose
when a skeleton is available (the bind pose otherwise) and has no pose choice.

## Discovery and map links

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-04 | Done | M | — | Suggest assets from the whole game folder, not only from opened files. Compare both modes for the same assets. See [details](#asset-04-game-folder-suggestions). |
| ASSET-05 | Done | M | — | Flag images and sounds that the game's loader would reject, without blocking export. See [details](#asset-05-image-and-sound-checks). |
| ASSET-06 | Ready | M | — | Show the teams and classes a map uses, for both team formats. See [details](#asset-06-files-used-by-a-map). |
| ASSET-07 | Ready | M | — | Suggest map entity names for `.siege` targets. Test `.ent` precedence, the BSP fallback, duplicates and a missing map. See [details](#asset-07-map-entity-picker). |
| ASSET-08 | Ready | S | — | Show images in the inspector. Verify each format, a staged replacement and unsupported input. See [details](#asset-08-image-view). |
| ASSET-09 | Ready | S | — | Page backwards in the inspector without restarting decompression each time. See [details](#asset-09-inspector-page-cache). |
| ASSET-10 | Ready | M | — | Explain which duplicate wins and why, and jump to it. Test equal basenames and duplicates inside one archive. See [details](#asset-10-duplicate-review). |

The [audio plan](audio-support.md#asset-11-inspector-playback) owns ASSET-11, split from ASSET-08.

### ASSET-04 Game folder suggestions

**Suggest assets from the game folder** is a per-profile option, off by default.
[GameFolderScan](../../Services/GameFolderScan.cs) reads names in the background
from PK3 directories and known loose asset folders under the game folder, `base`
and mod folders. **Profile tools → Refresh game folder suggestions** rescans and
reports skipped files and folders. Changing profiles cancels the previous scan.

The scanner shares the path rules in [AssetIndex](../../Models/Game/AssetIndex.cs)
for player models, skins, models, images, sounds, effects and maps. It keeps results
separate from opened names and source resolution. Pickers mark additional choices
“not opened in this profile” and accept free text. The scan excludes names defined
inside files, such as shaders, NPCs and sabers.

**Evidence.** [GameFolderScanTests and keyboard checks](../../JediEdit.Tests/GameFolderScanTests.cs)
cover profile settings, equivalent opened and scanned names, corrupt archives,
a missing folder, unchanged missing-sound diagnostics, switching profiles during
a scan, and adding and removing a PK3 while a picker is open. Headless UI checks
exercise the refresh menu, label and keyboard selection. No manual game installation
check was performed. Reconsider a disk cache if a real scan takes over two seconds.

### ASSET-05 Image and sound checks

Reopened and checked against the multiplayer loaders in OpenJK `e0d2d8e`.
[AssetFormatCheck](../../Services/AssetFormatCheck.cs) uses the destination
extension and at most 64 KiB of original or staged bytes. A header beyond that
limit produces no warning. The game can try a sibling image with a different
extension. The checker reports on the selected file alone.

| Type and OpenJK source | Header checks |
| --- | --- |
| [TGA](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/rd-common/tr_image_tga.cpp#L88-L141) | No palette. First color map index 0, length 0 or 256, entry size 0 or 24. [Types 2 and 3](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/rd-common/tr_image_tga.cpp#L216-L258) both accept 8, 24 or 32 bits. Type 10 requires 24 or 32 bits with both origin flags clear (left to right, bottom to top). A format error can end the session. |
| [PNG](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/rd-common/tr_image_png.cpp#L196-L226) | Power-of-two width and height, RGB or RGBA. Valid channel depths are 8 and 16 bits. OpenJK checks color type and assumes four bytes per pixel when reading rows. Passing the header check does not guarantee successful decoding of 16-bit channels. |
| [JPG, JPEG, BMP, PCX](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/rd-common/tr_image_load.cpp#L88-L137) | Only `.jpg` registers the [JPEG loader](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/rd-common/tr_image_jpg.cpp#L115-L150). Check the JPEG signature. Flag `.jpeg`, `.bmp` and `.pcx` even if the preview works. |
| [WAV effects](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/client/snd_mem.cpp#L132-L186) | [Mono](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/client/snd_mem.cpp#L902-L907) PCM. Search independently for `fmt ` and `data`, skipping padded chunks. |
| [WAV music](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/client/snd_dma.cpp#L4249-L4284) | PCM. The [chunk reader](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/client/snd_dma.cpp#L3968-L3990) expects `fmt ` at offset 12 and a nonempty `data` chunk at offset 36. The game warns about music that is not stereo at 22,050 Hz. |
| [MP3](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/mp3code/towave.c#L291-L306) | 44,100 Hz. [Music](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/client/snd_dma.cpp#L4141-L4166) requires stereo. [Effects](https://github.com/JACoders/OpenJK/blob/e0d2d8ed1901bd274dfff43bfd8ec293e069714b/codemp/client/snd_mem.cpp#L776-L786) can use mono or stereo. |

JediEdit treats WAV and MP3 files under `music/` as music and other sounds as
effects. OpenJK chooses the playback path at runtime. JediEdit checks header
fields without decoding samples, checking every frame or simulating playback.

The [asset browser](../../ViewModels/AssetBrowserViewModel.Formats.cs) checks
inventory and staged changes in the background. Closing cancels pending work.
**Check format only** filters warnings. **Check format** appears alongside the
existing row status, with the OpenJK rule in the details. Warnings leave export,
replacement and saving available.

**Evidence.** [AssetFormatCheckTests and keyboard checks](../../JediEdit.Tests/AssetFormatCheckTests.cs)
passed all 14 focused tests after the source review. They cover the table above,
empty and short data, missing and padded WAV chunks, ID3 tags, the read limit,
duplicate archive names, cancellation, filtering, renaming a JPEG, moving a
mono MP3 into `music/`, reverting and saving a flagged replacement. UI verification used
headless Avalonia. No manual game compatibility check was performed.

Excluded: converting files, and the game's renderer-specific size limits.

### ASSET-06 Files used by a map

- [x] [MapLink.FilesForMap](../../Models/Game/MapLink.cs) resolves the winning map,
  teams and classes and reports missing names using captured aliases.
- [ ] Add **Show files used by this map** to the row menu of `.siege` files. Reuse the temporary list
  behind **Show related files**, which returns with **Esc**. Group the map, teams and classes and
  name what is missing.
- [x] [EDIT-10](editor-improvements.md#edit-10-combined-filters) uses this query in the grid.
  Reuse it in the row menu.
- [x] `CombinedFilterTests` covers a `.mbtc` and a `.team` map, `SubclassesForClass` blocks, a class found by its internal name,
  a missing team and class, two copies of a map with different teams, and an edit to `UseTeam`.

Excluded: a list of BSPs without a `.siege` file. The asset browser already finds those with the filter `.bsp`.

### ASSET-07 Map entity picker

OpenJK reads `maps/<map>.ent` instead of the BSP's entities when that file exists.
Whether MBII does the same is open ([MAP-04.06](embeemap/04-game-data-integration.md#map-entity-and-weather-files)),
so the picker names the file its entries come from.

All 78 sampled BSPs are `RBSP` version 1 with the entities in lump 0. The largest lump was 291 KB.
In the sampled `.siege` files, only 19 of 64 target values match a `targetname`, and even stock maps
contain unmatched ones. An unmatched value is therefore not an error. In 53 of 78 maps,
several entities share a name.

- [ ] Add a reader for `maps/<map>.ent`, else the BSP. Resolve both through `AssetResolver`, with the map
  name from the `.siege` file. Check the magic, version and lump bounds. Read only the header and
  the lump, up to 16 MiB. Take key and value pairs with `AssetReferences.Words`.
- [ ] Add a `RefKind` for map targets and use it for `roundbegin_target`, `roundover_target`, objective
  `target` and HelpIcon `end0` to `end3`. Document it in the
  [template guide](../../Templates/formats/README.md). It must not add a **Go to** button or a reference search.
- [ ] Offer each non-empty `targetname` once, ignoring case, with its classnames and count. Values with
  `|` separate several targets, so complete the part being typed.
- [ ] Load in the background after the form is shown and cache by source and its stamp. Free text always
  works. Without a map, say so in the field's hint.
- [ ] Test `.ent` precedence, a loose file against a PK3, the BSP fallback, shared names, a truncated BSP, a
  bad lump offset, a missing map, and a map change while loading. Opening the picker must not change bytes.

Excluded: warnings for unmatched targets, and an entity form, which
[MAP-04](embeemap/04-game-data-integration.md#map-entity-and-weather-files) covers.

### ASSET-08 Image view

Field previews and the texture loader already share the
[image decoder](../../Services/GameImageDecoder.cs). The inspector shows images only as hex.

- [ ] Add an **Image** view to the [inspector](../../Views/AssetInspectorDialog.axaml) for TGA, PNG, JPG and
  BMP, shown first with **Hex** beside it. Decode the inspector's current bytes, so that a staged
  replacement is shown, in the background and within the decoder's limits.
- [ ] Show width, height and whether the image has transparency. Offer **Fit** and **100%** and a checkerboard
  behind transparent areas.
- [ ] If decoding fails, show the hex view and the reason. Export and replacement stay available.
- [ ] Test each format, transparency, a staged replacement, a wrong extension, a truncated file, an image
  over the size limit, closing while decoding, and keyboard use.

Excluded: sound (ASSET-11), PCX, thumbnails in lists and image editing.

### ASSET-09 Inspector page cache

[AssetInspector](../../Services/AssetInspector.cs) reopens a compressed member and skips from the
start for every step backwards.

- [ ] Keep the last 64 complete pages (256 KiB). While skipping forward to a page, keep the pages
  passed on the way, so that **Previous** near the end of a file needs no restart.
- [ ] Check the source and replacement stamps for cached pages too. Clear the cache when text is
  staged, on a read error and on closing. Never cache a partly read page.
- [ ] Test with a counter for opened streams: jump to the last page and go back several pages with one
  open. Also test a partial last page, cancellation during a skip, a changed source and new
  bytes after staging.

Excluded: caching files without compression, which can already seek.

### ASSET-10 Duplicate review

[AUD-09](platform-maintenance.md#aud-09-mcp-references-and-winners) added
`AssetMember.PriorityAgainst(other, out reason)` for path comparisons.
Reuse that decision for the asset browser and duplicate review. The grid
integration and material-specific explanations below remain open.

The [Duplicates tab](../../Views/DuplicatesPane.axaml) lists related entries with full paths, but it names
the winner by file name only, so two archives with the same name look alike. It gives no reason.

For two members with the same path in one archive, OpenJK finds the last one. JediEdit now does the same.

- [ ] Let `DuplicateResolver` return the winner with its reason: mod folder over `base`, PK3 over loose file, later
  archive name, later opened loose file, later member in the same archive, or `dl_` archive.
  [ShaderResolver](../../Services/Preview/ShaderResolver.cs) supplies the reasons for materials.
- [x] Let the last member at one path win, in the grid, previews, links, effect and weapon scans and bundles.
  Editing such a member stays refused on save. Verified in
  `DuplicateDetectionTests.SeveralMembersAtOnePath_LastOneWins` (including the refused save of an edit to
  the winning copy), `AssetBrowserTests.LastMemberAtOnePathIsReadAndListedFirst`,
  `McpTests.BundleUsesLastDuplicateTextAndBinaryMembersInOneArchive`,
  `McpTests.EffectDependencyScanUsesLastDuplicateEffectInOneArchive` and
  `ItmEditorTests.WeaponItemsUseLastDuplicateItemFileInOneArchive`.
- [ ] Show for each copy the archive path, entry number, game path, status and reason. Put the winner first
  and add **Go to winner**, which selects that exact entry.
- [ ] In the asset browser, keep **Ambiguous** for these members and show the reason in the details.
- [ ] Test two archives with the same file name in different folders, exact, case-only and slash-only duplicates in one
  archive, a loose file against `base` and the mod folder, `dl_` archives, `.shader` against `.mtr`, and the jump
  with a filter active.

Excluded: comparing more than two copies at once and changing the load order.

### Split-off asset work

- **ASSET-12** — the [reference index](../../Services/ReferenceIndex.cs) finds references to entries such as classes and
  shaders, not to models, images and sounds. It does not read `.skin` files. EDIT-13 supplies exact
  positions. Decide which formats count as covered, how to say that the search is incomplete, and
  whether updates become unsaved text or staged changes. Share occurrence data with
  [AUDIO-06](audio-support.md#references-and-audits). Test two sound references in one block,
  declining one update and preserving an unrelated path with the same basename.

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
| Images, fonts and sound | Edit alpha, crop and dimensions, follow the [audio plan](audio-support.md) for sound editing, and pair font glyph metrics with atlas textures and localization coverage. Validate output against the target loader. Support video/cinematic replacement and external transcoding after checking profile codecs. |
| Compiled and unfamiliar assets | Associate BSP, navigation, scripts and game modules with optional source/build recipes. Import verified outputs as staged replacements. Keep unknown binaries available for export and reimport without promising source recovery. |
