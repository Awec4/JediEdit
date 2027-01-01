# Asset authoring

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

The asset browser supports staged history, rename review, vertex positions, image inspection and scan explanations. Export and replacement must keep working for unknown binaries. See the [menu plan](menu-hud-editor.md) for game UI files.

Task details were checked on 28 December 2026 by reading the code at `fee6d51` and
OpenJK's public multiplayer source. Loader rules are OpenJK's. MBII and SWGL may differ and
were not checked. The task tables include subsequent implementation and verification.

Windows 10 x64 Debug runs at `c40081c-dirty` passed all 236 tests selected
by `./tools/test.ps1 Asset` and all 2,670 tests in `./tools/test.ps1 -Full`
with no skips. The [verification ledger](../verification.md)
records the synthetic and headless checks. Live screen-reader and in-game
verification were outside these tests.

After ASSET-07, ASSET-12, ASSET-14, ASSET-20, ASSET-25, ASSET-27,
ASSET-28 and ASSET-33, `./tools/test.ps1 -Full` passed 2,683 tests on
Windows 10 x64 Debug at `c40081c-dirty` with no failures or skips.
[Keyboard checks](../../JediEdit.Tests/KeyboardAccessTests.Assets.cs)
cover middle-target completion, reference review and text undo, and
position staging and asset undo. [Scan checks](../../JediEdit.Tests/KeyboardAccessTests.cs)
open and read the usage report. These checks used headless Avalonia.

For ASSET-15, ASSET-21, ASSET-34, ASSET-44, ASSET-57 and ASSET-58,
`./tools/test.ps1 Asset` passed 261 tests. The subsequent
`./tools/test.ps1 -Full` passed all 2,695 tests on Windows 10 x64 Debug
at `c40081c-dirty`, with the corpus enabled and no failures or skips.
Headless checks covered vertex attribute controls, heat-map selection
and scan comparison navigation. Native file pickers, live screen readers
and in-game appearance remain unverified.

For ASSET-22, ASSET-23, ASSET-24, ASSET-29 and ASSET-35, the final
`./tools/test.ps1 -Full` passed 2,706 tests on Windows 10 x64 Debug at
`c40081c-dirty` with the corpus enabled, no failures and no skips.
[Verification records](../verification.md) cover synthetic assets and
headless Avalonia. The built CLI also printed statistics help and returned
parseable JSON with exit 2 for an invalid minimum. Native file pickers,
live screen readers and in-game behavior were outside these checks.

### Asset review regression checks

On 1 January 2027, `./tools/test.ps1 -Full` passed all 2,719 tests with
the corpus enabled and no skips on Windows 10 x64 Debug at `c40081c-dirty`.
Synthetic inputs covered legacy GLM padding, bolt protection, BSP checksums,
truncated entities, log and cache limits and saved percentile consistency.
Headless Avalonia checks activated coverage actions with temporary files,
stepped preview frames and canceled a discard prompt. Native file pickers,
live screen readers and in-game rendering were outside this run.

