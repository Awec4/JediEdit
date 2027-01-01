# Player model workflow

[Roadmap](../ROADMAP.md) · [Plan index](README.md) · [Model preview](model-viewer-enhancements.md#player-model-checks) · [Asset authoring](asset-authoring.md#player-model-authoring)

Take a skinned model from a modelling tool into JediEdit, check it against
reference art and game poses, then verify a new player PK3. The Gimli exercise
exposed stretched mail, boots sampling the background and a coat that looked
correct standing still but clipped during a run.

## Delivery order

1. Extract [CAP-06](renderer-compatibility.md#cap-06-offscreen-capture) from the
   [screenshot tool](../../tools/README.md#textured-glm-screenshots), then expose it over MCP with MV-72. Use the same render path for portraits and pose batches.
2. Inspect one embedded mesh under the limits below, then map the imported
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
| MV-60 | Done | M | MV-08 | Compare bind-pose joint distances and limb-to-height ratios with a reference skeleton. Test a shorter leg, excluded equipment and missing joints. |
| MV-65 | Blocked | S | MV-45 | Compose a contact sheet labelled by clip, frame and view. Keep a warning cell for each missing or fallback sample without reordering later frames. |
| MV-75 | Done | M | MV-50, MV-49 | Export versioned CLI and MCP JSON with stable codes, severity, member, field, offset, expected and observed values where available. Compare reports on a malformed LOD and a missing portrait. Allow binary-only validation without package inspection. |

### MV-75 Package diagnostics

Export versioned validation and package reports over CLI and MCP.

## Model interchange

Use [ASSET-13](asset-authoring.md#player-model-authoring) for the reverse
direction, GLM to GLB. Keep imported geometry in a staged model. ASSET-14
owns direct vertex edits and ASSET-15 owns verified archive rebuilding.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ASSET-39 | Done | M | — | Inspect one embedded skinned GLB. Validate all referenced ranges, decode one pose and compare seams, weights and materials without publishing a file. |
| MV-52 | Ready | M | ASSET-39 | Compare imported joints with a target GLA by name, parent and bind transform. Review explicit mappings for missing or ambiguous names. Test reordered siblings, a mirrored limb and an unmapped weighted joint that prevents export. |
| ASSET-40 | Blocked | L | ASSET-39, MV-52, MV-50 | Write a native GLM against an existing GLA. Start with one LOD. Check bone palettes, packed weights, offsets and surface limits before publishing a new file atomically. Reopen independently, compare a known posed vertex and reject an over-limit surface without truncation. |
| MV-53 | Blocked | M | MV-52 | Apply one reversible root alignment with translation, proper rotation and positive uniform scale. Recompute inverse binds, normals and bolt origins. Verify two poses, reset and rejection of a shear or per-joint remap. |
| MV-54 | Blocked | M | MV-48, ASSET-40, ASSET-43 | Create, move and orient a staged bolt using the preview axes. Reopen a GLM and compare the hand attachment transform in two poses. Reject duplicate names and zero-area triangles. Verify undo leaves unrelated surfaces unchanged. |
| MV-55 | Blocked | M | ASSET-40, MV-02 | Evaluate constrained edge collapse in memory. Lock seams, material boundaries and bolt vertices. Compare source and reduced silhouettes, triangle counts and posed displacement at fixed views. Report infeasible cases. |
| MV-82 | Ready | M | ASSET-39 | Load a glTF with relative local buffers and base color images inside one selected root. Bound aggregate size and reject remote, escaping, redirected and missing resources. Match an embedded GLB pose. |
| MV-83 | Blocked | M | MV-55 | Publish one verified reduced LOD through the native writer. Reject over-budget output. Reopen and compare bolts, skin names and byte-identical original level. |

### ASSET-39 Embedded mesh inspection

Read a GLB 2.0 with one mesh of indexed triangle primitives, one embedded
buffer, one skin and one UV set. Accept finite float positions, normals, UVs,
weights and inverse binds, unsigned byte or short joints and unsigned short
or int indices. Support a base color factor and optional embedded PNG per primitive.
List omitted channels. Reject unsupported required extensions, sparse or
compressed data and external references. Keep imported data in memory.

- [x] Cap input at 64 MiB, vertices at 100,000, joints at 256 and image edges
  at 4096. Check offsets, strides, products and bounds before allocation.
  Reject non-finite transforms, cyclic joints, invalid indices and zero weights.
- [x] Keep source meters and handedness through inspection. Apply a documented
  Y-up to Z-up rotation to geometry and skeleton together for display.
  Use a two-joint fixture with a UV seam, known winding and one posed vertex.
  Compare inverse binds and weights. No GLA mapping or native write here.

### MV-52 Joint mapping

Match the inspected joint hierarchy to a target GLA. Require review of ambiguous
names and unmatched influences before allowing native export.

### MV-82 Local glTF resources

Use the same mesh checks for local JSON glTF. Confine relative buffers and
images to the selected directory and bound their combined size.

### MV-55 Reduction budget

Try a 25% triangle reduction first. At a fixed 512-pixel view allow at most
one pixel of silhouette drift and 0.5% of model height in sampled surface
displacement across bind and two bent poses. Require unchanged bolt transforms
and seam pairs. Record the achieved count and both errors. A failed trial
leaves publication blocked until a method passes.

## Reference and pose checks

### MV-56 Orthographic views

Inspect front, side, rear and top views at the same scale.

### MV-57 Reference sheets

Keep crop, offset, scale and opacity per orthographic view. Check registration
against fixed landmarks after a resize and keep art out of clean captures.

### MV-60 Skeleton proportions

Compare bind-pose lengths and proportions with a reference.

### MV-61 Player test clips

Resolve the named movement and combat poses against the active animation
file. Report each missing clip by name.

### MV-62 Surface intersections

Check two surfaces at the selected frame. Identify the faces that cross and
exclude tangencies, adjacent edges and ignored pairs.

### MV-63 Sole contacts

Compare marked contact intervals with one fixed floor across frames. Include
both feet, a jump and examples above and below the floor.

### MV-64 Grip comparison

Measure attachment offsets and orientation at each hand.

### Pose tasks

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-56 | Done | S | MV-09 | Offer orthographic front, side, rear and top views at a shared scale. Check a measured box at two depths and restore the previous perspective camera. |
| MV-57 | Ready | M | MV-56 | Align a local reference sheet per view using crop, offset, scale and opacity. Verify shoulder and boot landmarks survive resizing. Exclude reference art from player packages and clean captures. |
| MV-59 | Blocked | M | MV-57 | Compare the projected silhouette with a supplied or traced mask. Show excess and missing areas separately. Test a matching outline, a wider helmet and a reference with an opaque background. |
| MV-61 | Done | M | MV-10 | Provide a player test set by clip name covering idle, walk, run, strafe, jump, crouch, roll, saber stances and attacks, ranged fire, pain, knockdown and death. Resolve ranges from the active animation file. Test reordered clips and report unavailable moves without substituting unrelated frames. |
| MV-62 | Ready | M | MV-61 | Check two selected surfaces in a single pose. Report intersecting face IDs and frame. Exclude shared edges, tangential contact and explicit ignored pairs. Test coat penetration, a clean stance and near-contact. |
| MV-84 | Blocked | M | MV-62 | Scan up to 120 sampled poses for crossing pairs. List first and last frames per pair. Test a clean endpoint with intermediate clipping, cancellation and a truncated scan. |
| MV-63 | Ready | M | MV-08, MV-61 | Measure each sole against a fixed floor during marked contact intervals. Test planted, hovering and penetrating feet and an airborne jump. Keep the floor fixed across samples. |
| MV-64 | Done | M | MV-48, MV-15 | Compare each posed grip with a chosen hilt or weapon anchor. Show positional and angular differences. Test both hands, a reversed axis and a missing target. Keep game comparison in [CAP-02](renderer-compatibility.md#game-renderer-compatibility). |

Use a contact tolerance of one millionth of the posed bounding-box diagonal
for MV-62. Cap candidate triangle pairs at 100,000 per frame. A zero-size
model or exhausted budget produces an incomplete result, never a clean pass.

## Textures and skins

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MV-66 | Done | S | MV-46 | Export the selected UV layout as a transparent PNG or SVG for painting. Check orientation, split seams, surface filtering and pixel dimensions against a known atlas. |
| MV-67 | Done | M | MV-46 | Apply a temporary checkerboard and highlight directional stretch. Test a square, a stretched sleeve and a collapsed UV triangle. Restore the original skin without editing it. |
| MV-68 | Ready | M | MV-46, ASSET-25 | Reuse measured image dimensions to show texels per model unit by triangle and surface. Test a doubled texture resolution, a scaled mesh, zero area and a missing image. |
| MV-69 | Ready | M | MV-04, ASSET-43 | Store editable grayscale masks in a local sidecar keyed by source revision and material. Preview red and blue cloth and stage separate derived textures. Test unchanged alpha, skin, trim and source, stale masks and cancel. |
| MV-70 | Ready | M | MV-04, ASSET-02, ASSET-43 | Create or edit a staged `.skin` from the preview. Assign materials and toggle surfaces with `*off`. Verify a helmet and hair swap after reopening, preserve comments and untouched bytes, and discard edits without changing preview defaults. |
| MV-71 | Done | S | MV-44 | Export an icon for one selected skin from existing textured capture. Preview crop and confirm replacement. Preserve custom images on cancel. |

### MV-68 Texel density

Use the winning texture dimensions from ASSET-25. Report unavailable measurements for missing images or degenerate triangles.

### MV-69 Texture masks

Keep masks in revision-keyed sidecars. Stage two colour variants separately
and check unchanged source, trim and alpha, cancellation and stale masks.

### MV-70 Skin editing

Stage material assignments and hidden surfaces from the preview. Reopen the
result, compare untouched comments and test discarding a helmet and hair swap.

### MV-66 UV layout export

Export the selected UV layout as a transparent PNG or SVG.

### MV-67 Texture stretch

Highlight UV distortion with a temporary checkerboard.

### MV-71 Skin portraits

Use [ModelCapture](../../Rendering/ModelCapture.cs) with the current pose
and a user-adjustable square crop, initially head and shoulders. Export a
256 × 256 transparent PNG named `icon_<skin>.png` as a loose copy. Confirm
overwrites and publish atomically. Check helmet and team variants, missing
skin, cancellation and capture failure. Keep game loader verification and
automatic package insertion outside this export.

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
| MV-73 | Done | M | MV-01, MV-06 | Page through surfaces, joints, bolts and vertex influences over MCP using the inspector's identities. Verify duplicate names, normalized weights, hidden surfaces and stale page tokens. |
| MV-74 | Blocked | M | MV-72, MV-45, MV-65 | Sample named clips or explicit frames in bounded MCP batches. Reuse pose replay and return labelled images or a contact sheet with per-sample errors. Verify order, cancellation, total pixel limits and an invalid middle frame. |
| MV-76 | Done | M | MV-21 | Opt in to watching models, skins, GLA, textures and archives. Coalesce by source for 300 ms, re-resolve winners and prompt on dirty conflicts. Test atomic replacement, failed reload and profile switch. Retain edits and last good pose. |
| MV-77 | Ready | M | MV-49, ASSET-15 | Add a player package recipe to CLI and MCP using the existing bundle planner, validation and save operations. Review skins, portraits, sounds and external skeleton dependencies before writing a fresh PK3. Test matching manifests, stale bundle rejection, conflicting paths and reopening with the original archive unchanged. |
| MV-78 | Blocked | M | CAP-05, MV-10 | Export at most 120 ordered PNG frames at up to 1024 × 1024 with timestamps and fixed camera. Verify intermediate coat clipping, exact order, cancellation and partial-output cleanup. Exclude video encoding. |
| MV-79 | Done | M | MV-04 | Resolve an mbtc slot through the winning mbch and its explicit player, skin, saber and portrait. Show documented profile fallbacks and unresolved names. Compare two classes sharing a model, a missing skin and a team switch with no writes. |
| MV-80 | Blocked | M | MV-63 | Record standing and crouching clearance per build in a fixed test doorway. Compare the visual measurement against documented collision bounds. Mark unverified rules unknown even if sole checks pass. |
| MV-81 | Done | S | — | Validate [run notes](../photo-to-player-model.md#start-a-run) separately for each build and integration mode. Report missing evidence and the next action. |

### MV-73 Model inspection over MCP

Page through mesh, bolt and influence data over MCP.

### MV-76 Asset watching

Watch for model and texture changes and protect unsaved work.

### MV-77 Player package recipe

Reuse the verified archive write from ASSET-15 and the MV-49 package inventory.
Compare CLI and MCP manifests and test a stale bundle before publishing a new PK3.

### MV-79 Team slot preview

Resolve a team slot to its class, player, skin, saber and portrait.

### MV-81 Run note validation

Add a read-only check to the [player guide](../photo-to-player-model.md#start-a-run).
Use its example as the field list. Require source permissions and assumptions,
tool versions, variants, reference player, last verified stage and next action.
Accept unknown build or mode in a draft but report it as incomplete before
rigging. Keep standalone, replacement and FA results separate. Exercise a
missing evidence field and a passed standalone check paired with an untested
FA variant. Use synthetic notes and keep private paths out of examples.

MV-81 owns the [playability matrix](../photo-to-player-model.md#6-verify-playability-and-hand-off).
Record expected and observed results with evidence per variant for spawn and respawn,
movement, weapon use, damage, death, distance and team changes. Mark skipped cases
explicitly. MV-61 supplies repeatable poses and CAP-02 owns matched game frames.

## Verification

Follow the [definition of done](README.md#definition-of-done). Use a synthetic
two-joint model, alternate skins, a small atlas and a short animation in a
temporary profile. Check a changed package at the same path. Record native
renderer and in-game checks separately from parser and pose tests.

The Windows 10 x64 Debug run on `9525b1f-dirty` with .NET SDK 10.0.405
passed all 2,601 tests with no skips (full run `81d37754138b4a07bfe7c623ad7e1ca1`).
See the [verification ledger](../verification.md) for the individual checks.

- ASSET-39 and ASSET-13 share a two-joint fixture. `GlbTests` compares a
  posed vertex against native skinning, checks the seam and embedded image,
  and rejects invalid ranges, cyclic joints and unsupported inputs. The
  multi-surface round trip verifies rebased indices, separate embedded PNGs
  and rejection of an invalid material on the second primitive. Export
  tests identify the joint with a singular bind or inverse bind matrix.
- `PlayerPoseTests` covers MV-56, MV-60, MV-61, MV-64, MV-66, MV-67 and MV-71.
  Checks include two depths, camera restoration, a shorter leg, missing
  joints, all 19 moves in reverse order, reversed and degenerate anchors,
  culture-independent measurements, a rectangular atlas, collapsed
  UVs, restored materials, alpha and cancellation. Only body joints contribute
  to skeleton height. `KeyboardAccessTests` exercises the projection picker.
- `McpTests` checks MV-73 and MV-75 with duplicate names, hidden surfaces,
  bolt and influence indices, stale pages, a damaged LOD and a missing portrait.
  Both transports return the same JSON for the same package and renderer.
  An unrelated removal leaves inspection usable. Changing the rig invalidates
  joint inspection and reports while surface inspection remains available.
  Rend2 detects missing normal, specular and packed maps and verifies changes
  to resolved lighting textures.
- `PlayerWorkflowTests` covers MV-76, MV-79 and MV-81 with atomic replacement,
  a changed PK3 winner, a replaced texture and a corrupt replacement with
  the clip queue still active, pending edits, profile changes, two
  classes sharing a mesh, both grips, missing assets and separate playability
  results per build, mode and variant. It also checks directory renames and
  moves across watched roots, renderer changes during ordinary and confirmed
  reloads, callback retry, shared shader subscriptions, skin checks after
  disabling watch, slider coalescing, malformed JSON and YAML, quoted hash
  characters, invalid status values, duplicate keys and run-note limits.

On Windows, an additional offscreen ANGLE check drew a synthetic textured
quad with 61,504 opaque pixels from both front and rear. The checker showed
red U stretch. Restoring materials and perspective yielded byte-identical PNGs
and the 256-pixel crop retained transparent corners. In-game scale, visual
parity and portrait loading still require game checks.
