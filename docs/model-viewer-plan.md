# Model and animation viewer

Status — proposed. Each numbered item is one reviewable pull request. The
first useful release previews textured weapons, hilts and characters. The
second adds animation playback. Equipment on characters follows separately.

## Review rules

- Keep loaders and pose evaluation independent of Avalonia. Pass immutable
  mesh, material and pose data to the renderer. Keep GPU resources in the view.
- Preview the current in-memory selection. Never commit a field, rebuild the
  document from preview data, change save policy or mark a file dirty.
- Use synthetic fixtures in ordinary xUnit tests. Use `[CorpusFact]` or
  `[CorpusTheory]` for local archives. Never commit game assets.
- Include the checks below in each PR and run `dotnet test JediEdit.sln`.
  For visual changes record platform, graphics backend, local asset path,
  expected result and observed result. Update the user guide as controls ship.
- Before porting code, record the exact upstream revision, file-level grant,
  notices and changes in [third-party notices](../THIRD-PARTY-NOTICES.md).
  Check [MD3View](https://github.com/UberGames/MD3View) and
  [Blender Jedi Academy Tools](https://github.com/mrwonko/Blender-Jedi-Academy-Tools)
  per file. Use OpenJK and ModView for behavioral comparisons. Exclude
  GPLv2-only, unlicensed and unclear code from the combined application.

## Release A — static inspection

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
This can proceed alongside 01.

### 03. Read MD3 geometry

Decode surfaces, UVs, normals, vertices, frame bounds and tags into plain C#
data. Keep frame indexing available for playback. No UI changes.

**Review** — assert known coordinates and tag axes on a two-frame fixture.
Reject truncated offsets, overflowing counts and invalid triangle indices
before allocation. Sample a weapon from assets1.pk3.

### 04. Connect the first preview (01–03)

Add an opt-in preview pane and a typed view model for a selected MD3 asset.
Cancel stale loads and clear the previous result when resolution fails.

**Review** — rapidly switch between two weapons and a missing model. Verify
the latest selection wins and browsing preserves original bytes and dirty flags.

### 05. Read GLM meshes and surfaces (03)

Decode the highest-detail mesh, surface hierarchy, visibility defaults, bone
references, weights and GLA path. Retain bolt surfaces for later attachments.

**Review** — check local-to-global bone references, invalid weights and cyclic
hierarchies. Compare the GLM and MD3 versions of `models/weapons2/saber/saber_w`
for scale and orientation in the pane from 04.

### 06. Resolve skins and textures (01, 04, 05)

Apply skin overrides and hidden surfaces. Resolve simple shader image references
and TGA, JPG and PNG textures. Provide an identifiable missing-texture fallback.
Keep full multipass shader emulation out of this change.

**Review** — test a skin override from another PK3, an explicitly hidden
surface, alpha cutouts and missing images. Verify fallback diagnostics name
the unresolved path.

### 07. Connect editor fields (04–06)

Resolve character model and skin variants from MBCH, saberModel from SAB and
weaponModel from WPN where supported. Use the current form or raw editor state
without writing it back. Keep selection logic in the view model.

**Review** — change a skin, undo, switch tabs and close the pane. Exercise
noncanonical casing and spacing. Verify untouched bytes remain identical
and existing unsaved changes survive. Document supported field mappings.

## Release B — animation

### 08. Add playback controls and MD3 interpolation (04)

Introduce a reusable clock, play/pause, loop, speed, frame step and scrub.
Interpolate MD3 frames and tags. Stop scheduling frames while paused or hidden.

**Review** — use a fake clock for midpoint, wrap, last frame and single-frame
cases. Switching models must reset the timeline.

### 09. Decode GLA skeletons and frame samples (01, 05)

Resolve the GLM's skeleton, validate parent links and decode compressed
transforms on demand. Cache by resolved source and invalidate on profile change.

**Review** — check a two-bone fixture, malformed indices and missing GLA.
Sample first, middle and last frames of the local shared humanoid GLA.
Confirm two characters reuse the skeleton without sharing playback state.

### 10. Evaluate and display skeletal poses (05, 08, 09)

Compose hierarchical transforms and bind offsets, interpolate rotations and
translations, then apply weighted skinning. Start with a CPU implementation
that can be tested without a graphics context.

**Review** — verify bind-pose identity, a known joint rotation and a blended
vertex numerically. Compare a posed character against ModView. Measure frame
time and allocations before deciding whether GPU skinning is needed.

### 11. Browse named animations (07, 10)

Read animation.cfg clip names, ranges, playback rates and loop information.
Expose searchable clips and fall back to valid raw frames if metadata is absent.

**Review** — test reverse playback, partial loops, invalid ranges and missing
configuration. Verify standing, running and combat clips on a local character.

## Release C — equipment

### 12. Attach weapons and hilts (07, 10)

Map MD3 tags and Ghoul2 bolts to attachment transforms and update equipment
with each pose. Keep standalone inspection available.

**Review** — verify hand alignment in two poses, left/right selection and a
missing bolt. A failed attachment must leave the character visible.

### 13. Draw saber blades (12)

Use blade attachment transforms and current saber settings for count, colour,
length and radius. Render a simple preview independent of game effects.

**Review** — compare single, double and multi-blade fixtures. Verify changed
settings refresh the preview without altering authored values.

## Release checks

For each release, run the suite with synthetic fixtures and the available
corpus. Record unsupported assets and platform gaps. Exercise repeated profile
changes, measure memory after closing the pane and confirm the editor remains
usable on renderer failure. Check published files for required notices and
exclude game data. Exact gameplay blending, physics and full shader effects
remain outside this plan.