## Editing every asset

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-01 | Done | M | — | Open a member from the asset browser in the form, the 3D preview or the inspector. Unsupported, corrupt and ambiguous members still reach the inspector. See [details](#asset-01-open-in-the-right-editor). |
| ASSET-02 | Done | M | SAVE-01 to SAVE-05 | Review staged operations and unsaved text by source, with output path, conflicts and projected winners. Test 100 changes with identical basenames. See [details](#asset-02-change-review). |
| ASSET-03 | Done | M | SAVE-01 to SAVE-05 | Stage model edits in the asset browser. A staged rename, a model edit and unsaved text can be reviewed, canceled, retried and reopened without touching another member. See [details](#asset-03-staged-model-edits). |
| ASSET-12 | Done | M | ASSET-02, EDIT-13, ASSET-42, AUD-06 | Confirm each literal rename against a staged destination. Apply accepted references to unsaved text after rechecking all ranges. Show partial coverage and reject stale edits as a group. |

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

#### ASSET-13 Skinned GLB export

The selected GLM detail level exports one primitive per visible body surface.
The [interchange conventions](../preview-architecture.md#player-interchange)
cover axes, scale, omitted bolts and shader simplification. `GlbTests` reopens
a two-joint GLB with the independent reader, checks known winding, a hidden
helmet, a mirrored coordinate, inverse binds and a posed vertex, and verifies
cancelled and confirmed replacement. It also opens a two-surface export in
Inspect GLB and checks both material images and the second index range.
A separate Python check read two
primitives sharing one PNG with the standard library. Applying column-major
inverse binds, a half-turn and child translation to the first vertex reproduced
the native bind and animated positions to 0.00001 game unit on both surfaces.
See [player checks](player-model-workflow.md#verification).

#### Model tasks

The [player model workflow](player-model-workflow.md#model-interchange) owns
ASSET-39 (glTF import), ASSET-40 (native GLM creation), bolt editing and generated LODs. Use its
[skin editor and portrait tasks](player-model-workflow.md#textures-and-skins)
for player variants and [MV-77](player-model-workflow.md#automation-and-package-review)
for CLI and MCP packaging.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-13 | Done | M | [MV-50](model-viewer-enhancements.md#model-validation-and-revision-comparison) | Export an editable, skinned GLB from the selected GLM and skin. Use decoded vertices, UVs, normals, triangle winding, joint weights, hierarchy and inverse bind matrices. Embed resolved textures and list omitted surfaces or unsupported shader stages. Reopen a synthetic export independently and compare its bind pose and a posed vertex with JediEdit, including a hidden helmet and a mirrored axis. |
| ASSET-14 | Done | M | ASSET-03, MV-50, MV-46, ASSET-43 | Stage selected position changes on one LOD. Move a beard root, check two poses and undo to exact bytes. Preserve bolt surfaces, topology and all other levels. |
| ASSET-57 | Done | M | ASSET-14 | Adjust normals and UVs by vertex index. Correct a forehead seam without moving its twin. Reopen and verify untouched regions and tangent orientation. |
| ASSET-58 | Done | M | ASSET-14, MV-47 | Adjust existing bone weights. Check normalized packed weights, a shoulder following its arm and undo. Refuse an unrepresentable palette. |
| ASSET-15 | Done | M | ASSET-03, ASSET-14, [MV-50](model-viewer-enhancements.md#model-validation-and-revision-comparison) | Rebuild a player PK3 from reviewed staged edits through the existing asset save workflow. Validate the generated GLM, write a fresh temporary archive, reopen it and verify the intended member and all unchanged payloads before publishing atomically to a new path. Test duplicate names, a changed source, invalid offsets, cancellation and retry. Preserve the original and pending edits on failure. |

Use the same decoded model and staged revision for preview, export and save.
Keep binary layout knowledge in the model reader and writer so each workflow
can run without a separate script, interpreter environment or temporary build.
For ASSET-13, document units, axis conversion and treatment of attachment
points. Confirm replacements and write GLBs atomically.

#### ASSET-14 Vertex positions

Pick by surface and vertex index in the active LOD. Shared positions at UV
seams remain independent unless explicitly multi-selected. Never propagate an
edit across LODs. Check the other levels unchanged and warn about discontinuity.
Keep topology and import outside this workflow. ASSET-15 verifies the same
archive path for position, normal, UV and weight edits.
Offer the verified output to MV-51 when available without switching profiles.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
A synthetic two-level GLM checks the entire staged payload against a single position patch and
samples two animated poses. Tests cover coincident indices, explicit multi-selection, protected
bolts, reset and exact history undo. The rejection check identifies the
fixture's `*r_hand` bolt and verifies unchanged bytes.

#### ASSET-15 Verified player archive

Verify the published member and every unchanged payload using the checks in the player
model authoring table. Keep staged changes available for retry on failure.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.ModelEdits.cs)
A staged GLM and all other members are compared by exact path, size and SHA-256 after reopening
the temporary PK3. Tests cover a changed payload, duplicate paths, a broken second level,
source changes, cancellation, retry and a byte-preserving rename of a padded GLM.

#### ASSET-57 Normals and UVs

Use the ASSET-14 surface and vertex selection. Check a split seam and tangent orientation
after reopening.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.ModelEdits.cs)
A synthetic forehead seam checks the saved and reopened normal and UV, identical bytes
elsewhere, the coincident twin and tangent handedness.

#### ASSET-58 Bone weights

Reuse the ASSET-14 level selection and MV-47 weight display. Verify packed weight
normalization, animation and undo.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.ModelEdits.cs)
The shoulder test reopens packed weights of 767 and 256 units, checks motion and heat-map
selection, rejects missing palette entries and zero totals, and undoes to the original bytes.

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

ASSET-12 handles reference edits separately. Save review identifies accepted text edits
and reminds the user to check any remaining references.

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
| ASSET-06 | Done | M | EDIT-10 | Show the teams and classes a map uses, for both team formats. See [details](#asset-06-files-used-by-a-map). |
| ASSET-07 | Done | M | ASSET-41 | Suggest map entity names for `.siege` targets. Test `.ent` precedence, the BSP fallback, duplicates and a missing map. See [details](#asset-07-map-entity-picker). |
| ASSET-08 | Done | S | — | Show images in the inspector. Verify each format, a staged replacement and unsupported input. See [details](#asset-08-image-view). |
| ASSET-09 | Done | S | — | Page backwards in the inspector without restarting decompression each time. See [details](#asset-09-inspector-page-cache). |
| ASSET-10 | Done | M | AUD-09 | Explain which duplicate wins and why, and jump to it. Test equal basenames and duplicates inside one archive. See [details](#asset-10-duplicate-review). |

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

### ASSET-16 Assets with zero references

| Task | Status | Size | Requires |
| --- | --- | --- | --- |
| ASSET-16 | Done | M | none |

**Find unused assets** in [Assets](../user-guide.md#asset-browser) reports
JE4026 at Information severity. The user chooses which files to remove.
[AssetUsage](../../Services/AssetUsage.cs) checks excluded files as sources
and protects game module literals. The [browser](../../ViewModels/AssetBrowserViewModel.Usage.cs)
links same-name BSP and siege files in the same directory. Weapons, NPCs, vehicles and maps are
excluded. Player models require opt-in.

- [x] [Synthetic archive tests](../../JediEdit.Tests/AssetBrowserTests.cs) cover exclusions,
  extension aliases, narrow and wide module strings, map pairing, self-declarations
  and rescanning after a staged deletion.
- [x] [Headless Avalonia](../../JediEdit.Tests/KeyboardAccessTests.cs) verified keyboard
  activation and the accessible row announcement. No manual in-game check.
- [x] Documented coverage and static search limits. Missing modules and paths
  built at runtime can leave false positives. A name match can hide a candidate.

#### Game code checks

[GameAssetNames](../../Services/GameAssetNames.cs) uses four sets of virtual
asset names for profiles that omit the game binaries. To refresh them, compare
paths from the installed inventory with quoted paths in both OpenJK and
OpenJK-SWGL source trees (exclude comments) and printable strings in MB2's client, server and UI
DLLs. Normalize case, slashes, image and sound extensions, effect paths and
`%i` to `%d`. Keep numeric and letter formats. Check font registrations
separately because the renderer supplies the folder. Put shared names in
[OpenJK](../../Services/GameAssets/OpenJK.txt), campaign registrations used by
JA and SWGL in [SinglePlayer](../../Services/GameAssets/SinglePlayer.txt)
and only additional names in
[MB2](../../Services/GameAssets/MB2.txt) or [SWGL](../../Services/GameAssets/SWGL.txt).
The checked versions are OpenJK
`e0d2d8ed` and MB2 R22.7.00.

OpenJK checks used `codemp/cgame/cg_main.c` for numbered sounds, crosshairs
and unavailable weapon icons, `cg_weaponinit.c` for hand and barrel models,
`ui/ui_gameinfo.c` and `ui/ui_main.c` for map previews and menu fonts,
`rd-common/tr_font.cpp` for font atlases, `rd-rend2/tr_bsp.cpp` and
`tr_shader.cpp` for external lightmaps and companion images, and
`icarus/GameInterface.cpp` for script paths. The MB2 modules also request
`levelshots/%s2`, `fonts/%s.mbfont`, HUD variants and UI configuration files.
The synthetic profile tests cover both shared and exclusive names with the
same mixed packages in JA, MB2 and SWGL.

Read-only verification used the browser scanner on 99 installed MB2 PK3s
and four base PK3s (109,287 rows including duplicate copies). MB2 candidates
fell from 22,843 to 17,405. The same inventory under JA yielded 18,207
candidates. All seven MB2 modules (three DLLs and four Linux libraries)
were excluded from that JA scan. Its 802 extra rows included the Amban
shock effect and numbered perfect-block images. No remaining MB2 candidate
matched a checked literal or numeric/letter pattern in either catalog.
Counts describe this inventory only. No files were deleted or tested in-game.

#### SWGL verification

Checked OpenJK-SWGL `0e9216ac0` against OpenJK multiplayer `e0d2d8ed` and
the installed SWGL modules. Use both SWGL source trees when refreshing the
catalog. `code/ui/ui_main.cpp` supplies the character filename variants,
mission table and stance graphics. `code/game/g_itemLoad.cpp` reads
`ext_data/items.dat` and enumerates `.itm` files. `code/game/g_target.cpp`
uses the map name for victory sounds. `codemp/ui/ui_saber.c` and
`codemp/rd-vanilla/tr_init.cpp` register saber cores and splash images.
The SWGL profile includes both campaigns and multiplayer. Other profiles
ignore SWGL modules and the additional catalog, including when a DLL is
renamed but retains its exported name.

Shared lookups came from OpenJK `codemp/game/ai_wpnav.c` (bot routes),
`cgame/cg_players.c` and `game/bg_misc.c` (fallback voices),
`qcommon/msg.cpp` (field overrides), `qcommon/RoffSystem.cpp` (script
paths) and `client/snd_music.cpp` (level tracks and exit transitions).
The [browser tests](../../JediEdit.Tests/AssetBrowserTests.cs) cover mixed
modules, the three profile kinds, a session without a profile, unrelated
filenames and a reference past the default 16 MiB text limit in a map source.

The original scan stopped at an oversized map. After streaming map lines,
the baseline on 254 SWGL and five base packages was 20,740 flags across
121,239 entries. The lookup fixes cleared 2,255, including 1,433 character
defaults. The same archive inventory then yielded 18,485 candidates in
SWGL, 20,163 in JA and 20,147 in MB2. SWGL counted 15 modules. Both other
profiles counted nine, skipping the six SWGL DLLs. No SWGL candidate
matched a catalog path or numbered pattern. The remaining source match
`ui/menudef.h` was a compile-time include. This was a read-only archive
check with default player-model filtering, without in-game deletion tests.

#### Jedi Academy verification

Checked both OpenJK trees at `e0d2d8ed`. Moved 37 names previously listed
for both mods into the common catalog and 255 campaign registrations from
SWGL into the single-player catalog. The MB2 and SWGL scans above predate
this pass. Stock executable strings also confirmed `productid.txt` and the
JA force feedback loader. Only JA follows configured device folders under
`fffx/`.

Both `client/snd_mem.cpp` implementations substitute German, Spanish and
French voice paths. Multiplayer `client/snd_ambient.cpp`, `game/bg_panimate.c`,
`client/snd_dma.cpp`, `ui/ui_main.c` and `rd-vanilla/tr_model.cpp` account for
ambient subwaves, random animation sounds, map acoustics, force presets,
nested levelshots and MD3 detail variants. Single-player `game/Q3_Interface.cpp`,
`game/g_target.cpp`, `cgame/cg_weapons.cpp` and `rd-vanilla/tr_WorldEffects.cpp`
account for gendered dialogue, victory sounds, weapon models and map weather.

Read-only scans of the same four stock PK3s covered 22,789 rows and 12
modules per profile with default player filtering. JA flags fell from
9,199 to 71, MB2 from 9,180 to 1,017 and SWGL from 9,003 to 151. No new
flags appeared. No remaining JA path matched a normalized OpenJK source
literal. The 71 candidates still need runtime review before removal.
[Browser tests](../../JediEdit.Tests/AssetBrowserTests.cs) exercise the
profile boundaries and unrelated files alongside recognized assets.

### Unused asset audits

Extend [Find unused assets](#asset-16-assets-with-zero-references) in the
order below. Keep JE4026 informational, preserve the default player-model
filter and keep removal manual. Use synthetic packages and logs for the
checks so the tests run without an installed game.

| Task | Status | Size | Requires | Deliverable |
| --- | --- | --- | --- | --- |
| ASSET-32 | Done | M | ASSET-16 | Scan resilience and coverage reporting |
| ASSET-33 | Done | M | ASSET-32 | Reference provenance and exclusion explanations |
| ASSET-34 | Done | M | ASSET-33 | CSV and JSON export and scan comparison |
| ASSET-35 | Done | L | ASSET-34 | Configurable game source and binary scanning |
| ASSET-36 | Done | M | ASSET-35 | Custom profile-specific exclusion rules |
| ASSET-37 | Done | L | ASSET-36 | Incremental scanning and caching |
| ASSET-38 | Done | L | ASSET-37 | Runtime usage verification and unused dependency chains |

#### ASSET-32 Scan resilience and coverage reporting

- [x] Show progress by archive and file. Report scanned, skipped and failed
  inputs, including loose modules, with paths, reasons and retry actions.
  Stream large inputs where the format permits.
- [x] Continue past recoverable read failures. Show the skipped count and warn
  that references may be missing. Preserve the previous results on cancellation.
  [Browser tests](../../JediEdit.Tests/AssetBrowserTests.cs) cover oversized
  inputs, missing sources, changed archives, retry and cancellation.
  [Unreadable member tests](../../JediEdit.Tests/UnreadableMemberTests.cs)
  cover a profile member with a damaged checksum.
- [x] Test a change during an active read and cancellation after progress.
  Compare a successful retry with a fresh scan.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
The scan test changes the source during a read, cancels after progress and compares retry against a
clean scan including a loose module. Retry starts a fresh scan of the inventory.

#### ASSET-33 Reference provenance and exclusion explanations

- [x] Let users inspect any asset, including those omitted from the results.
  Show incoming references, source package and member, module or built-in
  rule, and each step of a derived lookup. Distinguish exclusions from uses.
- [x] Trace a localized voice back to a script. Check a numbered DLL
  registration, a profile-specific exclusion and an unrelated file with
  the same basename.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
A scan traces a localized player voice to a script member and a numbered icon to a module. The
test separates an SWGL loader exclusion from incoming references and checks a different
directory with the same basename.

#### ASSET-34 CSV and JSON export and scan comparison

- [x] Export package and member identity, path, size, reference count,
  evidence, exclusions, profile, scan settings and coverage. Support a
  saved JSON baseline and compare runs or profiles in the browser.
- [x] Separate newly flagged and resolved findings from added or removed
  files and changes in coverage or rules. Test duplicate members, CSV
  quoting and formula safety, JSON round trips and incomplete baselines.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Reports.cs)
Browser exports cover filtered and excluded assets, duplicate member indices, evidence,
settings and input outcomes. Tests distinguish file and finding changes, compare incomplete and
changed-rule baselines, and check CSV formula protection and JSON round trips.

#### ASSET-35 Configurable game source and binary scanning

- [x] Allow optional source directories and additional game modules per
  profile. Extract literal registrations and supported filename patterns
  without executing binaries. Record source lines or module names.
- [x] Compare discoveries with built-in rules and report unsupported
  dynamic lookups for review. Test comments, missing roots, renamed modules
  and shared versus game-specific registrations across JA, MB2 and SWGL.

**Evidence.** [Registration tests](../../JediEdit.Tests/AssetAuthoringTests.Registrations.cs)
exercise detached profile settings, missing roots and a successful retry. Synthetic C++ and
renamed modules distinguish shared registrations from MB2 and SWGL rules in each profile.
Comments, unsupported lookups, numeric and letter patterns, line numbers, coverage and both
exports are checked without executing game code.

#### ASSET-36 Custom profile-specific exclusion rules

- [x] Support exact paths and patterns with explanations, scoped to one
  profile or explicitly shared. Preview matches, temporarily disable rules
  and include active rules and their origins in reports.
- [x] Verify persistence, invalid patterns, overlapping rules and profile
  switching. Disabling a rule must reveal candidates it alone suppressed.

**Evidence.** [Workflow tests](../../JediEdit.Tests/AssetAuthoringTests.Workflows.cs)
round-trip the profile editor, reject invalid paths, preview disabled matches and
check overlapping local and shared explanations across two profiles. Ignoring
custom exclusions restores candidates immediately.

#### ASSET-37 Incremental scanning and caching

- [x] Reuse reference data from unchanged archives, loose files, source
  trees and modules. Refresh affected results after staged edits, reverts,
  profile or rule changes and scanner updates. Offer a full rescan.
- [x] Compare incremental and full reports after replacing a package,
  removing the last reference and changing an exclusion. Measure avoided
  reads and verify cancellation or corrupt cache data cannot hide findings.

**Evidence.** [Scan tests](../../JediEdit.Tests/AssetAuthoringTests.Scans.cs)
avoided four of four input reads on a repeat scan and three of four after
a source edit or package replacement. Incremental and full JSON matched after
the last reference disappeared, a rule changed, a package was reloaded and
a skin was staged and reverted. Tests also check cancellation, corrupt cache
bytes and game and scanner version changes. Cache lifetime follows the loaded
profile. Use a full rescan for edits that preserve size and modification time.

#### ASSET-38 Runtime usage verification and unused dependency chains

- [x] Import game filesystem access logs and show observed loads alongside
  static evidence. Absence from a play session cannot establish non-use.
- [x] Use the reference graph to identify groups with internal references
  but no path from known entry points. Show the chain and its evidence
  separately from individual zero-reference findings.
- [x] Test a cycle, a disconnected chain, a runtime load that makes the
  chain reachable, malformed logs and incomplete scan coverage.

**Evidence.** [Scan tests](../../JediEdit.Tests/AssetAuthoringTests.Scans.cs)
cover a disconnected chain, a cycle, a rooted branch and an isolated path.
Synthetic successful opens reach both groups while preserving static
evidence. Malformed imports retain the previous session. Missing module
coverage marks the review provisional. Live game log capture remains unverified.

### ASSET-17 Asset statistics

Use the same read-only report to compare a candidate against similar game
assets in the asset browser, CLI and MCP. A player model can have a typical
triangle count yet be twice the usual file size. Show which measurements
need review and the peers behind each guideline. Never block editing or
saving. All rows below are required for ASSET-17, including the extensions.

| Task | Status | Size | Requires | Deliverable |
| --- | --- | --- | --- | --- |
| ASSET-18 | Done | S | — | Select files and resolve sources. |
| ASSET-19 | Done | M | — | Measure one file and its model geometry. |
| ASSET-20 | Done | M | ASSET-18, ASSET-19 | Aggregate peers and compare candidates. |
| ASSET-21 | Done | S | ASSET-20 | Serialize reports to JSON and CSV. |
| ASSET-22 | Done | S | ASSET-21 | Run statistics from the CLI. |
| ASSET-23 | Done | M | ASSET-21 | Page through reports over MCP. |
| ASSET-24 | Done | M | ASSET-21 | Inspect and export results in the app. |
| ASSET-25 | Done | S | ASSET-19 | Measure images and GLA animations. |
| ASSET-26 | Done | M | ASSET-19, AUDIO-14 | Measure WAV and MP3 audio. |
| ASSET-27 | Done | S | ASSET-19 | Rank surfaces and compare detail levels. |
| ASSET-28 | Done | M | ASSET-19 | Measure model packages and missing dependencies. |
| ASSET-29 | Done | M | ASSET-21 | Save named baselines and compare releases. |
| ASSET-30 | Done | S | ASSET-22, ASSET-29 | Check submissions in CI. |
| ASSET-31 | Done | M | ASSET-22, ASSET-23, ASSET-24, ASSET-29 | Share baseline workflows across interfaces. |
| ASSET-17 | Ready | S | ASSET-25, ASSET-26, ASSET-27, ASSET-28, ASSET-30, ASSET-31 | Verify the complete feature across interfaces. |

ASSET-18 and ASSET-19 share one file with
a stable source identity, virtual path, optional archive member index,
known sizes and a cancellable content reader. ASSET-19 returns typed
measurements with units and scope (file, level, surface or package) plus
issues. Consumers must accept additional metrics without format-specific
branches. Use synthetic fixtures for every check below.

#### Selection and comparison

##### ASSET-18 File selection

- [x] **ASSET-18** Accept either explicit identities or a case-insensitive
  virtual path glob (`*` within a segment, `**` across directories) with
  optional extension and source filters. Apply filters to profile winners
  by default. Allow all copies and preserve explicitly selected shadows.
  Test loose and PK3 duplicates, repeated member names, repeated selections
  and no matches. Return each identity once in stable path and source order
  with winner status. Report missing selections individually. Resolve
  candidates separately, allowing loose files only in the CLI and app.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
`StatisticsInventory` tests cover explicit shadows, missing IDs, repeated names and selections, segment
globs, source filters and separate local candidates.

##### ASSET-19 File measurements

- [x] **ASSET-19** Report uncompressed bytes for all files and compressed
  member bytes separately when available. Reuse [GlmReader](../../Services/Preview/GlmReader.cs)
  and [Md3Reader](../../Services/Preview/Md3Reader.cs). Sum stored vertices
  and triangles across all surfaces, including hidden surfaces and seam
  splits. Verify separate GLM levels, one MD3 topology across frames and one
  file size. Unknown or corrupt input retains known bytes and a reason for
  unavailable metrics. Test cancellation and existing read limits.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
`AssetStatistics` tests measure two GLM levels and a multi-frame MD3, byte sizes, invalid inputs, limits
and cancellation.

##### ASSET-20 Peer comparisons

- [x] **ASSET-20** Exclude every candidate identity before grouping by format,
  user-supplied role and metric scope. Default to highest detail. Report valid
  count, median (average middle pair), nearest-rank P90, P95 and maximum.
  Flag only values strictly above the chosen percentile (default P95).
  Default to insufficient data below 20 valid peers, with a configurable
  minimum. For peers 1–20 verify median 10.5, P90 18, P95 19, equality passing
  and 20 flagged. Test missing versus zero, unrelated roles, empty groups,
  partial scans and a candidate exceeding only one metric. Keep incomplete
  comparisons inconclusive and show their available measurements.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
Twenty distinct role-matched peers give median 10.5, P90 18 and P95 19. Tests distinguish
equality, a single exceeded metric, zero, missing values, levels, candidate exclusions and
incomplete coverage.

##### ASSET-21 Statistics export

- [x] **ASSET-21** Emit versioned JSON and UTF-8 CSV with row kinds for
  measurements, summaries, comparisons and issues. Include selection,
  identities, units, thresholds and completeness. Parse both exports back
  and compare values under two locales, including quoted paths, missing
  values and a partial scan. Keep ordering deterministic.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Reports.cs)
The version 1 export round-trips JSON and parses UTF-8 CSV under en-US and de-DE. Tests cover
quotes, non-ASCII names, reversed input ordering, missing selections, partial comparisons and
nullable thresholds.

#### First usable interfaces

##### ASSET-22 Statistics CLI

- [x] **ASSET-22** Extend [CommandLine](../../Services/CommandLine.cs) with
  `--stats <profile>`, repeated `--file` or `--glob`, optional `--candidate`
  for loose files, and text, JSON and CSV output. Document filter and
  threshold options in help. Verify list and equivalent glob produce the
  same measurements, invalid combinations fail and JSON stdout stays clean.

**Evidence.** [Statistics tests](../../JediEdit.Tests/AssetAuthoringTests.Statistics.cs)
compare repeated files with overlapping globs, parse the complete JSON output and CSV,
and check invalid options, help, duplicate labels and loose candidate thresholds.

##### ASSET-23 Statistics over MCP

- [x] **ASSET-23** Register a read-only `asset_statistics` [MCP tool](../mcp.md)
  for profile identities and filters only. Reject external paths. Page rows
  within existing response limits, compute summaries over all matches and
  distinguish more pages from incomplete scans. Test registration, two
  pages without gaps, a failed member and cancellation.

**Evidence.** [Statistics tests](../../JediEdit.Tests/AssetAuthoringTests.Statistics.cs)
verify read-only registration, whole-group counts across two pages, candidate exclusion,
invalid paths and IDs, a corrupt member and cancellation. A longer set of filenames
forces earlier page breaks under the 16,384-character limit.

##### ASSET-24 Statistics in the browser

- [x] **ASSET-24** Add **Asset statistics** for selected rows or all filter
  matches in the asset browser. Allow a loose candidate without installing
  it. Show sortable results, peer counts, thresholds and issues. Support
  source navigation, cancellation and JSON/CSV export. Use TestApp to check
  keyboard access, selection versus filtering, an empty result and a
  cancelled scan leaving no stale comparison.

All three interfaces must expose role, percentile, minimum sample count,
detail level and optional skin selection. Use the same defaults and units.
Keep file-level metrics separate from surface and package breakdowns.

**Evidence.** [Keyboard checks](../../JediEdit.Tests/KeyboardAccessTests.Assets.cs)
open the dialog, switch from selected to filtered files, navigate back to the source,
select multiple files and cancel after a candidate comparison.
[Statistics tests](../../JediEdit.Tests/AssetAuthoringTests.Statistics.cs) cover sorting,
package and level separation, empty filters and cancellation after a loose comparison.

#### Additional measurements

##### ASSET-25 Image and animation measurements

- [x] **ASSET-25** Reuse [image decoding](../../Services/GameImageDecoder.cs)
  and [GlaReader](../../Services/Preview/GlaReader.cs) for width, height,
  pixel count, frames and bones. Verify a 4 × 8 image reports 32 pixels,
  a known skeleton and clip report exact counts and truncated files keep
  their byte sizes.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
A 4 × 8 PNG yields 32 pixels and a two-frame, one-bone GLA yields exact counts. Truncated inputs
retain their file and compressed sizes.

##### ASSET-26 Audio measurements

- [x] **ASSET-26** Read duration in seconds, channels and sample rate in Hz
  without playback via AUDIO-14. Reuse [format checks](../../Services/AssetFormatCheck.cs)
  where applicable. Test mono PCM WAV and variable-rate stereo MP3 against
  known sample counts within one audio frame. Mark indeterminate durations
  unavailable. Verify truncated headers and bounded reads.

**Evidence.** `AssetAuthoringTests.SoundStatisticsReportDurationAndFormat` checks exact sample counts of a mono WAV
and a variable-rate stereo MP3, files without a usable header or audio, and a baseline with fractional seconds.
Durations count decoded samples, so a truncated file reports what can still be heard.

##### ASSET-27 Surface rankings

- [x] **ASSET-27** Rank surfaces by triangle count within each level, breaking
  ties by surface index. Report vertex and triangle reductions relative to
  highest detail. Verify 100 to 40 triangles gives 60% savings, increases
  remain negative, zero denominators are unavailable and single-level
  models have no invented savings.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
GLM levels rank equal triangle counts by surface index. Tests cover 60% savings, negative
savings, a zero baseline and a single MD3 level.

##### ASSET-28 Model package totals

- [x] **ASSET-28** For a model and selected skin, reuse [SkinResolver](../../Services/Preview/SkinResolver.cs)
  and profile material resolution to list model, skin and referenced texture
  bytes. Sum unique resolved files per package. Test two surfaces sharing a
  texture, a shadowed texture, a hidden surface and a missing shader image.
  List unresolved references and label partial totals. Exclude incomplete
  packages from package guidelines.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
A skin with two shared assignments and a hidden helmet counts the winning image once. An
unresolved shader map leaves a partial package outside the comparison baseline.

#### Baselines and automation

##### ASSET-29 Statistics baselines

- [x] **ASSET-29** Save a named, versioned JSON baseline containing game
  and release, selection, peer identities and measurements, units and
  threshold settings. Reload without rescanning. Compare compatible releases
  by virtual path and role, reporting added, removed and changed files and
  percentile deltas. Verify a round trip, a changed winner, unknown schema,
  incompatible units and refusal to silently replace an existing baseline.

**Evidence.** [Statistics tests](../../JediEdit.Tests/AssetAuthoringTests.Statistics.cs)
reload the JSON after moving the source, compare added and removed paths, a changed
winner and threshold deltas, and reject overwrite, wrong game, unknown schema and
incompatible units. This step supplies the service for the next two tasks.

##### ASSET-30 CI threshold checks

- [x] **ASSET-30** Add opt-in CLI `--fail-on-exceed` against a saved baseline.
  Return 0 for pass, 1 for an exceeded threshold and 2 for invalid input,
  incomplete measurements or insufficient peers, with errors taking priority.
  Test each exit and machine-readable reasons, including a mixed batch.
  Ordinary reporting remains advisory. Document a reproducible CI example.

##### ASSET-31 Shared baseline workflows

- [x] **ASSET-31** Expose save, reload and release comparison in the CLI and
  app. Let MCP return baseline data and accept bounded inline snapshots
  without server filesystem writes or external reads. Verify an app export
  produces identical deltas and flags through CLI and MCP. Reject oversized
  snapshots explicitly and show the active baseline name and release.

**Evidence for ASSET-30 and ASSET-31.** [Workflow tests](../../JediEdit.Tests/AssetAuthoringTests.Workflows.cs)
check advisory output, all three CI exits, a malformed image alongside an
exceedance, insufficient peers and reuse after moving the peer archive.
An app baseline produces matching release changes, deltas and flags in CLI
and MCP. Tests cover portable snapshot reuse and both MCP size limits.

#### Completion check

- [ ] **ASSET-17** Run the same mixed synthetic profile through all three
  interfaces. Compare every metric, surface ranking, package total, issue
  and candidate flag after collecting all pages. Verify unchanged input
  bytes and a passing and failing CI submission. Record the full suite,
  manual keyboard check and equivalent examples in the user guide, CLI and
  MCP docs. Update architecture notes and record remaining gaps here.

### ASSET-06 Files used by a map

- [x] [MapLink.FilesForMap](../../Models/Game/MapLink.cs) resolves the winning map,
  teams and classes and reports missing names using captured aliases.
- [x] Add **Show files used by this map** to the row menu of `.siege` files. Reuse the temporary list
  behind **Show related files**, which returns with **Esc**. Group the map, teams and classes and
  name what is missing.
- [x] [EDIT-10](editor-improvements.md#edit-10-combined-filters) uses this query in the grid.
  Reuse it in the row menu.
- [x] `CombinedFilterTests` covers a `.mbtc` and a `.team` map, `SubclassesForClass` blocks, a class found by its internal name,
  a missing team and class, two copies of a map with different teams, and an edit to `UseTeam`.

Excluded: a list of BSPs without a `.siege` file. The asset browser already finds those with the filter `.bsp`.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
Both team formats, a shadowed map, missing names and restoring a filtered selection are covered by the
map view test.

### ASSET-41 BSP entity lump reader

Parse the header and lump 0 of an RBSP v1 through a bounded stream.
For PK3 members, stream the remaining bytes to verify the entry CRC.
Check signature, version, offset, overflow and length before allocating,
with a 16 MiB cap. Return exact entity bytes and source identity. Test a
loose file, compressed member, empty lump, truncation, wrong version,
oversized range and cancellation. Share this with MAP-04.12 for export.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
[BspEntityReader](../../Services/BspEntityReader.cs) reads the [RBSP header](https://github.com/JACoders/OpenJK/blob/master/codemp/qcommon/qfiles.h#L331-L355) and exact lump
bytes. Tests cover both source types, bad ranges, invalid headers, empty entities,
cancellation and corruption after the entity lump.

### ASSET-07 Map entity picker

OpenJK reads `maps/<map>.ent` instead of the BSP's entities when that file exists.
Whether MBII does the same is open ([MAP-04.06](embeemap/04-game-data-integration.md#map-entity-and-weather-files)),
so the picker names the file its entries come from.

All 78 sampled BSPs are `RBSP` version 1 with the entities in lump 0. The largest lump was 291 KB.
In the sampled `.siege` files, only 19 of 64 target values match a `targetname`, and even stock maps
contain unmatched ones. An unmatched value is therefore not an error. In 53 of 78 maps,
several entities share a name.

- [x] Resolve `maps/<map>.ent` via `AssetResolver` using the siege basename.
  If absent, resolve the BSP and use ASSET-41. Parse pairs with `AssetReferences.Words`.
- [x] Add a `RefKind` for map targets and use it for `roundbegin_target`, `roundover_target`, objective
  `target` and HelpIcon `end0` to `end3`. Document it in the
  [template guide](../../Templates/formats/README.md). It must not add a **Go to** button or a reference search.
- [x] Offer each non-empty `targetname` once, ignoring case, with its classnames and count. Values with
  `|` separate several targets, so complete the part being typed.
- [x] Load in the background after the form is shown and cache by source and its stamp. Free text always
  works. Without a map, say so in the field's hint.
- [x] Test `.ent` precedence, a loose file against a PK3, the BSP fallback, shared names, a truncated BSP, a
  bad lump offset, a missing map, and a map change while loading. Opening the picker must not change bytes.

Excluded: warnings for unmatched targets, and an entity form, which
[MAP-04](embeemap/04-game-data-integration.md#map-entity-and-weather-files) covers.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
The form loads shared names and classes from the winning entity file, retains unmatched text and
preserves source bytes. Tests cover loose overrides, BSP fallback, missing and damaged lumps,
stale reads and completion inside a list.

### ASSET-08 Image view

Field previews and the texture loader already share the
[image decoder](../../Services/GameImageDecoder.cs). The inspector uses the same limits for current asset bytes.

- [x] Add an **Image** view to the [inspector](../../Views/AssetInspectorDialog.axaml) for TGA, PNG, JPG and
  BMP, shown first with **Hex** beside it. Decode the inspector's current bytes, so that a staged
  replacement is shown, in the background and within the decoder's limits.
- [x] Show width, height and whether the image has transparency. Offer **Fit** and **100%** and a checkerboard
  behind transparent areas.
- [x] If decoding fails, show the hex view and the reason. Export and replacement stay available.
- [x] Test each format, transparency, a staged replacement, a wrong extension, a truncated file, an image
  over the size limit, closing while decoding, and keyboard use.

Excluded: sound (ASSET-11), PCX, thumbnails in lists and image editing.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
Synthetic PNG, BMP, JPEG and TGA inputs cover alpha, limits, bad data and replacement bytes.
[KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.Assets.cs) switches views and zoom and
closes during background work under headless Avalonia.

### ASSET-09 Inspector page cache

[AssetInspector](../../Services/AssetInspector.cs) keeps a bounded window of inflated pages.

- [x] Keep the last 64 complete pages (256 KiB). While skipping forward to a page, keep the pages
  passed on the way, so that **Previous** near the end of a file needs no restart.
- [x] Check the source and replacement stamps for cached pages too. Clear the cache when text is
  staged, on a read error and on closing. Never cache a partly read page.
- [x] Test with a counter for opened streams: jump to the last page and go back several pages with one
  open. Also test a partial last page, cancellation during a skip, a changed source and new
  bytes after staging.

Excluded: caching files without compression, which can already seek.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
The compressed paging test checks stream counts, the partial final page, cancellation mid-skip, stamp
verification and staging.

### ASSET-10 Duplicate review

[AUD-09](platform-maintenance.md#aud-09-mcp-references-and-winners) added
`AssetMember.PriorityAgainst(other, out reason)` for path comparisons.
The asset browser and grid use the same reasons for path comparisons.

The [Duplicates tab](../../Views/DuplicatesPane.axaml) identifies the winning entry by full path, member and block. It also reports the definitions used by each renderer.

For two members with the same path in one archive, OpenJK finds the last one. JediEdit now does the same.

- [x] Let `DuplicateResolver` return the winner with its reason: mod folder over `base`, PK3 over loose file, later
  archive name, later opened loose file, later member in the same archive, or `dl_` archive.
  [ShaderResolver](../../Services/Preview/ShaderResolver.cs) supplies the reasons for materials.
- [x] Let the last member at one path win, in the grid, previews, links, effect and weapon scans and bundles.
  Editing such a member stays refused on save. Verified in
  `DuplicateDetectionTests.SeveralMembersAtOnePath_LastOneWins` (including the refused save of an edit to
  the winning copy), `AssetBrowserTests.LastMemberAtOnePathIsReadAndListedFirst`,
  `McpTests.BundleUsesLastDuplicateTextAndBinaryMembersInOneArchive`,
  `McpTests.EffectDependencyScanUsesLastDuplicateEffectInOneArchive` and
  `ItmEditorTests.WeaponItemsUseLastDuplicateItemFileInOneArchive`.
- [x] Show for each copy the archive path, entry number, game path, status and reason. Put the winner first
  and add **Go to winner**, which selects that exact entry.
- [x] In the asset browser, keep **Ambiguous** for these members and show the reason in the details.
- [x] Test two archives with the same file name in different folders, exact, case-only and slash-only duplicates in one
  archive, a loose file against `base` and the mod folder, `dl_` archives, `.shader` against `.mtr`, and the jump
  with a filter active.

Excluded: comparing more than two copies at once and changing the load order.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
Duplicate review tests cover member numbers and same-named archives, hidden winners, loose files,
download packages and renderer choices. Existing duplicate and renderer suites cover load order and save
refusal.

### Split-off asset work

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-41 | Done | S | — | Read BSP entities for pickers and exports. See [reader checks](#asset-41-bsp-entity-lump-reader). |
| ASSET-42 | Done | S | EDIT-13 | Specify and test a common record for literal asset references and scan coverage. |
| ASSET-43 | Done | M | ASSET-02 | Add bounded, grouped undo and redo for staged changes by source, separate from document undo. |
| ASSET-44 | Done | M | ASSET-12, ASSET-43 | Index literal .skin material tokens and group accepted edits in staged history. Test repeated paths, comments, *off, ambiguous winners and declined edits. Refresh from staged skins when available. |

### ASSET-44 Skin rename review

Extend the ASSET-12 review to literal skin material paths. Stage accepted changes together
and preserve every other token.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Skins.cs)
The review reads staged skin revisions. Tests verify distinct repeated tokens, declined
matches, comments, hidden mappings, external sources, stale and ambiguous copies, BOM
preservation, group undo and redo, and the history limit.

### ASSET-42 Literal asset occurrences

Extend [ReferenceIndex](../../Services/ReferenceIndex.cs) and the existing
resolver for explicit sound, image and model paths in template-backed fields.
Start with direct values and individually located list elements. A match
records physical source and member index, revision, decoded range, spelling,
kind, resolved game path, winner and ambiguous alternatives. Treat dynamic
names, unreadable files and unsupported formats as coverage gaps. No writes.

- [x] Test repeated tokens in one block, same basenames in different folders,
  two copies of a member, a winner change and a revision change before use.
- [x] Share these results with AUDIO-06 and ASSET-12. Only a current unambiguous
  range may be proposed for replacement. An empty result cannot establish safe deletion.

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
[ReferenceIndex.ScanLiterals](../../Services/ReferenceIndex.Literals.cs) supplies read-only occurrences
and coverage gaps for AUDIO-06 and ASSET-12. Tests check repeated effect sounds, animation frames, same
basenames, ambiguous members and stale proposals.

### ASSET-12 Rename review

Keep a rename staged in the browser. Apply accepted text edits only to loaded
documents of the same source in the first pass. Show other sources as review-only.
Use the original token's quoting and separators. Revalidate revision, spelling
and winner before applying a batch. Show unsaved text alongside the staged rename
in the existing save review. Reverting the rename must warn about remaining
text edits. Offer text batch undo separately. Test accepting one of two sound
references, declining the other and preserving an unrelated same-basename path.
ASSET-44 handles skins outside the editable document set.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Progress.cs)
The browser applies checked same-source occurrences after a batch preflight. Tests cover one
accepted sound, a declined match, another folder, external review, changed documents and
winners, combined save review, revert warnings and independent text undo.

### ASSET-43 Staged asset history

[AssetBrowserViewModel](../../ViewModels/AssetBrowserViewModel.cs) can stage
and revert individual rows or a source. Keep one history per source for add,
replace, copy, rename and delete. Capture exact before/after payloads and paths
with source revisions. One confirmed operation is one undo group.

- [x] Retain at most 32 groups and 64 MiB of unique history payloads per source.
  Evict oldest complete groups. Warn before a change too large to retain and
  offer cancellation. Never discard pending changes to meet a history limit.
- [x] Refuse stale or colliding restores. A branch drops redo. Discard or
  successful save resets only that source. Failed saves keep its history.
  Test grouped undo to clean, branching, limit eviction and two staged sources.
  Document text retains its own [undo](platform-maintenance.md#aud-18-undo-and-redo).

**Evidence.** See [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.cs).
History tests cover mixed operations, separate archives, budget and group eviction, cancellation, stale
restores, branches, failed and successful saves and source discard.

## Additional authoring work

These gaps come from sampled JA and mod files and the
[tool survey](../research/asset-tool-review.md). Extend the existing templates for FA
formats and give other grammars their own views over preserved source.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-45 | Done | M | ASSET-80 | Match SWGL player definition filenames and expose known fields without changing unfamiliar keys. |
| ASSET-46 | Done | M | — | Dispatch modeldata.cfg by exact filename and profile. Validate a lossless form before enabling writes. |
| ASSET-47 | Done | M | — | Open a synthetic .arena with two named maps. Verify lookup, a missing map and byte preservation. |
| ASSET-48 | Blocked | M | MV-70 | Preview .surf visibility with skin assignments. Report conflicting directives and preserve both sources. Reopen a hidden surface. Keep tag inspection separate. |
| ASSET-49 | Done | M | — | Edit named animation.cfg ranges, loop counts and rates. Verify a reverse clip, invalid range and unknown lines. |
| ASSET-50 | Done | M | ASSET-49 | Compare two clips by frame, timing and skeleton. Mark mismatched hierarchies and refuse to treat equal names as equal motion. |
| ASSET-51 | Done | M | — | Establish a reproducible .car and XSI build fixture and measure one GLM/GLA pose before automating builds. |
| ASSET-52 | Done | M | — | Edit ICARUS sources while preserving unfamiliar commands and unrelated .txt files. |
| ASSET-53 | Done | M | ASSET-02, ASSET-08, ASSET-43 | Start with PNG crop, resize and alpha adjustment from inspector preview. Limit decoded dimensions, preserve transparency and verify cancel, undo and reopen. |
| ASSET-54 | Done | M | ASSET-02 | Inspect one font metric table against its atlas. Report invalid bounds, missing localized glyphs and unknown loaders. |
| ASSET-55 | Done | S | ASSET-02 | Inventory cinematic codecs by profile and check bounded headers before offering replacement. |
| ASSET-56 | Done | M | ASSET-02 | Preview an explicit local build recipe for one compiled map. Record inputs, revisions and expected output. Reject stale results and preserve unknown binaries. |
| ASSET-59 | Done | M | ASSET-46, ASSET-80 | Edit MB2 holster.cfg and holster_<skin>.cfg blocks. Change one attachment offset and verify comments and unknown slots on reopen. |
| ASSET-60 | Done | S | ASSET-46 | Edit one value in an MB2 saberauth.cfg group. Report missing sabers and preserve every other line. |
| ASSET-61 | Done | S | ASSET-46 | Edit the sound folder or gender in sounds.cfg. Report a missing folder and leave unexpected layouts in Raw. AUDIO-10 owns voice slots and fallback. |
| ASSET-62 | Done | M | ASSET-47 | Edit the MB2 maps.info list. Link each name to its map, preserve ordering and report missing maps and repeated names. |
| ASSET-63 | Done | M | ASSET-47 | Edit bot declarations and resolve model and personality names. Test duplicate bot names, missing definitions and clean browsing. |
| ASSET-64 | Done | M | ASSET-49 | Edit verified animation event records. Preserve unknown fields and check a reverse range and an out-of-range event. |
| ASSET-65 | Proposed | S | ASSET-49 | Edit animsounds.cfg sound references if a supported game is shown to load them. Test repeated frames, missing cues and untouched unknown records. |
| ASSET-66 | Done | M | ASSET-50, MV-50 | Extract a clip into a new animation file. Check joint order, first and last poses and byte-identical inputs after reopen. |
| ASSET-67 | Blocked | M | ASSET-66, ASSET-64, ASSET-65 | Assemble compatible clips and remap event and sound frames. Reopen at the join and reject mismatched skeletons without output. |
| ASSET-68 | Done | M | — | Round-trip one ROFF camera motion independently of skeletal build tools. |
| ASSET-69 | Done | M | ASSET-52 | Run a user-selected ICARUS compiler on a temporary snapshot. Link errors to source spans and reject stale or missing output. |
| ASSET-70 | Done | M | ASSET-52 | Inspect supported .ibi records with bounded reads. Mark unsimulated camera, actor, sound and effect commands. Test truncated input without execution. |
| ASSET-71 | Done | M | ASSET-55, ASSET-43 | Stage a compatible cinematic replacement and reopen a short fixture. Preserve the original on unsupported input, cancel or undo. |
| ASSET-72 | Done | M | ASSET-71 | Transcode through an explicitly configured local tool. Test missing tool, interrupted conversion and profile validation before staging. |
| ASSET-73 | Done | M | ASSET-56, ASSET-43 | Stage a verified fresh map output after an explicit local build. Reject path escape, a nonzero exit and stale input. Reopen and compare the new member. |
| ASSET-74 | Done | M | ASSET-51, MV-50 | Run the verified .car/XSI toolchain on an isolated snapshot. Reject invalid geometry or a mismatched GLA and reopen a valid pair before offering output. |
| ASSET-75 | Done | S | ASSET-63 | Navigate from the selected bot to its winning personality in the existing .jkb form. Edit one value, return to the same bot and verify the link after reopen. Test missing and shadowed personalities. |
| ASSET-76 | Done | S | MV-01 | Inspect MD3 tags separately from visibility edits. Check axes and origins in two frames, including a missing tag. |
| ASSET-77 | Done | M | ASSET-73 | Extend verified output staging to navigation data. Reject a stale source map and reopen the selected result. |
| ASSET-78 | Done | M | ASSET-73, ASSET-69 | Stage verified script outputs from the configured compiler. A failed build must leave the previous staged member intact. |
| ASSET-79 | Done | M | ASSET-73 | Link module build outputs by exact profile and revision. Keep binaries opaque. Test an unknown module, architecture mismatch and byte-exact reopen. |
| ASSET-80 | Done | S | ASSET-46 | Match templates by filename prefix or suffix within a profile. Verify precedence in both discovery orders. |

### ASSET-76 MD3 tag inspection

Tag details resolve by name in each frame, including missing frames. The model tree selection leaves surface visibility unchanged.

Extend the model tree's tag marker with per-frame axes and origin values.
Keep this inspection independent of surface visibility.

PreviewMotionTests verified both frame origins and X axes and a missing tag in the model preview.

### ASSET-45 SWGL player definitions

Verified with PlayerDefinitionTests covering profile and path selection, missing targets, empty slots and mixed endings on reopen.

The [loader](../../Models/Game/KnownFormats.cs) already admits .cfg.
Use the ASSET-80 suffix match for `_def.cfg` under `ext_data/characters/`.
The SWGL single-player executable contains that path. All 1,433 sampled files
are flat `ui_*` keys with one value each. 41 keys appear in every file and
`ui_jump_level` in seven. Group them as identity, weapons, sabers, Force
levels and colors. Resolve `ui_npc_type`, `ui_npc_weapon`, `ui_weaponOne` to
`ui_weaponSix`, `ui_saber` and `ui_saber2`. Treat `empty` and `weapon_none`
as intentional. Test a missing target and a different profile. Edit one value
and compare comments, unknown keys and mixed line endings on reopen.

### ASSET-46 Configuration dispatch

Start with one verified modeldata.cfg shape. Use the existing template
`FileNames` list for exact basenames and limit the form to verified profiles.
Never classify by a substring in the document. Use the existing FA parser
for compatible blocks and preserve unrecognized syntax as raw text. Check both discovery orders, a different .cfg and a malformed
file. Each later dialect must pass a separate byte-preserving edit fixture.
Verified locally. ModelDataTests checks MB2 scalar fields, raw fallback, discovery order and an isolated quoted path edit.
A local MB2 sample of 26 modeldata files contained quoted values for all
five fields and additional keys including dismemberEffect. Preserve unknown
keys without suggesting removal or renaming. CLI checks on an out-of-range
quoted breath value reported JE3011 only for MB2, with no issues for JA or SWGL.

### ASSET-47 Arena maps

Register .arena in [KnownFormats](../../Models/Game/KnownFormats.cs), filters
and the format selector. Use anonymous FA blocks and the profile resolver to
link each map name to its BSP. Load loose and archived copies,
edit one field in the second block and verify the other block is identical.
Report unresolved or duplicate names without rewriting the list.
Verified locally. ArenaTests loads loose and PK3 declarations, checks BSP links and duplicate and missing names, and changes only the second block.
The local MB2 sample covered 34 declarations with integer frag limits.
Checking the archive alone reported 34 missing maps and no unknown keys.
The schema remains partial. Keep unknown fields and allow bot name lists.

### ASSET-49 Animation ranges

Share validation with [AnimationClip.Parse](../../Services/Preview/AnimationClip.cs).
Edit the four literal operands of named animation.cfg entries by token range.
Keep frame count positive and use a negative rate for reverse playback.
Preserve comments, positional entries and unsupported layouts as source.
Test zero rate, reverse playback, loop beyond clip length and a no-op edit.
After a valid edit compare the reopened clip with the preview. Event writers
and animation binary changes have separate IDs.
Verified locally. AnimationRangeTests exercises no-op, invalid and reversed ranges, retained comments and reopening through the preview parser.
The tests also cover history, comparison reverts, duplicate clip selection
and bounds from a sibling GLA header.

### ASSET-51 Skeletal build feasibility

**Go for ASSET-74 with a locally configured G2C CLI.** Built
[G2C 9fe0795aa5ea20768de954894bec0f4b83bef8a4](https://github.com/DennisHerrm/G2C-toolkit/tree/9fe0795aa5ea20768de954894bec0f4b83bef8a4)
(GPL v2, source checkout, dev build) on Windows x64 with CMake 3.30.5 and
MSVC 19.44.35224 in Release mode. The [reproduction steps](../../tools/README.md#two-bone-conversion-check)
use only the CLI target. No converter or output ships with the editor.
The unversioned Carcass executable remains unverified and was never run.

#### Two-bone reference

The [CAR recipe](../../tools/fixtures/two-bone/models/players/twobone/twobone.car)
uses scale 1, origin zero and no root motion. G2C retains model_root, so the
[dotXSI source](../../tools/fixtures/two-bone/models/players/twobone/test_turn.xsi)
uses that node as its first joint. The hand pivot is (1,0,0). G2C maps Y-up
(x,y,z) to Z-up (x,-z,y). A +90 degree turn about local Y becomes a +90
degree turn about local Z. The XSI filename supplies the clip name.
Each vertex has one influence of weight 1.

Two clean builds each generated twobone.glm (500 bytes), twobone.gla
(496 bytes) and animation.cfg from just the CAR and XSI. SHA-256 matched
between runs for all three outputs. The generated TEST_TURN clip starts
at frame zero with two frames at 20 Hz and no loop. Inspector measured
the following game-space positions before viewport transforms without
editing the converter output.

| Joint | Bind, expected and measured at 0 ms | Expected at 50 ms | Measured at 50 ms |
| --- | --- | --- | --- |
| model_root | (0,0,0) | (0,0,0) | (0,0,0) |
| hand | (2,0,0) | (1,1,0) | (0.9998274,0.9999999,0) |
| hand | (1,0,1) | (1,0,1) | (0.9999137,-0.0000000596,1) |

All six distances were below 0.001 game units. GlaReaderTests covers a
wrong skeleton reference, wrong joint on the rotation axis, stationary
motion and a 30 Hz clip. This trial establishes feasibility for this
fixture only. In-game playback and other converter versions remain untested.

### ASSET-52 Script source

Register .icarus in [KnownFormats](../../Models/Game/KnownFormats.cs).
For .txt restrict script diagnostics to files explicitly opened as ICARUS.
Use the Raw editor with location diagnostics for unbalanced delimiters. Keep
quoted strings and unknown opcodes intact. Check a malformed script, a plain
text file, a one-token edit and reopening a new archive. No script execution.
Verified locally. IcarusTests checks opt-in, diagnostic jumps, unbalanced source and a one-token PK3 edit with escaped quotes and unknown commands.
Recovery tests cover missing quotes across CR, LF and CRLF and escaped continuations.

### ASSET-53 Image editing

Inspector edits use integer crop and output dimensions with percentage opacity. Staging uses the existing asset history. AssetAuthoringTests checked preview, transparent pixels, staged reopen and undo. SavedPngReopensWithCropAlphaAndUntouchedNeighbors exercises discard, bounds, saving a fresh PK3, transparency and preservation of the original and an unknown member. Editing the parameters clears the previous preview. Live keyboard checks remain separate.

Start from the inspector's decoded PNG. Preview crop, resize and alpha
adjustments inside the decoder limits. Test transparent pixels, cancel,
staging, undo and reopening the output.

### ASSET-54 Font atlas inspection

Checked codemp qcommon/qfiles.h and rd-common/tr_font.cpp. The 7180-byte layout uses 256 glyphs, five shorts and tail padding. Inspector checks direct image atlases and Latin-1 slots. FontAtlasTests checked truncation, missing atlas, oversized glyph and absent localized slot. The synthetic 16 by 8 atlas fixture exercises direct and single-stage clampmap lookup, fractional bounds and non-finite coordinates. Animated and multi-stage layouts stay unsupported.

Start read-only with one verified .fontdat layout and a synthetic atlas.
Use bounded table reads and the existing asset resolver. Check metric bounds,
missing texture, absent localized glyph and truncated table. Record the
target loader and mark unverified layouts unsupported.

### ASSET-55 Cinematic compatibility

OpenJK codemp client/cl_cin.cpp checks RoQ marker 0x1084 and limits chunk payloads to 65536. CinematicTests checked recognized, truncated, malformed and unknown headers. Read the first 16 bytes of each archived cinematic in GameData and the selected game folder, including shadowed members. All 86 RoQ members used the 30 fps marker. The first chunk was either an 8-byte video info record or a 11776-byte stereo record. No playback test was performed. Header matching is evidence only.

| Profile | Container and codec evidence | Limits |
| --- | --- | --- |
| JA | 4 PK3s, 14 RoQ files, 13 stereo first | Reference chunk maximum 64 KiB |
| MB2 | 99 PK3s, 63 RoQ files, 1 stereo first | Unknown |
| SWGL | 254 PK3s, 9 RoQ files, all video info first | Unknown |

Build a per-profile evidence table for container, codec and known limits.
Use [AssetFormatCheck](../../Services/AssetFormatCheck.cs) for a bounded probe.
Distinguish unknown compatibility from a malformed header. Test a recognized
header, a truncated stream and an unknown codec. Keep export available.

### ASSET-56 Local build recipes

Set MapBuildTool locally to preview a single .map input and maps/*.bsp destination in the inspector. Settings retain the tool and up to 64 explicit additional game paths. Each input has a SHA-256 revision. MapBuildTests also cover changed binary dependencies, path collisions and read-only handling. MapBuildTests rejected changed input, missing output and unexpected paths. The preview never runs the tool. ASSET-73 runs the build with its declared dependencies and stages the result.

For a single BSP, preview the configured tool, snapshot of relative inputs,
revisions, expected output and destination. Keep tool paths in local settings.
Never take executable commands from an archive. Compare a fake result with
the manifest and reject an unexpected path, changed input or missing output.
Execution and publication belong to ASSET-73. Share manifest rules with MAP-06.

### ASSET-68 Camera motion interchange

OpenJK RoffSystem.h and RoffSystem.cpp use XYZ deltas, pitch/yaw/roll degrees and milliseconds per record. Support is limited to world-space, note-free v2 records. Inspector reports duration. No camera timeline UI.

Use a synthetic two-key path with translation and rotation. Record the axis,
angle and time conversion in the reader and writer. Reopen a fresh output,
compare both endpoints and duration, and reject a truncated record or
non-finite transform without touching the source.

RoffTests reopened a two-step output, compared both transforms and duration and rejected truncation and NaN.

### Format evidence

On 1 January 2027 the formats below were sampled from installed JA, MB2 and
SWGL archives, and the installed game modules were searched for the filenames
they contain. A name inside a module shows a likely loader, not its rules.
Files unpacked only at run time were not searched. Keep samples out of git.

| File | Samples | Modules naming it | Layout |
| --- | --- | --- | --- |
| `holster.cfg`, `holster_<skin>.cfg` | 588 | MB2 client | Anonymous brace blocks |
| `saberauth.cfg` | 181 | MB2 menu | Groups of seven lines, no braces |
| `sounds.cfg` | 1,421 | JA, MB2 and SWGL clients | Usually a sound folder, then `m` or `f` |
| `maps.info` | 1 | MB2 menu | One map name per line |
| `botfiles/bots.txt`, `scripts/*.bot` | 4 | `bots.txt` in all three | Anonymous brace blocks |
| `animevents.cfg` | 288 with variants | All three, `animevents_<skin>.cfg` only in MB2 | Records in two brace blocks |
| `animsounds.cfg` | 169 | None | Records in two brace blocks |
| `.ibi` | 2,935 read | Not searched | Binary records, version 1.57 |

The two sound configuration counts use a separate recount. For each install,
scan PK3s directly in `GameData` and its selected game folder (`base` for JA,
`MBII` for MB2, `SWGL` for SWGL). Match the full filename case-insensitively
at any depth inside each archive. Count every matching member, including
shadowed copies. Exclude loose files and skin variants. For layout counts,
trim each line and skip blank lines.

| Game | `sounds.cfg` read | Two lines ending in `m` or `f` | One line | More than two | `animsounds.cfg` |
| --- | ---: | ---: | ---: | ---: | ---: |
| JA | 44 | 44 | 0 | 0 | 0 |
| MB2 | 73 | 71 | 2 | 0 | 36 |
| SWGL | 1,304 | 1,295 | 6 | 3 | 133 |

### ASSET-80 Filename patterns

ModelDataTests passed all four cases including reversed discovery and invalid wildcard placement.

[TemplateService](../../Services/TemplateService.cs) accepts exact names and patterns. Allow one `*` at the start or end of the basename, such as
`*_def.cfg` or `holster_*.cfg`. Order matches by exact name, then longest
literal pattern, then generic extension. Equal-length patterns resolve by
pattern text, then format ID, both ordinal and case-insensitive. Reject other wildcard positions when
loading templates. Apply `Games` as exact names do today. Keep this order when
TPL-01 adds overlays. Whichever lands second extends the shared precedence tests.

- [x] Test both discovery orders, two overlapping patterns, a different
  profile, letter case and an unrelated .cfg. Existing formats must resolve unchanged.
- [x] Document the syntax in the [template guide](../../Templates/formats/README.md).

### ASSET-59 Holster configuration

Verified with HolsterTests for both filename forms, repeated custom slots, a single component edit, missing fields and RTF fallback.

Add an MB2 template for anonymous blocks with `holsterType`, `boneIndex`,
`posOffset` and `angOffset`. Offsets are quoted, comma-separated triples.
Two sampled blocks also use `quatOffset` with four values. Name grid rows by
`holsterType`. Offer sampled names as suggestions and accept others. Match
`holster.cfg` exactly and `holster_*.cfg` by pattern.

- [x] Edit one component of `posOffset` and verify that only that token changes.
  Test an unknown type, `HOLSTER_NONE`, a missing field, a repeated type and comments.
- [x] Keep a file that is not plain text, such as one saved as RTF, in Raw
  with a diagnostic. One such file exists in the sample.

### ASSET-60 Saber authorization

Edit a name or number by position. Missing saber names appear in the field list.

This is a positional format, so the FA template system does not fit. Each
group has a header, `all_sabers` or `sabers_<skin>`, followed by three pairs
of a saber name and a number on separate lines. `none` is a valid name. 179 of
the 180 files read follow this shape. The meaning of the three pairs and the
number is unconfirmed, so label them by position and do not enforce a range.

- [x] Edit one name or number by line range, following the ASSET-49 approach.
  Resolve names against the profile's sabers and list missing ones.
- [x] Test two groups, a repeated header, a file without a final newline and an
  incomplete group, which must stay editable only in Raw. Limit this to MB2.

SourceFieldTests changed a name and a number without disturbing mixed line endings. PositionalTests covered repeated headers and incomplete groups.

### ASSET-61 Sound configuration

OpenJK cg_players.c uses sound/chars and detects lowercase f, otherwise defaulting to male. Offer edits for sampled lowercase m/f pairs only, including MB2 and SWGL variants. Other layouts remain in Raw.

In the [recount](#format-evidence), 1,410 of 1,421
files had a sound folder on the first line and a gender letter on the second.
The game supplies the voice slot names. AUDIO-10 owns slots and fallback.

The JA editor matches sounds.cfg. MB2 and SWGL also accept variants with the sounds_ prefix.

- [x] Edit the folder or the gender by line range. Check that the folder exists
  under `sound/chars/` in the profile and report a missing one.
- [x] Confirm the folder root and accepted gender values before enforcing them.
- [x] Test both lines, a missing gender, an extra line, which stays in Raw, and
  mixed line endings. Verify the untouched line byte for byte.

SoundLineTests checked independent edits and profile-specific variants. PositionalTests checked missing folders, missing gender and extra lines.

### ASSET-50 Clip comparison

Use the secondary selector to pin a reference and compare another clip. Sampling is capped at 257 normalized times. GlaReaderTests checked identical clips and equal names with different motion. Reordered samples agree by name. Added, missing, duplicate and reparented joints suppress distances. Clear clip comparison releases the pinned rig.

Select two named clips from [AnimationClip](../../Services/Preview/AnimationClip.cs)
in the model preview, from one GLA or two. Show start, count, rate, duration
and loop side by side. Then compare joint names and parents.

- [x] For matching skeletons, sample both clips at the same normalized times
  and report the largest joint displacement with its joint and frame.
- [x] For different skeletons, list missing and reparented joints and withhold
  pose differences. Equal clip names never count as equal motion.
- [x] Test the same clip twice, equal names with different motion, different
  rates, a reverse clip, a one-frame clip and reordered joints. Write no files.

### ASSET-64 Animation events

Sound, footstep and effect records retain spacing. Unknown layouts and includes remain visible in Raw. PositionalTests reopened an effect on a reverse clip and checked an out-of-range offset. EventEditingTests exercise same-frame selection, rejected inline comment delimiters, unsupported layouts, MB2 variants and offsets against a loaded sibling animation.cfg. Unresolved clips show unchecked bounds.

Share parsing with [AnimationEvents](../../Services/Preview/AnimationEvents.cs),
which reads only `AEV_EFFECT` today. Records are a clip name, an event type, a
frame offset and type-specific operands, in `UPPEREVENTS` and `LOWEREVENTS`
blocks. Samples use `AEV_SOUNDCHAN`, `AEV_SOUND`, `AEV_FOOTSTEP`, `AEV_EFFECT`,
`AEV_AMBIENT` and `AEV_FIRE`, with varying operand counts. Some files start
with `include` and another model folder.

- [x] Edit the frame offset and known operands of one record by token range, as
  ASSET-49 does. Start with sound, footstep and effect records. Show other
  records without editing them.
- [x] Match `animevents.cfg` in every profile and `animevents_<skin>.cfg` only
  in MB2. Show an `include` and keep its target unchanged.
- [x] Test a reverse clip, an offset beyond the clip, two events on one frame,
  an unknown type, extra operands and a no-op edit. Compare the reopened effect
  records with the preview.

### ASSET-65 Animation sounds

Proposed because no checked JA, MB2 or SWGL module contains `animsounds.cfg`
or its `UPPERSOUNDS` block name. The sampled files may be leftovers that these
games ignore, with sounds taken from `animevents.cfg` instead. Editing them
could then have no effect.

- [ ] Use a synthetic `animsounds.cfg` for base JA, where the recount found
  no sample. Use a copy of a sampled file for MB2 and SWGL. In each game,
  choose a playable clip and a frame it reliably reaches.
- [ ] First verify that a distinctive cue plays through `animevents.cfg` on
  that clip and frame. Remove the control event, reload and confirm silence.
  Then trigger the same cue only through `animsounds.cfg` at full chance.
  Reload between trials and record the game build, model, clip and results.
  If the control fails or the cue persists without it, leave the result open.
- [ ] If a game plays the cue through `animsounds.cfg`, specify the six-value
  record (clip, frame, sound, first and last variant, chance) for that profile.
  Reject this task and remove it from ASSET-67 only if all three games pass
  the control checks and none plays the test cue.

### ASSET-62 Map information

Raw supports edits and line labels show resolution and repeats. BSP and arena buttons open the winning rows. Raw diagnostics use source offsets. MapListTests covers loose folder discovery and command-line loading at the exact game path.

MB2 reads `ext_data/mb2/maps.info`. The sample is a plain list with one map
basename per line, 316 names without repeats. Register .info for this exact
path in [KnownFormats](../../Models/Game/KnownFormats.cs) and use Raw with
line diagnostics. No brace parser is needed.

- [x] Link each line to its winning BSP and .arena declaration using the
  ASSET-47 lookup. Report missing maps and repeated names by line.
- [x] Add, remove and move one line. Verify all other lines, the line ending
  style and the final line byte for byte. Test a blank line and another .info file.

MapListTests checked both navigation targets, source offsets and insertion, removal and movement around a blank line. PositionalTests checked unrelated paths.

### ASSET-63 Bot declarations

BotTests checked both paths and clean browsing. The loose and archived tests select both declarations, verify duplicate names and unresolved personalities, then edit one color-coded name without altering comments or unknown keys. MB2-only fields are scoped by profile.

Use anonymous FA blocks for `botfiles/bots.txt` and `scripts/*.bot`. Sampled
keys are `name`, `model`, `color1`, `color2`, `saber1`, `saber2` and
`personality`, plus `siegeclass` and `siegeteam` in MB2. Register .bot and
give `bots.txt` a form by exact path. Other .txt files must stay formless.

- [x] Resolve `model`, both sabers and the .jkb personality through the profile.
  Accept a model with or without a skin, a leading slash in the path and `none`.
- [x] Test two bots with one name, a missing personality, a color code in a name,
  comments, an unknown key and clean browsing of both file types.

### ASSET-69 Script compilation

Raw compilation uses local IcarusCompiler and IcarusArguments with {input} and {output} placeholders. Line-number messages link to Raw. CompilerTests checked line numbers, cancellation, timeout, stale revisions, nonzero exits and missing or truncated output. An isolated Windows probe built IBIze from the OpenJK Amiga tools at b64a4446 with MSVC 14.44 Win32, NOT_USING_MODULES and /wd4430. The runner compiled a single print statement with the default input argument, returned exit code zero and validated a 31-byte IBI 1.57 output. No compiler or output is bundled. SettingsDialogViewModel retains the path and separate argument lines.

Keep the compiler path and arguments in local settings. Never read them from a
profile or an archive. Copy the current script text to a private temporary
folder, run without a shell and bound the run time and captured output.

- [x] Accept output only after exit code 0, a fresh .ibi and a valid header
  (see ASSET-70). Recheck the script revision and discard stale results.
- [x] Link messages with a line number to Raw. Show others as plain text.
- [x] Test with a fake compiler. Cover a nonzero exit, a timeout, cancellation,
  missing and truncated output and an edit during the run. Record a run with a
  real compiler separately. ASSET-78 owns staging.

### ASSET-70 Compiled script inspection

Inspector validates version 1.57, reports numeric IDs, offsets and member previews. Command names remain unverified.

All 2,935 files read use version 1.57. 2,933 start with `IBI` and a zero byte
and split exactly into little-endian records. The header is four bytes and a
32-bit float. Each block has a 32-bit ID, a 32-bit member count and one flag
byte. Each member has a 32-bit ID, a 32-bit size and that many bytes. The other
two files have a space instead of the zero byte and fail this layout.

- [x] Read blocks as a list with offsets, IDs and bounded values. Cap file size,
  block count and member count, and check every size before allocating.
- [x] Name a block only after confirming its ID. Show the rest as numbers and
  mark camera, actor, sound and effect commands as not simulated.
- [x] Test a valid file, another version, a truncated member, an oversized
  length, a negative count and the malformed header. Never execute a record.

IbiTests checked the supported version, malformed header, alternate version, negative counts, truncation and oversized members.

### ASSET-66 Clip extraction

Verified with GlaReaderTests covering a partial range, reverse playback, joint order, endpoints and no overwrite.

Extract one clip and verify joint order, endpoints and unchanged inputs after reopening.

### ASSET-71 Cinematic replacement

Verified with CinematicTests for profile gating, truncated payloads, cancellation, undo, redo and byte comparison after archive reopen.

Stage a compatible cinematic and verify cancellation, undo and archive reopen.

### ASSET-73 Map build staging

Verified with MapBuildTests using an injected compiler for nonzero exits, modified temporary dependencies, invalid lump bounds, source and dependency changes before save and exact archive reopen, plus revision and path checks. A real compiler was not exercised.

Run a configured local map build and stage a verified fresh BSP.

### ASSET-74 Skeletal build staging

The asset browser runs an explicitly configured G2C CLI against a private
copy of a CAR recipe and the dotXSI files it references in the same PK3.
It requests a new skeleton with caching disabled and only GLM and GLA
output. The editor reopens both files, validates mesh levels, the skeleton
identity and bone count, and decodes every animation frame. It stages the
pair in one undo step. Save checks the SHA-256 revisions of all inputs and
both outputs before publishing the verified archive.

SkeletalBuildTests ran the [ASSET-51](#asset-51-skeletal-build-feasibility)
fixture through the source-built Windows x64 G2C CLI at 9fe0795aa5ea20768de954894bec0f4b83bef8a4.
The original archive stayed byte-identical. Both staged files matched the
reopened archive and the six pose measurements passed at 0 and 50 ms using
the fixture timing reference. Injected runs cover unsafe recipes, failed or
canceled builds, stale inputs, corrupt geometry, mismatched animation and
incomplete pairs. Other platforms and in-game playback remain unverified.

### ASSET-75 Bot personality navigation

BotTests verifies that a missing personality has no link, the winning copy opens
for editing and the shadowed copy stays untouched. The return link restores
the second declaration and the edited personality resolves again on reopen.

### ASSET-72 Cinematic transcoding

Verified with CinematicTests covering a missing executable, interrupted conversion, unsupported SWGL header and exact saved copy using a simulated FFmpeg runner. No FFmpeg executable was available for playback checks.

Transcode through a configured local tool and validate the result before staging.

### ASSET-77 Navigation output staging

Verified with NavigationOutputTests for game checksum compatibility, a stale BSP at import and save, and byte-exact NAV reopen.

Stage navigation data against the current map revision.

### ASSET-78 Script output staging

Verified with IcarusTests and CompilerTests covering compiler failures, previous output retention, stale input checks and byte-exact IBI reopen with a simulated compiler.

Stage verified compiler outputs and preserve previous edits on failure.

### ASSET-79 Module output linking

ModuleBuildTests verified that unknown names, mismatched architectures, wrong
profiles and stale source or output hashes fail before staging. Synthetic PE
and ELF headers exercise the platform checks. A linked DLL reopened byte for
byte from a new archive, with the original archive unchanged. The local JSON
record binds the build to its profile ID, game, module path and both SHA-256
revisions. No module is loaded or executed.
