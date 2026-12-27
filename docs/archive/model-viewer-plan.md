# Model viewer, shader editor and effect editor

[Remaining renderer work](../plans/renderer-compatibility.md) · [Plan index](../plans/README.md)

Historical implementation record. 01–13, R1, the R2 prototype selector, R3, R4, F1, F2, S1–S7, E1–E4, P1–P8 and C1–C3 are implemented.
Each ID represents one reviewable pull request. Keep the
original model IDs 01–13 stable. Dependencies determine merge order.
See the [UI mockups](../ui-design.md#planned-preview-workspace) and
[architecture](../preview-architecture.md).

For the combined demo, select a weapon, enable **Animate materials** and
**Test effects**, then choose a muzzle flash under **Weapon shot** and use **Replay**.
Renderer comparisons and the native Vulkan investigation remain open.

## Review rules

- Keep loaders and pose evaluation independent of Avalonia. Pass immutable
  mesh, material and pose data to the renderer. Keep GPU resources in the view.
- Preview the current in-memory selection. Preview controls never commit
  fields or mark files dirty. Explicit edits use the existing form, raw text,
  diagnostics and save paths. Test each editor with a no-op byte round-trip,
  one targeted edit, a raw edit and a save/reopen from loose and PK3 sources.
- Use synthetic fixtures in ordinary xUnit tests. Use `[CorpusFact]`
  only for rules that hold for any local file. Never commit game assets.
- Include the checks below in each PR and run `dotnet test JediEdit.sln`.
  For visual changes record platform, editor backend, target game renderer,
  game build and relevant settings, local asset path,
  expected result and observed result. Update the user guide as controls ship.
- Before porting code, record the exact upstream revision, file-level grant,
  notices and changes in [third-party notices](../../THIRD-PARTY-NOTICES.md).
  Check [MD3View](https://github.com/UberGames/MD3View) and
  [Blender Jedi Academy Tools](https://github.com/mrwonko/Blender-Jedi-Academy-Tools)
  per file. Use OpenJK and ModView for behavioral comparisons. Exclude
  GPLv2-only, unlicensed and unclear code from the combined application.

## Shared foundations

### 01. Resolve binary assets on demand

Extend AssetIndex and FileService to locate loose and archived assets by
normalized game path. Keep the original source and archive entry spelling.
Open only requested bytes, enforce read limits and reject path traversal.

**Review** — duplicate winners match GameProfile, including loose AddOrder.
Test mixed case, missing files, oversized streams and releasing archive handles.

### 02. Prove the viewport independently

Prototype Avalonia OpenGlControlBase with an asymmetric synthetic mesh, orbit,
pan, zoom and reset. Report unsupported graphics contexts without blocking editing.

**Review** — check winding, depth, resize, DPI, hide/show and disposal. Record
Windows, Linux and macOS results or gaps before choosing the final backend.

**Prototype results** — Windows ANGLE OpenGL ES 3.0 rendered the synthetic
crystals at 760 × 486 and 530 × 470 pixels. Framebuffer sampling found all
three colours and 16 depth bits. Hide/show and close/reopen produced new
frames. Automated tests check winding, projection and camera movement.
Linux, macOS, mixed-DPI transitions and graphics failure recovery still
need live verification. Keep the backend decision provisional.
This can proceed alongside 01.

## Game renderer compatibility

Keep two choices separate. **Game renderer** selects the material and lighting
behaviour to preview. **Editor backend** identifies the graphics API actually
drawing the frame. The current prototype uses OpenGL or OpenGL ES. A Vulkan
game preview drawn through OpenGL must say so. Changing the editor backend
alone cannot reproduce a particular game's renderer.

| Game renderer | Preview goal | Comparison fixture |
|---|---|---|
| Classic (default) | Establish the baseline for ordered `.shader` stages, skins, alpha and additive blending. | A textured hilt, transparent surface and animated glow. |
| Rend2 | Resolve `.mtr` materials and legacy fallbacks. Preview normal and specular response under adjustable directional light. Identify missing world lighting or reflection data. | One material name with distinct legacy and Rend2 definitions, plus a model with mirrored UVs. |
| Vulkan | Match the selected game's Vulkan module for shader stages, glow, depth and transparent effects. Verify differences against a named build before adding overrides. | The classic fixture plus overlapping particles and a saber blade against light and dark backgrounds. |

Use the [Movie Battles Rend2 development notes](https://community.moviebattles.org/threads/dev-diary-rend2.9875/),
[MBII Vulkan release notes](https://community.moviebattles.org/threads/moviebattles-ii-1-9-2-released.9434/)
and [MB2OpenJK Vulkan shader implementation](https://github.com/Wookiee-/MB2OpenJK/blob/master/codemp/rd-vulkan/tr_shader.cpp)
as behavioural references. Record the tested revision for each game or mod.
Do not assume every fork uses the same lookup order or defaults.

| PR | Depends on | Scope | Review evidence |
|---|---|---|---|
| R1 | 02 | Separate the viewport host and graphics resources from camera, mesh, material and draw data. Keep OpenGL as the first adapter. | Submit the same crystal scene to a recording test backend and OpenGL. Simulate an unavailable device and release resources on close. |
| R2 | R1 | Add Classic, Rend2 and Vulkan targets shared across model, material and effect previews. Display the active backend and distinguish approximate, unsupported and verified features. | Switch at a paused frame. Preserve camera, pose, time, seed, raw bytes and dirty state. Invalidate target-specific passes without reloading meshes. |
| R3 | S2, S3, R2 | Register `.mtr` as editable text using shared FA stages. Apply the file selection rules below before indexing material names. Show the selected path and flag definitions hidden by replacement. | Test a cross-PK3 pair, a partial replacement, empty and orphan files, repeated stages and unknown directives. Verify byte-exact round trips and targeted edits. |
| R4 | R3, S5, 06 | Implement experimental Rend2 lighting, tangent generation and explicit or inferred texture inputs, including on ordinary `.shader` stages. | Rotate the light over mirrored UVs. Check missing maps, degenerate UVs and neutral fallbacks. Flag unmodelled map lighting. |
| R5 | R2, S7, P2 | Compare Classic and Vulkan game output. Implement only observed shader and particle differences, with settings documented. | Compare matched frames for stage order, glow, alpha and depth. Record identical behaviour where applicable. |
| R6 | R1 | Prototype a native Vulkan editor backend independently of game targets. Evaluate Avalonia presentation, device selection, shader compilation, depth targets and swapchain lifetime. | Render the 02 mesh on supported hosts. Record Windows, Linux and macOS portability requirements, DPI, resize, device loss, licensing and packaging costs. |
| R7 | R6, S5 | If viable, implement native Vulkan submission for shared material passes with explicit backend reporting and OpenGL fallback. | Compare identical scenes with the game target held fixed. Exercise missing drivers and failed initialization. Document the decision if deferred. |

**R1 results** — the recording backend received the crystal mesh, camera
matrix and material settings. Tests cover unavailable devices, draw failure,
context loss, retry and cleanup. Windows ANGLE matched the 02 framebuffer
colour counts at both sizes with 16 depth bits after resize and reopen.

**R2 results** — the Windows ANGLE test switched Classic → Rend2 → Vulkan
without changing the OpenGL ES backend or crystal colour counts. Tests cover
camera and mesh retention, material identity and device recovery. Repeat
with paused animation, effect seed, compiled passes and document state as
those integrations land. The prototype has no game material passes yet.

**R3 results** — `.mtr` files open as material rows with the shared shader
form. [ShaderResolver](../../Services/Preview/ShaderResolver.cs) ranks each
extension separately, then replaces whole files for Rend2. Material and model
previews follow the selected target and name the source file. Diagnostics
cover orphans, empty files, omitted names and changed stages, and link to the
other definition. [Rend2 tests](../../JediEdit.Tests/Rend2MaterialTests.cs) use
synthetic pairs across archives. [Shader editor tests](../../JediEdit.Tests/ShaderEditorTests.cs)
cover repeated stages, unknown directives and saving for both extensions.
Selection has not been compared with a running game.

**R4 results** — stages are lit on ordinary `.shader` files and `.mtr` files, with
authored maps and maps found by name. See the
[user guide](../user-guide.md#rend2-lighting) for the inputs and their limits.
[Lighting tests](../../JediEdit.Tests/Rend2LightingTests.cs) cover stage selection,
directive order, name lookup, missing maps, mirrored and degenerate UVs, and poses.
On Windows ANGLE (OpenGL ES 3.0), Rend2 target, no running game, framebuffer
readback of synthetic one-pixel maps matched a CPU reference of the same formulas
within 3 of 255 levels at four light angles for the constant, `rmoMap`, `moxrMap` and
`specularMap` inputs. With a normal leaning towards +U on mirrored halves and the
light at 60°, green measured 114 on the left and 37 on the right. At −60° the values
swapped. Back faces, a turned model, glow and unlit frames after lit ones also
passed. No game captures have been compared. Reflections, shadows, parallax, cloth
and dynamic lights are not modelled.

R6–R7 do not block game renderer comparisons. Keep a target labelled
experimental until there is reference evidence.

### Comparison of OpenJK and the MB2 renderer

Keep one Rend2 target for the local OpenJK `1a6a6434` and the MB2 renderer
`3c48e1f` revisions. Both mark the MP build experimental and enable it by
default. Both use the file replacement and texture lookup rules below.
Compare OpenJK `codemp/rd-rend2/` with the MB2 renderer `shared/rd-rend2/` for the
following cases before claiming visual equivalence.

| Fixture | Source difference | Review |
|---|---|---|
| Glowing cutout | OpenJK selects glow and alpha-test shader variants in `CollapseStagesToLightall`. The MB2 renderer uses runtime controls in `glsl/lightall.glsl`, including `u_EnableTextures.x` for glow. | S7 should check edge discard and glow separately. Both paths support alpha testing. |
| Multiply pass and transparent foreground | The MB2 renderer adds blend checks when selecting diffuse stages in `CollapseStagesToGLSL` and skips the simple depth shortcut for a blended first active stage in `FinishShader`. | S5 should compare pass ordering and occlusion against both builds. |
| HDR fog | The MB2 renderer converts fog colours from sRGB when HDR lighting is active in `tr_shader.cpp` near line 2771. | Flag scene fog as approximate unless tested under matching HDR settings. |

These are source differences. Verify visible effects with matched captures
before adding fork-specific overrides.

### MB2 renderer lookup rules

Prioritize standard shader editing, Classic rendering and Vulkan compatibility.
Next support paired Rend2 files and automatic map discovery. Advanced lighting
can follow independently. Defer full Rend2 parity until supported by runtime
evidence.

| Review | Diagnostic or comparison | Expected behaviour |
|---|---|---|
| R3 | Orphan `.mtr` | Warn that discovery needs a matching `.shader` and show its expected path. |
| R3 | Partial replacement | List omitted material names and link back to the original file. |
| R3 | Renderer differences | Compare effective definitions by name, including changed stages, additions and omissions. Distinguish identical content from different source paths. |
| R4 | Missing normal or specular input | Warn on unresolved explicit references. Show optional inferred candidates as informational when absent. |

Keep these findings read-only. Never create a counterpart or merge stages
as a side effect of previewing a file.

Local revision `3c48e1f` enables the experimental Rend2 build by default
(`CMakeLists.txt`), while the client defaults to vanilla
(`codemp/client/cl_main.cpp`). Scope these rules to that revision.

1. Enumerate `shaders/*.shader` for all three targets. Resolve duplicate
   paths independently for each extension using profile precedence.
2. For Rend2, probe the same virtual path with the extension changed to
   `.mtr`. A positive-length result replaces the **whole file** before
   parsing. Missing or empty replacements use the original shader file.
   Do not merge omitted definitions back in. Standalone `.mtr` files are
   editable but undiscovered by this scan. See `shared/rd-rend2/tr_shader.cpp`
   lines 4897–4930 and the vanilla and Vulkan scans in `codemp/rd-*/tr_shader.cpp`.
3. Resolve explicit maps first. On eligible lit stages check automatic
   normal suffixes `_nh`, then `_n`, and material inputs `_specGloss`,
   `_rmo` and `_orm` according to the active mapping settings
   (`shared/rd-rend2/tr_shader.cpp`, lines 3101–3185). A filename alone
   does not demonstrate that a particular texture is used.

The 18 local MBII archives contain 142 shader files and one replacement,
`MB_Effects2.pk3/shaders/Khorne_GFX.mtr`. Its ten jetpack definitions are
byte-identical to the sibling shader file. Use this optional corpus pair to
test source selection and round trips. Use deliberately different synthetic
files to test visual changes, missing definitions and renderer switches.

## Shared textures and playback

### F1. Shared textures (01)

Extend GameImageDecoder for bounded TGA, JPG and PNG loading. Track colour
versus linear data usage so normal maps avoid colour correction. Cache decoded
images by resolved source and revision. Keep GPU uploads in the viewport.
Test alpha, orientation, oversized images, fallback and profile changes.

Implemented through `GameProfile.Textures`. F1 supplies CPU pixels. S4 binds
static colour textures and selects repeat or clamp-to-edge sampling.

### F2. Shared playback (02)

Provide a clock with pause, seek, speed, loop and restart. Test with fake
time, including hiding and reopening the pane without a time jump.

Implemented with an eight-second crystal turntable. Windows ANGLE testing
confirmed that hiding stopped frame requests, showing resumed without a jump,
changing targets preserved a paused sample and 4× playback stopped at the
end with looping disabled. Reuse the timeline for S6, 08 and P1.

## Shader editing and preview

S1 provides [anonymous stage and occurrence bindings](../../Templates/formats/README.md#anonymous-stages-and-ordered-directives).
S2 uses [shader.json](../../Templates/formats/shader.json) for material rows,
global properties and ordered stage tabs. [Shader editor tests](../../JediEdit.Tests/ShaderEditorTests.cs)
cover stage operations and reopening loose and PK3 saves.

S3 adds [ShaderResolver](../../Services/Preview/ShaderResolver.cs) to each profile.
It resolves whole-file replacements before comparing material names. The grid
and shader reference suggestions use the same index. [Resolver tests](../../JediEdit.Tests/ShaderResolverTests.cs)
cover competing sources, omitted definitions, raw edits, reverts and image
warnings. S3 checks texture sources without decoding pixels.

S4 introduced ordered [material passes](../../Services/Preview/MaterialCompiler.cs)
and static texture sampling. **Preview** captures the selected
definition again after edits. **2× UVs** exposes the edges on all three shapes.
Windows ANGLE (OpenGL ES 3.0) framebuffer readback at the same out-of-range
coordinate on a red/green checkerboard returned red 8, green 247 for repeat
and red 251, green 4 for clamp. Both draws reported zero GL errors.
The window also displayed the path for a missing image.

S5 adds [static render state](../../Services/Preview/StageState.cs) and draws
supported passes in file order. Solo uses a temporary pass and relaxes an
equal depth test when the earlier depth writer is absent. Windows ANGLE
readback over black gave RGB (64, 0, 127) for half-opacity red then blue,
and (127, 0, 64) in reverse. Add, filter, depth writes, equal depth, disabled
depth, alpha discard, back-face visibility, vertex paint and Solo also
passed the framebuffer checks. [State tests](../../JediEdit.Tests/StageStateTests.cs)
cover compilation and isolation without a graphics device.

The OpenJK and the MB2 renderer Rend2 stage parsers agree on blend shortcuts and
implicit depth writes. The preview uses the authored order across targets.
Matched game captures for the Rend2 pass optimizations above remain pending.

S6 samples [material animation](../../Services/Preview/MaterialAnimation.cs)
from the shared clock. The preview supports looping, clamped and one-shot
image sequences, ordered UV transforms, turbulence and independent RGB and
alpha waves. **Rotate shape** controls the turntable separately.
[Fixed-time tests](../../JediEdit.Tests/MaterialAnimationTests.cs) cover frame
boundaries, seeks, missing images, modifier order and waveform phase.
Windows ANGLE readback at 0, 0.5 and 1 second showed red, green, red for a
two-frame 2 fps sequence. A backward seek to 0.5 seconds returned green.
Scroll, RGB sine and alpha triangle samples also matched the expected pixels.
Noise and random use a deterministic preview table. Exact renderer lookup
table values and entity-driven texture translation remain unverified.

S7 adds a [screen-space glow approximation](../../Rendering/OpenGlBackend.Glow.cs)
and [partial preview warnings](../../Services/Preview/MaterialCompiler.Limitations.cs).
Windows ANGLE, OpenGL ES 3.0, Classic target, no game build. The synthetic
`cut.png` fixture used two red texels (180) with alpha 255 and 0, `clampMap`,
`alphaFunc GE128` and `glow` on a 128 × 128 plane. The expected halo fades
into the discarded side. At 2, 7 and 16 pixels past the edge, red measured
38, 9 and 0 with glow enabled and 0 throughout with it disabled. Fully
discarded, occluded and zero-intensity passes gave no halo. Resizing and
Solo also worked. [Regression tests](../../JediEdit.Tests/ShaderGlowTests.cs)
cover fallback images, mixed-case flags, skipped stages and byte preservation.
This is a shared approximation. Matching game-specific bloom still needs
reference captures.

| PR | Depends on | Scope | Review evidence |
|---|---|---|---|
| S1 | — | Extend generic FA tokens and template bindings to address anonymous stages and repeated directives by occurrence. | A property before a stage stays separate. Edit only the second of two mixed-case `tcMod` directives and preserve comments. |
| S2 | S1 | Add `shader.json`, material selection, global properties and stage fields. Support adding, duplicating, removing and ordering stages. | Edit one of two materials in a file. Check stage order after reopening and preserve unknown directives. |
| S3 | S1, 01 | Index material names inside shader files, resolve overrides and report missing images or shadowed definitions. | Distinguish a material name from a file path. Verify a loose override and competing PK3 definitions against profile precedence. |
| S4 | S3, F1, R2 | Compile map and clampMap stages into backend-independent passes for plane, sphere and cube previews. | Compare wrap and clamp on a checkerboard. Missing textures show their paths. |
| S5 | S4 | Apply ordered passes, blending, alpha tests, depth, culling and vertex colour. Add temporary stage isolation. | Reverse two translucent stages and compare output. Solo leaves source untouched. |
| S6 | S5, F2 | Animate animMap, tcMod, rgbGen and alphaGen waveforms. | Assert frame wrapping, transform order and colour at fixed timestamps. |
| S7 | S6 | Add a glow approximation and identify unsupported deformation, surface sprites and map-dependent inputs. | A partial preview lists skipped directives and retains their text. |

For reusable shader logic, check the specific files in
[webgl-quake3](https://github.com/toji/webgl-quake3/blob/master/js/q3shader.js)
and [ioquake3](https://github.com/ioquake/ioq3/blob/main/code/renderergl2/tr_shader.c)
under the review rules above.

## Static model inspection

### 03. Read MD3 geometry

Decode surfaces, UVs, normals, vertices, frame bounds and tags into plain C#
data. Keep frame indexing available for playback. No UI changes.

**Review** — assert known coordinates and tag axes on a two-frame fixture.
Reject truncated offsets, overflowing counts and invalid triangle indices
before allocation. Sample a weapon from assets1.pk3.

Implemented in [Md3Reader](../../Services/Preview/Md3Reader.cs) with
[reader tests](../../JediEdit.Tests/Md3ReaderTests.cs). All 595 MD3 entries
in the local `base/assets1.pk3` decoded. The saber has two surfaces,
`tag_blade1` and `tag_parent`. Twenty stock files have no mesh surfaces.
Their tags remain available even when there is no geometry to frame.

The local MBII scan decoded 1,247 of 1,248 entries. Six exceed the format
limit of 4,096 vertices per surface. They are the three `people_*` crowd
meshes, `car_ref.md3` and `jeep_ref.md3` in `01_MovieGameMappack.pk3`,
and `energyshield.md3` in `MBAssets2.pk3`. The `packered_mortar/projectile.md3`
entry in `FAMBModels.pk3` declares zero frames and still fails validation.

Classic, Rend2 and Vulkan reject surfaces at 1,000 vertices or 6,000 indices
in `R_LoadMD3`. JediEdit warns at those thresholds and flags the nominal
MD3 limits separately when exceeded. Both warnings allow inspection.

### 04. Connect the first preview (01–03, R1)

Implemented in the **Preview** tab (first named Model) and [ModelPreviewViewModel](../../ViewModels/ModelPreviewViewModel.cs).
Browse loaded MD3 paths or follow a selected entry's first MD3 reference.
The shared viewport displays the first pose with neutral lighting, camera
controls, counts and compatibility warnings. Hiding the tab, switching assets
or changing profiles cancels outstanding work and clears the previous mesh.

**Review** — rapidly switch between two weapons and a missing model. Verify
the latest selection wins and browsing preserves original bytes and dirty flags.

Windows smoke check on OpenGL ES 3.0 (ANGLE), default camera, first frame,
no running game. The stock `models/weapons2/saber/saber_w.md3` submitted
534 triangles. A missing path cleared the viewport as expected. The MBII
`models/weapons2/energyshield/energyshield.md3` loaded with both warnings
for its 4,284-vertex body. Switching Classic → Rend2 → Vulkan kept the
same mesh and OpenGL backend.

### 05. Read GLM meshes and surfaces (03)

Implemented in [GlmReader](../../Services/Preview/GlmReader.cs) and the
[shared preview scene](../../Rendering/ModelPreviewScene.cs). Decode LOD 0,
surface hierarchy, visibility defaults, bone references, weights and the GLA
path. Retain bolt surfaces for later attachments. Display the bind pose
without requiring the animation file.

**Review** — check local-to-global bone references, invalid weights and cyclic
hierarchies. Compare the GLM and MD3 versions of `models/weapons2/saber/saber_w`
for scale and orientation in the pane from 04.

[Reader tests](../../JediEdit.Tests/GlmReaderTests.cs) compare all 583 visible
saber vertices after the Ghoul2 root rotation, allowing MD3 quantization.
On Windows with OpenGL ES 3.0 (ANGLE), Classic target, default camera and
no running game, both stock saber formats submitted 534 triangles as
expected. The GLM retained two bolts. The stock Kyle bind pose showed 19
visible surfaces and 2,761 triangles across Classic, Rend2 and Vulkan.
Selecting a missing GLM cleared the viewport.

The local scan decoded all 127 base GLMs and 914 of 917 MBII GLMs.
In `mb2_pb_assets.pk3`, `gibson_w.glm` declares 65,536 LODs, and
`Talon.glm` and `Luciendar2.glm` contain non-finite normals. These
files report errors in the pane. See [GLM geometry](../preview-architecture.md#glm-geometry)
for the two exporter variations accepted with warnings.

### 06. Resolve skins and materials (04, 05, S4)

Implemented in [SkinResolver](../../Services/Preview/SkinResolver.cs) and
[ModelMaterialResolver](../../Services/Preview/ModelMaterialResolver.cs).
The Preview tab supports automatic and manual skin selection, embedded
materials, hidden surfaces and direct texture fallback. Surface ranges
share S4–S7 compilation, image preparation, animation and glow.

**Review** — test a skin override from another PK3, an explicitly hidden
surface, alpha cutouts and missing images. Verify fallback diagnostics name
the unresolved path.

[Regression tests](../../JediEdit.Tests/ModelMaterialTests.cs) cover the archive
and fallback cases. On Windows with OpenGL ES 3.0 (ANGLE), Classic target,
default camera and no running game, both stock saber formats rendered.
The stock saber reports unsupported specular alpha. For
`models/players/kyle/model.glm`, switching from the default to the red
skin changed framebuffer colours with identical pixel coverage and no GL
errors. Damage overlays remain available separately on vehicles.

### 07. Connect editor fields (04–06)

Implemented in [ModelPreviewViewModel](../../ViewModels/ModelPreviewViewModel.Fields.cs).
The [Preview tab](../user-guide.md#3d-preview) follows MBCH appearances, SAB hilts
and explicit WPN models from the current form or raw editor without writing
back. [Regression tests](../../JediEdit.Tests/EditorModelPreviewTests.cs) cover
pending edits, selection, revert and loose and archive round trips.

On Windows with Avalonia Headless, default Classic settings and no running
game, selecting Variant 2 by keyboard changed the displayed skin from
`models/players/pilot/model_red.skin` to `model_blue.skin` as expected.
The synthetic class stayed clean. This check covers the controls only.

**Review** — change a skin, undo, switch tabs and close the pane. Exercise
noncanonical casing and spacing. Verify untouched bytes remain identical
and existing unsaved changes survive. Document supported field mappings.

## Model animation

### 08. Connect MD3 interpolation (04, F2)

Implemented in [Md3Timeline](../../Services/Preview/Md3Timeline.cs) and
[Md3Animation](../../Rendering/Md3Animation.cs). Frame stepping and scrubbing
pause the shared playback clock. Vertices and tags use the same sample.
The viewport stops its timer when hidden or when both timelines are paused.

On Windows with Avalonia Headless, Classic target, default speed and loop,
and no running game, the synthetic two-frame `test.md3` paused at the
midpoint, stepped to the last pose and reset on model change as expected.
Hiding its parent suspended playback. This check did not render GPU output.

**Review** — use a fake clock for midpoint, wrap, last frame and single-frame
cases. Switching models must reset the timeline.

### 09. Decode GLA skeletons and frame samples (01, 05)

Implemented in [GlaReader](../../Services/Preview/GlaReader.cs) and
`AssetResolver.ResolveGla`. The profile shares compressed animation data by
resolved source. Each caller chooses its own frame. Vehicle previews and
diagnostics use the same reader.

**Review** — check a two-bone fixture, malformed indices and missing GLA.
The [reader tests](../../JediEdit.Tests/GlaReaderTests.cs) cover these cases and
two characters sampling one skeleton independently. Local checks decoded all
53 bones at frames 0, 10688 and 21375 of the base shared humanoid GLA and
0, 13083 and 26165 of the MBII version. Both store bone 52 after its children.

### 10. Evaluate and display skeletal poses (05, 08, 09)

Implemented in [SkeletalPose](../../Services/Preview/SkeletalPose.cs) and
[GlmAnimation](../../Rendering/GlmAnimation.cs). Non-vehicle GLMs use the
shared raw-frame timeline. [Tests](../../JediEdit.Tests/GlaReaderTests.cs)
check bind identity, joint rotation, parent motion and weighted skinning.

On Windows, Avalonia Headless with the Classic target, default speed and
loop, the synthetic `models/test/model.glm` paused at the midpoint as
expected. A damaged second frame produced a bind pose and warning.
No game was running. A separate Release CPU check used the base
`models/players/kyle/model.glm` and its 53-bone humanoid GLA. The first,
middle and last sampled intervals produced finite vertices. After 500
warmup poses, 1,000 interpolated poses averaged 0.18 ms each with zero
managed bytes allocated on the calling thread. This excludes drawing and
UI work. Keep CPU skinning for now. A visual comparison with ModView
remains open.

**Review** — verify bind-pose identity, a known joint rotation and a blended
vertex numerically. Compare a posed character against ModView. Measure frame
time and allocations before deciding whether GPU skinning is needed.

### 11. Browse named animations (07, 10)

Implemented in [AnimationClip](../../Services/Preview/AnimationClip.cs) and
[Md3Timeline](../../Services/Preview/Md3Timeline.cs). The Preview tab searches
clips beside the referenced GLA and keeps raw frames available. Tests cover
reverse sampling, partial loops, invalid ranges, missing configuration and
returning to raw frames.

A local CPU check sampled the base Kyle model at whole and half frames for
`BOTH_STAND1`, `BOTH_RUN1` and `BOTH_A1_BL_TR`. All 8,283 output vertices
remained finite. This check did not compare rendered poses with the game.

**Review** — test reverse playback, partial loops, invalid ranges and missing
configuration. Verify standing, running and combat clips on a local character.

## Equipment

### 12. Attach weapons and hilts (07, 10)

Implemented in [Equipment](../../Rendering/Equipment.cs). The Preview tab attaches
one MD3 or GLM to either hand. The main picker still opens standalone models.

On Windows with Avalonia Headless, the Classic target and no game running,
the synthetic `models/test/model.glm` and `models/test/hilt.glm` switched
from the right bolt to the left and detached as expected. Numeric checks in
[EquipmentTests](../../JediEdit.Tests/EquipmentTests.cs) covered both hands
at 0°, 45° and 90°, an interpolated MD3 weapon tag and missing-asset
fallback. A visual comparison with an in-game grip remains open.

**Review** — verify hand alignment in two poses, left/right selection and a
missing bolt. A failed attachment must leave the character visible.

### 13. Draw saber blades (12)

Implemented in [BladeRig](../../Rendering/SaberBlade.cs). The selected SAB
supplies count, colour, length and radius for a simple glowing preview.
Equipment selected by model path alone has no associated SAB.

On Windows, [SaberBladeTests](../../JediEdit.Tests/SaberBladeTests.cs) checked
synthetic `hilt.glm` and MD3 geometry without a running game or GPU backend.
Single, double and eight-blade fixtures followed their expected bolt axes
and animated poses. Form and raw edits refreshed the same hilt and preserved
unrelated bytes through loose and PK3 saves. Visual comparison of glow and
colour against the Classic target in a game build remains open.

**Review** — compare single, double and multi-blade fixtures. Verify changed
settings refresh the preview without altering authored values.

## Effect editing

E1 reads `.efx` lists as [FaListToken](../../Models/Fa/FaToken.cs) with exact
separators, quoting and comments. The rules follow `GetToken` and
`CGPValue::Parse` in OpenJK `codemp/qcommon/GenericParser2.cpp` at revision
`e0d2d8e`. Truncated lists stay raw text and end before the next brace, so
other blocks remain editable. [List tests](../../JediEdit.Tests/BracketListTests.cs)
cover item edits, truncation and reopening.

E2 and E3 add [efx.json](../../Templates/formats/efx.json) with one tab per
primitive. Field names, aliases, flags and limits follow
`codemp/client/FxTemplate.cpp` and `FxScheduler.cpp` at the same revision.
[Editor tests](../../JediEdit.Tests/EffectEditorTests.cs) cover byte round-trips,
targeted and raw edits, neighbouring and unknown blocks, omitted values and
reopening from loose files and PK3s. The loader accepts ranges with reversed
ends, so they are not reported.

E4 follows nested effects in
[EffectDependencies](../../Services/EffectDependencies.cs).
[Dependency tests](../../JediEdit.Tests/EffectDependencyTests.cs) cover missing
assets, cycles with their full path, and the refresh after an edit. The form
was checked in headless renderings on Windows. The MB2 .dlls were not checked.

| PR | Depends on | Scope | Review evidence |
|---|---|---|---|
| E1 | — | Expose bracket lists in the generic FA grammar with exact separators and comments. | Edit one shader list item. Truncated lists remain recoverable as raw text. |
| E2 | E1 | Add `efx.json` for root settings, repeated primitive blocks and nested transitions. | Add, duplicate and remove a particle without touching an adjacent particle or unknown block. |
| E3 | E2 | Add range, vector, colour, flag and start/end transition controls. | Preserve authored single values, spaced flags and omitted endpoints until edited. Diagnose invalid ranges. |
| E4 | E2, S3 | Add shader, model, sound and nested effect pickers with dependency diagnostics. | Show the full path to a missing reference or cycle. Keep unresolved names editable. |

## Effect simulation and viewing

Each step adds a primitive family to the same preview. Show unsupported
components in the inspector and allow temporary mute and solo. Sound,
camera shake and force feedback remain inspectable without triggering them.

P1 added [EffectReader](../../Services/Preview/EffectReader.cs) and
[EffectSimulator](../../Services/Preview/EffectSimulator.cs) without a view. The timing follows
`FxScheduler.cpp`, `FxTemplate.cpp` and `FxUtil.cpp` in OpenJK `codemp/client` at
revision `e0d2d8e`. [Simulator tests](../../JediEdit.Tests/EffectSimulatorTests.cs) cover
delays, lifetimes, repeats, replay after restart and seek, and extreme counts. In the
local corpus no effect reached a limit when played once. The MB2 .dlls were not checked.

P2 to P4 add [EffectMotion](../../Services/Preview/EffectMotion.cs),
[EffectMaterials](../../Services/Preview/EffectMaterials.cs), [EffectScene](../../Rendering/EffectScene.cs)
and the [effect player](../../Views/EffectPlayer.axaml.cs). Motion, curves and sprite corners follow
the same OpenJK revision. [Scene tests](../../JediEdit.Tests/EffectSceneTests.cs) cover the evidence below.
On Windows 10 with ANGLE (OpenGL ES 3.0), a synthetic effect with all drawn types was compared at 20, 400,
900 and 1200 ms. Sprites, tails, the light on the floor and the flash looked as expected and were gone after
their life. It was not compared with game captures, and macOS and Linux were not checked.
[Effect preview](../preview-architecture.md#effect-preview) lists the differences from the game.

P5 to P8 add [EffectBolt](../../Services/Preview/EffectBolt.cs), [EffectModel](../../Services/Preview/EffectModel.cs),
[EffectLoader](../../Services/Preview/EffectLoader.cs) and [EffectPath](../../Services/Preview/EffectPath.cs). They follow
the same OpenJK revision, with `tr_surface.cpp` and `tr_decals.cpp` in `codemp/rd-vanilla` for bolts, cylinders and
decals. [Shape tests](../../JediEdit.Tests/EffectShapeTests.cs) cover P5, P6 and decals.
[Nested effect tests](../../JediEdit.Tests/EffectNestedTests.cs) cover P7 and impacts. On Windows 10 with ANGLE
(OpenGL ES 3.0), a synthetic effect with a floor was drawn at 450, 900 and 2500 ms in Classic and at 450 ms in Rend2.
The bolt, cylinder, models, nested particle and decal looked as expected, and only the decal was left at the end.
The MB2 .dlls, game captures, macOS and Linux were not checked.

| PR | Depends on | Scope | Review evidence |
|---|---|---|---|
| P1 | E3, F2 | Schedule delay, count, lifetime and repeat with a fixed time step and seed. Bound live particles and work per tick. | Restart and seek reproduce the same samples. Extreme counts stay within limits. |
| P2 | P1, E4, S5 | Draw camera-facing particles with motion, size, colour and opacity curves. | Compare start, midpoint and expiry. Test isolation with two particles. |
| P3 | P2 | Add oriented sprites, lines and tails. | Verify orientation and trail length while orbiting. |
| P4 | P2 | Approximate lights and flashes on sample geometry. | Check radius, fade and expiry at fixed times. |
| P5 | P3 | Add electricity and cylinders. | Check seeded arcs, endpoint placement and zero-length inputs. |
| P6 | P2, 06 | Spawn model emitters using cached meshes. | Repeated spawns share geometry and release instances on expiry. |
| P7 | P2 | Resolve nested runners and death effects with depth and spawn limits. | Verify child timing and stop cyclic chains with diagnostics. |
| P8 | P7 | Add an optional ground plane for impact triggers and decals. | Verify one impact per crossing and no collision with the plane disabled. |

## Combined previews

| PR | Depends on | Scope | Review evidence |
|---|---|---|---|
| C1 | 07, S2, S6, P2 | Offer a selected model as shader geometry. Refresh dependent model and effect previews after unsaved material edits. | Change a shared material, revert it and switch profiles. No stale frames or dependent file writes. |
| C2 | C1, 12, P3 | Attach a muzzle flash and projectile trail to test transforms. | Check alignment during playback and standalone fallback for missing tags. |
| C3 | C2, 13, P8 | Combine hilt, blades and selected clash effects with a test impact. | Check a dual blade, replay and missing effect fallback without changing saber settings. |

[Combined preview tests](../../JediEdit.Tests/CombinedPreviewTests.cs) use synthetic
models, shaders and effects. They check unsaved material changes and revert,
animated hand and muzzle alignment, replay on all three targets, a second
blade contact and missing assets. Headless UI tests cover the shader geometry
picker, pinned effect refresh and keyboard replay. These checks exercise
scene data and controls on Windows without a GPU or running game.
Matched game captures and other platforms remain open.

## Release checks

For C1–C3, repeat the same scene across Classic, Rend2 and Vulkan targets.
Hold camera, lighting, animation frame and effect seed fixed. Compare with
local in-game captures when available. Record selected material paths,
unsupported features and visible differences by target. Separately compare
available editor backends with the same target. Never report a fallback
frame as native Vulkan verification.

For each release, run the suite with synthetic fixtures and the available
corpus. Record unsupported assets and platform gaps. Exercise repeated profile
changes, measure memory after closing the pane and confirm the editor remains
usable on renderer failure. Check published files for required notices and
exclude game data. Document approximations for gameplay blending, world
lighting, map compilation and collision physics. Editing must work even
when the graphics backend cannot initialize.
