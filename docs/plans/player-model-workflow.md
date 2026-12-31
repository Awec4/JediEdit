# Player model workflow

[Roadmap](../ROADMAP.md) · [Plan index](README.md) · [Model preview](model-viewer-enhancements.md#player-model-checks) · [Asset authoring](asset-authoring.md#player-model-authoring)

Take a skinned model from a modelling tool into JediEdit, check it against
reference art and game poses, then verify a new player PK3. The Gimli exercise
exposed stretched mail, boots sampling the background and a coat that looked
correct standing still but clipped during a run.

## Delivery order

1. Extract [CAP-06](renderer-compatibility.md#cap-06-offscreen-capture) from the
   [screenshot tool](../../tools/README.md#textured-glm-screenshots), then expose it over MCP with MV-72. Use the same render path for portraits and pose batches.
2. Agree on import limits and axis conventions, then map the imported
   skeleton to a target GLA. Check a small GLM round trip before adding
   mesh transformations, editable bolts or generated detail levels.
3. Build reference and motion checks on the existing viewer tasks. Use the
   same skin mappings, validation results and package review in the UI and tools.

### Ownership

[Viewer enhancements](model-viewer-enhancements.md) owns MV-01–51. This plan
owns MV-52 onward and ASSET-39–40. IDs follow assignment order. The following
four tasks separate extensions from their original prerequisites.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-58 | Blocked | S | MV-51 | Synchronize orbit, zoom and scrubbing between live revision views. Check both directions without refitting or feedback loops. |
| MV-60 | Blocked | M | MV-08 | Compare bind-pose joint distances and limb-to-height ratios with a reference skeleton. Test a shorter leg, excluded equipment and missing joints. |
| MV-65 | Blocked | S | MV-45 | Compose a contact sheet labelled by clip, frame and view. Keep a warning cell for each missing or fallback sample without reordering later frames. |
| MV-75 | Blocked | M | MV-50, MV-49 | Export versioned CLI and MCP JSON with stable codes, severity, member, field, offset, expected and observed values where available. Compare reports on a malformed LOD and a missing portrait. Allow binary-only validation without package inspection. |

## Model interchange

Use [ASSET-13](asset-authoring.md#player-model-authoring) for the reverse
direction, GLM to GLB. Keep imported geometry in a staged model. ASSET-14
owns direct vertex edits and ASSET-15 owns verified archive rebuilding.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-39 | Proposed | L | — | Import a skinned GLB or glTF for inspection. Decide supported accessors, material channels and local resource boundaries. Start with one embedded mesh and skin. Verify units, winding, UV seams, materials, inverse binds and weights. Report unsupported extensions and reject out-of-range buffers before staging. |
| MV-52 | Blocked | M | ASSET-39 | Compare imported joints with a target GLA by name, parent and bind transform. Review explicit mappings for missing or ambiguous names. Test reordered siblings, a mirrored limb and an unmapped weighted joint that prevents export. |
| ASSET-40 | Blocked | L | ASSET-39, MV-52, MV-50 | Write a native GLM against an existing GLA. Start with one LOD. Check bone palettes, packed weights, offsets and surface limits before publishing a new file atomically. Reopen independently, compare a known posed vertex and reject an over-limit surface without truncation. |
| MV-53 | Proposed | M | MV-52 | Preview alignment, uniform scale and bind-pose corrections. Decide which transforms can preserve the target skeleton. Check that inverse binds, normals and bolt origins stay aligned in two poses and that reset restores the import. |
| MV-54 | Blocked | M | MV-48, ASSET-40, ASSET-43 | Create, move and orient a staged bolt using the preview axes. Reopen a GLM and compare the hand attachment transform in two poses. Reject duplicate names and zero-area triangles. Verify undo leaves unrelated surfaces unchanged. |
| MV-55 | Proposed | L | ASSET-40, MV-02 | Evaluate automatic lower-detail meshes. Choose a reduction method and error budget for seams, joint deformation and silhouettes. Verify reduced triangle counts, preserved bolts and skin names, and an unchanged original level after reopening. |

## Reference and pose checks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-56 | Blocked | S | MV-09 | Offer orthographic front, side, rear and top views at a shared scale. Check a measured box at two depths and restore the previous perspective camera. |
| MV-57 | Blocked | M | MV-56 | Align a local reference sheet per view using crop, offset, scale and opacity. Verify shoulder and boot landmarks survive resizing. Exclude reference art from player packages and clean captures. |
| MV-59 | Blocked | M | MV-57 | Compare the projected silhouette with a supplied or traced mask. Show excess and missing areas separately. Test a matching outline, a wider helmet and a reference with an opaque background. |
| MV-61 | Blocked | M | MV-10 | Provide a player test set by clip name covering idle, walk, run, strafe, jump, crouch, roll, saber stances and attacks, ranged fire, pain, knockdown and death. Resolve ranges from the active animation file. Test reordered clips and report unavailable moves without substituting unrelated frames. |
| MV-62 | Proposed | L | MV-61 | Evaluate bounded intersection checks between selected posed surfaces. Decide tolerances and exclusions for intended contact. Report frame and triangle pairs for a thigh passing through a coat. Check a clean stance and adjacent faces sharing an edge. |
| MV-63 | Blocked | M | MV-08, MV-61 | Measure each sole against a fixed floor during marked contact intervals. Test planted, hovering and penetrating feet and an airborne jump. Keep the floor fixed across samples. |
| MV-64 | Blocked | M | MV-48, MV-15 | Compare each posed grip with a chosen hilt or weapon anchor. Show positional and angular differences. Test both hands, a reversed axis and a missing target. Keep game comparison in [CAP-02](renderer-compatibility.md#game-renderer-compatibility). |

## Textures and skins

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-66 | Blocked | S | MV-46 | Export the selected UV layout as a transparent PNG or SVG for painting. Check orientation, split seams, surface filtering and pixel dimensions against a known atlas. |
| MV-67 | Blocked | M | MV-46 | Apply a temporary checkerboard and highlight directional stretch. Test a square, a stretched sleeve and a collapsed UV triangle. Restore the original skin without editing it. |
| MV-68 | Blocked | M | MV-46, ASSET-25 | Reuse measured image dimensions to show texels per model unit by triangle and surface. Test a doubled texture resolution, a scaled mesh, zero area and a missing image. |
| MV-69 | Proposed | M | MV-04 | Define material masks for red and blue variants. Decide how to store editable masks outside the package. Preview and stage derived textures with unchanged alpha. Verify dyed cloth leaves skin, gold trim and shared source textures intact. |
| MV-70 | Blocked | M | MV-04, ASSET-02, ASSET-43 | Create or edit a staged `.skin` from the preview. Assign materials and toggle surfaces with `*off`. Verify a helmet and hair swap after reopening, preserve comments and untouched bytes, and discard edits without changing preview defaults. |
| MV-71 | Proposed | S | MV-44 | Generate `icon_<skin>` portraits through textured capture. Decide crop, dimensions, format and replacement review. Check matching helmet and team variants and protect existing custom portraits on cancellation. |

## Automation and package review

Use [MCP session IDs and output limits](../mcp.md). The existing
`preview_asset` response for GLM and MD3 is an untextured thumbnail.
Keep that contract available when textured rendering is unavailable. A
textured request must report the failure explicitly. Keep inspection and
rendering read-only. Reject stale inputs and identify unsupported rendering
explicitly. Run package writes through the existing review and save paths.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-72 | Blocked | M | MV-44, CAP-06 | Adapt MCP session IDs to a revision-checked profile and exact member paths for CAP-06. Reject ambiguous shadows and recheck identity before returning a textured frame. Accept model and skin IDs, exact GLA frame, camera angles, dimensions and transparency. Return PNG and resolved settings. Compare pixels with the screenshot tool on the same backend. Test a stale ID, bad frame, oversized request and unavailable renderer. Keep the lightweight thumbnail available. |
| MV-73 | Blocked | M | MV-01, MV-06 | Page through surfaces, joints, bolts and vertex influences over MCP using the inspector's identities. Verify duplicate names, normalized weights, hidden surfaces and stale page tokens. |
| MV-74 | Blocked | M | MV-72, MV-45, MV-65 | Sample named clips or explicit frames in bounded MCP batches. Reuse pose replay and return labelled images or a contact sheet with per-sample errors. Verify order, cancellation, total pixel limits and an invalid middle frame. |
| MV-76 | Proposed | M | MV-21 | Extend manual texture reload to opt-in monitoring of model, skin, GLA, texture and PK3 changes. Decide how to coalesce saves and resolve dirty conflicts. Test atomic replacement, changed winners, failed reload and profile switches. Preserve unsaved edits and the last good pose. |
| MV-77 | Blocked | M | MV-49, ASSET-15 | Add a player package recipe to CLI and MCP using the existing bundle planner, validation and save operations. Review skins, portraits, sounds and external skeleton dependencies before writing a fresh PK3. Test matching manifests, stale bundle rejection, conflicting paths and reopening with the original archive unchanged. |
| MV-78 | Proposed | M | CAP-05, MV-10 | Export a bounded frame sequence with timestamps for a running clip. Check coat clipping between endpoints, exact frame order, fixed camera, cancellation and partial-output cleanup. Evaluate GIF or video encoding separately. |
| MV-79 | Proposed | M | MV-04 | Resolve an mbtc slot and mbch class to player, skin, saber and portrait using profile winners. Compare two classes sharing a model, a missing skin and a team switch without dirtying files. |
| MV-80 | Proposed | M | MV-63 | Compare visual height with documented gameplay bounds per build. Record standing and crouching clearance in game. Mark unknown collision rules unverified even when sole measurements pass. |
| MV-81 | Proposed | S | — | Validate a [run note](../photo-to-player-model.md#start-a-run) per build and integration mode (standalone, replacement, FA). Record inputs, permissions, assumptions, tools, variants, reference player, last verified stage and next action. Test missing evidence and separate results for two modes. |

MV-81 owns the [playability matrix](../photo-to-player-model.md#6-verify-playability-and-hand-off).
Record expected and observed results with evidence per variant for spawn and respawn,
movement, weapon use, damage, death, distance and team changes. Mark skipped cases
explicitly. MV-61 supplies repeatable poses and CAP-02 owns matched game frames.

## Verification

Follow the [definition of done](README.md#definition-of-done). Use a synthetic
two-joint model, alternate skins, a small atlas and a short animation in a
temporary profile. Check a changed package at the same path. Record native
renderer and in-game checks separately from parser and pose tests.
