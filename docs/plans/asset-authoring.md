# Asset authoring

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

ASSET-01 to ASSET-03 are done. ASSET-09 is small and independent. Export and replacement must keep working for unknown binaries. See the [menu plan](menu-hud-editor.md) for game UI files.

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
| ASSET-04 | Ready | M | — | Suggest assets from the whole game folder, not only from opened files. Compare both modes for the same assets. See [details](#asset-04-game-folder-suggestions). |
| ASSET-05 | Ready | M | — | Flag images and sounds that the game's loader would reject, without blocking export. See [details](#asset-05-image-and-sound-checks). |
| ASSET-06 | Ready | M | — | Show the teams and classes a map uses, for both team formats. See [details](#asset-06-files-used-by-a-map). |
| ASSET-07 | Ready | M | — | Suggest map entity names for `.siege` targets. Test `.ent` precedence, the BSP fallback, duplicates and a missing map. See [details](#asset-07-map-entity-picker). |
| ASSET-08 | Ready | S | — | Show images in the inspector. Verify each format, a staged replacement and unsupported input. See [details](#asset-08-image-view). |
| ASSET-09 | Ready | S | — | Page backwards in the inspector without restarting decompression each time. See [details](#asset-09-inspector-page-cache). |
| ASSET-10 | Ready | M | — | Explain which duplicate wins and why, and jump to it. Test equal basenames and duplicates inside one archive. See [details](#asset-10-duplicate-review). |
| ASSET-11 | Proposed | M | — | Play WAV and MP3 files. Split from ASSET-08. See [open questions](#split-off-asset-work). |

### ASSET-04 Game folder suggestions

Suggestions come from [AssetIndex](../../Models/Game/AssetIndex.cs), which only knows opened
sources. The original plan was a cache in `asset-index.json`. A quick measurement does not
justify one: listing 60,000 names in 20 synthetic PK3s took about 0.25 seconds. Scan into memory instead.

- [ ] Add a per-profile option, off by default: **Suggest assets from the game folder**. Carry it
  through `ProfileDialogViewModel.BuildSettings`, which copies properties by hand.
- [ ] Scan in the background when the profile opens, with a **Refresh** command. Read only names from
  PK3s and the known asset folders, in `GameDirectory` and in its `base` and mod folders.
  Skip unreadable files and report how many.
- [ ] Limit it to kinds that follow from the path: player models, skins, models, images, sounds,
  effects and maps. Share the path rules with `AddFromArchiveEntry`.
- [ ] Keep these names separate from `AssetIndex`. Previews, missing-file checks and winners must
  still use opened sources only. Mark such suggestions "not opened in this profile".
- [ ] Free text stays allowed. An open form gets the new names without being rebuilt.
- [ ] Test the same assets opened and scanned, a refresh after adding and removing a PK3, a corrupt
  PK3, a missing folder, a profile switch during the scan, and unchanged diagnostics.

Excluded: names inside files, such as shaders, NPCs and sabers, and a cache on disk. Reconsider
the cache if a scan of a real installation takes more than two seconds.

### ASSET-05 Image and sound checks

OpenJK picks the loader by extension and does not look at the content first. JediEdit's own
decoder is more tolerant, so a working preview does not prove that the game can load the file.

| Type | OpenJK accepts |
| --- | --- |
| TGA | Types 2, 3 and 10 without a palette. Type 10 must be stored bottom to top with 24 or 32 bits. Anything else stops with an error that ends the game session. |
| PNG | 24-bit RGB or 32-bit RGBA, width and height each a power of two |
| JPG | JPEG data |
| BMP, PCX | No loader |
| WAV | PCM. Sound effects must be mono. Music should be stereo at 22,050 Hz, otherwise the game prints a warning. |
| MP3 | 44,100 Hz |

- [ ] Add a checker that takes a path and the start of a file and returns a message, or nothing. Read
  at most 64 KiB per file. If the needed header lies beyond that, report nothing.
- [ ] Treat files under `music/` as music and other sounds as effects.
- [ ] Check in the background after the browser has loaded, with cancellation. Check staged replacements
  too. Show "Check format" in the row's status, the message in its details, and offer a filter.
- [ ] Name OpenJK as the source of the rule in the message. Never block export, replacement or saving.
- [ ] Test each rule with a synthetic file, a wrong extension, an empty and a truncated file, a WAV
  with extra chunks before `fmt`, and a replaced file.

Excluded: converting files, and the game's renderer-specific size limits.

### ASSET-06 Files used by a map

[MapLink](../../Models/Game/MapLink.cs) links `.siege` to `.mbtc` or `.team` and on to `.mbch` or
`.scl`, but only answers "which maps use this file". It also merges links from shadowed copies
of the same map.

- [ ] Add the opposite query: for one `.siege` file, its teams, their classes and the names that match no
  loaded file. Record team names per `.siege` file, as is done for classes per team file, so
  that no document is read on a worker. Use the winning copy of each file.
- [ ] Add **Show files used by this map** to the row menu of `.siege` files. Reuse the temporary list
  behind **Show related files**, which returns with **Esc**. Group the map, teams and classes and
  name what is missing.
- [ ] [EDIT-10](editor-improvements.md#edit-10-combined-filters) adds a map filter to the grid. Both must use this
  query. Whichever task comes first adds it.
- [ ] Test a `.mbtc` and a `.team` map, `SubclassesForClass` blocks, a class found by its internal name,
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

- **ASSET-11** — decide on an audio dependency. Avalonia has none. SoundFlow 1.4.2 is the first candidate: MIT
  license, no further packages, and native files for Windows, Linux and macOS. It has not been run
  here. Before this task is Ready, try WAV and MP3 playback on Windows and Linux and a machine
  without a sound device, and add the package and its native library to the
  [notices](../../THIRD-PARTY-NOTICES.md). The first version needs play, stop, position and volume in the inspector.
- **ASSET-12** — the [reference index](../../Services/ReferenceIndex.cs) finds references to entries such as classes and
  shaders, not to models, images and sounds. It does not read `.skin` files. EDIT-13 will supply exact
  positions. Decide which formats count as covered, how to say that the search is incomplete, and
  whether updates become unsaved text or staged changes.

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
