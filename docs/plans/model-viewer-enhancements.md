# Model viewer enhancements

[Roadmap](../ROADMAP.md) · [Plan index](README.md) · [Preview architecture](../preview-architecture.md)

Extend JediEdit’s model preview so authors can inspect geometry, test
animations and equipment together, and capture a scene they can reopen.

## Delivery order

1. Ship MV-01 and MV-02 first. Use the same selection for visibility,
   geometry diagnostics, skin parts and attachment targets.
2. Build a playable character with MV-15–17, then test contact effects with
   MV-18. In parallel, start with MV-10 for animation and MV-23 for capture.
3. Finish the inspection, animation and rendering tasks in dependency order.
   Add scene restoration once the relevant controls exist. Use MV-26 to
   check the combined workflow. Promote each unblocked task on the roadmap.

Keep temporary controls in the model preview and share them between the tab
and detached window. Start with the [current preview defaults](../user-guide.md#3d-preview).
Keep selection and overrides separate from document edits, including vehicle
tag and region changes. Resolve assets through the active profile, honoring
unsaved edits, loose files and PK3 winners. Cancel stale loads on model or
profile changes. Keep parsing and sampling in Services/Preview, drawing and
GPU resource lifetimes in Rendering, and commands in the preview view models.

## Model inspection

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-01 | Ready | M | — | Expose a searchable, keyboard-navigable GLM tree in the model pane. Show surface parentage, bones, tags, counts and references. Highlight the selected surface, bone or bolt on the animated pose. Test duplicate names under different parents, hidden nodes and clearing selection on replacement. |
| MV-02 | Ready | S | — | Expose available GLM levels through GlmReader.ReadLod and ModelPreviewViewModel. Include level in mesh cache keys. Verify different triangle counts at the same frame, skin and camera. Disable switching for single-level assets and retain the last valid mesh on a damaged level. |
| MV-03 | Blocked | M | MV-01, MV-02 | Toggle one surface, suppress its subtree, isolate a root and show, hide or reset all default-off surfaces. Apply explicit overrides after skin defaults. Test siblings, absent LOD surfaces and exact restoration of skin visibility. |
| MV-04 | Blocked | M | MV-01 | Choose head, torso and lower skins independently. Show effective mappings and validate one or all skins for unresolved surfaces and materials. Test mixed parts, comments, missing parts, `*off` and reset to the referenced appearance. |
| MV-05 | Blocked | M | MV-01, MV-02 | Add wireframe, posed vertex normals, vertex and triangle indices and actual tag triangles. Limit dense labels to the selected surface. Verify indices against a tiny known mesh before and after an LOD change. |
| MV-06 | Blocked | M | MV-05 | Show surface bone references and per-vertex influences. Highlight vertices affected by the selected bone with an adjustable weight threshold. Test known two-bone weights, equality at the cutoff and a moving joint. |
| MV-07 | Blocked | M | MV-05 | Offer forced-white textures, forced two-sided drawing and an experimental crack overlay. Flag candidate gaps and surfaces unsuitable for shadow volumes using edge adjacency. Test a closed mesh, an open edge, split UV seams and non-manifold edges. Explain false positives and restore original culling. |
| MV-08 | Blocked | M | MV-01 | Draw model axes, origin lines, posed bounds, height ruler and a floor with numeric height or snap to the primary mesh's lowest point. Test a translated pose and ensure attached equipment cannot move the floor. |
| MV-09 | Blocked | S | MV-08 | Add background colour, field of view including 10°, 80° and 90°, and camera reset. Verify framing and floor alignment across resize, extreme zoom and switching between the tab and window. |

## Animation and events

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-10 | Ready | S | — | Add a pose interpolation switch, forced wrap and 15, 20 and 40 FPS overrides alongside authored rates. Test fractional scrub, reverse clips, exact stepping and return to the authored rate without changing material time. |
| MV-11 | Blocked | M | MV-10 | Allow a session GLA override on GLM load or after opening. Resolve clips beside the override. Validate skeleton compatibility and bounds. Test switching back, incompatible skeletons and missing files without losing the last valid pose. |
| MV-12 | Blocked | M | MV-01, MV-10 | Select a secondary start bone and play separate primary and secondary clips. Compose the subtree in parent space before skinning. Test running legs with an independent torso, a moving hand bolt and clearing the split. |
| MV-13 | Blocked | M | MV-12 | Add independent sequence locks and ordered queues for both tracks, with add, remove, clear, repeat and name or frame sorting. Test different rates, reverse playback, wrap, empty queues and switching back to a single clip. |
| MV-14 | Blocked | M | MV-11, MV-13 | Resolve `animevents.cfg` beside the active GLA. Parse frame-bound AEV_EFFECT records and dispatch to the effect player at the posed bolt. Test skipped frames, both tracks, reverse and loop boundaries, pause and seek without duplicate firing. Warn on missing bolts, bad records or missing effects and continue playback. |

## Equipment and sabers

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-15 | Blocked | M | MV-01 | Replace the single equipment slot with a preview attachment tree. Add, replace and detach MD3 or GLM items at arbitrary bones, tags or bolts. Provide both hands, hips, back and torso shortcuts. Test two hands, multiple siblings on one bolt, nested transforms, cycle and depth guards and missing targets. |
| MV-16 | Blocked | M | MV-15, MV-10 | Give each child its own skin, clip, play state and local pose. Compose child motion with its animated parent. Verify a paused child follows the hand, a playing child advances independently and detaching releases descendants. |
| MV-17 | Blocked | M | MV-15 | Equip a `.sab` entry directly and reuse standalone blade generation including numbered overrides. Add per-hand ignition, length, preset colour and live RGB controls with a fallback when textures are missing. Test two lit hilts, a staff, missing blade bolts and cancel or reset without editing the definition. |
| MV-18 | Blocked | M | MV-08, MV-17 | Test each active blade segment against the floor during motion and play `saber/saber_cut.efx` at contact. Allow independent collision effects per hand. Check fast crossings, resting contact without repeated bursts, pause, seek, disabled blades and missing effects. |

## Rendering controls

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-19 | Blocked | M | MV-01 | Add per-model entity RGBA with a live picker and global shader bypass. Feed entity and inverse entity colour and alpha into model stages. Check two instances sharing a material, alpha cutouts, default white and independent shader animation. |
| MV-20 | Blocked | M | MV-19 | Expose model glow enable, soft glow, fullbright compensation and raw glow buffer inspection through OpenGlBackend.Glow. Verify occlusion, cutouts, a non-glowing surface and framebuffer failure. Restore normal composition on exit. |
| MV-21 | Blocked | M | MV-19 | Add texture filtering, picmip 0–3, alpha blend inspection modes and reload of current textures on demand. Invalidate affected caches without losing pose or unsaved shader edits. Check changed loose assets, PK3 winners, missing images and repeated reloads without GPU leaks. |
| MV-22 | Blocked | M | MV-05 | Implement `deformVertexes bulge` in material compilation and drawing. Check UV-dependent displacement along the posed normal at fixed times, matching colour, depth, glow and wireframe passes. Keep diagnostics for malformed or unsupported deformations. |

## Capture and reopening

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-23 | Ready | M | — | Render a transparent offscreen frame and offer PNG export and clipboard copy with optional overlay suppression. Test orientation, alpha at hair edges, glow, DPI and identical pixels for both outputs. Confirm file replacement, write atomically and handle cancelled saves or unavailable clipboard without changing the viewport. |
| MV-24 | Blocked | S | MV-23 | Add always-on-top to the detached window, distinguish recent models by parent folder and expose viewer shortcuts within viewport focus. Verify window reopen, unsupported hosts and that text copy and search still work in editors. |
| MV-25 | Blocked | L | MV-03, MV-04, MV-09, MV-13, MV-16, MV-17, MV-19 | Automatically restore camera, LOD, skin parts, visibility, entity colour, animation tracks, frame, equipment tree and saber settings per profile and model. Support explicit save, load and reset of local scenes. Test two same-named models, changed winners, missing children and malformed or newer state. |
| MV-26 | Blocked | M | MV-06, MV-07, MV-14, MV-18, MV-20, MV-21, MV-22, MV-24, MV-25 | Run the combined workflow below. Record results for each task, platform limitations and remaining visual discrepancies. Link evidence before marking the workflow complete. |

### Scene storage

For MV-25, first round-trip a versioned local scene using stable asset keys
and revision data. Then add automatic restore after model resolution, with
bounded attachment depth and a warning for each skipped override. Never
silently reapply stale indices to a changed mesh. Keep local paths out of
shared files. Reuse the scene representation for future named presets.
[CAP-02 and CAP-04](renderer-compatibility.md#game-renderer-compatibility)
retain ownership of matched game comparisons and batch preset replay.

## Combined verification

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
