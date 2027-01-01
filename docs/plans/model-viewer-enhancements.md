# Model, effect and shader previews

[Roadmap](../ROADMAP.md) · [Plan index](README.md) · [Preview architecture](../preview-architecture.md)

Help authors trace a visible problem to a surface, shader stage or effect
primitive, test a change in context and compare it with the original view.

## Delivery order

1. Build on MV-01 and MV-02. Use the same selection for visibility,
   geometry diagnostics, skin parts and attachment targets.
2. Build a playable character with MV-15–17, then test contact effects with
   MV-18. Use MV-10 for animation. MV-23 and MV-44 shipped together.
3. Finish the inspection, animation and rendering tasks in dependency order.
   Add scene restoration once the relevant controls exist. Use MV-26 to
   check the combined model workflow. Promote each unblocked task on the roadmap.
4. For the first editing workflow, use MV-28 with MV-29 or MV-30 to jump from a visible issue
   to its source. Follow with [cross-preview checks](#cross-preview-checks).
5. Use the [player model workflow](player-model-workflow.md) for model
   interchange, reference overlays, pose diagnostics, skins and automation.
   CAP-06 extracts the offscreen host from MV-44 before MV-72 adapts MCP sessions.

Keep temporary controls in the model preview and share them between the tab
and detached window. Start with the [current preview defaults](../user-guide.md#3d-preview).
Keep selection and overrides separate from document edits, including vehicle
tag and region changes. Resolve assets through the active profile, honoring
unsaved edits, loose files and PK3 winners. Cancel stale loads on model or
profile changes. Keep parsing and sampling in Services/Preview, drawing and
GPU resource lifetimes in Rendering, and commands in the preview view models.

## Model inspection

MV-01–51 cover GLM where skeletal features are specified. Preserve MD3
geometry, tags and frame interpolation in shared controls. Test a static MD3
and a multi-frame MD3, hiding unsupported GLA and bone actions.

### MV-01 Model tree

Search and select the exact node in a synthetic hierarchy with repeated names.
Verify keyboard traversal and the highlight after animation advances.

### MV-02 Detail levels

Switch levels on a posed two-level fixture, then corrupt the second level.
Keep the previous pose and explain the failure.

### MV-03 Surface visibility

Toggle a surface or an entire subtree and restore skin defaults.

### MV-04 Part skins

Choose and validate independent head, torso and lower skins.

### MV-05 Geometry overlays

Inspect wireframe, normals, mesh indices and tag triangles at each level.

### MV-08 Measurements

Measure the posed body against axes and a snapped or fixed floor.

### MV-06 Bone weights

Highlight vertices by bone influence and threshold.

### MV-07 Mesh checks

Inspect culling, forced-white textures and candidate mesh gaps.

### MV-09 Camera controls

Set the background colour and field of view and reset framing.

### Inspection tasks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-01 | Done | M | — | Expose a searchable, keyboard-navigable GLM tree in the model pane. Show surface parentage, bones, tags, counts and references. Highlight the selected surface, bone or bolt on the animated pose. Test duplicate names under different parents, hidden nodes and clearing selection on replacement. |
| MV-02 | Done | S | — | Expose available GLM levels through GlmReader.ReadLod and ModelPreviewViewModel. Include level in mesh cache keys. Verify different triangle counts at the same frame, skin and camera. Disable switching for single-level assets and retain the last valid mesh on a damaged level. |
| MV-03 | Done | M | MV-01, MV-02 | Toggle one surface, suppress its subtree, isolate a root and show, hide or reset all default-off surfaces. Apply explicit overrides after skin defaults. Test siblings, absent LOD surfaces and exact restoration of skin visibility. |
| MV-04 | Done | M | MV-01 | Choose head, torso and lower skins independently. Show effective mappings and validate one or all skins for unresolved surfaces and materials. Test mixed parts, comments, missing parts, `*off` and reset to the referenced appearance. |
| MV-05 | Done | M | MV-01, MV-02 | Add wireframe, posed vertex normals, vertex and triangle indices and actual tag triangles. Limit dense labels to the selected surface. Verify indices against a tiny known mesh before and after an LOD change. |
| MV-06 | Done | M | MV-05 | Show surface bone references and per-vertex influences. Highlight vertices affected by the selected bone with an adjustable weight threshold. Test known two-bone weights, equality at the cutoff and a moving joint. |
| MV-07 | Done | M | MV-05 | Offer forced-white textures, forced two-sided drawing and an experimental crack overlay. Flag candidate gaps and surfaces unsuitable for shadow volumes using edge adjacency. Test a closed mesh, an open edge, split UV seams and non-manifold edges. Explain false positives and restore original culling. |
| MV-08 | Done | M | MV-01 | Draw axes, origin, posed dimensions, height ruler and a fixed or snapped floor. MV-60 adds skeleton comparisons. Test a translated pose and equipment excluded from floor placement and measurements. |
| MV-09 | Done | S | MV-08 | Add background colour, field of view including 10°, 80° and 90°, and camera reset. Verify framing and floor alignment across resize, extreme zoom and switching between the tab and window. |

## Animation and events

### MV-10 Pose stepping

Compare a fractional time with the preceding exact frame and restore authored timing.

### MV-11 Animation overrides

Try another compatible GLA and restore the original pose on failure.

### MV-12 Split playback

Animate a bone subtree independently of the main clip.

### MV-13 Sequence queues

Lock and queue animation sequences for each track.

### MV-14 Animation events

Play frame-bound effects from `animevents.cfg` on the posed bolt.

### Animation and events tasks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-10 | Done | S | — | Add a pose interpolation switch, forced wrap and 15, 20 and 40 FPS overrides alongside authored rates. Test fractional scrub, reverse clips, exact stepping and return to the authored rate without changing material time. |
| MV-11 | Done | M | MV-10 | Allow a session GLA override on GLM load or after opening. Resolve clips beside the override. Validate skeleton compatibility and bounds. Test switching back, incompatible skeletons and missing files without losing the last valid pose. |
| MV-12 | Done | M | MV-01, MV-10 | Select a secondary start bone and play separate primary and secondary clips. Compose the subtree in parent space before skinning. Test running legs with an independent torso, a moving hand bolt and clearing the split. |
| MV-13 | Done | M | MV-12 | Add independent sequence locks and ordered queues for both tracks, with add, remove, clear, repeat and name or frame sorting. Test different rates, reverse playback, wrap, empty queues and switching back to a single clip. |
| MV-14 | Done | M | MV-11, MV-13 | Resolve `animevents.cfg` beside the active GLA. Parse frame-bound AEV_EFFECT records and dispatch to the effect player at the posed bolt. Test skipped frames, both tracks, reverse and loop boundaries, pause and seek without duplicate firing. Warn on missing bolts, bad records or missing effects and continue playback. |

## Equipment and sabers

### MV-15 Attachment tree

Attach several items to named hands, bones, tags or bolts.

### MV-16 Child playback

Set each attachment’s skin, pose and playback independently.

### MV-17 Equipped sabers

Attach saber definitions and control blades on each hand.

### MV-18 Blade contacts

Test moving blades against the floor and trigger contact effects per hand.

### Equipment tasks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-15 | Done | M | MV-01 | Replace the single equipment slot with a preview attachment tree. Add, replace and detach MD3 or GLM items at arbitrary bones, tags or bolts. Provide both hands, hips, back and torso shortcuts. Test two hands, multiple siblings on one bolt, nested transforms, cycle and depth guards and missing targets. |
| MV-16 | Done | M | MV-15, MV-10 | Give each child its own skin, clip, play state and local pose. Compose child motion with its animated parent. Verify a paused child follows the hand, a playing child advances independently and detaching releases descendants. |
| MV-17 | Done | M | MV-15 | Equip a `.sab` entry directly and reuse standalone blade generation including numbered overrides. Add per-hand ignition, length, preset colour and live RGB controls with a fallback when textures are missing. Test two lit hilts, a staff, missing blade bolts and cancel or reset without editing the definition. |
| MV-18 | Done | M | MV-08, MV-17 | Test each active blade segment against the floor during motion and play `saber/saber_cut.efx` at contact. Allow independent collision effects per hand. Check fast crossings, resting contact without repeated bursts, pause, seek, disabled blades and missing effects. |

## Rendering controls

### MV-19 Entity colours

Compare per-model colour, opacity and shader bypass.

### MV-20 Model glow

Compare model glow options and inspect the glow buffer.

### MV-21 Texture controls

Adjust filtering, picmip and blending and reload current textures.

### MV-22 Bulge deformation

Preview UV-driven bulge displacement along posed normals.

### Rendering tasks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-19 | Done | M | MV-01 | Add per-model entity RGBA with a live picker and global shader bypass. Feed entity and inverse entity colour and alpha into model stages. Check two instances sharing a material, alpha cutouts, default white and independent shader animation. |
| MV-20 | Done | M | MV-19 | Expose model glow enable, soft glow, fullbright compensation and raw glow buffer inspection through OpenGlBackend.Glow. Verify occlusion, cutouts, a non-glowing surface and framebuffer failure. Restore normal composition on exit. |
| MV-21 | Done | M | MV-19 | Add texture filtering, picmip 0–3, alpha blend inspection modes and reload of current textures on demand. Invalidate affected caches without losing pose or unsaved shader edits. Check changed loose assets, PK3 winners, missing images and repeated reloads without GPU leaks. |
| MV-22 | Done | M | MV-05 | Implement `deformVertexes bulge` in material compilation and drawing. Check UV-dependent displacement along the posed normal at fixed times, matching colour, depth, glow and wireframe passes. Keep diagnostics for malformed or unsupported deformations. |

## Capture and reopening

### MV-24 Window controls

Keep the viewer on top and add recent models and focused shortcuts.

### Capture tasks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-23 | Done | M | — | Render a transparent offscreen frame and offer PNG export and clipboard copy with optional overlay suppression. Test orientation, alpha at hair edges, glow, DPI and identical pixels for both outputs. Confirm file replacement, write atomically and handle cancelled saves or unavailable clipboard without changing the viewport. |
| MV-24 | Done | S | MV-23, MV-27 | Add always-on-top to the detached window, distinguish recent models by parent folder and expose viewer shortcuts within viewport focus. Verify window reopen, unsupported hosts and that text copy and search still work in editors. |
| MV-25 | Blocked | L | CAP-04, MV-03, MV-04, MV-09, MV-13, MV-16, MV-17, MV-19 | Automatically restore camera, LOD, skin parts, visibility, entity colour, animation tracks, frame, equipment tree and saber settings per profile and model. Support explicit save, load and reset of local scenes. Test two same-named models, changed winners, missing children and malformed or newer state. |
| MV-26 | Blocked | M | MV-06, MV-07, MV-14, MV-18, MV-20, MV-21, MV-22, MV-24, MV-25 | Run the combined workflow below. Record results for each task, platform limitations and remaining visual discrepancies. Link evidence before marking the workflow complete. |

### Scene storage

Extend the CAP-04 local record for MV-25. Bound attachment depth, warn for
skipped overrides and never restore stale mesh indices. Keep paths local.
[CAP-05](renderer-compatibility.md#game-renderer-compatibility) owns batch replay.

## Shared preview tools

### MV-27 Detached model preview

Open the active pose with the currently supported single attachment and skin. Leave equipment trees to MV-15 and part skins to MV-04.

### MV-28 Warning navigation

Test a skipped pass and two same-name primitives. A stale warning must explain why navigation failed.

### MV-31 Effect and material capture

Capture a paused effect or material as a transparent image.

### MV-33 Surface picking

Pick a posed triangle to inspect its surface, skin and material.

### MV-32 Frozen comparison

Compare a frozen frame with a live preview using a divider.

### Shared preview tools tasks

The [separate window](../user-guide.md#preview-window) follows models,
effects and materials. A pinned effect still picks up material edits.
Keep that behaviour and give a frozen comparison its own command.
Use the [preview workspace guidance](../ui-design.md#planned-preview-workspace)
for compact layouts and keyboard access.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-27 | Done | M | — | Enable Open in window and Pin for models in PreviewPane and PreviewWindow. Preserve pose, current attachment, active skin and camera on opening. Test changing rows while pinned, closing during a load and clearing the pin on profile switch. Avoid double playback and duplicate GPU ownership. |
| MV-28 | Done | M | — | Link a preview warning to the offending shader stage or effect primitive in the form and its raw span. Preserve source identity through skipped passes and nested effects. Test repeated names, reordered blocks and stale or missing targets. Never jump to a different occurrence or commit an edit on navigation. |
| MV-31 | Done | M | MV-23, MV-27 | Extend transparent PNG and clipboard capture to EffectPlayer and MaterialPlayer. Freeze the current sample during readback. Verify repeatable pixels at a fixed seed and time, including additive particles, cutouts, optional floor and hidden controls. Resume only if previously playing. |
| MV-32 | Done | M | MV-31 | Add a frozen reference image and draggable before/after divider for all three previews. Hold camera, viewport, time, light and seed fixed for the live side while editing. Test shader edits under a pinned effect, resize, reset and profile change. Label a mismatched view and allow recapture. |
| MV-33 | Done | M | MV-01 | Pick a visible posed triangle in the viewport and reveal its surface, skin mapping, shader and winning texture source. Offer the same path from the tree. Test overlapping surfaces, hidden meshes, missing textures and switching LOD without reusing a stale hit. |

MV-32 compares one captured frame during editing. [CAP-04](renderer-compatibility.md#cap-04-local-view-presets)
owns saved presets and CAP-05 owns batch replay. Leave backend confidence to CAP-03.

## Player model checks

### MV-48 Bolt axes

Check a bolt’s local axes on the current pose before attaching an item.

### MV-46 Texture atlas selection

Highlight picked triangle corners on the mesh and texture atlas.

### MV-49 Player package report

Check player skins, portraits, materials, skeleton and hand bolts.

### MV-47 Weight heat map

Show continuous bone weights and a numeric legend on the posed mesh.

### Player model tasks

The Gimli model exposed issues that a bind-pose thumbnail missed. The boots
sampled the sheet background, the mail stretched along the sleeves and a thigh
passed through the coat during a run. Checking the fixes required a separate
textured renderer and manual checks across six skins. Use synthetic models,
textures, animations and PK3s for the checks below so no game files are needed.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-44 | Done | M | MV-23 | Extend the screenshot tool to render a textured GLM to PNG without opening the editor. Accept a profile, model path, skin, exact GLA frame, camera angles, output size and transparent background. Verify a known pose, skin colour and alpha. Report missing assets, invalid frames or unavailable rendering instead of silently returning the untextured thumbnail. |
| MV-45 | Blocked | M | MV-44, [CAP-05](renderer-compatibility.md#game-renderer-compatibility) | Expose CAP-05 replay through the screenshot tool. Replay standing, running and saber poses from fixed angles before and after a PK3 rebuild. Match outputs by preset name and test a changed coat at the raised knee. MV-65 adds contact sheets. |
| MV-46 | Done | M | MV-33 | Show the picked triangle and its three UV coordinates over the winning texture atlas. Highlight the matching corners on the posed mesh. Test a seam with shared positions and different UVs, a triangle sampling a background patch and a missing texture. Refresh the overlay on skin or LOD changes. |
| MV-47 | Done | S | MV-06 | Add a continuous heat map and numeric legend to the selected bone's influence view. Verify zero, half and full weights on a coat spanning two moving legs. Keep the colours tied to vertex weights while scrubbing and restore normal materials on exit. |
| MV-48 | Done | S | MV-01 | Draw labelled local X, Y and Z axes at the selected bolt before attaching equipment. Verify origin and orientation against the attachment transform for both hands across two poses. Clear the axes when the bolt disappears and warn on a degenerate bolt triangle. |
| MV-49 | Done | M | MV-04 | Add a read-only player package report using the effective skin mappings. List visible surfaces, missing portraits and textures per skin, resolved GLA and bone count, and both hand bolts. Compare embedded visibility with the default skin and flag possible overlapping alternatives by name. Test a helmet hiding hair via `*off`, a missing icon, an unresolved texture, a mismatched skeleton and a missing hand bolt. |

### Model validation and revision comparison

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-50 | Done | M | — | Add **Validate model** to the asset browser and preview. Reuse the GLM and GLA readers for loose, archived and staged bytes. Check every LOD, hierarchy, geometry ranges, weights and animation compatibility before rendering or exporting. Report the member, field, byte offset, observed value and expected bounds. Test corrupt hierarchy, LOD and end offsets independently, a truncated mesh and a bad later frame. A valid model must still open after each failure. |
| MV-51 | Blocked | M | MV-50, MV-44, [CAP-05](renderer-compatibility.md#game-renderer-compatibility) | Compare two model revisions side by side in JediEdit. Select a source and a staged or rebuilt candidate, replay a named pose group and export paired PNGs with a local comparison page. Test opposite running strides, a side view of the beard and a close view of the forehead. Verify unchanged inputs give identical pixels and a changed model cannot shift the camera fit. |

#### MV-50 Binary validation

MV-50 covers binary integrity. MV-49 owns the skin and package inventory.
Use one validation result in the app and screenshot tool. Keep the last valid
preview on a failed check. Show a copyable diagnostic inline and return a
nonzero exit code with the same detail on the command line. Test missing
assets and unavailable graphics without a crash dialog or partial output.
Binary checks must work without a GPU.

[MV-75](player-model-workflow.md#mv-75-package-diagnostics) exposes these
checks and missing portraits in machine-readable reports.

#### MV-51 Revision comparison

Use CAP-05 replay for paired views. MV-58 adds live synchronization. MV-45 owns
command-line access. Keep frame, skin, renderer, lighting, camera, crop and
pixel dimensions fixed for each pair. Resolve the two packages independently,
including archives with identical filenames. Identify shared profile assets
and flag missing or substituted inputs. Reload a rebuilt PK3 at the same path
and confirm that a missing candidate texture cannot come from the original.
Use synthetic fixtures for automated tests. Gimli frames 12310 and 12318 are
optional manual references.

See [player model authoring](asset-authoring.md#player-model-authoring)
for editable GLB export, mesh changes and rebuilding a PK3.

## Effect inspection

### MV-29 Effect timeline

Step across a loop at a fixed seed and check that equal timestamps retain primitive order.

### MV-34 Spawn details

Trace sampled events to their child effects, assets and triggers.

### MV-35 Effect overlays

Inspect trajectories, trace ends, collision normals and light radii.

### MV-36 Collision planes

Test effects against an adjustable wall and sloped plane.

### MV-37 Mounted effects

Play effects at animated tags and bolts.

### MV-38 Effect sounds

Play the sounds of an effect on request, with silent markers otherwise.

**Evidence.** [EffectSoundTests](../../JediEdit.Tests/EffectSoundTests.cs) covers seeded selection, nested effects,
loops, seeks, restarts and a new version of a playing effect.
`KeyboardAccessTests.EffectSounds_AreOffUntilChosenAndStopWithTheEffect` covers muted markers, pause, hide,
closing and a first-frame sound when switching to a non-looping effect.
`KeyboardAccessTests.EventSounds_PausingDuringLoadCancelsTheInitialCue` checks cancellation.
`EventSoundsTests` covers the voice limit and a changed profile. Listening is unverified.

### MV-39 Motion accuracy

Compare wind and paper trajectories at different simulation rates.

### Effect inspection tasks

Build on [existing playback](../user-guide.md#effects), including Solo,
Repeat, Seed and floor impacts. Read the same sampled events that feed
the renderer. Inspection must not draw fresh random values or change the
[simulation limits](../preview-architecture.md#effect-preview).

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-29 | Done | M | — | Add a timeline lane per primitive showing delay, spawn times and lifetimes. Step to the previous or next event and select its primitive. Test a delayed burst, zero-duration events, identical timestamps, looping and backward scrubbing at a fixed seed. Bound the visible interval for repeat. |
| MV-34 | Done | M | MV-29, MV-28 | Expand a spawn into child effects, sampled values, chosen asset paths and impact or death triggers. Show live and omitted counts with the reason for truncation. Test two parents calling the same child, recursion limits and navigation to a missing shader reference. |
| MV-35 | Done | M | MV-29 | Draw optional spawn origins, directions, trajectories, trace endpoints, collision normals and light radii at the paused time. Verify a bounced particle, a missed trace and a decal. Hiding a primitive must hide its overlays and disabling overlays must restore the same frame. |
| MV-36 | Done | M | MV-35 | Add an adjustable wall and sloped plane to the floor test. Use the nearest valid hit consistently for traces, bounce, decals and impact children. Check a grazing hit, competing planes and unchanged floor-only results. |
| MV-37 | Done | M | MV-15, MV-29 | Attach a selected effect to any animated bolt or tag and preview bursts or continuous emission. Distinguish particles left in world space from those following the emitter. Test a moving hand, a missing bolt, rewind and detach alongside existing weapon tests. |
| MV-38 | Done | M | ASSET-11, MV-29 | Reuse the [asset audio player](audio-support.md#asset-11-inspector-playback) for opt-in sound events. Show markers while muted. Test deterministic selection, no retrigger on seek, bounded simultaneous voices and silence on pause, hide or profile change. |
| MV-39 | Done | M | MV-35 | Record reference trajectories for one wind-driven and one tumbling paper particle. Compare fixed simulation steps at 60 and 120 Hz against sampled positions and angles. Retain the cheaper step within one projected pixel at the reference view. Label approximations and require identical seeded scrubs across rates. |

## Shader inspection

### MV-30 Stage inspection

Mute a depth-writing stage and verify that restoring it reproduces the original composite.

### MV-40 Texture channels

View colour, alpha and packed lighting channels separately.

### MV-41 UV coordinates

Compare base and transformed UVs against a numbered grid.

### MV-43 Synthetic lighting

Compare stages using a gradient lightmap and vertex colours.

### MV-42 Surface shader override

Preview a shader edit on chosen surfaces of a posed model.

### Shader inspection tasks

The [material player](../user-guide.md#form-tab) already offers Solo, 2× UVs,
glow and a model in a fixed pose. Solo changes equal-depth testing for
inspection. Preserve the real preceding passes when explaining a composite.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-30 | Done | M | — | Add a cumulative “through stage” view and temporary per-stage mute alongside Solo. List actual pass order, blend factors, depth test and writes. Verify an equal-depth overlay with its base present and muted, skipped source numbers, and restoration of the full composite. |
| MV-40 | Done | M | MV-30 | Inspect RGB, alpha and individual channels of the selected stage input. Decode normal, roughness, metalness and occlusion using the active Rend2 packing. Test distinct channel values in ORM and RMO, animated frames, inferred maps and a neutral fallback. |
| MV-41 | Done | M | MV-30 | Overlay a numbered UV grid and show base versus transformed coordinates at a picked point. Freeze time or step animated maps. Test scroll, rotation, scale, clamp and repeat outside 0–1 on a plane and a model seam. Flag unsupported coordinate sources. |
| MV-42 | Done | M | MV-33, MV-30 | Apply the shader being edited to selected surfaces of a posed model. Preserve other skin assignments and hidden surfaces. Test a moving character, unsaved stage edits, changing LOD and clearing the override without writing a skin or model. |
| MV-43 | Done | M | MV-30 | Offer a preview-only gradient lightmap and a vertex-color test mesh behind an explicit synthetic-input toggle. Compare known corners and stage order against the white fallback. Disable to restore the original frame. Never insert generated inputs into the asset resolver. Document unsupported map effects. |

### Cross-preview checks

- [ ] Scrub a delayed burst to an impact, identify the child responsible for
      a missing image and navigate to its source. Fix the path in memory,
      return to the same seed and time and compare against the frozen image.
- [ ] Pick a character surface, inspect its shader through successive passes,
      check alpha and UVs, then preview an edit on that surface alone.
      Clear all overrides and verify the original skin and scene return.
- [ ] Repeat with a loose asset and a shadowed PK3 member. Confirm the named
      source matches the rendered asset. Test keyboard-only navigation and
      closing a detached window mid-load. Record results by task below.

## Combined verification

For MV-14, MV-18 and MV-47, `./tools/test.ps1 -Full` passed 2,588 tests
with no skips on Windows 10 x64, .NET SDK 10.0.405, Debug, `9525b1f-dirty`
(local run `0fb7dfe3dc314e36809290e4fd4a5b60`). All 35 plan checks passed.
MV-26 still depends on scene restoration in MV-25.

**MV-14 and MV-18** — `MotionPlaybackTests` checks a replacement GLA
and its own clips and events, missing bolts and effects, invalid records,
mixed-rate queues, split and reverse playback, skipped frames, loop
boundaries, pause, seek, natural completion and suspension. It verifies
that edited winning files supply the event and the effect. Three overlapping
instances of one particle effect retain their individual ages and posed
origins in the combined frame.
Two equipped staffs use separate contact effects, including a downward
stroke and return between refreshes. Tests cover resting contact, snap,
disabled contact and extinguished blades.

**MV-47** — `ModelInspectionToolsTests` checks a synthetic coat with
weights 0, 0.5 and 1 at two poses and a fractional scrub, then verifies
restoration of the original batches and posed vertices. A headless
`KeyboardAccessTests` case toggles the weight display, heat map and
animation effects with Space.

A separate Windows ANGLE check rendered a synthetic mesh to transparent
512 × 512 PNGs. Two poses each contained 286 opaque colours. The ramp
endpoints were exact and the nearest midpoint was within 0.5 of the expected
8-bit RGB value. Clearing the map and returning to the original pose
restored identical PNG bytes. Two instances of one particle scene at 50
and 150 ms each covered 1,369 pixels on opposite sides of the model.
Repeating that sample produced identical bytes. Other platforms and
comparisons with actual gameplay remain unverified.

An earlier Windows Debug run at `9525b1f-dirty` passed 2,579 tests, including
35 plan checks, with no skips. Headless screenshots checked control layout
in the model tab and both player windows. Separate offscreen ANGLE checks
used synthetic geometry and textures. Native driver failure, other platforms
and visual comparisons with in-game captures remain unverified.

**MV-06, MV-07, MV-09, MV-46 and MV-49** — `ModelInspectionToolsTests`
checks a moving two-joint triangle at and above the cutoff, closed, open
and non-manifold edges across a UV seam, separate corner coordinates,
missing images, LOD changes, lens framing and zoom limits. The synthetic
player package hides hair, lacks a portrait, texture and left hand, and
has an incompatible GLA. Name overlap and edge warnings are heuristics.

**MV-13, MV-16 and MV-17** — The same suite checks ordered and repeating
queues, mixed rates, reverse clips, switching to one clip, clearing,
a playing child with a paused descendant, a moving parent, detaching,
two equipped hilts, a numbered staff, a missing blade mount and restoring
definition colours without changing the SAB.

**MV-20, MV-21, MV-22 and MV-42** — The Windows offscreen ANGLE check
compared soft, sharp, disabled and raw glow on an alpha-tested synthetic
surface, a black non-emitter mask and restoration after white textures,
nearest filtering and picmip 0–3. Additive, floor and cutout renders were
repeatable. A synthetic occluder blacked out the center of the mask.
Simulating an unavailable glow target through the backend's cached failure
state produced the expected warning and rejected an incomplete capture.
Clearing the failure restored glow. Twenty image replacements at varying
picmip levels retained one uploaded image in the same GL context.
Tests check blend isolation, posed normals, fixed UV and time samples,
invalid deformations, an unsaved shader change, changed loose image,
missing image, switching LOD and restoring the skin.

**MV-32, MV-36 and MV-37** — `KeyboardAccessTests` freezes a supplied PNG
on an effect, updates the shader, holds the timestamp and size, detects
a smaller viewport, recaptures and clears on profile change. It also checks
both model queues, pose replacement and split controls during comparison.
`PlaybackClockTests` checks release after shortening a playing or paused preview.
`PreviewMotionTests` checks competing planes, a grazing miss, wall
reflection, impact children, projected decals, moving tags and world-space
particles, restart, continuous emission and detach during a weapon test.

**MV-39** — Reference paths are analytical preview approximations at phase
zero with no other motion. Coordinates are in game units, angles in degrees.
These are reproducible test targets, without in-game trajectory evidence.

| Seconds | Wind X, Y | Paper X, Y | Paper angle |
| --- | --- | --- | --- |
| 0 | 0, 0 | 0, 0 | 0 |
| 0.25 | 3.8633, 0.8415 | 1.9950, 2.5244 | 79.4395 |
| 0.50 | 6.9950, 0.9093 | 0.2822, 2.7279 | 77.7226 |
| 1 | 10.2822, −0.7568 | −0.5588, −2.2704 | 202.9945 |
| 2 | 19.4412, 0.9894 | −1.0731, 2.9681 | 394.6713 |

Compare interpolated fixed steps at every millisecond through two seconds.
At ten pixels per unit, adding angular arc error at a 20-pixel radius gives
peak errors of about 0.008 and 0.002 pixels for wind and 0.049 and 0.012
for paper at 60 and 120 Hz respectively. Keep 60 Hz. Seeded samples match
after different seek intervals and a rewind. Gravity remains independent.

**MV-03, MV-04, MV-05, MV-08 and MV-33** — `ModelToolsTests` checks
mixed part mappings, comments, unresolved materials and surfaces, a missing
skin, `*off`, restoring defaults, siblings, missing triangles on a second
LOD, original indices and closest-hit selection. A rotating, translated
body keeps equipment out of its dimensions. The selected surface reports
the resolved texture paths and the warning for a missing texture.

**MV-11, MV-12, MV-15 and MV-48** — Synthetic tests check sibling clip
metadata, corrupt and incompatible replacements, restoration, a hand under
a moving parent, clearing the split, both hands, siblings, nested mounts,
invalid parents and depth. The bolt overlay uses the same posed triangle
and basis as the attachment. MD3 coverage includes interpolated tags.

**MV-19 and MV-24** — Two instances use one prepared shader with separate
entity colours, inverse alpha, an alpha test and animated coordinates.
Headless keyboard checks toggle shader bypass and wireframe with focus in
the viewport, leave search input alone and toggle the detached window flag.

**MV-31** — `PlayerInspectionTests` freezes a seeded sample and checks
clock restoration on readback failure. On Windows 10 x64 at `9525b1f-dirty`,
an offscreen ANGLE check produced byte-identical pairs of transparent
256 × 256 PNGs. An additive effect at seed 12 and 350 ms covered 42,436
pixels, or 55,264 with the floor. The cutout and opaque planes covered
11,963 and 27,726 pixels respectively. Controls are outside this framebuffer.

**MV-34 and MV-35** — The indexed child tree distinguishes two callers,
impact and death triggers, recursion and the missing shader's source block.
Tests sample a bounce, a missed trace, light radius and decal, then hide
the parent and compare the unaffected geometry.

**MV-40, MV-41 and MV-43** — Tests cover three packed map layouts, animated
alpha and green, a missing input, out-of-range repeat and clamp, plane
picking, a seam, grid modifiers, synthetic corners and restored fallback
and pass order. Headless checks exercise the channel and UV controls.

The Windows Debug run at `9525b1f-dirty` passed all 2,562 tests including
35 plan checks, with no skips. Headless screenshots showed the model
controls, effect detail panel and material capture controls. The narrow
shader pane test also checks that the viewport keeps a positive height.
These local checks leave native clipboard consumers, window manager
behaviour, visual overlay alignment on game assets and other platforms
for separate verification.


**MV-01, MV-02, MV-10 and MV-27** — `PreviewInspectionTests` checks hidden
surfaces and repeated names under different parents, moving bone and bolt
highlights, level changes and damage to a later level. `PlaybackClockTests`
covers fractional reverse playback, exact poses, wrap and rate restoration.
`KeyboardAccessTests.PreviewInspection` drives the searchable tree and moves
one paused viewport with a skin and attachment to the window. It checks
row changes, profile reset and cancellation while a load is pending.

**MV-28, MV-29 and MV-30** — Synthetic tests cover a nested effect with two
same-type primitives, reordering and stale targets, an indented skipped
stage, and an equal-depth overlay with its base present, muted and restored.
A fixed-seed timeline agrees with live copies after backward seeks. Tests
cover tied and zero-life events, wrap and a bounded dense repeat. Headless
keyboard checks use both warning destinations and restore the composite.

**MV-50** — `PreviewInspectionTests`, `GlmReaderTests`, `GlaReaderTests`,
`StagedModelTests` and `ModelCaptureTests` cover invalid offsets, truncation,
bad geometry and weights, later animation frames, staged replacements,
successful retries and missing inputs. Interactive playback falls back to
bind pose for an unusable animation. Explicit validation and textured model
capture report the failure. The checks run without OpenGL.

On Windows 10 x64 at `9525b1f-dirty`, the Debug headless screenshots
showed the initial LOD 0 selection, pose controls, spawn lanes and warning
links for a missing particle shader and a skipped video stage. The headless
views exercise the controls without rendering the OpenGL viewport.
The separate ANGLE screenshot command rendered frame 1 of a synthetic
two-level GLM twice with identical 384 × 384 PNGs. Changing only its
second GLA index to 255 produced exit code 1, identified frame 1 at byte
279 and reported the expected range 0–1. No PNG was created for that input.
Live window transitions, screen readers and other platforms remain unverified.

**MV-23 and MV-44** — `ModelCaptureTests` checks synthetic PK3 skin pixels,
exact frames, invalid inputs, orientation, fractional coverage, additive glow,
150% scaling, cancelled replacement and missing clipboard. `KeyboardAccessTests`
opens Capture and checks that an unavailable renderer leaves the paused pose intact.

On Windows, the [screenshot helper](../../tools/README.md#textured-glm-screenshots)
rendered Gimli using ANGLE with a saved profile and with explicit archives.
Inspected six transparent 640 × 800 images at default 14651, wanderer 15068,
guard 13052, smith 20442, red 12310 and blue 12318. Helmet, cape and team
colours changed as expected. Small armour patches show through the team shoulders
in the running poses. All six PNGs matched the decoded pixels from Avalonia's
headless clipboard. In a Windows OpenGL ES 3.0 viewport, two clean 500 × 500
captures were byte-identical and enabling a synthetic marker changed 1,112
pixels. Missing skin, missing GLA and frame 99999 failed explicitly.
At acceptance, native clipboard integration and Linux/macOS rendering were unverified.
[PLAT-08](platform-maintenance.md#platform-decisions) tracks those checks.

Follow the [definition of done](README.md#definition-of-done) for every task.
Use synthetic ModelFixtures, temporary loose files and PK3s, TestApp and
isolated settings. Test geometry, timing and pixel conversion without a GPU.
Record actual OpenGL and clipboard checks separately on Windows, Linux and
macOS, identifying any untested hosts. Update the user guide, accessibility
shortcuts and preview architecture with each delivered control.

- [ ] Open a two-level character, hide a branch, combine three skins and
      inspect a weighted joint on both levels. Restore the original view.
- [ ] Queue a run and an independent torso action. Equip two sabers and
      an animated child. Check frame events and floor contact across a loop.
- [ ] Switch rendering controls, inspect glow, reload a texture and capture
      a clean transparent frame. Reopen the scene and compare the same pose.
- [ ] Replace a PK3 winner and remove an attachment. Verify useful warnings,
      no stale geometry and unchanged source bytes, dirty flags and undo history.
- [ ] Record test commands, manual results and outstanding gaps here as work lands.

## Design references

The initial review compared JediEdit `8b82394` with the
[ModView 3 feature list](https://github.com/Milamber0/ModView#whats-new-in-modview-3),
[3.1 changes](https://github.com/Milamber0/ModView/blob/master/CHANGELOG.md)
and [legacy menus](https://github.com/Milamber0/ModView/blob/master/code/modview.rc).
Menu entries establish intent only. Verify uncertain behavior in the reference
viewer and record differences when comparing results.
