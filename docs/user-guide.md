# JediEdit user guide

JediEdit edits Jedi Academy and Movie Battles II text game files. It can open
loose files and files inside `.pk3` archives, show a template-driven form when a
format has a template, and save changes without rewriting untouched text.

Press **F1** for keyboard shortcuts. See [Accessibility](accessibility.md) for using
JediEdit without a mouse and making it easier to read.

## 3D preview

Open the **Preview** tab beside **Raw** to inspect an MD3 or GLM without launching
the game. For effects and materials it plays [the selected one](#effects) instead. Select
**Browse models** there to look at a model. Search loaded models by part of their path, use the dropdown arrow (**Alt+Down** or **F4**)
to browse, or type a relative path such as `models/weapons2/saber/saber_w.md3`.
You can also use **Open File(s)…** with the **Models and skins** filter. Loose
models appear in the picker by filename and have no editable text row.

In a short window the skin, pose, playback and overlay controls wait behind **Options**,
so that the model keeps most of the room. A taller window shows them all the time.

Choose **Capture** beside **Reset camera** to save a transparent PNG or copy
the current model image. The image uses the viewport's physical pixel size.
Pause playback first for a specific pose. Enable **Include visible markers and
labels** to keep tag and muzzle annotations. The controls stay out of the image.
Saving asks before replacing an existing PNG.

In all three previews, choose **Capture** → **Freeze or replace reference**.
The left side shows the captured frame. The right side shows live edits at
the held time. Drag the divider or focus it and use the arrow keys. Camera
movement, seed changes and playback controls, including model queues and
splits, are locked during comparison. Clearing the reference restores the
previous play state. If an edit shortens the preview past the held time,
playing previews restart and paused previews stay at the new end. If you reset the
camera or shrink the preview, a message flags a changed view. Capture again
to match it or choose **Clear reference** to resume. Switching profiles
discards the reference.

The Preview tab follows the selected row, including unsaved form and raw edits.
Browsing leaves the model, skins, shaders and referring text untouched. A missing
or malformed model clears the previous mesh.

| File | Fields used for preview |
| --- | --- |
| MBCH | In `ClassInfo`, `model pilot` opens `models/players/pilot/model.glm`. An explicit MD3 or GLM path also works. `skin red` looks for `model_red.skin` then `red.skin` beside the mesh. Separate skin parts with `\|`. |
| MBTC | **Appearance** lists class and subclass slots. The winning class supplies the model, skin and explicit sabers. The report looks for `uiglobal`, then `uishader`. With neither specified it tries `icon_<skin>` and `mb2_icon_<skin>` beside the player. Missing names stay visible. |
| SAB | The selected hilt's `saberModel` and optional `customSkin`. |
| WPN | The selected block's explicit `weaponModel` path. Inherited base weapon models are not looked up. |
| VEH | The vehicle's `model` selects its player model folder. |

When a class offers multiple appearances, use **Appearance** to switch between
the primary pair and numbered `model_1` / `skin_1` through `model_20` / `skin_20`.
A skin alone uses the primary model. A model alone uses **Automatic**.
Changing the picker never changes the class. Without a mapped reference, the
viewer follows the first direct MD3 or GLM value in the block. Whole-file rows
also search nested fields such as `WeaponInfo`.

**Skin** controls which materials appear on the model. **Automatic** tries
`<model>_default.skin` and then `<model>.skin` beside the mesh. For example,
open `models/players/kyle/model.glm` and compare `model_default.skin` with
`model_red.skin`. The dropdown lists loaded skins from the same directory
first. Loose models and skins under a recognized game folder appear with
their game paths. Other loose files appear by filename.
**Embedded materials** skips the skin entirely. Selecting a different model
manually resets the choice to **Automatic**. Returning to the referenced path
restores its specified skin.

Turn on **Watch player assets** to reload changes to models, skins, animations,
textures or profile archives after 300 ms of quiet. This includes moving
a folder into or out of a watched directory. Returning to Preview checks for
changes made while the tab was closed. If you have pending edits or the new
model loses assets such as textures or hand bolts, choose **Reload preview**
to accept the new preview while keeping your edits, or **Keep current pose**
to dismiss the change. An unreadable model leaves the previous preview in
place. Turning watching off restores the profile’s asset list for subsequent
model loads. Skin checks, surface details and renderer changes keep using the
displayed model’s asset index until you replace the model. Switching profiles
also turns watching off.

Skin entries marked `*off` hide the corresponding surface. An explicit
`hair_off,material` mapping can enable a disabled `hair_off` surface
unless an ancestor suppresses it. Other mappings
override the embedded shader. JediEdit uses the winning shader definition
from the profile, including unsaved edits when you return to the Preview tab.
If no supported stages are available it tries the name as a texture path.
Missing images appear as a magenta and black checkerboard. The warning
below the model identifies the affected material and path.

Check **Animate materials** to play animated images, scrolling textures
and colour or opacity waves. Uncheck it to pause. The pose stays fixed.
Diffuse lighting and glow are approximations. Unsupported inputs such
as `alphaGen lightingSpecular` appear in the warnings.

**Inspect model** opens a searchable tree of surfaces and attachment points.
GLMs with a loaded skeleton also show bones. A number identifies each part
even when names repeat. Select a surface for its posed bounding box, vertex
and triangle counts and material reference. GLM details also list the parent,
hidden state and bone palette. A cyan ring follows the selected bone or tag.

**Ctrl+click** a triangle to select its surface. The same details appear
when you use the tree, including the skin mapping, shader and winning image
paths. Toggle one surface, hide or isolate a branch, or change all default-off
surfaces. **Reset all** returns to the current skin. These choices persist
across detail levels, including levels that omit the selected triangles.

Turn on **Wireframe**, **Normals** or **Tag triangles** to inspect the pose.
**Indices** labels the selected surface with up to 256 vertex and 256
triangle numbers, starting at zero. The overlay draws up to 60,000 triangles.
Select a bolt to see its red X, green Y and blue Z axes. **Measurements**
shows the game origin, body dimensions and height ruler. The floor stays
at game Z = 0 until you check **Snap floor** to follow the lowest visible
body vertex. Equipment and blades are excluded.

**Rendering and camera** lets you set the background and a 10°–90° lens.
**Reset camera** restores 45°. Compare soft or sharp glow, switch it off,
or view the raw emission mask. Fullbright compensation dims the emitting
stage before composition. Inspect alpha blending, nearest filtering or
picmip 0–3, where each level halves the texture dimensions. **Reload
textures** refreshes current images and preserves the pose. Uncheck
**White textures** and **Two-sided** to restore stage colours and culling.

Under **Mesh checks and UV atlas**, enable **Bone weights** and select a
surface to list influences or a bone to highlight vertices. Positive
weights at the threshold are included. For a selected bone, **Heat map**
replaces the dots with a continuous blue (0) to yellow (1) scale on the
mesh. The colours stay with the vertices as you scrub. Clear **Heat map**
or select a different kind of part to restore the materials. **Check edges** flags open,
reversed and non-manifold edges. Separate clothing, intended openings
and coincident parts can produce misleading results.

Ctrl+click a triangle to match its numbered corners to the UVs on the
winning image. On a shader row, open a model and choose **Apply edited
shader to selection** for each surface to test. **Clear overrides**
restores the original mappings. **Inspect player package** compares
embedded and effective skins, checks images, portraits, GLA and hand
bolts, and flags possible alternatives by name. These checks are read-only.
Switching renderers keeps the last report. Run the check again to update it
for the new renderer.

In **Appearance and animation**, choose head, torso and lower skins, then
**Apply parts**. Earlier parts win duplicate surface names. Choosing another
variant restores that variant's skin even if it uses the same mesh. **Validate current**
checks the active selection and **Validate folder** also checks the loaded
loose and archived skins directly in the model folder. **Reset appearance** restores the referenced skin
and clears visibility overrides. Recent models are listed by path in this
profile for the current session.

**GLM** starts at the highest-detail mesh (LOD 0). Try
`models/players/kyle/model.glm`. The summary includes bone and bolt counts
and the referenced GLA path. Characters open on the first pose of that
animation. The raw timeline covers the entire GLA, so you may see jumps between
unrelated moves. If the animation is missing, damaged or incompatible, the
viewer shows the bind pose and a warning. Hidden surfaces and attachment
bolts are excluded from drawing.

Use **Detail level** to switch meshes while keeping the pose, camera and
skin. Single-level models have no other choice. **Validate model** checks every
level and every frame of the linked GLA without using the graphics card.
Copy the status text for the failing member, field and byte position.
If a level fails to load, the last working mesh stays on screen.
GLM image capture requires a valid linked animation, even when the viewer
can show a fallback bind pose.

For exact poses, clear **Interpolate**. Fractional times then show the
preceding frame in playback order, including reversed clips. **Force wrap**
repeats the whole sequence and lets **Previous** and **Next** cross either
end. Choose 15, 20 or 40 FPS, or **Authored FPS** to restore the clip rate.
These settings leave the material clock alone.

Enter a profile-relative animation path and choose **Use GLA** before
opening a GLM or while it is displayed. The viewer checks the bone count
and frames, compares names and parents when the original skeleton is
available, and reads `animation.cfg` beside the replacement. A failed
change keeps the displayed pose. **Restore GLA** uses the model's file.
For a second animation, select its start bone in the tree, choose the
secondary clip and press **Split at selected bone**. Both clips play at
their authored rates under the same play and pause controls. **Clear split**
returns the whole skeleton to the primary clip.

Open **Primary sequence** or **Secondary sequence**, choose a clip and
press **Add** for each entry. Sort by name or start frame, remove a selected
entry or clear the queue. **Lock to queue** uses the list in order and
**Repeat** loops the whole list. The secondary queue needs an active split.
Unlock to return to single-clip playback.

Choose a secondary animation and **Extract GLA** to write a file in playback order. Choosing an existing file asks before replacing it. The first frame becomes frame zero. The file contains the skeleton and compressed poses. Timing and loops stay in the source configuration.

**Play animation effects** reads `animevents.cfg` beside the active GLA.
An `AEV_EFFECT` starts at the bolt's position when playback reaches its
frame. With a split, lower events use the primary clip and upper events
use the secondary clip. Both follow the primary clip without a split.
Pausing holds the effects. Stepping or seeking clears them without
triggering events. Pressing **Play** at the end of a clip or queue restarts
it and triggers first-frame effects once. Missing effects, invalid records and unusable bolts
appear in the model warnings.

**Play animation sounds** is off at first and appears when the file has `AEV_SOUND` or `AEV_SOUNDCHAN` records for
this model. The line below it names the last sound that playback reached, also while sounds are off. A record with a
range or a chance picks the same sound for the same playback. Up to 16 sounds overlap, each up to 30 seconds long.
Pausing, seeking, hiding the preview or changing the model or profile silences them. Clips that run backwards mark
their sounds without playing them. Footsteps and names that start with `*` depend on the surface and the player
model, so they stay silent. The volume is the one of the other sound players.

**Weapons and hilts** — Open a character first. In **Equipment**, search for
a weapon or hilt model or enter its MD3 or GLM game path. The viewer attaches
one item to the right hand by default. Check **Left hand** to switch sides.
Scrub or play an animation to inspect the grip. Changing hands keeps the
current frame. **Detach** removes the item. To inspect a weapon by itself,
open it in the main model picker.

The viewer starts with the item's original origin, first pose and automatic
skin. It looks for hand bolts such as `*r_hand` and
`*l_hand` or MD3 tags such as `tag_weapon` and `tag_weapon2`. If the selected
hand or equipment is unavailable, a warning appears and the character stays
visible. These controls change only the preview.

Use **Attachments and colour** for additional items. Select the body or
an existing item, choose a hand, hips, back, torso or a named tag, bolt or
bone, and select **Add child**. Each entry identifies its parent. **Replace
item** keeps the mount and **Detach branch** removes descendants too.
The preview supports 32 items and eight attachment levels. The RGBA sliders
change entity-based shader stages for the selected instance. White is the
default. **Bypass model shaders** shows the shaded mesh for all instances.

Select an item to set its skin, choose a clip or enter a local frame.
**Play item** advances that item even when the character is paused. A
paused item still follows its parent. To equip a defined saber, choose a
mount and a `.sab` entry, then **Equip saber on selected mount**. Reselect
the body before equipping the other hand. Adjust ignition, length as a
percentage of each blade's original length, colour preset or RGB on each
hilt. **Reset blades** restores the definition.

Each lit blade can trigger `saber/saber_cut.efx` where it crosses the floor.
Select each equipped saber to toggle **Floor contacts for this saber** or
enter another effect path and Tab out of the field. The floor follows the
same **Snap floor** setting as **Measurements**. Resting on it does not
repeat the burst. **Reset blades** also restores the default contact effect.

**Saber blades** — Select a `.sab` entry and open **Preview** to see its hilt
and up to eight blades. The viewer reads `numBlades`, `saberColor`,
`saberLength` and `saberRadius`. Numbered fields such as `saberLength2`
override the base settings. Preview defaults are one blue blade, length 32
and radius 3 in game units. Random colours use a fixed preview colour.
A zero length or radius hides that blade. Missing blade attachments produce
a warning and leave the other blades visible. Opening a model by path or
attaching it as equipment supplies no saber settings and shows the hilt alone.

**Test effects** — With a non-vehicle model open, enable **Test effects** and
choose an effect from the profile. **Replay** repeats the test from the start
with the same seed. The camera, model pose and document stay as they are.

- **Weapon shot** accepts a muzzle flash, a projectile trail or both. The
  viewer follows the weapon in the selected hand, or the main model when
  nothing is attached. It looks for `tag_flash` or `tag_muzzle` on MD3 and
  `*flash` or `*muzzle` on GLM, including names ending in `1`. The trail
  travels straight out along the current muzzle axis over its lifetime.
- **Saber clash** uses the hilt and blades of a selected `.sab` entry.
  Choose the clash effect and a blade number. The test impact is three
  quarters of the way from that blade's base to its tip.

These tests use a simulated shot or contact point. They do not simulate
gameplay collisions, projectile speed or dynamic lighting on the model.
If a tag, blade or effect is unavailable, the model stays visible with a warning.

For a separate **Effect on a bolt or tag**, select the mount in the tree,
choose an effect and press **Mount on selected bolt or tag**. Replay a burst
or enable **Continuous** for repeated emission. With **Follow emitter** off,
particles keep their birth transform as the mount moves. Detaching the effect
leaves the weapon test available.
Use **Animate materials** to play the weapon's material alongside the shot.

**Vehicles** — Select a `.veh` row and open **Preview**. JediEdit follows the
block's `model` field and starts in **Flight**. A GLM opened directly also
gets vehicle controls if it contains an `*exhaust1` bolt. Choose **Rest** for
the idle pose, **Bind pose** for the unanimated mesh, or **GLA frame** to
step through individual frames. The status shows the sampled sequence and
zero-based frame. Missing animation data falls back to the bind pose.

- **Tags** labels attachment points, including ones behind the visible mesh.
- **Muzzle rays** draws yellow arrows along the model's firing axes before
  aim correction. They include unused muzzles. A numbered `*flash` substitutes
  for a missing `*muzzle` with the same number.
- **Damage regions** colors visible surfaces by the fighter hit detection
  rules. Hover a legend item to see surface names. Gray surfaces have no
  matching direct-hit region. Clear this option to see the vehicle's materials.
  Collision damage follows separate rules.

For the MOO B-wing, compare **Rest** (frame 14), **GLA frame** 7 and
**Flight** (frame 1). The wings move while their damage regions stay attached
to the same named meshes. Each pose is fitted to the viewport independently.

**Editing a vehicle model**

1. Select a vehicle, open **Preview**, choose the pose you want to work in and
   click **Edit model**. This opens a private copy of the displayed GLM.
   The original model and the vehicle text remain unchanged.
2. Under **Tags**, choose a tag. A cyan ring marks the origin. Enter relative
   offsets in model units (X forward, Y left, Z up) and rotations in degrees.
   **Apply transform** rotates around the origin and moves it. Positive yaw
   turns left and positive pitch points up. **Point straight forward** aligns
   the selected tag with the vehicle's nose without moving the origin. For
   `mini_arc`, repeat for each of the four muzzles in **Flight**.
3. Under **Damage regions**, select the original surface and inspect the
   white highlight. Choose a region, check the proposed name and click
   **Apply region**. Disable the highlight to check the assigned color.
   For example, assigning the trifighter's `wingl` to **Left** renames it
   to `l_wing1_wingl`. Decide separately how to treat the top wing.
   **Unmapped** removes direct-hit classification. Renaming can affect
   external skins, scripts and destruction effects. These references are
   not updated automatically.
4. **Undo** reverses one applied operation. **Save new PK3** writes the
   applied changes to a new file. For an archived GLM, the export copies the
   full archive that supplied the model and replaces that GLM. For a loose GLM,
   confirm its relative path under `models/` in the new archive. Unsaved
   text edits are separate. Reopen the exported PK3 to inspect the result
   and check which copy wins before testing in-game.

Edits change the shared model across animations. A tag aligned in one pose
can point elsewhere in another. The editor leaves the GLA unchanged.

**Named animations** appear when a character's GLA has a neighbouring
`animation.cfg` with valid clips. Type part of a name such as `run` or press
**Alt+Down** to browse all clips. Select one to pause on its first pose.
The details show zero-based GLA indices and the signed rate. Negative rates
play backwards. The slider counts from 1 in playback order. **Loop** starts
at the clip's default setting. Some clips play an introduction once and
repeat only the last few frames. Choose **Raw frames** to browse the whole
GLA again. Missing or unusable clip data leaves raw playback available.

To edit `animation.cfg`, select a named clip in **Raw**. The number beside
each name distinguishes repeated entries. Enter start frame, frame count,
loop frames and frames per second, then choose **Apply value**. A negative
rate plays backward. The editor checks the frame range against a single
readable GLA header in the same folder. If it cannot determine the bounds,
it reports that after applying the edit. Preview skips out-of-range clips.

**Raw MD3 and non-vehicle GLM playback** starts paused on frame 1. For a model with multiple frames, press
**Play** to see the poses blend at 10 frames per second at **1×**. Use the
speed menu to slow down or speed up the preview. **Loop** blends the last
pose back into the first. Clear it to stop on the last pose.

Drag the frame slider to pause between poses. **Previous** and **Next** step
to whole frames. **First** and **Last** jump to the ends. Switching models
resets playback. **Animate materials** runs independently, so you can inspect
a moving shader on a paused pose. On MD3 models, **Tags** shows attachment names and forward
directions, including on models that contain only tags.

Each MD3 surface above 999 vertices or 1,999 triangles gets a compatibility
warning. The game can reject these models even when JediEdit displays them.

Models, materials and effects share the camera controls below.

| Action | Mouse | Keyboard with viewport focused |
|---|---|---|
| Orbit | Left drag | Arrow keys |
| Pan | Right drag | Shift + arrows |
| Zoom | Wheel | + or − |
| Reset | Reset camera | Home |

The material preview starts paused. **Play** advances the preview. **Rotate shape**
turns it once every eight seconds at 1×. Choose a speed from 0.25× to 4×. Drag the timeline to
pause at a specific time. **Restart** plays from zero. Turn off **Loop** to
stop at the end. Playback waits while the preview is hidden or its window is minimized.

**Game renderer** selects Classic, Rend2 or Vulkan for the current preview.
Switching preserves the camera and leaves game settings and files untouched.
Previews start on Classic. Rend2 previews
use definitions from `.mtr` files where the game would, see
[Rend2 materials](#rend2-materials), and light them with an adjustable light.
Classic and Vulkan share the same approximate shader rendering.

**Backend** shows the actual graphics API, driver version and viewport size
in pixels. Selecting Vulkan as the game target still uses the OpenGL backend.
If OpenGL is unavailable, close the preview and continue editing.

## First run and profiles

A profile is a named unit of work for one game install or mod folder. It remembers
its game kind (Jedi Academy base, MB2, or SWGL), its game directory, and the
pk3 and loose files you opened.

- On first launch, open or create a profile from the ribbon (**New Profile…**, or
  any of the **Open** buttons prompt for one). The empty file list offers the same first steps.
- Manage profiles in **Settings… → Profiles**: add, edit, make active, or remove.
- Switching profiles while files have unsaved edits asks for confirmation before
  discarding them.
- The last active profile is re-opened automatically on startup (disable
  **Re-open the last used profile on startup** in **Settings… → Defaults** to
  start with no profile). If the saved selection is missing, the most recently
  used profile is restored instead.

Activating a profile reopens its saved files. To see more choices in asset fields,
set **Game folder** and turn on **Suggest assets from the game folder** in the
profile dialog. This option is off by default. JediEdit scans PK3 names and
loose asset paths in that folder, `base` and mod folders in the background.
It can suggest player models, skins, other models, images, sounds, effects and maps.

Choices marked **not opened in this profile** come from the scan. Selecting one
inserts just the name. You can also type your own value. Suggestions do not open
files or change previews, missing asset checks or which duplicate wins.
After adding or removing files, choose **Profile tools → Refresh game folder
suggestions**. The status bar reports the number of names found and unreadable
files or folders skipped.

## Opening files

Use the ribbon buttons:

- **Open pk3(s)…** — add one or more `.pk3` archives. Every recognized text entry
  becomes an editable row, and every compiled map (`.bsp`) becomes a read-only
  row for browsing; all archive entries also feed the asset index for
  autocomplete.
- **Open File(s)…** — add loose files. Choose the all-files filter for other
  formats. Files without rows are available under **Assets…**.
- **Open Folder…** — add the recognized text files and compiled maps (`.bsp`) in
  the chosen folder. If subfolders also contain recognized files, JediEdit shows
  both counts. Choose **This folder only**, **Include subfolders** or **Cancel**.
  The scan skips inaccessible folders and links and reports how many it skipped.

The status bar shows progress while opening loose files. Choose **Cancel** during
the scan or while reading to leave the profile unchanged. The profile remembers
the individual files. It does not rescan the folder on startup.

New files from a folder load in full-path order. Most loose files use only the
file name for duplicate matching, even across unrelated folders. For example,
if you open a folder containing both `a/hero.txt` and `z/hero.txt` for the first
time, the later file `z/hero.txt` wins.

Opening the same path again refreshes it from disk. For a pk3, this includes
new, changed, and removed entries. If any files being refreshed have unsaved
edits, JediEdit asks before discarding them. Declining cancels the entire open
operation. Edits in other sources stay in memory.

Profiles remember each path once. Reopening a loose file keeps its original
load order, so it cannot take priority over a later copy in another folder.

Selecting another row never prompts and never discards pending edits.

Recognized text extensions: `.mbch`, `.mbtc`, `.npc`, `.veh`, `.sab`, `.jkb`,
`.scl`, `.team`, `.siege`, `.wpn`, `.itm`, `.vwp`, `.efx`, `.shader`, `.mtr`, `.dat`,
`.ent`, `.cfg`, `.txt`.

Compiled maps are listed too: every `.bsp` in a loaded pk3 or opened loose file
appears as a read-only `.bsp` row, labeled winner or shadowed like any other
file. Its bytes are not loaded or edited, and it is not reported as an error;
saving copies it unchanged. Use **Assets…** to export, replace or inspect the
original bytes, or choose **Open in editor** there to select its row.

A damaged text member or one that exceeds the file or archive limit in
**Settings… → Defaults** does not stop the rest of the archive from loading. It appears as a **Not loaded**
row (diagnostic JE5014) with the reason, keeps winning over copies in other archives
exactly as the game would use it, and cannot be edited until you repair the source and
reload. Saving other files still copies it unchanged; a damaged member that cannot be
copied refuses the save instead. The load message, the Assets browser and MCP search
all list these failures. Its contents are unknown, so it is never listed as identical to
another file, and a comparison says that its text is not loaded. An `.mtr` file that is
not loaded still replaces its `.shader` file in Rend2.

## Player checks and exports

Use **Preview** and open **Options** in a short window.

- In **Rendering and camera**, choose **Front**, **Side**, **Rear** or **Top**
  for fixed orthographic views that share zoom. **Perspective** restores the
  previous orbit, framing and field of view.
- In **Player checks**, select a reference GLM and choose **Compare skeletons**.
  Each row compares parent-to-joint bind lengths and their fraction of the
  skeleton's vertical span. Missing, ambiguous and reparented joints are flagged.
  To check both hands, attach equipment and enter its socket name, such as
  `*grip`. Read the offset in hand-local units and rotation in degrees.
- **Replace primary queue with available poses** resolves named movement,
  stance, attack, hit and death clips in the active animation file. Missing moves
  stay listed. If none match, your queue stays intact.
- In **Inspect model**, select a visible textured body surface. **Mesh checks
  and UV atlas** exports its UV edges at the image size as transparent PNG or
  SVG, up to 16 megapixels. The origin is the upper left. **Check UV stretch**
  temporarily replaces the texture with checks. Red indicates U stretch,
  blue V, gold diagonal and magenta collapsed triangles. Clear it to restore
  the material.
- Choose **Skin portrait…** for a GLM with one loaded skin and complete
  textures. Pause at a pose, restore textured display, position the square
  crop and check the preview. Save a transparent 256 × 256 `icon_<skin>.png`.
- **Export GLB…** saves the selected GLM detail level and skin in bind pose.
  If a joint has a singular bind or inverse bind matrix, export stops and
  identifies the joint so you can correct the rig.
  Check the omissions before saving. See [units, axes and material limits](preview-architecture.md#player-interchange).
  Exports are loose files. Replacement requires confirmation.
- **Inspect GLB…** opens an embedded skinned GLB in a separate read-only view.
  Choose a vertex to inspect its coordinates, posed position, UVs and joint
  weights. The reader handles one skinned mesh with up to 4096 triangle
  primitives. Each can use its own base colour and embedded PNG.
  Input limits are 64 MiB, 100,000 vertices, 524,288 triangles, 256 joints,
  4096 pixels per image edge and 128 MiB of decoded images in total.

## Command-line checks

For player validation, use the [model report](mcp.md#player-inspection)
or [run-note checks](photo-to-player-model.md#start-a-run).

Run the DLL from the build or installation directory. On Windows, launching the GUI
executable directly can hide the output. These commands open no window and write no files.

```sh
dotnet JediEdit.dll --check a.mbch b.mbtc --game mb2
dotnet JediEdit.dll --check ./fixtures --game ja --json
dotnet JediEdit.dll --list "My profile" --json
```

`--check` accepts loose text files, PK3s and folders. A folder contributes supported
files in its top level, in filename order. Supply related files together so reference
checks can see them. Choose `ja`, `mb2` or `swgl`. The report includes diagnostics and
save blockers. A single issue can appear in both groups.

`--list` accepts a saved profile name or ID. Each row shows the source and its
`unique`, `winner` or `shadowed` status. The archive index distinguishes repeated
members. Use `dotnet JediEdit.dll --mcp --list-profiles` to look up IDs.

Both commands print text by default. With `--json`, standard output is one object
with `version` (1), `exitCode`, `checkedFiles`, `issues`, `blockers`, `entries` and
`failures`. Issues include the [diagnostic code](diagnostic-codes.md), severity,
source, location and message. Reports can contain local paths.

Exit code 0 means success, including warnings alone. Code 1 means errors or save
blockers. Code 2 means invalid arguments, unreadable input or no text to check.
If a source fails to load, results from readable sources may still be present.

### Asset statistics from the command line

Run `dotnet JediEdit.dll --stats --help` for the filters and thresholds.

```sh
dotnet JediEdit.dll --stats "My profile" --file icons/a.png --file icons/b.png
dotnet JediEdit.dll --stats "My profile" --glob "icons/**/*.png" --role icon --candidate ./new.png --minimum 10 --percentile 90 --json
dotnet JediEdit.dll --stats "My profile" --glob "models/**/*.glm" --detail all --skin models/demo.skin --csv
```

Use repeated `--file` game paths or repeated `--glob` patterns. Matches form one
set. Quote wildcards so the shell leaves them intact. A single star stays in
one directory and `**` crosses directories. Omit both to measure the whole
profile. Only winning copies qualify by default. Use `--all-copies` to include
shadowed files, `--extension png` to narrow the format or `--source` with the
path of a loaded archive or loose file to restrict the source.

Each `--candidate` names a loose file on disk. Candidates never count as
peers. The [browser](#asset-browser) uses the same units and defaults.
Reporting is advisory. An exceeded threshold or partial scan still returns
0. Invalid arguments return 2. Choose text (default), `--json` or `--csv`.
Successful JSON output is one versioned object with `Selection`, `Complete`
and `Rows`. Check issue rows and comparison results before using the values.
Local reports can contain full paths.

#### Check submissions in CI

For a saved profile called `QA` with at least two valid icons, create the
baseline once, then run the second command for each submission.

```sh
dotnet JediEdit.dll --stats QA --glob "icons/**/*.png" --role icon --minimum 2 --percentile 95 --save-baseline icons-r1.json --name Icons --release R1
dotnet JediEdit.dll --stats QA --baseline icons-r1.json --candidate ./submission.png --fail-on-exceed --json
```

Use a new output filename for each release. CLI baselines omit the command
line and use hashed source identifiers. Keep names, release labels and roles
free of private information. Baseline files can be up to 128 MiB. The loader
checks the saved percentiles against the peer measurements.

The baseline supplies role,
percentile, minimum, detail and skin. Repeat `--candidate` to check a batch.
Without peer filters, candidate checks skip the original peer files.
Package measurements still load profile dependencies. To compare a release
against R1, pass `--baseline icons-r1.json --glob "icons/**/*.png"` and
look for change and delta rows. You can save that selection as R2 in the
same run.

Only `--fail-on-exceed` makes thresholds affect the exit code. A pass
returns 0. Any exceedance returns 1 unless invalid input, incomplete
measurements or insufficient peers require 2. In JSON, check `exitCode`,
the `Result` and `Issue` fields of comparison rows, and any issue rows.
Invalid arguments or unreadable inputs can instead produce `failures`.

## Asset browser

Select a GLM and choose **Validate model** to check the chosen member and
its animation before saving. Validation reads staged replacements and reports
binary errors in the selectable status text. It leaves the source untouched.

Choose **Assets…** on the ribbon. The list includes all files loaded in the
profile, even extensionless files, binary data and assets without a preview.
Use **Browse PK3…** or **Browse loose file…** to open a file just for this
session, even without a profile. These buttons skip text parsing, so they
also work with archives containing text above the editor's size limit.

Select one or more files and open **Asset statistics…**. Use **Scan selected**
for those rows or **Scan filter matches** for all visible files, including
shadowed copies. The scan reads staged bytes and omits deleted files.
**Choose candidate…** lets you compare a loose file without installing it.
Look for **Winner**, **Shadowed** and **Candidate** beside the source.
Use **Cancel scan** to discard a run. Choose a sort order or select a result
and use **Go to source** to return to its browser row. **Export JSON…** and
**Export CSV…** save the last report in its original order.

After scanning, enter a baseline name and release and choose **Save baseline…**.
Use a new JSON file. **Load baseline…** displays saved peer measurements
immediately, including the active name and release. Scan the same selection
in a newer release to see added, removed and changed paths and percentile
deltas. Candidate flags use the saved thresholds. **Clear baseline** restores
the editable settings. Local snapshots may contain full paths.

Give the group an optional role, such as `portrait`. The default threshold is
the 95th percentile of at least 20 peers of the same format and role. Only
values strictly above that threshold exceed the guideline. Incomplete scans
and insufficient peer counts can make a comparison inconclusive. Check the
peer counts and issues for each metric.

For **Detail**, enter `highest` (the default), `all` or a level starting at
zero. File bytes, level geometry and individual surfaces have separate rows.
WAV and MP3 files report their duration in seconds, channels and sample rate in Hz. The duration counts
decoded audio, so a false length in the file does not matter.
Enter a relative `.skin` game path to include package totals for models.
The scan looks up dependencies in the loaded profile. Each package counts
its model, skin and unique resolved textures once. Missing references make
the total partial.

Choose **Find unused assets** to show files with no incoming references detected
in the current inventory. **0 references only** combines with path and type
filters. Clear it to see all matching rows again. **Include player models**
adds candidates under `models/players/` without rescanning. Changes to the
inventory or staged edits clear results. Run the scan again after changes.

**Scan coverage…** lists scanned, skipped and failed reference inputs, including
loose game modules. Check the paths, member numbers and reasons before removing
anything. Restore missing sources or reload changed archives, then choose **Retry scan**
to retry missing or changed inputs. Canceling keeps the previous results.

**Find unused assets** and **Retry scan** reuse verified references in memory
for the loaded profile. **Scan coverage…** shows how many input reads were
avoided. New scans check the current inventory, staged content, source trees,
modules and exclusions. Reload a replaced archive or changed profile file
before rescanning. Use **Full rescan** to bypass the cache, especially if
a loose file changed without changing its length or modification time.

In **Scan coverage…**, **Import access log…** reads a local UTF-8 filesystem
log up to 16 MiB. Invalid UTF-8 bytes in console chatter do not interrupt
import. Paths containing decoding replacement characters are skipped.
Use successful read records or one normalized load per line.

```text
FS_FOpenFileRead: models/example/model.glm (found in 'base/example.pk3')
LOAD gfx/example.png
```

The browser keeps the first matching line per game path, ignoring case.
Review **Observed loads** for paths and line numbers. A successful import
replaces the previous session. **Clear log** restores static findings.
Observations apply to every copy of that game path. They appear alongside
static evidence in **Explain usage…** and in CSV and JSON reports. An
unobserved path may still be needed in another session.

**Disconnected chains** groups references that cannot be reached from known
entry points, including cycles. Review the directed edges and source evidence
separately from individual zero-reference results. Game inputs, implicit
loader rules, registrations, paired maps, active custom exclusions and
observed loads can make a chain reachable. Missing inputs make the review
provisional. Check dynamic lookups before removing anything.

Under **Optional asset scan inputs** in the profile dialog, enter one unused
asset exclusion per line. Each rule needs a reason after `|`.

```text
gfx/logo.png | Selected by the launcher
shared sound/events/**/*.wav | Chosen at runtime
# gfx/test/*.png | Disabled during review
```

Paths are relative to the game and ignore case. A single star stays in one
directory. A whole `**` component spans directories. Rules belong to this
profile unless prefixed with `shared `, which applies them to every profile.
Prefix a rule with `#` to disable it. After scanning, open **Scan coverage…**
and **Preview exclusions** to see matches, including disabled rules.
**Ignore custom exclusions** temporarily removes all custom rules in this
browser. Other exclusions and incoming references still apply. Explanations
show every matching active rule. Both exports include active rules and owners.

In the profile dialog, expand **Optional asset scan inputs** to add C or C++
source directories and additional game modules, one absolute path per line.
The scanner visits subdirectories, skips links and reads module strings
without running the files. Select **Scan coverage…** and **Registrations**
to compare discoveries with the current game's built-in rules. Results show
the module or source line. Numeric `%d` and `%i` and single-letter `%c`
filename patterns can match files. Dynamic expressions and unsupported
formats such as `%s` need manual review. The scanner does not expand macros.

Select a row and choose **Explain usage…** to see which files refer to it,
including the package, member number and lookup steps for a derived name.
The report also identifies game modules and built-in registrations. A separate
section lists exclusions such as files loaded by a directory scan. Clear
**0 references only** to inspect assets that were left out of the results.

Open **Scan coverage…** to **Export CSV…**, **Save JSON baseline…** or
**Compare baseline…**. Reports include the whole active inventory, even
when the browser is filtered. They contain full source paths, zero-based
member indices, sizes, reference counts, evidence, exclusions, profile,
scan settings and input outcomes. Check the paths before sharing a report.
The CSV protects spreadsheet cells that could be interpreted as formulas.

Save a JSON baseline before changing packages. After the next scan, compare
against that file, including from a different profile. Baselines up to
128 MiB are supported. The comparison pairs equal paths within the same
source and distinguishes repeated members by occurrence. It separates
newly flagged and resolved findings from added and removed files and lists
changes in coverage. If either scan was incomplete or rules changed, check
the provisional findings under **Review change**. **Show coverage** returns
to the input list.

The scan skips WPN, weapons.dat, NPC, vehicle, map and game module files as
candidates, but checks them for references. Select a BSP or siege file to see
its partner in Details. Both files must share a directory and filename stem.
A paired siege file stays out of the results.

Choose the correct game in the profile before scanning. All profiles recognize
shared OpenJK assets, including localized dialogue, numbered animation sounds,
lower-detail models, levelshots and external lightmaps for installed maps.
**Jedi Academy** and **SWGL** also recognize single-player assets such as
map weather, victory sounds and alternate dialogue. Only **Jedi Academy**
recognizes the stock force feedback configuration and device libraries.
Only **Movie Battles II** uses MB2's built-in
names, second levelshots, HUD variants and MB2 game modules. Only **SWGL**
includes SWGL-specific registrations, mission previews,
item definitions in `ext_data/` and character configurations such as
`ext_data/characters/faction_code_variant_def.cfg`. When another game is
selected, these assets need an independent reference to stay out of the
results. A session without a profile uses the shared rules.

An **Incomplete scan** reports the number of skipped inputs. These can include
unavailable profile files, oversized text, unreadable archive members and loose
modules. An inaccessible module directory counts once. Any skipped input could
reference a listed asset. Resolve the problem, reload changed sources and scan
again before deleting. Canceling a retry keeps the previous results.

The scanner reads large `.map` sources line by line, including references
beyond the asset inspector's configured editing limit.

**Info · 0 refs** (JE4026) is optional and never blocks saving. Check the
module count and load all relevant packages before reviewing candidates.
The scan recognizes literal paths in available game modules, text references
and some embedded binary names. Runtime-generated names and files outside
the inventory can be missed. An unrelated matching name can also hide an
unused file. Review each candidate before using **Delete…**.

The browser checks image and sound headers in the background. Choose **Check
format only** to show warnings, then select a row to see which OpenJK rule
applies. A preview can work even when the game would reject the file. The
check uses the destination path. Staging a replacement clears this filter to
keep the edited row selected and checks the replacement under its game name.

- Use `.jpg` for JPEG images. OpenJK has no `.jpeg` loader. For compressed type 10
  TGA images, save rows left to right and bottom to top. PNG images need RGB
  or RGBA color and power-of-two dimensions.
- JediEdit treats WAV and MP3 files under `music/` as music. Use stereo MP3 at
  44,100 Hz or stereo PCM WAV at 22,050 Hz. WAV music needs the standard
  16-byte format block immediately followed by a nonempty data chunk. Extra
  metadata before either block can prevent playback.
- Elsewhere, sound effects need mono PCM WAV or 44,100 Hz MP3. WAV effects can
  include extra chunks. MP3 effects can be mono or stereo.

Warnings never prevent export, replacement or saving. The check reads at most
64 KiB per file and skips unreadable data or headers beyond that limit. A
file without a warning can still fail to load. Closing the browser cancels
outstanding checks.

Choose **Models**, **Effects** or **Shaders** in **All assets** to show a category
filter. **Shaders** includes images and material files. A loaded shader file
appears in every category represented by its declarations. Session-only sources
use paths until a text replacement supplies a definition. Staging text for the winning effect
updates its categories and direct links in the browser. Staged shader text uses
its edited declarations and stages. Reverting restores the original results.
Choose **All categories** to see every asset of that type, or **All assets** to
include other file types.

The **.efx**, **.shader** and **.mtr** tabs also offer category filters. These
apply to individual entries. An edit can move a row out of the selected category.
Choose **All categories** to see it again. In form and preview pickers, use **Category** beside
the arrow to narrow suggestions without changing the field. You can still type
a custom value. Each picker has its own filter. Preview pickers keep the selected
category across row changes when the same asset type and category are available.

Categories are estimates. Vehicle definitions distinguish vehicles from players
in `models/players/`. Weapon references can identify models outside weapon folders.
Effects can appear in multiple categories based on their names and usage. For
example, an explosion used as a projectile impact appears under both **Explosion**
and **Weapon impact**. The browser treats `rings` and `line_cap` as weapon shots
when the same folder contains a muzzle flash. **Jetpack** and **Beams & glows**
group effects by appearance or use.

For loaded effects the browser also examines the winning definition. **Electricity**
includes electrical arcs, **Shockwaves** includes expanding shockwave rings, and
**Camera & screen** finds standalone flashes and camera shakes, including those
with sound. **Weapon charge** uses weapon references and charge effects with a
muzzle glow. A Force ability’s `ConeEffect` identifies **Force** effects.

For ambiguous names, the browser checks referenced sounds, models, materials
and direct calls from other effects. A weapon shot can identify a nested projectile
or an impact. A smoke texture in an already recognized weapon shot does not by
itself add the shot to **Smoke & fire**.

Look under **Items & ammo** for pickups and their materials. **Effects & debris**
contains models such as fragments and explosion meshes. **Map props** includes
object folders and custom model folders named after a loaded map. For ambiguous
MD3s, the browser also checks for map names, numbered model variants with a
shared skin, and matching part images in the same PK3. These checks use the
archive index without loading map or mesh data.

In the shader picker, map lighting images and root PCX files with matching
terrain shaders appear under **Map textures**. Fonts and class icons appear
under **UI**. When a shader name gives no clue, the browser checks the image
paths in its stages. A shader using only `$whiteimage` appears under **Graphics**.
Conflicting stage categories and other unrecognized assets stay in **Misc**.

To customize labels, order or matching rules, see the
[asset category definitions](../Templates/asset-categories/README.md).
Restart JediEdit after changing these files. A startup warning identifies
invalid definitions. You can still browse assets without a category filter.

1. Filter by part of the original or staged game path or the source path.
   Results update when you pause typing or press **Enter**. The selected asset
   stays selected if it still matches.
   A move or deletion keeps the filter if the row still matches. Check the source and
   archive entry number before editing. Winner and shadowed labels compare
   whole paths among the loaded sources. The entry grid separately resolves
   individual definitions. Loose paths use recognized game folders such as
   `textures/` or fall back to the filename.
2. **Export original…** copies that member's on-disk bytes to a new file.
   This ignores staged replacements and unsaved text. If multiple members
   in one archive share a path, select each by entry number to export,
   move or delete it. **Replace…** and **Duplicate…** stay disabled while
   that path is ambiguous.
3. **Replace…** selects a file whose bytes will take the original's place.
   Check its path, size and SHA-256. Keep that file available and unchanged.
   No conversion is performed. Use **Staged only** to review changes.
4. For a loose file choose **Save copy…**. For a PK3 select any member of
   that archive and choose **Save new PK3…**. Choose a new filename first. The suggested
   `source_edited.pk3` wins over the source if you keep both in one folder.
   Then [review the changes](#reviewing-a-save) and choose **Save**. Repeat for other sources.

Saving never overwrites existing files. It clears the saved asset changes
and leaves the original profile and pending text edits in place. Open the
output to inspect it. If a member already has pending text edits, resolve
them before replacing the whole member. Unsafe or conflicting paths still
present in the output block repacking. Canceling a write or encountering an error leaves staged
changes available. If you try to close the browser during an operation,
the status message prompts you to wait or choose **Cancel operation**.
Close again when it finishes. The browser asks before discarding staged changes.

### Reviewing a save

The review lists every staged change and unsaved text edit of the source, including members that the
filter hides. Each line shows the operation, the old and new path, the sizes and the SHA-256 of new content.
Changes staged for other sources follow under **Still staged, not saved now**.

- **Projected winner** names the copy that would win if you opened the output beside the loaded sources. It
  uses the output's real name and folder. If the source itself wins, the line also says what wins without it.
  Two PK3s with the same name in different folders are shown as undecided. The game can load files that are
  not open here.
- A **conflict**, such as two members at one path or a replacement file that changed on disk, blocks **Save**
  until you resolve it.
- Select an unsaved text edit and choose **Compare text…** to see it beside the original.

After saving, the staged changes of this source are cleared and text edits stay unsaved in the editor.
**Cancel** writes nothing and keeps everything staged.

### Opening an asset in its editor

**Open in editor** closes the browser and shows the selected asset in the main window. Text opens in the
form, or in **Raw** if it has none. This is exactly the selected copy, even if it is shadowed. GLM and MD3
models open in the 3D preview, which always shows the winning copy.

The inspector opens instead for other file types, ambiguous paths, shadowed or unreadable models and text the
editor did not load. The status line gives the reason. While changes are staged the browser stays open, so save or
revert them first. Open a source in the profile before editing it if you only browsed it for this session.

### Moving GLM vertices

Select a GLM and choose **Move vertices…**. Pick the detail level and surface,
then enter one vertex index or a comma-separated list. **Ctrl+click** a triangle
to fill in its three indices. Choose **Show** to see the selection. Two vertices
at the same position can have different UVs. Include both indices to move them together.

Enter an offset in bind-pose model coordinates and choose **Move selected**.
The three offsets return to zero after a successful move. Closing the editor
with unstaged changes asks whether to discard them.
Set **Preview frame** to a frame number to check the pose, or use **−1** for
the bind pose. A missing or incompatible GLA leaves the bind pose available.
Bolt surfaces are protected. Only the selected level changes, so check for a
visible jump when the game switches levels.

Use **Show** after entering indices to load the first vertex's attributes.
Each edit applies to every selected index. Under **Normals and UVs**, type
three space-separated normal components or two texture coordinates using
a decimal point. **Set normal** normalizes the direction. **Set UV** assigns
the exact coordinates, including values outside the unit square.

Under **Bone weights**, select a bone to see its influence from blue (zero)
to yellow (one). Enter up to four distinct bone IDs from the surface list
with nonnegative weights. For example, `7=3 0=1` assigns about three quarters
of the influence to bone 7. Choose **Set weights** to normalize and pack the
values. Check the result at several preview frames before staging.

**Reset edits** returns to the revision you opened and unlocks the level
selector. **Stage changes** returns to the browser with one undoable model
replacement. Use **Undo asset** to restore the previous revision.

When a staged GLM is saved to a new PK3, JediEdit reopens the temporary
archive, checks every member against the intended contents and validates
all levels of the edited model. A failure or cancellation leaves the original
archive and staged changes available for correction and retry.

### Editing a vehicle model in place

**Edit model…** opens the selected GLM in the [vehicle model editor](#3d-preview). It works for models with an
`*exhaust1` tag and models named by a loaded `.veh` file. **Stage model** returns the result to the row, where it is
saved together with your other changes. Editing the row again continues from the staged model.
Without a profile, the model is shown in its bind pose.

### Inspecting and editing an asset

Select **Inspect…** for a loose file or PK3 member. The read-only hex view
shows byte offsets, hexadecimal values and printable ASCII in 4 KiB pages.
Use **Previous**, **Next** or enter a page number and choose **Go**.
For compressed members the inspector keeps the last 64 pages it read, including
pages passed during a jump. Earlier pages may require restarting decompression.

TGA, PNG, JPG and BMP images open in **Image** first. Check the dimensions and
transparency below the preview. Use **Fit** to see the whole image, **100%** for
its original size or **Hex** for the bytes. The checkerboard shows through
transparent pixels. If decoding fails, the inspector shows the reason alongside
the hex view. You can still export the original or replace an editable asset.

WAV and MP3 sounds have playback controls above the hex view. Nothing plays until
you choose **Play**. **Stop** returns to the start. Drag the position or use the arrow
keys to start elsewhere. The volume also applies to
sounds played from form fields and lasts until you close JediEdit. You hear exactly
the selected file, archive member or staged replacement, even if the game would use
another copy. Playback stops when you minimize or close the inspector.

If the path has several copies or a staged replacement, a list below the controls shows each one with
its role and source, such as **Winner, staged** or **Shadowed**. Select another to switch. It goes on at the
same time and volume, also during playback. A copy that is already over at that time stops at its end.
The hex view keeps showing the file you opened.

Below them you see the duration, channels, sample rate, encoding, bitrate, peak and RMS level of the chosen copy
and its waveform. All channels share one outline. Drag across the waveform, or hold **Shift** while you press the
arrow keys, to select a range and read its exact levels. Zoom with the mouse wheel, **+** and **-** or the buttons.
**Zoom to selection** and **Show all** set the visible part. Levels are relative to full scale (dBFS). This works
without an audio device and never changes the file.

**Discard staged** restores the original bytes and keeps independent renames. If conversion changed the
extension, discarding restores the original extension and closes the inspector. Free the restored path first
if another file occupies it. **Undo** in Assets brings the replacement back.

A sound that plays here can still be unsuitable for the game, so check **Check format**
warnings as well. Files above 64 MiB are not played. If the audio device disappears, the
inspector stops and keeps the position. Reconnect it and choose **Play** to continue there.

The inspector uses staged replacements when present and otherwise reads
the source bytes. Pending edits in the main editor stay separate.
Choose **Edit as text…** for plausible text, including unfamiliar extensions
and extensionless files. JediEdit checks the entire file before opening it.
By default, opening and staging text allows 64 MiB for `.map` sources and
16 MiB for other files, including any BOM. Adjust these limits in **Settings… → Defaults**.
Binary data, larger files, ambiguous rows, members with pending editor
changes and DAT files other than items.dat and weapons.dat stay read-only.

**Stage text** keeps the detected encoding and BOM. Plain ASCII uses
Windows-1252. If a character cannot be saved, correct it in the editor.
Closing without staging leaves the asset unchanged. Use **Save copy…** or
**Save new PK3…** to write the staged bytes. **Revert** undoes all staged
changes to the row, including any move.

**Undo asset** and **Redo asset** step through changes for the selected source,
independently of text undo in the main editor. Each source keeps up to 32 steps
and 64 MiB of distinct payloads. Older steps expire while staged changes stay
intact. A change too large for history prompts before clearing that source's
history. **Revert source…** and a successful save clear its history too. A failed
save leaves it available. Keep replacement files unchanged until saving.

### Sound variants

Games often pick one of several numbered files, such as `step1.wav` to `step4.wav`. Select one and choose
**Sound variants…** to compare the whole set. JediEdit groups sounds of one folder whose names differ only in a
number. Use the list at the top to open another set.

Each sound shows its duration, peak and RMS level, how far the RMS level is from the median of the set, and any
sound with the same recording or number. The line above lists missing numbers. A gap alone does not mean that the
game expects another file. Only the copies that win in the profile are listed.

**Play set** plays them in order with the **Pause** you choose. **Random order** shuffles them. The same **Seed**
always gives the same order. Use **Repeat** to go on until **Stop**. Press **Enter** on a sound to play it alone.

To close gaps, enter the first number and the smallest number of digits. The list shows each new name.
**Stage new names** renames the files in Assets as one undo step, which works for PK3 members. References keep the old
names. Select each renamed sound and use **Review references…** to update them, in any order. Names that you already
updated are marked and stay as they are when the next file gives up the same name.

### Convert a sound

Select a WAV or MP3 and choose **Convert sound…** to change it to a format that suits its game path. Music becomes
stereo, at 22,050 Hz in WAV and 44,100 Hz in MP3. Other WAV files become mono and keep a rate of 11,025, 22,050 or
44,100 Hz. Other MP3 files keep their channels at 44,100 Hz. A loose file keeps its format, because its name cannot
change here.

The window shows the format, length and levels before and after, and lists each loss, such as MP3 compression,
resampling or a mix to mono. JediEdit reads the result back before you can choose **Stage replacement**. The source
stays as it is until you save. In a PK3 the file also gets the new extension, so choose **Review references…**
afterwards. MP3 needs the LAME encoder. It comes with JediEdit on Windows. On Linux install your system's package,
which is often named `libmp3lame0`. Sounds with more than two channels cannot be converted.

### Export sounds

Select one or more sounds and choose **Export sounds…** to copy them to a new PK3 together with the profile
documents that name them. The window lists each file with its source and the reason it is included. It also lists names
without a file, other sounds these documents use and documents that could not be checked. Nothing is written until
you choose **Export PK3…** and a new filename.

Staged replacements and unsaved document edits are included. Of several document copies, the one the game uses is
exported. JediEdit reads the new PK3 back and compares every file before it keeps it. If either the PK3 or its list
of sources cannot be written, neither is kept. A text file beside it, such
as `sounds.sources.txt`, records each source, SHA-256 and everything that was not resolved. It contains no folders
of your computer.

### Sound references

Choose **Sound references…** to see where loaded documents name a sound and which copy
plays. With a sound selected, the window starts with its uses. Otherwise it lists every use.
Filter by sound, document or source.

- **Found** resolves to one copy. **Overrides copies** means that other sources also have it.
- **Missing** has no file in the profile. **Ambiguous** means that several members of one
  PK3 share the path of the sound or the document.
- **No known use** lists sounds that no loaded document names directly. Scripts, maps and
  game code can still play them, so check further before deleting any.
- **Not checked** lists unreadable or unsupported files and names that are not literal
  paths, such as sound sets.

Choose **Go to use** or press **Enter** to close the browser and select that name in its
document. Save or revert staged asset changes first. The search itself changes nothing.

### Organizing a PK3

Select a row from the archive you want to change. These actions apply to
one file at a time within that PK3. Enter the complete game path, including
the filename, relative to the archive root. For example, to move a texture
from `textures/old/rock.tga` to a new folder, enter `textures/cliffs/rock.tga`.
There is no need to create folders first.

- **Add file…** imports a local file. The destination starts in the selected
  member's folder. For an empty archive, select **(Empty PK3)**. Keep the
  imported file unchanged until you save.
- **Duplicate…** creates an independent destination with the selected
  content, including a staged replacement or pending text edits. Duplicating
  a large archived file does not extract it to disk first.
- **Rename / move…** changes the filename, folder or both. Pending text
  edits and replacements follow the new path. A case-only rename is allowed.
  Other paths must be unique within the archive, ignoring case. A file
  cannot take the path of an existing folder, even an empty one.
- **Delete…** omits the member from the output. Deleting an addition drops
  it from staging. Resolve pending text edits before deleting the original.
- **Revert** restores the original member or drops a new member. If you
  reused the old path, free it first or use **Revert source…** to discard
  all staged asset changes for that source. Text editor changes are separate.

To repair a PK3 with unsafe or conflicting file paths, use **Rename / move…**
or **Delete…** on the affected entries. Check the entry numbers in the save
review. Applying the current path leaves the row unchanged. For a move
without a replacement, entering the original path works like **Revert**,
even when that path was ambiguous. Resolve unsaved text edits on duplicate names first, since the text
editor cannot identify which copy to update. Explicit directory entries
are preserved and cannot themselves be moved or deleted here.

After staging a rename, select the moved row and choose **Review references…**.
Check the individual sound, model or image paths to change, then choose
**Apply selected**. This edits loaded documents in the same source. Other sources
and ambiguous matches are read-only. The review reports gaps such as dynamic
names. For renamed images, **Stage skin** rows show direct material paths
from the latest staged or original `.skin` content. Repeated occurrences can
be selected separately. Comments, `*off` and tag entries stay untouched.
All accepted skin edits form one **Undo asset** step. Check scripts and
indirect shader lookups that may still use the old path.

The save review shows accepted text edits beside the staged move. Reverting
or discarding the move leaves the edited documents in the text editor. Use
**Undo reference edits** in the browser to reverse the last text batch
separately. The list projects priority among loaded sources using
the original archive names. The save review identifies remaining copies at
removed paths. A new PK3 cannot delete a file supplied by another PK3. If
you keep the original installed, it can still supply the old path. Check
the winning copies after loading your chosen output and game configuration.

## Entry grid

The grid on the left lists every loaded entry.

- **Name** comes from the template's entry-name field when available (for `.mbch`
  this is `name`), the top-level block name for block-entry formats (for `.npc`
  each NPC block is its own row; for `.veh` each vehicle block is its own row; for
  `.vwp` each vehicle weapon block is its own row; for `.sab` each lightsaber
  block is its own row; for `items.dat` each anonymous block is named by its
  `itemname`; for `weapons.dat` each anonymous block is named by `weapontype`,
  `ammo`, or `weaponclass`; for `.wpn` by `weaponclass` or `ammo`; for `.itm` by `itemname`),
  otherwise from the file name.
- By default, template columns follow the name (class, model, skin, health, armor, force pool,
  weapons count, power estimate, and any other columns defined by the template).
- Open **Columns** beside **Sort** to show or hide columns. **Name** always
  stays visible. Use **Move left** and **Move right** or drag a header to
  reorder columns. Each profile remembers a separate layout for each file
  type and **All**. **Reset** restores the current tab's default order and
  visibility. Drag a header edge to resize. Widths are shared across profiles
  and survive a layout reset.
- Hiding a sorted column keeps the rows in order. **Sort** marks hidden
  columns and lets you change the sort even while the column is hidden.
- Click a column header to sort and click again to reverse. The arrow shows
  ascending (↑) or descending (↓) order. Text sorts without regard to
  case, and point budgets such as `9/50 pts` sort by the points spent. The **Sort** button beside
  the filters offers the same columns and directions by keyboard. Changing a filter,
  switching file types or editing a file clears the sort. Related files have their
  own sort. Returning restores the main sort unless an edit cleared it. The grid scrolls
  horizontally when a template defines more columns than fit in the pane.
- Drag the divider to resize the panes, or focus it with **Tab** and press **Left**
  or **Right**.
- **Filter** controls: pick a file type from the tab strip above the grid, type in
  **Filter by name…** for a case-insensitive substring filter, and choose a
  filter from **All files**. **Changed only** shows unsaved edits. The **Type** column is
  hidden while a single file type is selected because the tab already identifies it.
  `items.dat` and `weapons.dat` each have their own tab, separate from other `.dat` files.
- **Statistics...** starts with the visible rows or a multi-row selection.
  You can also choose the entire profile. Choose one or two themes, then
  **Refresh**. The combined column counts each entry once, even if both
  themes match it. The first group defaults to all entries in the selection.
  Shadows are excluded unless you enable them. Each repeated block counts
  as a separate observation. Authored values omit unknowns. **Effective
  values** uses known defaults. Select a field to see its frequency bars,
  coverage, missing and invalid counts, and distribution details. Search
  by field path to narrow the table. **Export CSV** and **Export JSON**
  use the displayed fields, groups and counting rules. CSV prefixes text
  that could be read as a spreadsheet formula with an apostrophe. Signed
  numbers stay numeric. JSON preserves the original text.
- **Statistics...** → **Heuristic review…** uses the same row selection,
  shadow setting and value mode. Choose two or more themes for one format.
  With no pair selected it starts with all saved themes. The default
  thresholds require 20 valid samples and 80% coverage in each of at least
  two stable groups. Numeric variation (standard deviation divided by mean)
  must be at most 10%. A category must cover at least 90% of valid samples.
  Edit those limits and choose **Review** to rerun the comparison.
  Select a field to see counts, distributions and reasons for exclusion.
  Higher percentages indicate larger differences between stable groups.
  Check overlap and defining conditions before interpreting a difference.
  A theme filtered by armor will tend to show an armor difference.
  Weight suggestions are advisory. Review never updates a power profile.
- **Entry themes** saves a named set of conditions for one extension. Pick
  Duelist, Marksman, Heavy or Force user and choose **Apply saved**, or use
  **New** to start a definition. Enter the format (for example `mbch`) and
  one condition per line. Use spaces around `=`, `>=`, `<=` or `has`. For
  example, `weapons has WP_SABER` and `maxarmor >= 100` together require
  both a saber and at least 100 armor. Use `forcepowers has *` for any power
  or `forcepowers has FP_PUSH` for one ability. Each entry can match several
  themes. **Include selected row** and **Exclude selected row** override
  those conditions. Remove a path from the box to restore automatic matching.
  Switching definitions keeps each unsaved draft for this session. **New**
  returns to the unfinished new definition. **Apply saved** uses the last
  saved version. **Save and apply** updates it. Definitions are shared
  across profiles. The flyout lists missing paths. Remove the active filter
  chip to see all entries again.
- Open **More filters** to search for a **Class**, **Model**, **Origin** or **Map**.
  Pick one value per list. Rows must match every active filter, including the tab,
  name and file status. Class and model require a matching grid value. Origin
  distinguishes archives and loose files. A map includes the winning `.siege`
  file, its teams and their classes and subclasses.
- Select a filter's **×** to remove it or **Clear filters** to start over.
  Editing a class or model keeps the row in view until you change a filter.
  Reloading drops choices that no longer exist. Canceling a close with unsaved
  edits switches to **Changed only** across all file types.
- An empty grid shows a hint when no profile is loaded or when no rows match the
  current filters.
- A row with diagnostics shows a badge in the grid: `N!` for N hard errors, or `!`
  for warnings only. Click the **Issues** header to list the worst files first.
  For `.mbtc`, `.team` and `.siege` rows, the badge and **MAJOR** filter include
  referenced classes and subclasses. Maps also include each team's own issues.
  Each file counts once per row. Hover over **MAJOR** to see the affected filename.
- A field can have several issues. The form shows an error first when a value
  also has a warning. The file diagnostics list both.
- After a profile loads, you can work while JediEdit checks the files for issues. The
  status bar shows the progress. Badges, the **Major issues** and **Information**
  filters and an **Issues** sort are complete once it disappears.
- A red **MAJOR** tag beside the name marks a file that would crash the game or stop
  it with an error when loaded. Hover over it for the reason, or choose **Major issues** in the filter list
  to show only these files. A file you fix stays listed until the list is refreshed,
  so you can still save it.

### Conflict search

Select an entry in the grid or choose a model in Preview. Open **Profile tools →
Conflict search…** and choose which one to follow. Save or revert pending edits
first. If edits are pending, the command leaves them in place and shows a reminder.

Mark packages that must stay loaded **Always**. Give optional packages the same
group name to keep them together. Names ignore case and surrounding spaces.
Blank groups are independent. Loose files stay
loaded throughout. **Start search** loads the full profile in a separate preview.
Use the list to test the same files in the game. JediEdit neither launches the
game nor changes your installation.

Choose **Bad** if the problem occurs, **Good** if it does not, or **Cannot tell**
if the test is inconclusive. **Back** lets you correct the last response. After a
bad full run, the search checks the always-loaded files alone, then tries subsets
and their complements. The result is the smallest failing set found. Packages
may interact, and an inconclusive answer can leave a larger set. Close the
window to discard the trials and answers.

### Pinned winners

From **Profile tools → Check pinned assets…**, choose the selected grid entry
(including materials and effects) or the current Preview model. **Pin selected asset**
records the winning game path, archive filename or loose status, root file hash
and missing references locally. The list follows the profile when you rename it.

Only the selected asset’s file is hashed. Replacing a dependency such as a texture
or skeleton at the same path can leave the pin **Unchanged**. Two archives with
the same filename count as the same source, as do loose copies at the same game path.

Reload changed packages in the profile, then choose **Check pinned assets**.
Winner changes, content changes, missing or resolved references and removed
assets appear separately. Text checks cover the entire winning file, including
other entries and current edits, as in the selected-files PK3 option. Material names follow Classic
for shader files and Rend2 for MTR files. **Accept selected** or **Accept all**
updates the saved expectations. Accepting a removal unpins that asset. Failed
checks keep their previous state. **Unpin selected** forgets one expectation.
These actions leave game files and edit flags alone.

### Duplicates

The **Duplicates** column flags exact copies and game overrides. **2 identical**
means this file and one other match byte for byte, even if their names differ.
Hover to see matching locations. The comparison includes edits, whitespace,
line endings and any byte-order mark. Different files named `modeldata.cfg`
in separate model folders stay unmarked.

JediEdit also checks for **near duplicates** in the background after loading
or editing files. Choose **Near duplicates** in the filter dropdown to set
the minimum similarity for this session (70–99%, initially 95%). **Equivalent**
means the parsed fields match in order despite differences such as comments,
indentation or line endings. Byte-identical files keep their exact-copy label.
These suggestions never change which file wins or what gets saved.

Right-click a text row and choose **Show similar entries** to see up to 20
matches scoring at least 70%, strongest first. This search includes small
entries and exact copies and skips shadowed candidates. Hover over a score
for matching, changed and unpaired field counts. Click the score to compare
against the starting row. **Esc** returns to your list.

Scores compare fields in the same format, including nested blocks, repeated
keys and unknown properties. Filenames carry no weight. Names and descriptions
carry less weight than ordinary fields. Automatic checks require four matching
fields including two ordinary values beyond empty, 0 or 1. Files containing
multiple definitions are checked both as a whole (shown on the first row)
and by definition. Review the differences before deciding whether two entries
are interchangeable.

Click a badge or right-click a flagged row and choose **Show related files**.
The grid temporarily ignores the file type, search and dropdown filters. It
shows the selected entry, similar entries, identical copies and direct overrides, including
competing shader definitions. Select any row to inspect it. Use **Clear** or
press **Esc** to return to your previous list and selection. If a dropdown or menu
is open, **Esc** closes that first.

On a `.siege` row, choose **Show files used by this map** to list the winning
map followed by its teams and classes. This works for both MB2 and Jedi Academy
team formats. The heading names missing teams and classes. Press **Esc** to
restore your filters and selection.

Use the dropdown next to the search box to narrow the current list.

| Filter | What appears |
| --- | --- |
| All duplicates | Every row with a duplicate badge |
| Identical contents | Files with at least one byte-identical copy |
| Equivalent contents | Entries with a parsed match outside their exact-copy group |
| Near duplicates | Entries with a non-equivalent match at or above the current threshold |
| Overrides | Winners and shadowed entries, including identical copies |
| Conflicting overrides | All competing entries in a group whose files differ |
| Winners only / Shadowed only | The selected side of an override |
| Unique files | Entries without a duplicate badge at the current threshold |

Click the **Duplicates** count in the status bar to clear the other filters
and show all flagged rows in the profile. The count covers grid rows, so a
file containing several definitions can contribute more than one row.

When the same normalized entry path is loaded from several sources, one copy wins
and the others are shadowed:

1. Files in the mod folder (such as `MBII`) win over files in `base`, whatever their names
   are. A pk3 opened from any other folder counts as part of the mod folder.
2. In the same folder, pk3s win over loose files.
3. Among pk3s, the name that sorts last (case-insensitive, OpenJK `FS_PathCmp`
   order) wins. Among loose files, the one loaded later wins.
4. If one pk3 has several entries at the same path, ignoring case and slash direction, the
   last entry wins.

JediEdit recognizes the folder of a loose file by the game layout, for example
`MBII/shaders/x.shader`. Loose files opened from anywhere else come after all pk3s.
Previews and class icons follow the same rules. They also use other files on disk in the
game folder of a loose file you opened.

`dl_` pk3s come last. The game downloads them from servers and skips them unless the
server you join uses them.

The winner is labelled `(winner)` and shadowed copies `(shadowed)`. Hovering the
duplicate cell explains which copy is used by the game. A status-bar warning
appears when you select a shadowed copy. The game uses only the winning copy.

## Editing an entry

Selecting a row opens its tabs on the right. **Raw** and **Preview** are always present.
**Form** is hidden for `.txt` files and unstructured `.dat` files; `items.dat`
and `weapons.dat` have structured forms. **Diagnostics** appears when the
selected file or the profile has issues and **Duplicates** appears for flagged entries. **References**
appears for types that other files can refer to.

### Point-buy skills

For an MB2 class, turn on **Point Buy** in **Custom Build**. The table shows
the skill, title, costs by rank, total and description for each occupied slot.
Use **Show empty slots** to see all 45 slots, including `-1` and `MB_ATT_INVALID`.
Tab commits a cell and moves to the next one. Enter costs separated by commas.
A zero is a free rank and −1 marks a rank the class already owns.

The summary uses the [power estimate](#power-estimate), including exclusive groups
and archetype settings. The highest price can be lower than the sum of the rows.
Each row edits the existing combined line or separate keys. A mixed row uses
the nonempty combined line. New slots use separate keys. The individual fields
remain available below the table.

On a combined line, `|` separates the four cells. A pipe in the skill, title
or rank costs shows an inline error. Correct it to apply the row. Descriptions
can contain pipes.

### Profile field notes

Right-click a field label and choose **Field note…**, or press **Ctrl+Shift+N**
(**Cmd+Shift+N** on macOS) in a field. Enter the reason for a change, review
the old and new values and choose **Save note**. The values start with the
field's values when the form opened and when you opened the note. You can
edit both. Saving a note records the date and leaves game files unchanged.

**Help → Profile field notes…** lists saved notes, with missing targets first.
While editing, choose **Save note** to save and close, or **Discard changes**
to restore the original values and select another note.
A rename, move or change of entry position can leave a note without a target.
Open the intended field's note menu, select the missing note and choose
**Assign to current field**. An existing note on that field prevents reassignment.
Use **Delete…** to remove a note after confirmation.

Notes stay in `field-notes-<profile ID>.json` beside the settings. They include
local source paths to distinguish copies. If the file is damaged, JediEdit
reports the problem and keeps the original file. Restore it before saving notes.

### Review your changes

Select a file and click **Compare changes** beside **Save**, or right-click a
modified grid row and choose **Compare changes**. Use **Changed only** to
find edited files. This works even when the file has no duplicates.

The left pane shows the original bytes as loaded. The right pane shows the
current file including pending edits. Selecting a block compares the whole
file. **Overwrite** makes the written file the new original. Saving a copy to
another path or a new pk3 does not. Opening the comparison does not save or discard edits.

- **Summary** lists added, removed and modified fields for formats with a
  form template. It shows the block and occurrence for repeated fields.
  Choose **Revert** beside a field to restore its original value. Changes to
  formatting, ordinary comments and unrecognized keys appear in **Raw**.
- **Raw** shows the side-by-side text comparison. Select a changed line or use
  **Next change**. Choose **Revert line** to restore that line or **Revert group**
  to restore the entire run of adjacent changed lines. Check the resulting
  syntax when reverting part of a multiline value or block.
- **Revert all** asks for confirmation before restoring the entire selected
  file, including any edits visible only in Raw. Other files are unaffected.

Reverts take effect immediately in memory. Closing the comparison keeps them.
Reverting the last difference clears the modified flag. No revert writes to
disk or changes a pk3. If you already overwrote a loose file, restoring it on
disk requires a separate **Overwrite**.

Every text edit can be undone: choose **Undo** on the toolbar or press
**Ctrl+Z**, and **Redo** or **Ctrl+Y** brings it back. Undo and redo work per
file and cover form edits, raw edits, fixes, added and removed blocks and
reverts; the toolbar buttons and their tooltips say what the next undo or
redo will do, and the status bar confirms each step. While a text box has
focus, its own undo comes first, so press **Ctrl+Z** again after moving focus
to the file list to undo the file edit. The same goes for **Ctrl+Y**. A value the form did not accept is
discarded first, without undoing the edit before it. A new edit ends redo. Undoing every edit restores the
original bytes and clears the modified flag. The history holds the last 100
edits per file, is kept when you save a copy, and is cleared when the profile
reloads. After you edit the selected file, select another file to redo what you
undid there. A batch of safe fixes is one step per file. **Undo batch fixes** in
the profile diagnostics window takes back the whole batch, except in files where
you already undid it.

### Inspect and compare duplicates

Select a flagged row and open **Duplicates** to see related locations without
changing your grid filters. Each entry shows its source, whether its contents
match the selected file, its override status and any unsaved edits. You can
copy the location text. Use the buttons on each card to act on it. **Go to file**
selects that entry and clears filters that hide it. **Show in grid** opens
the temporary related-files view.

**Go to winner** selects the exact winning member or definition, even when
filters hide it. Review the full source path, member number and reason for the
override. Materials also show the Classic/Vulkan and Rend2 definitions.
Repeated paths inside a PK3 remain **Ambiguous** in Assets. The last member
wins, but editing a repeated path is unsafe.

Choose **Compare** beside a related entry. The selected file appears on the
left and the related file on the right. The read-only comparison includes
current edits. **Summary** is available when both entries share a form
template. For two definitions in the same shader file, it compares the
two definition blocks. Vertical scrolling is synchronized. Scroll each side
horizontally to inspect long lines.

Use **Previous change** and **Next change** to move between groups of changed
lines. A minus marks a left-only line, a plus marks a right-only line and
`~` marks a modification. The headers show encoding, byte-order mark and size.
Differing line endings are marked inline, including a missing final newline.
For large rewrites, repeated lines may align differently from a minimal diff.
Binary files show a byte comparison result without a text preview.

**Compare PK3…** on the ribbon compares two archives by game path without adding
either to the profile. It lists added, removed and changed members (names differing
only by case group together), shows several members at one path in archive order with
the one the game uses marked, and reports a member it cannot read instead of stopping.
Select a changed text member and choose **Open text comparison** to view it in the
comparison above, read only; other files are shown by size and checksum. The
comparison runs in the background and can be canceled. If an archive changes afterwards,
compare again before opening its text.

### Find what refers to an entry

Open **References** to list every entry that names the selected class, team, saber, NPC,
vehicle, vehicle weapon, SWGL weapon, material or effect. Each entry lists a numbered button
for every occurrence. Choose one to focus its field in **Form**. If the field is hidden,
shows a different occurrence or has no unique editor, JediEdit selects the exact text in
**Raw**. This clears filters that hide the entry. Unsaved edits count.

Use **Next** (F8) and **Previous** (Shift+F8) to step through the original results. At either
end, navigation wraps around. **Back** returns to the original entry and its **References** tab.
Selecting a different row yourself ends navigation. After an edit, the list is marked outdated
until the search finishes. Navigation waits for the refreshed positions. If the chosen
occurrence is gone, the caret stays in place. Finish or correct pending form input before
moving to another reference or going back.

The search covers the text files in the profile that have a form, plus `.ent` map entities. Fields that the profile's game does not read are left out, as in the form. It does not read skins, models or compiled maps, so an entry without results can
still be in use. All copies of an entry with the same name share the same results.

### Go to an asset from a field

Fields that name another asset have a **Go to** button. For entries in the file list it selects
the copy the game uses. Models, skins, sounds and images open in the **Assets** window with the
file selected. A sound set shows its first sound. If a field names several assets, such as an animated map or a three-part
skin, choose one from the menu. The status bar says if the asset is not in the profile.

### Play a sound from a field

Sound fields have a **Play** button. It plays the copy the game uses and shows that file and its source
below the field. **Stop** ends it early. A sound set plays its first sound. If a field names several
sounds, choose one from the menu. If a sound is missing or cannot be decoded, the same line says so.

Playing never changes the field. You can type a name and play it before the text is written to the file.
Only one sound plays at a time. It stops when you edit the field, open another section or file, or
minimize the window. Set the volume in **Assets… → Inspect…**.

### Look up a value in the glossary

**Help → Glossary…** on the toolbar explains the values that forms offer, such as saber styles, classes,
attributes and class flags. It lists what the active profile's game uses, or every game's values
without a profile. Search looks in names, game tokens and explanations. Choose a topic to see one list.

To open it at a particular value, use one of these:

- the **?** button beside a field. If several values are checked, it starts at the first one.
- **Shift+F1** on a dropdown, checkbox, level box or text field that has a list of values.
- **Show in glossary** in the right-click menu of a dropdown or checkbox.

Values marked **No description** have no explanation in JediEdit's data yet. This includes every
animation name. Force powers are described for each game: JA values are those of multiplayer, and
SWGL values those of single player, apart from the two team powers. Check **With a description only** to hide unexplained values.
The glossary never changes your files.

### Form tab

The field reference lists keys, defaults, limits and enum values by format.

- Classes and teams — [mbch](reference/mbch.md), [mbtc](reference/mbtc.md),
  [scl](reference/scl.md), [team](reference/team.md), [siege](reference/siege.md)
- Characters and vehicles — [npc](reference/npc.md), [jkb](reference/jkb.md),
  [veh](reference/veh.md), [vwp](reference/vwp.md)
- Equipment — [sab](reference/sab.md), [itm](reference/itm.md), [wpn](reference/wpn.md),
  [items.dat](reference/items.md), [weapons.dat](reference/weapons.md)
- Visuals — [efx](reference/efx.md), [shader and mtr](reference/shader.md)

In SWGL profiles, open [player definitions](reference/playerdef.md) under ext_data/characters/ ending in _def.cfg to edit identity, weapons, sabers, Force levels and colors. Empty slots can use empty or weapon_none.

MB2 [holster files](reference/holster.md) use one row per attachment. Choose a suggested type or enter a custom name. Edit comma-separated offsets in Form. Rich text opens in Raw.

In MB2 profiles, open [`modeldata.cfg`](reference/modeldata.md) to edit quoted breath and impact
values. Unsupported layouts, sound sets and unfamiliar keys stay in **Raw**.

Each [`.arena`](reference/arena.md) declaration has a grid row. The section containing **Map** links
to the winning loaded BSP. Enter whole numbers for frag and time limits.
Diagnostics flag missing maps and repeated names in the same file.

For formats with a template, the form is split into section tabs plus instance
lists for block-list fields (`WeaponInfo0`, `WeaponInfo1`, … and
`ForceInfo0`, …; `.siege` team blocks also contain their own nested `Objective1..N`
instance lists). Fields labeled **(Deprecated)** are old keys that the game no longer
reads. Existing lines are kept, and the description names a replacement if there is one.
Choose **Find section** (Ctrl+J, Cmd+J on macOS) to see edited, invalid and
hidden field counts for each section, including nested blocks. Type a section
title, field label or key to narrow the list. Hidden fields and sections with
no visible content are marked unavailable. A section with related files stays
available. Press **Down** to reach the results. Press **Enter** or double-click a result. Field results
move focus to the editor. **Esc** returns to the previous control.

On an `.mbtc` or `.team` form, choose **Generate classes…**. Choose a parent
folder and a new team name. The name also sets the new subfolder and
team filename. MBTC has six MBCH slots. TEAM has 16 SCL slots and uses
Infantry, Heavy or saved SCL presets. Fill gaps before a generated slot so
Siege can reach it. TEAM must stay below 2048 bytes and each SCL below
4096 bytes. Check the slots to fill or replace. For each slot choose
a starter or loaded class, enter an independent name and filename,
then select a built-in or saved preset. **Repeat** applies that preset to
all checked slots. Blank caps use the preset's cap, if any.

**Preview** shows the new links, file contents, slot seeds and power.
The team total includes retained classes with unique winning matches.
Unresolved links make the estimate partial. Subclasses are preserved and
excluded from the sum. Change the master seed for a new batch or **Reroll**
one checked slot. There is no automatic balancing. Copies include unsaved
source edits. **Create and open** publishes the whole folder and opens
the new team. The original files and map references stay unchanged.

On a `.mbch` form, choose **Randomize…** to preview a class under a power cap.
The cap starts at the current [power estimate](#power-estimate). Check the
fields to replace and adjust the inclusive ranges suggested from loaded classes
and template limits. Health and armor change the maximum values only.
**Force powers** replaces the entire list with distinct powers. Choose a count
and a level range. If you allow `FP_ALL`, a count of one can produce that
standalone grant, which ignores the level range.

**Step** restricts a range to multiples of that number. For example,
83 through 105 with a step of 10 gives 90 or 100. Use a decimal point for
fractional steps. **Duelist** favors saber attributes and higher damage
modifiers when you select those fields. Ammunition rows belong to individual
existing WeaponInfo blocks. Sampling weights leave scoring weights alone.

**Generation presets...** opens a library separate from fixed form presets.
Choose **Global** or the current profile. **New from checked fields** copies
your selected fields, ranges and seed. You can also start from an editable
Duelist, Marksman, Tank or Support copy on an MBCH form, or Infantry or
Heavy on an SCL form. Search filters the list while retaining the draft
and its original preset, even when the match disappears. Select a field to
edit its range and step. Choose **Entire field** to set the probability of
changing that field, or choose an ability to edit its weight, probability
and inclusion. Click **Update rule** to update the JSON draft. Use the JSON
editor for weighted ranges, mutually exclusive groups and the seed.
**Save** stores the draft. **Duplicate** starts a new copy. **Import JSON**
loads a `.json` draft up to 1 MiB into the chosen scope. **Export JSON** writes a portable
version 1 file. **Load and preview** returns to the randomizer. Check the
cap and preview before applying.

The following formats also support **Randomize...**.

- In `.scl`, select starting or maximum health and armor independently.
  Omitted starts follow their maxima. A Force count of zero writes `0`.
  Individual levels run from 0 to 5. The file must remain under 4096 bytes.
  Leave the optional power cap blank for an unrestricted roll.
- In `.veh`, the vehicle type suggests shield, acceleration, speed and
  turning ranges. Minimum speed can be negative. Keep idle speed between
  minimum and maximum and the malfunction threshold at or below armor.
- In `.wpn`, choose the low-ammo warning or main and alternate attack
  damage, firing interval and spread. Zero uses the base weapon value.
  A cap requires a resolved main attack. Leave it blank to edit a weapon
  whose damage or timing is unavailable. Selecting a missing attack field
  creates that attack. Other inherited
  fields and shared ammo pools stay untouched.
- In `.npc`, only the selected definition changes. Select a saber field
  to draw a hilt from the profile. SWGL profiles can also draw a loaded
  weapon class. The other definitions, models, sounds and scripts stay intact.
- In `.jkb`, select combat settings, personality, chat controls and weapon
  weights independently. For Force powers choose a rank range from 0 to 7
  and a side (1 light, 2 dark). The preview respects alignment and the
  rank budget. Chat text and attachments stay intact.

**Preview** tries up to 100 rolls with your seed. The same starting class,
settings, ranges and seed repeat the preview. **Try again** changes the seed.
If no roll fits, lower the ranges or raise the cap. Review the old and new
values and estimated score before choosing **Apply**. **Cancel** discards
the preview. If the class changes while the dialog is open, reopen it.

**Auto-fill...** suggests a single field from at least two other winning
entries in the same format and theme. If you lack peers, explicitly broaden
to all winners of this format. **Typical value** favors the median for numbers
or frequent categorical values. **Target power** minimizes the difference
from a custom target or the median peer score. **Balanced** gives equal
weight to each rank. MBCH, SCL, NPC, VEH and WPN have the two score-based options.
Numeric suggestions stay in the observed range. For more than 200 steps
the editor samples common values, the median, endpoints and values near
the target score. Enter a step or take one
from a saved generation preset. Preview up to 20 alternatives and choose
**Apply selected value** to commit one change. Cancel leaves the entry alone.

Use **Presets** in the form header to start from the current entry, or
**Form presets…** on the empty Form tab to start without a file. Under
**Save as preset**, choose a format, enter a unique name and optionally give
it a category such as *Loadouts*. Draft values are independent of the file.

Check fields in any number of sections. Editing a value selects it automatically.
**Select all** and **Unselect all** affect only the current section or block.
Unselecting fields keeps their draft values and leaves selections elsewhere intact.
The counts beside the section names show what will be saved. For a class,
**+ WeaponInfo** and **+ ForceInfo** add numbered blocks to the draft.
Choose **Save as preset** to keep the selected fields together. Lists,
directives, presence switches and individual occurrence editors are excluded.

On the destination entry, open **Presets** and choose a saved name under
**Apply preset**. Search by name or filter by category and section. The
section filter finds presets that include that section. Applying still uses
all selected sections. Review the old and new values, unchanged fields and reasons
for skips. A supported field can be added to the entry. Hidden fields and
missing blocks stay untouched. If a block name repeats, **#2** means the second
block with that name. Choose **Apply preset** to edit the selected entry,
then save the file as usual. **Close** leaves the preview unapplied.
Use **Update details** to change the name or category, or **Delete** to
remove a preset. Presets are shared
across profiles in `presets.json` alongside settings.

Field editors depend on the field type:

| Field type | Editor |
| --- | --- |
| `string`, `int`, `float` | Text box with validation |
| `range`, `vectorRange`, `colorRange` | One or two values in `.efx`. See [Effects](#effects) |
| `list` | One box per name with autocomplete, **Add** and **Remove** |
| `vector3` | Three `X` / `Y` / `Z` text boxes (for example `.veh` `centerOfGravity`), or named ones such as **Easy**, **Medium** and **Hard** in `.wpn` |
| `bool` | Checkbox (`1` / `0`; existing numeric qboolean values are accepted) |
| `enum` | Dropdown with labels and descriptions |
| `enumFlags` | Checkbox list of tokens separated by pipes, or by spaces in `.efx` |
| `enumLevels` | Checkbox list with an optional level number per token |
| `bitmask` | Checkbox per bit in a numeric bitmask (`.mbtc` `ClassesAllowed`) |
| `multilineString` | Multiline text box |
| `modelRef`, `skinRef`, `shaderRef`, `soundRef`, `effectRef`, `fileRef` | Text box with autocomplete from loaded assets (`.mbch` class names for `mbtc` class slots) |
| `rawBlockList` | Raw multiline editors for free-form blocks (`.jkb` emotional attachments and chat groups) |
| `forceInfo` | Interactive `.jkb` force-power editor: rank, Light/Dark side, 18 power-level selectors, cost/budget and side-mismatch warnings, packed value preview |

Hover over an attribute name to see its game token, description and documented
level effects. For class-specific ranks, the help names the field that supplies
the values.

Some fields show a note when a related field makes them ineffective or supplies
a fallback value — for example weapon animation fields while **Custom
Animations** is off, a second blade color with no second saber, or the missing
slots of a per-rank list (the note names the base field's current value). The
note never changes a value; when it names another field, its **Go to** link
selects that field. A few numeric fields offer named numbers in a dropdown
(such as the WeaponInfo charge animation type); numbers without a known name
stay as written.

The **Saber** tab has one perk list per saber style, such as **Fast Style Perks**
(`SS_FastPerks`). These fields require MB2 R22.7 or later.

In the `.mbch` **Attributes** and **Force Powers** tabs, check **Show incomplete options** to
see options with documented implementation issues or no effect in the checked
game source. Support varies by game build. Selected options always stay visible and editable, including those
marked **(incomplete)**. Changing the filter leaves the file untouched. The
filter resets when the form is rebuilt.

For `.shader` and `.mtr` files, select a material in the grid. **General** edits global
properties such as culling and surface parameters. Each numbered **Stage**
tab edits one pass. Enter just the arguments in a text field, for example
`scroll 1 0` for a texture modifier. Use the last empty field to add another
occurrence or clear an existing field to remove that directive.

**Add stage** appends a pass with `map $whiteimage`. Select a stage to
**Duplicate** it immediately after the original, **Move up**, **Move down**
or **Remove** it. Duplicates include comments and unknown directives inside
the stage. **Raw** edits the entire file, including other materials.

The **Preview** tab shows the selected definition and updates after each edit.
**Open in window** shows it [beside the form](#preview-window). Choose **Plane**,
**Sphere**, **Cube** or **Model**. For **Model**, search for an MD3 or GLM.
The selected material covers every visible surface in the first MD3 frame
or GLM bind pose, using the model's own UVs. Surfaces hidden by the automatic
skin stay hidden. To inspect the normal surface
assignments instead, use **Browse models**. The preview combines supported stages in file
order. The stage selector shows the current frame and path for animated maps.

Enable **Solo** to view just that pass. Switch stages to compare them,
then clear **Solo** to return to the composite. A solo pass uses `lequal` in place of `depthFunc equal` because
earlier stages have not written any depth. These controls leave the file
untouched.

**Through stage** stops after the selected pass. Expand **Pass order and depth**
for blend factors, depth tests and depth writes. Mute individual passes here.
An equal-depth overlay can disappear when you mute its base. **Restore composite**
clears Solo, the stage cutoff and all mutes.

Expand **Stage inputs and coordinates** to see RGB, individual channels
or decoded Rend2 lighting inputs for the selected pass. Missing maps use
a flat normal, full roughness and occlusion, and zero metalness. Choose
**Composite** to return to normal shading. **UV grid** numbers columns and
rows. Ctrl+click a point to compare base UVs with the transformed and
addressed coordinates. Pause or use **Previous map** and **Next map** for
animated inputs. Unsupported coordinate sources use the shape's base UVs.

**Synthetic lighting and vertex colours** substitutes a dark-to-light
gradient for the white lightmap fallback and applies a colour ramp to
the test shapes. This does not reproduce map lighting, extra map UV sets,
deluxe maps, shadows or surface sprites. Generated inputs are temporary.

On the built-in shapes, turn on **2× UVs** to compare how the image behaves outside its edges.
`map` repeats the image and `clampMap` extends the outermost pixels.
Missing textures use a magenta and black checkerboard with the path shown
above the viewport.

The **Glow** checkbox in a stage form edits the shader. When a supported
stage has glow, a separate **Glow** checkbox in the preview toggles a soft
halo for comparison. The preview toggle leaves the file unchanged. Use
**Solo** to inspect a glowing stage by itself. Missing textures and white
placeholders for unavailable lighting do not emit glow.

**Partial preview** means there are warnings above the viewport.
JediEdit keeps the original stage numbers, skips surface sprite stages,
and supports `deformVertexes bulge` along the posed normal. Other vertex
deformations produce warnings. It uses white for
missing map lightmaps and base UVs for unsupported coordinate generators.
Map effects such as sky, fog and portals require a game scene. Skipped
directives remain in the shader. If no supported stage remains, the
tab explains why the material cannot be previewed.

Classic and Vulkan use the same approximate preview. Rend2 adds
[lighting](#rend2-lighting). All three support `blendFunc` shortcuts and explicit factors, `alphaFunc` tests,
`depthFunc`, `depthWrite`, `cull`, and constant or vertex colour and alpha.
The shapes use a synthetic colour and opacity gradient for vertex inputs.
For `cull back`, orbit behind the plane to see the material.

Use **Play** or drag the timeline to inspect shader animation. Turn off
**Rotate shape** to hold the geometry still. The timeline extends beyond
eight seconds when a longer image sequence needs it.

- Enter `2 gfx/red gfx/green` in **Animated map** to switch images every
  half second. **Clamped animation** holds the image edges. **One-shot
  animation** holds the last frame until the timeline restarts. Turn off
  **Loop** to keep it there.
- Texture modifiers run in authored order. The preview supports `scroll`,
  `scale`, `rotate`, `transform`, `stretch` and `turb`. For example,
  `scroll 0.5 0` moves through half the texture width each second.
- Enter `wave sin 0.5 0.5 0 1` in **RGB generation** or **Alpha generation**
  for a one-second pulse. The four numbers specify base, amplitude, phase
  and frequency. Use `blend` in **Blend function** to see opacity changes.
  Other wave shapes include `triangle`, `square`, `sawtooth` and
  `inverseSawtooth`. Noise and random patterns are approximate.

The preview uses up to 32 frames and four texture modifiers per stage.
Unsupported modifiers such as `entityTranslate` produce a warning.

JediEdit looks up materials by the names inside loaded shader files. A
higher-priority file at the same path replaces the entire lower-priority file,
even if it omits some materials. When different files define the same name,
the [duplicate priority rules](#duplicates) apply again. For ties between
different files in one archive, or within one file, JediEdit uses the first definition encountered. Shader reference
fields suggest winning material names and direct image paths.

Select a **shadowed** row and open **Diagnostics** to see which source won.
Missing image warnings identify the directive and, where applicable, the
stage and animation frame. Load the archive containing the image or check
the game directory before editing a path. These checks look for a matching
source and do not validate the image contents. Built-in references such as
`$whiteimage` and `$lightmap` do not need image files.

The active profile selects the weapon, Force, NPC, saber and vehicle choices.
**SP only** and **MP only** mark differences between the singleplayer and
multiplayer loaders in Jedi Academy and SWGL. Both sets remain selectable.
An existing value outside the profile's list remains visible. Switching profiles
or opening the form leaves its spelling and spacing intact.

In the `.mbch` **Force Powers** section, clear individual powers to select
**All Force Powers** (`FP_ALL`). This grants every power at level 3. Clear it
to choose individual powers again. Saber restrictions and Force overrides
always use individual powers.

In the `.mbch` **Attributes** section, the text under **Resource** shows how many
points per second the class gains or loses in each state. It includes unsaved
changes to the resource, class, attributes and regeneration multipliers. Without a
`resource` value it uses the type set by the attributes or class. Rates assume the
default server rate and leave out temporary effects such as poison or an active
jetpack. In a custom build, the player's attribute choices can change them.

For `.npc` files the grid lists one row per top-level NPC block and the form edits
only the selected block. Repeated `weapon` and `saberStyle` lines appear as
checkbox lists and are committed back as separate lines. `.veh` files use the same
block-entry grid and form: each vehicle block is one row, with dedicated sections
for identity, handling, durability, weapon 1/2, weapon muzzles, turret 1/2, visuals,
effects, sounds, camera, and MBII extras; weapon and muzzle refs autocomplete from
loaded `.vwp` names.

JediEdit looks up `models/players/<model>/model.glm` in the active profile.
Load the model archive alongside the vehicle file. If the model is missing or
unreadable, Diagnostics explains why checks are unavailable and the form stays
editable. When the model is available, the form disables unsupported muzzle,
droid, exhaust, turbo, trail, nose and wing effect fields. It checks turret
muzzle numbers and starred gunner view tags on commit. A `*flashN` bolt can
substitute for `*muzzleN`. Existing values stay intact. Use the raw editor to
remove obsolete assignments or change the model in the form.

Only `weap1` and `weap2` select pilot weapons. Assigning a third weapon to a
muzzle cannot add another fire mode. The two turret slots are independent.
Diagnostics checks these assignments even if the model is unavailable.

Choose **Information** in the grid's **All files** filter to find advisory
notes. They appear separately in Diagnostics and do not count toward issue
badges, sorting or save warnings. For fighters, an absolute `mouseYaw` of
0.01 or higher gets a note because it amplifies the roll caused by wing
damage. This threshold is an editor heuristic. The game accepts these values.

For fighters, the Model field shows the sampled GLA frame. JediEdit uses the
end of `BOTH_WINGS_OPEN`, then tries `BOTH_GEARS_CLOSE` or `BOTH_VS_IDLE` when
the preceding sequence is absent. A missing or unreadable animation produces a
warning and a GLM bind-pose check. Muzzle fields show the angle from forward.
Diagnostics flags gaps in numbered effects, angles over 3° and differences
over 1° between muzzles for the same weapon. The check samples one pose.
Transitions, intentional convergence and in-game aim correction can change
the result. Fighter hit surfaces determine damage regions separately from
the tags used to render damage effects.

`.vwp` vehicle weapon files use the same block-entry rows and
form: each weapon block has **General**, **Flight & Targeting**, **Damage & Ammo**,
**Size & Collision**, and **Visuals & Effects** tabs, with effect/shader/sound/model
refs, fractional damage values, and `homingFOV` range validation. `.sab` lightsaber
files also use block-entry rows and form tabs: each saber block has **Identity**,
**Blades & Colors**, **Combat**, **Behavior Flags**, **Animations**,
**Visuals & Effects**, and **Sounds** tabs, with enum choices for saber
type/color/style, repeated Force restrictions and styles, indexed blade length/radius/color slots 2–8, secondary
`damageScale2`, effect/sound fields,
and model/skin/shader/effect/sound/saber refs that autocomplete from loaded
assets. Indexed blade fields for blades 2–8 stay hidden until `numBlades` covers
that slot. `.jkb` bot personality files are whole-file entries with **General**,
**Personality**, and **Force** tabs for the `GeneralBotInfo` fields, a **Weapon Weights** tab for the
`BotWeaponWeights` block, an **Emotional Attachments** raw-text tab, and a **Chat**
raw-text tab listing the chat groups after `BEGIN_CHAT_GROUPS` (one chat line per
line). For `.jkb` bot files, the **Force** tab parses OpenJK's packed
`rank-side-<18 digits>` `forceinfo` value into a force rank selector, a Light/Dark
side selector, and one level selector per power in OpenJK `FP_*` order. It shows
the packed value live, the total points used against the rank budget, and warnings
when powers do not match the selected side or exceed the budget (OpenJK zeroes
opposite-side powers and trims excess powers on spawn; the stored rank is replaced
by the server's `g_maxForceRank`, and for non-Siege bots OpenJK then forces some
powers to level 3: always Push and Pull, Absorb for light-side bots, and (at bot
skill 4+) Heal/Protect or Grip/Lightning/Dark Rage/Drain). A malformed token is
reported and left byte-exact until you change a control, which writes the canonical
22-character value. `camper` is a three-way mode (0 never, 1 tactical, 2 always),
`EmotionalAttachments` is read only in the plural form and capped at four entries,
and chat groups only count exact section names (`BelovedKilled`, not
`Beloved Killed`) after `BEGIN_CHAT_GROUPS` (8192-byte buffer, 128-character lines).
For `.mbtc` team files
the form edits the top-level team fields (**Team** tab,
with **Classes Allowed** as per-bit checkboxes), then a **Classes** tab that lists
only the classes and subclasses present in the file under their parent class.
New entries use class slots 1 through 6 and subclass slots 1 through 41.
Existing higher slots remain in the file. Missing classes/subclasses can be added with the **Add class** / **Add subclass**
buttons or the right-click context menu, subclasses can be dragged by their handle
onto another class or moved by focusing
the handle and pressing **Enter** to choose a class, and items can be removed from the context menu or the Remove
button; class and subclass rows also have an **Open** button for the matching
`.mbch`. A **Preview** tab shows the resolved icon and name for every class and
subclass in a grid; clicking an icon opens the matching `.mbch` in the form view.

For `.scl` JA siege class files the form edits the `ClassInfo` fields in
**Identity**, **Stats & Balance**, **Weapons**, **Force Powers**, **Saber**,
**Class Flags**, and **Description** tabs; the top-level `description` string is
edited in the Description tab, and the Identity tab lists referencing `.team`
files and `.siege` maps. Force power levels accept 0–5 in JA class files, and
`0` is accepted as the no-weapons/no-powers sentinel. For `.team` JA siege team
files the form edits the top-level **Team** fields and a **Classes** tab with
class slots 1–16 naming loaded `.scl` classes; there are no subclass slots, and
the Classes/Preview tabs open the matching `.scl` files. JA `.scl` files must be
under 4096 bytes, `.team` files under 2048 bytes, and `.siege` map files under
16384 bytes (32768 in MB2 profiles); the form header shows the byte count against that limit.

For `.siege` JA siege map files the form has a **Map** tab for `missionname`,
`mapgraphic`, radar bounds, `roundbegin_target`, `preround_state`, `countin_time`, and in MB2
profiles `MBModesAllowed` (deprecated: the game no longer reads it, but it is kept); a **Team
Names** tab for `Teams` `team1`/`team2`; **AutoMap**, **Help Icons**, and
**Levelshot Descriptions** tabs with numbered block lists; and a **Teams** tab
listing one section per team block named by `Teams` (`Rebels`, `Imperials`, or
translated names such as `@SIEGE_*`). Each team section edits its objective
count, timer, `UseTeam` theme (suggesting loaded `.team`/`.mbtc` names),
`TeamIcon`, colors, round text/sounds, briefing, and its nested `Objective1..N`
blocks (goal text, messages, target, graphics, map icons, and map position).
Team sections themselves cannot be added or removed from the form; objectives
can be added and removed. The radar bounds and the **AutoMap**, **Help Icons** and
**Levelshot Descriptions** tabs are Movie Battles II additions that Jedi Academy does
not read, so they only show in MB2 profiles; other profiles can still edit them in **Raw**. `UseTeam` references still feed the **Used by maps**
linkage, and the `levelshot`/automap/help-icon graphics use shader suggestions.

For round targets, objective targets and Help Icon `end0` through `end3`,
the form suggests entity names from `maps/<map>.ent`, falling back to the
BSP entity lump if the entity file is absent. The hint names the source.
Each choice includes the number of matching entities and their class names.
In a list separated by `|`, put the caret in the target you want to replace.
You can always type a value, including one missing from the map.

For SWGL `.wpn` files each weapon is one row. **Weapon**, **Scope**, **Ammo & Sounds** and
**Ammo Pool** hold the weapon's own values. **Main Attack**, **Alt Attack**, **Scoped Main Attack**
and **Scoped Alt Attack** each edit one `attackDefinition` block. A tab for an attack that the file
does not have is empty, and its first value adds the block. To remove an attack, delete its block in
**Raw**. An empty field usually means that the game takes the value from the **Base Weapon**.
**Main Attack** shows the effective damage, fire interval, ammo per shot
and spread below the authored fields. An omitted value or zero follows
the loaded **Base Weapon** chain for that field. The grid shows damage
and interval with their source classes. A missing base or cycle leaves
unresolved fields unavailable. Browsing never copies values into the file.
JediEdit does not save a weapon with an unknown attack name, a missing brace or no
**Weapon Class**. SWGL's own `weapons.dat` can also contain `attackDefinition` blocks. Edit those in **Raw**.

In SWGL profiles, other forms can use these weapons by their **Weapon Class**. NPC **Weapons**, the
`items.dat` **Tag** and the `.wpn` **Base Weapon** list the classes from loaded `.wpn` files and
`weapons.dat`. A weapon that already has a `WP_*` name is listed under that name only. A class marked
**(not loaded)** is in the file you are editing, but no loaded file defines it. **Base Weapon** shows a
note instead. Start a **Weapon Class** with `weapon_`: the game loads other names, and NPCs and base weapons
can use them, but `items.dat` cannot. JediEdit warns about them. **Go to** opens the
weapon. If a `.wpn` file changes a weapon from `weapons.dat`, it opens the `.wpn` file. **References** on a
weapon lists its NPCs, items and dependent weapons, and the `NPC_Weapon` keys of `.ent` files.

Select a vehicle or weapon in the grid to open or create its companion above the form tabs.
**Open NPC** jumps to a loaded NPC with the vehicle's name, or a `CLASS_VEHICLE` NPC whose
**Player Model** names that vehicle. **Open ITM** jumps to the block that sets the pickup's
weapon tag in a loaded `.itm` file or `items.dat`. Editing **Weapon Class** updates the button.
If no match is loaded, the button offers to create a file.

To go back, use **Open VEH** on an NPC form or **Open WPN** on a SWGL pickup form.
These buttons appear only when the profile contains a matching definition. For a vehicle NPC,
JediEdit follows **Player Model** or uses the NPC name when the model is blank. For a weapon
pickup in `.itm` or `items.dat`, it follows **Tag**, including built-in `WP_*` names and inherited
tags. A loaded `.wpn` override takes precedence over `weapons.dat`. Navigation keeps unsaved edits.

- **Create NPC…** on a `.veh` form uses the vehicle block name for both the NPC name and
  **Player Model**. It sets **Class** to `CLASS_VEHICLE`, sets both teams to neutral and copies
  positive integer width and height values when present. Save it in `ext_data/npcs/`.
  For Windows device names such as `con`, JediEdit suggests `npc_con.npc` and keeps the NPC name `con`.
- **Create ITM…** on a SWGL `.wpn` form uses **Weapon Class** (for example, `weapon_scout`)
  for both **Classname** and **Tag**. It creates an `IT_WEAPON` pickup with count 1 and copies
  the weapon model and icon when supplied. Save it directly in `ext_data/`. The button appears
  only in SWGL when **Weapon Class** starts with `weapon_` and has a valid name after the prefix.

For a PK3 entry, the dialog looks for the recommended folder beside the archive. If the suggested
folder is missing, the dialog starts in the last export folder or your Documents folder.
Review the destination before saving. Different mod folders can use the same filename.
JediEdit saves and opens a new loose file. Existing files are never overwritten.
The new file uses current form values. Save any edits to the source separately.

SWGL reads `.itm` files after `items.dat`, and both have the same form. A built-in **Item Name** changes
that item, so the block only needs the values that differ. Any other name adds an item, which needs a
**Classname**. A `.wpn` weapon gets a warning when no loaded `.itm` file or `items.dat` has an item with
the **Type** `IT_WEAPON` and the weapon's class or `WP_*` name as its **Tag**. NPCs can use such a weapon,
but maps and the `give` command cannot refer to it by name. Load the mod's item files together with
its weapons. Stock weapons are only checked when an `items.dat` is loaded.

The `.mbch` **Identity** tab lists every `.mbtc` that references that class and
every `.siege` map that uses it (through its teams), with clickable entries that
open those files in the form view; the `.mbtc` **Team** tab shows the same
clickable `.siege` list. When `.siege` files are loaded, the form header shows
**Used by maps** for the selected entry: directly for `.mbtc` and `.team` files,
and through the team→class chain for `.mbch`/`.scl` files. These links include unsaved edits.

- **Edited** marks a field changed since the form opened. Typing its starting
  value back clears the marker. An invalid field shows its error in that space.
  The header says **Unsaved changes** or **No unsaved changes** for the whole
  file, even after reopening the form. Saving a copy leaves the original's
  changes pending. The form header also shows **Validation errors** or
  **Warnings** badges and the byte count. Section tabs wrap and scroll to keep
  the selection in view. In a small window, forms with many sections show a **Section**
  list instead.
- `.mbch` classes get a warning when an ability such as `MB_ATT_BARGE` or
  `MB_ATT_SELFEXPLODE` has no class special binding. Set one of `special1`–`special4`
  or `meleeSpecial1`–`meleeSpecial4` to the value named in the warning. Default
  specials of the `MBClass` count as bindings.
- The `.mbch` **Weapon Flags** tab has one row per weapon, followed by abilities such as
  the wrist laser and Force Lightning. Each row shows the flags that are set. Click it to
  change them. Hover over the name to see the key it writes.
- Hover over a flag checkbox to see what it does. Class flags marked
  **(incomplete)** are accepted by the game but have no effect in the checked source.
  Clearing every box in an existing list writes `0`, meaning none.
- The class special fields are dropdowns. Specials that do nothing or have known
  faults in the checked game source come last, marked **(incomplete)**. To go back
  to the default special of the `MBClass`, delete the line in the raw text.
  Choosing **None** leaves the slot empty instead.
- **Regenerate description** writes a summary of the class into the `.mbch` description:
  health, weapons, items, powers, attributes and skills. Your own text stays below a
  **Details:** line. If JediEdit did not write the existing description, all of it is kept there,
  so remove an old handwritten summary, or one from an earlier JediEdit version, yourself. Later runs replace only the generated part,
  including changes made to its lists. A summary without lists or a **Details:** line is
  only recognized while the class name above it is unchanged. After a rename, remove it yourself.
  A heading such as **Weapons:** without list entries below it counts as your own text.
- Conditional fields appear only when their rule holds; variant slots (for example
  `model_2`) appear only after the previous slot is filled. Hidden fields are not
  discarded and keep their values.
- Clearing a number removes its line, because the game would read the next line as the
  value. So does unticking everything in an attribute list. A comment on that line is kept.
  Cleared text fields are written as `""`.
- When a key appears twice, the form shows and edits the one the game uses: the first in
  class, team, siege and bot files, and the last in files with one entry per block, such as `.npc`.
- Block-list tabs have **Add instance** and **Remove** buttons for repeated blocks.
  Adding uses the first free number. Removing a `WeaponInfo`, `ForceInfo`, `AutoMap` or
  `desc` block renumbers the ones after it. `Objective` and `HelpIcon` blocks keep their
  numbers, because maps and other files refer to them.

Changing fields never rewrites tokens you did not edit. Authored casing, token
order, spacing, and omitted level suffixes are preserved until you change that
field. The form shows an `.mbch` attribute without a rank as rank 3 and a Force power
without a level as level 1.

#### Rend2 materials

Rend2 can read a `.mtr` file instead of the `.shader` file with the same path
and name. The two can come from different archives. The `.mtr` replaces the
**whole** file, so materials it leaves out do not exist in Rend2. An empty
`.mtr` is ignored. One without a matching `.shader` is never loaded, but you
can still edit it. Classic and Vulkan read only `.shader` files.

**Diagnostics** on either file shows which definition Rend2 uses, whether its
stages differ and which materials are missing. **Go to** opens the other
definition. JediEdit never creates or merges the counterpart for you.

**Preview** starts with the selected definition, on Rend2 for a `.mtr` file.
Change **Game renderer** to see the definition another renderer uses for the
same name. Your choice stays for the next materials. The file the definition comes from
appears below the renderer. For models, the status lists materials taken from `.mtr` files.

#### Rend2 lighting

Lighting is experimental and has not been compared with the game. On Rend2, the
preview lights stages with `rgbGen lightingDiffuse`, `vertex` or `exactVertex`,
stages combined with `$lightmap`, and model surfaces without a shader. This also
applies to ordinary `.shader` files. Use **Light direction** and **Light height**
to move the light and **Reset light** to restore it. The files stay untouched.

| Input | Directive in the stage | Found by name |
|---|---|---|
| Normal | `normalMap`, `normalHeightMap` | `_nh`, then `_n` |
| Specular and gloss | `specularMap`, `specMap` | `_specGloss` |
| Roughness, metalness, occlusion | `rmoMap`, `rmosMap` | `_rmo` |
| Occlusion, roughness, metalness | `ormMap`, `ormsMap` | `_orm` |
| Metalness, occlusion, unused, roughness | `moxrMap`, `mosrMap` | |

For `gfx/hilt.tga`, Rend2 looks for `gfx/hilt_n`. The material preview lists the
maps of the selected stage and says which ones were found by name. The model viewer
lists them below the model. A missing map that the stage names is a warning in
**Diagnostics** and the preview uses a neutral value. A missing optional map is not.

`normalScale` belongs after `normalMap`. Values such as `roughness`, `gloss` and
`specularScale` only count after `specularMap`, or with a packed map set to
`$whiteimage`. A warning names values that Rend2 ignores.

The preview light replaces baked map lighting. Reflections, shadows, parallax and
dynamic lights are not shown. Edit the inputs in **Raw**.

#### Effects

An `.efx` form has a **General** tab and one tab per primitive, such as **Particle 1** or **Sound 2**.
The number is the position in the file. To add a primitive, choose its type and select **Add primitive**.
**Duplicate**, **Move up**, **Move down** and **Remove** act on the selected tab. Other primitives,
comments and unknown blocks stay as they are. The form shows the fields the type uses, plus any others
the file already has.

- **Ranges** have two boxes. Leave the second one empty for a single value. The game picks a random
  value between both. Vectors and colours have three boxes for each end. They are written once all
  three are filled in. Colours go from 0 to 1 and show a swatch.
- **Colour**, **Opacity**, **Size** and **Length** have a start, an end, a parameter and flags. A
  missing group is added with its first value. The end only counts with a flag such as **Linear**.
- **Shaders**, **Models**, **Sounds** and the effect lists take several names. The game picks one at
  random. Names that are not loaded stay editable.

**Diagnostics** warns about shaders, models, sounds and effects that are not in the profile. For nested
effects it shows the path, such as `a → b → gfx/none`. It also reports effects that start themselves
again. Open the base game's PK3s too, or their assets count as missing.

If a group or a flags line appears twice in a primitive, the form edits only the last one and Diagnostics
asks you to merge them.

The **Preview** tab plays the selected effect and updates after each edit. Nothing in it changes the file.

- **Primitives** opens the list of primitives. Clear a box to hide one, or select **Solo** to see it alone.
  Gold marks show spawns and blue bars show sampled lifetimes. **Previous** and
  **Next** pause on an event and select its primitive. Simultaneous spawns
  follow file order. Loop wraps across the displayed events. The timeline
  covers up to 30 seconds or the first 8,192 top-level spawns.
- Expand **Spawn details** after stepping. Choose a child to see its trigger,
  sampled values and chosen shader or model. **Select source warning** puts
  its warning first for **Form** or **Raw**. The counters report live copies
  and omissions caused by simulation, recursion or drawing limits.
- **Play effect sounds** is off at first and appears when the effect or an effect it starts has sounds. The line
  below it names the last sound that playback reached, also while sounds are off. The **Seed** picks the sound
  from a list. Up to 16 overlap. Sounds reached while the files load play once ready. Pausing, seeking and
  hiding the preview silence them and cancel pending sounds.
- **Guides when paused** draws origins, directions, paths, traces, collision
  normals and light radii for visible primitives. Missed traces are red.
- **Restart**, **Loop**, **Speed** and the timeline control playback.
- **Options** has **Repeat**, **Floor**, **Impacts** and **Seed**. **Repeat** plays the effect again after
  its repeat delay, as an effect that loops on a map.
- **Seed** picks other random values. The same seed always looks the same.
- **Floor** shows a surface that receives the lights. It starts switched on if the effect has a light.
- **Impacts** lets the floor stop what falls on it. This also starts impact effects and shows decals.
  **Height** is the distance between the effect and the floor. **Point at the floor** turns the effect around,
  so that a traced line can hit it. A primitive only collides if it has the flags `usePhysics` and `expensivePhysics`.
  Set **Slope** in degrees or enable **Wall** and set its distance. **Aim at
  wall** takes precedence over pointing down. The nearest valid contact
  determines the trace endpoint, bounce, decal or impact effect.
- **Game renderer** uses the materials that this renderer reads.

The preview also plays the effects that a primitive starts, with your unsaved edits. Hiding the primitive hides them too.
It warns about missing effects and about effects that start themselves. Those stop after 8 nested effects.

Another effect starts in the middle of the view, at about the same size as every other effect. Edits keep how far you
turned and zoomed. If the effect has more copies than the preview can show, the line with the graphics card says so.

Wind and tumbling paper use approximate seeded motion. The test planes
stand in for map geometry. Sounds do not play and the camera does not shake.

#### Preview window

**Open in window** follows your selection while you edit. For models it moves
the existing view and controls together, keeping the pose, attachment, skin
and camera. Press **Escape** to close it and return the controls to Preview.
**Pin** keeps the current preview when you select another row. A pinned effect
keeps its definition while its materials follow shader edits and reverts.
Switching profiles clears the pin.
**Always on top** applies to this window where the host supports it.

In the effect and shader players, **Capture** saves a transparent PNG or
copies it to the clipboard. It holds the displayed sample during readback,
includes the visible effect floor and excludes controls and inspection guides.
Playback resumes if it was running. Additive light can look different on
a bright background.

For shader and effect warnings, choose a source in the list below the player.
**Form** opens its stage or primitive. **Raw** selects the corresponding block
in the file. A stale warning or a missing nested file shows an explanation.
Finish pending edits before navigating.

### Raw tab

The raw tab shows the full file text. Edits apply when the text box loses focus
and mark the file as modified. Form edits and raw edits stay synchronized:
switching between tabs does not overwrite one with the other. Selecting a row that
stands for one block of a file, such as an NPC, material or item, scrolls the text
to that block.

Open `.icarus` sources in **Raw**. For a `.txt` script, check **Treat this
text file as ICARUS** for the loaded file. Click a delimiter diagnostic to
jump to its line and column. An unclosed string ends at the first unescaped
line break so checking can resume. The editor never executes scripts.

For `.dat` files other than `items.dat` and `weapons.dat`, the raw tab is read-only so text edits cannot corrupt a format
that is not edited as text. Non-text `.dat` files (binary payloads) are not loaded
as editable entries, and malformed deeply nested input is preserved verbatim
instead of being parsed into a broken tree.

### Diagnostics tab

Diagnostics show issues with severity, a stable code such as `JE3006`,
location, and a fix button when available. Activating a location (Enter) jumps
to its field in the form, or to
the exact line in Raw when the field is hidden; Alt+Left returns to the
diagnostic. A severity choice and a text filter narrow the list. The tab is
hidden when there are no issues to show.

For a `.siege` map, Diagnostics follows each `UseTeam` and shows issues in
the team file itself and in its classes.
You can also check a team directly. A `.mbtc` includes its `.mbch` classes and
subclasses, and a `.team` includes its `.scl` classes. Each class appears once
even if several slots refer to it. Filter by filename or select an issue's
location to open the team or class and fix it there. A missing team or class warning
means the reference could not be resolved in the loaded profile. Check that
all relevant files are loaded before changing the reference.

[Profile diagnostics](#profile-diagnostics) lists issues under their original
files. Checks include:

- duplicate keys inside a block or duplicate block instances; the fix keeps the one the
  game uses,
- keys without a value in class, team, siege and bot files,
- gaps in numbered blocks, which make the game skip the blocks after the gap,
- files in UTF-16, which the game probably cannot read,
- unknown keys (with a "did you mean" suggestion when close to a template key),
- invalid values (enum tokens, numeric ranges, duplicate quotes, levels above the
  allowed maximum, invalid booleans),
- the 16,384-byte `.mbch` file limit and separate limits for `ClassInfo`
  (under 8,192 bytes), each `WeaponInfo` (under 4,096), each `ForceInfo`
  (under 2,048) and individual parsed values (under 2,048),
- names the game does not know in `WeaponBasedOff`, custom skill slots and animation
  fields (animation names are checked in Jedi Academy and MB2 profiles),
- a block with no closing brace,
- line layout: a warning when the game still reads the file as intended, such as `100//note`, and
  an error when it does not, such as a second key on a line of a class or vehicle file, an
  unquoted value with spaces, or text after a closing quote. **Split lines** and **Add space** fix
  the layout,
- a comment between a block's name and its `{` in a class, team or siege file, because the game
  then ignores the block, and a value there with no closing quote, which stops the game,
- `//` inside a quoted value of a class, team, siege or bot file, because the game cuts
  the value off there,
- unrecognized top-level text, which is preserved verbatim.

Fixes operate on the parsed document and mark the file edited; nothing changes
until you apply a fix or edit a field.

### Export a diagnostic example

Choose **Example…** or press **Shift+Enter** on a diagnostic location to preview
a smaller file that produces the same code for the same key. The preview
identifies the retained value or block structure. Review the full text before
sharing. Names, values and comments can remain if the check needs them.
**Export example…** scans the encoded bytes again and writes only to a new file.
The original stays unchanged. Examples are unavailable for reference checks,
unreadable members, vehicle checks JE3034–JE3037, unrecognized text, unexpected
or empty lists and whole-file size limits. Hover over a disabled button for the reason.

### Profile diagnostics

**Diagnostics…** on the ribbon opens a window with the problems of every file in
the profile, grouped by file. It reuses the checks behind the grid badges and
includes rows the current filter hides. It has its own severity choice and text
filter, which also finds file names. While background checks are still running
the list says it is incomplete, and it keeps at most the first 10,000 problems.

The window can stay open while you edit. Activating a location opens the entry in
the main window and checks its file again first, so a problem an edit already
removed is reported instead of jumped to. Alt+Left returns to the row in the
window. The window is disabled while the main window shows a dialog.

**Fix safe issues…** previews the fixes that have
one possible result across the profile, grouped by file with their old and
new text. Unticking a fix leaves it out; spelling suggestions, removals of
differing values and `//` that the game reads as part of a value stay single
fixes. The button waits until the background checks are done. Applying works one
fix at a time and checks the entry again before each, so a fix an intervening
edit made stale is skipped and reported instead of applied. **Cancel** stops
a long batch and keeps the fixes made so far. To apply another selection, choose
**Undo batch** first or open the preview again. Files stay unsaved, and **Undo batch
fixes** in the window restores every file of the last batch to its
pre-batch text. Choose it again to undo the batch before it, up to ten batches.
Files that changed since are left alone and named in the status bar.

The code identifies the kind of problem, so the same problem keeps the same code
in the form, Diagnostics, the save check and MCP results. See
[Diagnostic codes](diagnostic-codes.md) for the full list.

## Create a class from an existing one

Select a loose or archived `.mbch` and choose **New class from selection…**.
Enter the new `ClassInfo` name, then choose a new loose `.mbch` file. Both the
class name and the filename without its extension must be unique across the
names and filenames of loaded `.mbch` and `.scl` files. Case differences do
not count. The new name and filename can match each other.

The copy includes unsaved edits and keeps the source encoding. JediEdit runs
the usual save checks, then opens and selects the new file. The source keeps
its unsaved changes. Add the new class to a team separately if needed.

## Unsaved changes and saving

Edited files are tracked in memory. The status bar shows how many unsaved files
exist (a file with many rows counts once), and **Changed only** filters the grid to them.
Copies and exports leave the original edited.

Select rows with **Ctrl+click** or **Shift+click** and choose **Save…** (Ctrl+S).
The dialog starts with those files, counting multiple entries from one file once.
Click files to add or remove them. **Select all changed** replaces the selection
with every edited file in the profile, even on other tabs or hidden by filters.
**Restore selection** returns to the original list. Saving includes the field
you are typing in.

Set **Save in** directly or choose **Browse…** for a folder. JediEdit remembers
the last successful export folder for each profile. For a single output, edit
**File name** or use the first available suggestion (for example,
`name_edited_2.pk3`). If your typed name is taken, choose the suggested
alternative or enter another name. Names are checked without regard to case.
Keep the suggested file extension. Until you choose or type a folder, the
default follows the selected source if there is no remembered folder.
A failed export keeps the Save window open.

Choose **New PK3 · selected files** to combine files from different sources,
or **Loose files in a folder** to write the same paths as separate files.
Both show a preview. If two files have the same game path, deselect one.
For loose exports choose a folder where none of the output files exist.
Use **View conflicts…** to see which paths are blocked.
Each file is written atomically. If a later write fails, earlier files remain.

To put an override into a copy of an existing mod, choose **New PK3 · merge
with base** and **Choose PK3…**. The base can be outside the profile.
For example, select a class and choose the mod archive, then check the
`ext_data/mb2/character/` path and filename. **Replace** means a matching
path (ignoring case and slash direction) will use the previewed bytes in the
new archive. **Add** means the path is new. Included dependencies follow the
same rule. Check these labels before choosing **Create merged PK3**.
Other members come from the base on disk. Neither the base nor the selected
originals change. Repeated folder entries and unrelated names with trailing
dots or spaces are preserved. Unsafe paths, duplicate files and file/folder
conflicts block the merge, including collisions after trimming dots and spaces.

**New PK3 · full source archive** is available for files from one archive.
It copies all members, applying just the selected edits. **Single loose copy**
lets you rename one loose file. **Overwrite loose originals** confirms each
replacement separately. Cancel stops the remaining writes.

A text check blocks game
load errors and unencodable edits, and asks before continuing with other errors.
**Overwrite loose originals** uses only the blocking checks and its overwrite prompt.
The checks cover every entry in each affected file.

| Action | What gets written | Checks | If the source changed | What stays unsaved |
| --- | --- | --- | --- | --- |
| Save a loose copy | Current file, suggested as `name_edited.ext` | Text check | Uses the editor snapshot. Choosing the original path offers a switch to Overwrite. | Original stays edited |
| **Overwrite** | Original loose file | Blocking text checks and explicit overwrite confirmation | Warns about changed, missing or unreadable originals. A further change before writing blocks the save. | Clears edits to this file |
| Merge with base | A copy of the selected PK3 with previewed additions and replacements | Text checks and unique, safe paths | Recheck base size, modification time and replacement paths | All edits |
| Full source archive | Entire source archive with selected edits applied | Text checks on the selected file and edits, unambiguous edited paths and checksums | Missing or changed edited members block saving. Confirm other changes to include them. Further changes during confirmation block saving. | All original edits |
| Assets mixed save | Loose copy or new archive with staged changes and text edits | Review conflicts, replacement sources and text in its destination format | Reload changed sources before retrying | Text edits remain. Successful saves clear that source’s staging. |
| Model editor **Save new PK3** | A new PK3 containing the source archive with the GLM replaced or, for a loose model, only the GLM under `models/` | Applied change, valid path and unique archived model | Changed or missing archived GLM blocks export. Other members come from disk. Loose models use the editor snapshot. | The model editor closes after export. Text edits stay unsaved. |
| Selected files to PK3 or folder | Reviewed snapshot of selected files and optional dependencies | Text checks, paths, size limits and dependency warnings | Uses current editor text for the root. Preview verifies archived dependencies, checks unedited loose text and reads loose binaries afresh. | All edits |

New archives require an unused filename. Unedited members copy unchanged.
Plain ASCII uses Windows-1252. Invalid original bytes can be copied intact,
but editing such a file can block saving. Overwrite checks the confirmed bytes
again just before replacing the file. A concurrent write in that final instant
can still be lost.

For a single file in a package or folder, check the game path and choose **Update preview**
after changing it. **Include referenced dependencies from this profile** is off by
default. It follows recognized links recursively and adds each whole file once,
including other entries and their edits. Review sources, sizes and referring paths
before sharing. Unresolved references stay external. The preview allows 512 MiB
total and 64 MiB per binary asset. The preserved base archive is outside these preview limits.

- Saves write atomically (temp file, then move). A dialog explains any save that fails.
- Copies and new pk3s are written in the background, and the status bar shows **Saving…**.
  The Save window stays open with its controls locked during the write. It shows
  progress and **Cancel save** for archives. Closing the main window waits for the
  save to finish. While a new pk3 (or an Assets copy) is being
  written, the status bar shows uncompressed bytes written and a **Cancel save** button;
  canceling deletes the temporary file, keeps your edits and staged changes, and leaves a
  close request open. Once the finished file is being moved into place it can no longer be
  canceled. The Assets window shows the same progress with its **Cancel operation** button.
  If two new pk3s are written at once, the status bar shows the newer one first.

These problems block saving:

| Format | Must not be blank or missing |
| --- | --- |
| `.mbch` | `name`; in each `WeaponInfo`: `WeaponToReplace`, `WeaponBasedOff`, `NewWorldModel`, `NewViewModel`, `Icon`; in each `ForceInfo`: `ForceToReplace`, `Icon`; in custom builds, `c_att_names_N` and `c_att_ranks_N` for every `c_att_skill_N` line |
| `.mbtc`, `.team` | `name`, `class1`, and any other class or subclass slot that is present |
| `.scl` | `name`, `weapons`, `uishader` |

`NewWorldModel`, `NewViewModel`, `Icon`, `c_att_names_N` and `c_att_ranks_N` may be blank
(`Icon ""`), but the line must be there. MB2 then shows no model, or the default icon.

Saving is also blocked for a `.sab` `numBlades` outside 1-8, and in class and team
files for a known key with no value at the very end of its block, or a block with
no closing brace. These are the same problems the **MAJOR** tag marks.

Closing the window with unsaved edits offers three choices:

- **Save…** groups every edited file by source, asking where to put each loose file
  and each new pk3, then closes. The window stays open if you cancel a save, a save fails,
  or you edit a file while saving. Files already saved stay saved.
- **Discard** reverts all edits and closes.
- **Cancel** keeps the window open.

When the window stays open, **Changed only** turns on so you can find the edited files.

## Settings

**Settings…** has four tabs:

- **Appearance** — **Follow System** switches between Light and Dark and uses
  Dark when the system gives no preference. The seven Standard choices are
  Light, Dark, High Contrast Dark, High Contrast Light, Paper, Graphite and
  Midnight. Select a high contrast palette explicitly for stronger outlines.
  The nineteen Fun choices include Star Wars, Datapad, Dwarf, Elf, Wizard,
  Jedi, Sith, Imperial, Rebel, Retro Terminal, Art Deco, Mandalorian, Holocron,
  Tatooine, Hoth, Cyberpunk, Vampire, Synthwave and Goblincore.
  **Reduce decoration** keeps the colours and restores plain controls,
  dividers and headings. The raw editor keeps its own font. Changes preview
  instantly. **OK** saves them and closing without OK restores the previous
  settings. If the theme fails to apply on **OK**, no settings are saved
  and the status bar explains the problem.
  **Reset to Default** selects Dark, enables decoration and sets
  the raw editor font to 13 pt.
- **Defaults** — default root folder, default game kind for new profiles, and
  whether to re-open the last used profile at startup (enabled by default).
  **File size limits** sets the maximum for individual text files (default 16 MiB),
  `.map` sources in the asset inspector (64 MiB), and total uncompressed text
  loaded per PK3 (512 MiB). Choose 1–256 MiB per file and 1–4096 MiB per archive.
  Higher limits can increase memory use. Reopen files or reload the profile to
  apply new limits to existing rows. Profile loading uses the general text limit
  for `.map` files. The CLI and MCP server read the saved profile limits at startup.
- **Balance** — tune the weights, caps, and default levels used by the power
  estimate heuristic, with a live preview of the selected entry. **Reset to
  defaults** restores the built-in values.
- **Profiles** — add, edit, activate, or remove profiles; each row shows the game
  kind and game-folder path, and the active profile is marked and summarized in
  the footer. The profile editor only shows the required-name error after you
  edit the name or attempt to save.

Settings are stored in `%AppData%/JediEdit/settings.json`. A missing or corrupt
settings file falls back to defaults; the application reports when settings cannot
be saved.

### Custom themes

Open **Settings → Appearance**. Click a tile or browse with the arrows and
press **Space** to preview. **New copy** starts from the previewed palette.
Follow System copies the current Light or Dark palette. Name the copy, choose
a style and expand **Pick RGB** or type a hex value. **Reset** shows the
inherited value. **Reset all** returns to the base and **Restore start**
undoes the draft, including its name. Check **Contrast ratios** for the
tested pairs. Each pair below its minimum is marked **Fails**. High contrast
bases require 7:1 for primary text on the main surfaces. Invalid input keeps
the last readable sample and blocks saving.

**Save theme** writes a local file. Select a custom tile to **Edit / rename**
or **Delete** it. Names can repeat. Check the file ID when confirming.
If the file changed elsewhere, reload before deleting. Deleting the selected
theme previews Dark.
**OK** saves the selection. Cancelling Settings restores the previous choice
using its latest saved colours. Files saved or deleted remain changed.

**Export** writes all twelve colours and the bundled style ID to a portable
JSON file outside the library. **Import** opens a draft for review. If the ID
already exists, choose **Save with new ID** to keep both or **Save theme** to
confirm replacement on save. Use **Reload** after external changes. Missing
or invalid choices use Dark until restored or replaced. Check the filenames
and errors in Appearance, repair the file and reload.

Each local file is UTF-8 JSON up to 64 KiB in the `themes` directory beside
`settings.json`. Use a lowercase UUID plus `.json` as the filename. Settings
stores `custom/<uuid>`. For example, save the following as
`85ccbe2a-e13c-4024-9496-a16ec55deb29.json` or import it from elsewhere.

```json
{
  "version": 1,
  "id": "85ccbe2a-e13c-4024-9496-a16ec55deb29",
  "name": "Ocean",
  "baseTheme": "dark",
  "style": "sith",
  "colors": {
    "BgWindow": "#081822",
    "Accent": "#36D9C4"
  }
}
```

Use a printable name of 1–80 characters and a built-in palette ID as
`baseTheme`. Omit `style` to inherit it, choose `plain`, or use a Fun ID
of the same light or dark variant. The `colors` object accepts any subset of
`BgWindow`, `BgPanel`, `BgSurface`, `BgField`, `FgPrimary`, `FgSecondary`,
`Accent`, `AccentForeground`, `Danger`, `Warning`, `EditedTint` and
`BorderSubtle`. Values use opaque `#RRGGBB`. Unknown fields are rejected.

## Power estimate

MBCH, SCL, NPC, VEH and WPN have separate estimates. In **Settings > Balance**, select
the format to review component contributions, omitted inputs and settings.
Reset restores only that format. Scores are editor estimates and should
only be compared within the same format.

NPC scores each named block independently. Defaults give 0.1 points per
health or armor unit, 0.03 per run speed unit, 3 per reaction or aim rank,
2 per movement, evasion or Force rank and 1 per aggression rank. Each
distinct weapon or saber adds 6. The default caps are 600 health, 400
armor, 500 run speed, 5 each for reactions, aim, movement, evasion and
aggression, 24 combined Force ranks and 3 distinct weapons or sabers.
Cosmetic fields add nothing. Omitted inputs contribute zero for NPC and VEH.

VEH divides armor points, shield points, maximum speed in game units per
second and distinct weapon count by the role baselines below. Each ratio
is capped at 3 and weighted by 30, 15, 20 and 20 points respectively.

| Role | Armor | Shields | Speed | Weapons |
| --- | ---: | ---: | ---: | ---: |
| Fighter | 1100 | 500 | 2950 | 2 |
| Walker or deka | 3300 | 150 | 305 | 2 |
| Speeder | 600 | 150 | 900 | 1 |
| Animal or flier | 350 | 150 | 350 | 1 |
| Other or missing | 1000 | 250 | 500 | 1 |

Primary, secondary and turret mounts sharing a weapon count once. Link
flags add no damage bonus. Both estimates count declared equipment by name
even when an asset is unavailable. Balance lists unresolved references.
Weapon damage and firing rate are outside these estimates.

WPN uses primary, unscoped player fire. **Damage/s (est.)** is damage
per shot × 1000 ÷ milliseconds between shots. It assumes continuous firing
at that interval for all firing modes. Burst timing, input delays, charge,
alternate and scoped attacks, splash and NPC damage are excluded. A dash
means the damage or positive interval could not be resolved.

**WPN Power** uses the unrounded damage rate once. It adds no separate
damage or firing-speed points. The initial weights are 0.2 per damage/s
up to 1,000 damage/s, 10 per shot per ammo unit (1 ÷ energy per shot),
and 10 times the accuracy factor 1 ÷ (1 + spread in game units). Both
factors are capped at 1. Unavailable energy or spread adds no points.
Balance shows the resolved inputs, their sources and each contribution.
Adjusting weights leaves **Damage/s (est.)** unchanged.

SCL counts starting health and armor at full value and unused capacity at
half value. The initial weights are 0.2 for health, 0.15 for armor, 10 per
weapon, 4 per holdable, 6 per powerup, 3 per Force level, 4 per saber style
and 2 per class flag. A bare power defaults to level 3, an explicit zero
gives no points, and `FP_ALL` grants 18 powers at level 3. The result is
rounded once.

For classes with point buy, the grid compares the price of the skills with the points a player
gets, for example `42/45 pts`. The price is that of the most expensive selection the class
allows. It leaves out skills that exclude each other and, with **Single Specialization**, the
other pages. `OVER` means that a player cannot buy everything, which is normal for most classes.
For other classes it shows the tunable heuristic score from **Settings… →
Balance**.

## Known limitations

### Parsing and formats

- `.menu` files are not editable formats. The generic parser preserves them
  verbatim through raw tokens, but they are not offered as text files to open.
- `.c` and `.h` files are not editor formats.
- Shader directives without a dedicated form field remain editable in **Raw**.
- `[ ... ]` lists (for example in `.efx` files) are preserved verbatim as
  unrecognized raw token text and are not shown in a form.
- In unquoted values, `//` preceded by whitespace starts a trailing comment. Without the
  space (`100//note`) it is also a comment in class, team, siege, `.sab`, `.npc`, `.shader` and
  `.mtr` files. In other formats it stays part of the value, as in the game.
- Inside a block, an unquoted value ends at the closing brace. Paired braces such as
  `{EXE}` stay part of the value.
- Several keys on one line, such as `maxhealth 100 maxarmor 50`, are read as one value until
  you use **Split lines** in **Diagnostics**.
- Quoted values do not support escape sequences, matching the game parsers. A
  missing closing quote treats the rest of the file as part of the value.
- Mid-line braces such as `} else {` in C-like content are preserved as raw text
  and not semantically parsed.

### Editing

- Editing a flags field rewrites that field's value and may normalize casing and
  spacing. Fields with levels, such as **Attributes**, keep every entry you do not change
  exactly as written. Untouched fields are never rewritten.
- Regenerating a description uses the line endings of the file. If the file mixes
  them, the description uses CRLF.
- **Add instance** on a block-list tab appends the new block at the end of the
  file, after the description block; the game accepts blocks after `ClassInfo`.
- Junk keys from broken files (prose leaks, stray tokens) are preserved raw and
  not shown in the form.
- Asset autocomplete is limited to names discovered from opened pk3 archives
  (plus saber names); it is not a full model/skin/shader picker with previews.
- The [skill table](#point-buy-skills) estimates costs without simulating purchases.
- `WP_*Flags` / `AB_*Flags` keys bind through dynamic fields; full block-list
  binding for `WP_*Flags` blocks is not implemented.
- Grid filtering covers extension, name substring, unsaved edits and duplicate
  status. Advanced filter queries are unavailable.
- Map linkage is shown as **Used by maps** in the form, and compiled maps
  (`.bsp`) can be browsed as read-only rows, but there is no
  "show only classes used on this map" filter yet.

## Asset format tools

- In Raw, choose a source field and apply its value to change one saber authorization, sound setting, map name or supported animation event. Animation event fields show clip bounds when a matching animation.cfg is loaded beside the event file. Record numbers distinguish simultaneous events. Unrecognized layouts remain in the source. Use **Winning personality** on a bot to edit the active .jkb file. Choose **Return to bot** in General to revisit the same declaration. Bot forms share the .bot grid tab for botfiles/bots.txt and scripts/*.bot. Check warnings for repeated names or unresolved personalities, models and sabers.
- In the animation tools, choose a secondary clip, pin it, then select another clip and compare. The two columns show both timing summaries. The largest sampled difference uses joint positions. Clear clip comparison releases the pinned skeleton. Select an MD3 tag in the model tree to read its origin and axes for each frame.
- In the asset inspector, enter crop X, Y, width, height, output width, output height and opacity percentage as seven space-separated integers. Preview uses nearest-neighbor sampling. Change any input or choose Reset preview to discard a candidate. Close to discard or stage the preview, then use Assets to undo or save a copy.
- Replace checks RoQ chunk boundaries, dimensions and frame presence. Save verifies the new archive before publishing. These checks do not decode the movie.

- The first hex page shows available IBI, font and ROFF (.rof) details. OpenJK font checks use the active profile to find a direct image or single-stage shader atlas and report invalid rectangles and missing Latin-1 slots. RoQ replacement requires an active profile and header patterns observed in its sample archives. The first chunk must fit in the file. Export remains available for unknown or malformed movies. Header checks cannot establish playback support.
- Set **Skeletal converter** under Settings > Defaults > Local tools to the absolute path of a trusted [G2C CLI](../tools/README.md#two-bone-conversion-check). In Assets, select a CAR under models/ in a PK3 and choose **Build GLM/GLA**. Stage source changes first. The converter runs for up to five minutes using a temporary copy of the recipe and its dotXSI sources from that PK3.
  - Use a self-contained ASCII recipe like [twobone.car](../tools/fixtures/two-bone/models/players/twobone/twobone.car). Use unquoted models/ paths with letters, numbers, underscores and hyphens. The recipe must use $aseanimgrab and $aseanimconvertmdx_noask with -makeskel. Includes, external skeletons and base directory overrides are unsupported. The recipe limit is 1 MiB, with up to 256 XSI inputs and 64 MiB of sources in total.
  - The GLM goes beside the CAR and the GLA follows -makeskel. Both are checked before staging. Animation timing files stay unchanged. Use Undo to remove both changes or save a new PK3 to keep them. Rebuild after changing inputs or removing one output.
- Select an archived .map and choose **Build BSP** to run your configured q3map2 with the ja game and BSP stage in a temporary folder. The build has five minutes. A verified RBSP up to 64 MiB is staged under maps/ in the same archive. Sources below maps/ keep their subfolder, so maps/mp/name.map becomes maps/mp/name.bsp. Save a new PK3 to publish it. If the map or its configured inputs change before saving, revert the staged BSP and rebuild it.

- Configure an absolute FFmpeg path under Defaults and select a recognized RoQ. **Transcode** converts a local video to 30 fps RoQ with dimensions padded to multiples of 16. The five-minute run accepts outputs under 64 MiB. The profile checks also apply to converted files.

- Select an archived maps/*.bsp and use **Stage NAV** to choose its JNV5 output. The editor checks the map checksum and node layout and stages a sibling .nav. Changing the BSP before saving requires new navigation data.

- Select an archived .icarus and choose **Compile and stage IBI** to build its sibling .ibi using the local compiler settings. Stage any source edits in the asset browser first. A failed build keeps the last staged output. Rebuild after changing the script.

- For a recognized game DLL or Linux .so in the active profile, **Export build record** creates a JSON file containing the profile ID, game, module name and original SHA-256. Keep this record with your local build. Have the build fill `OutputSha256` with the uppercase hexadecimal SHA-256 of the finished binary. Place the record beside the binary, for example cgamex86.dll.json next to cgamex86.dll. **Link module** accepts the matching filename, architecture and revisions. Save writes a new copy or archive. The editor never loads the module. The record checks consistency and does not establish trust.
- For a map recipe preview, set a map build tool path and optional relative input paths under Defaults. Inspect a .map to review SHA-256 revisions of the map and resolved profile files. Additional inputs share a 64 MiB limit. The preview never launches the tool.
- Settings > Defaults > Local tools accepts an absolute ICARUS compiler path and one argument per line. For IBIze, keep the default input argument. Clearing the arguments restores it. Choose Check with local compiler in Raw. Select a line-number diagnostic to locate the error. Use {input} and {output} for temporary paths. Only run a trusted compiler. Checking a script discards its temporary output.
