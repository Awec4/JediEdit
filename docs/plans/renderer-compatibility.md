# Renderer compatibility

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Compare a fixed scene across game targets first. Native Vulkan presentation has a separate decision.
The [implementation record](../archive/model-viewer-plan.md) preserves IDs 01–13,
R1, the R2 selector, R3–R4, F1–F2, S1–S7, E1–E4, P1–P8 and C1–C3.
See [preview architecture](../preview-architecture.md) and [screen layouts](../ui-design.md#planned-preview-workspace).

## Game renderer compatibility

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| R5 | Ready | M | R2, S7, P2, CAP-07 | Compare matched Classic and Vulkan frames with fixed stage order, glow, alpha, depth and particle probes. Record differences or agreement. Only reproduced differences justify follow-up changes. |
| CAP-01 | Ready | M | R3, R4, CAP-07 | Match Rend2 game frames against the same fixture. Check pass order, glow, alpha cutouts and HDR fog. Record target, backend and unsupported passes separately. |
| CAP-02 | Ready | M | [archived steps 10–13](../archive/model-viewer-plan.md#10-evaluate-and-display-skeletal-poses-05-08-09), [C1–C3](../archive/model-viewer-plan.md#combined-previews), CAP-07 | Compare bind and bent poses with ModView, then grips, blade color and combined effects with game frames. Report missing reference sources by platform. |
| CAP-03 | Ready | S | — | Show and copy selected game target, actual backend and fallback or failure reason beside playback controls. |
| CAP-04 | Ready | M | — | Save and restore named local view presets. See [storage checks](#cap-04-local-view-presets). |
| CAP-05 | Blocked | M | CAP-04, MV-44 | Replay a preset group against a selected revision. Preserve order, report missing inputs per view and flag newly substituted materials or fallback rendering after a rebuild. Compare two runs on the same backend. |
| CAP-06 | Ready | M | MV-44 | Share offscreen GL capture between tools. See [context checks](#cap-06-offscreen-capture). |
| CAP-07 | Done | M | MV-44 | Fix a reproducible comparison scene, camera and measurement procedure for renderer and pose checks. |
| R6 | Deferred | M | R1 | Prototype a native Vulkan editor backend independently of game targets. Evaluate Avalonia presentation, device selection, shader compilation, depth targets and swapchain lifetime. Render the 02 mesh on supported hosts. Record Windows, Linux and macOS portability requirements, DPI, resize, device loss, licensing and packaging costs. |
| R7 | Blocked | L | R6, S5 | If viable, implement native Vulkan submission for shared material passes with explicit backend reporting and OpenGL fallback. Compare identical scenes with the game target held fixed. Exercise missing drivers and failed initialization. Document the decision if deferred. |

Keep the selector experimental pending evidence. Follow the
[comparison fixtures](../archive/model-viewer-plan.md#comparison-of-openjk-and-the-mb2-renderer)
and [lookup rules](../archive/model-viewer-plan.md#mb2-renderer-lookup-rules).
Keep synthetic regressions runnable without game files. Record manual capture gaps separately.

R6–R7 do not block game renderer comparisons. Keep a target labelled
experimental until there is reference evidence.

### CAP-03 Preview status

[PreviewSession](../../Rendering/PreviewSession.cs) already emits backend and
failure messages. Pass separate target, backend and reason values to the
[playback bar](../../Views/PlaybackBar.axaml.cs) instead of parsing that text.
Keep status keyboard-copyable. Show unavailable while no backend exists.

- [ ] Simulate an initialization exception, a no-frame timeout and context loss.
  Verify editing remains usable and a successful retry clears the old reason.
- [ ] Change target on the same backend. Check copied and displayed status
  agree and a Vulkan target never implies native Vulkan rendering.

### CAP-07 Comparison fixture

Prepare a synthetic two-joint pose and a deterministic material and effect
scene with an opaque depth marker, alpha cutout, emissive patch and fog ramp.
Record viewport, camera, lights, frame, seed, target and actual backend in a
local comparison sheet. Keep game files and reference captures outside git.

- [x] Reproduce the same scene twice. Reject mismatched settings before
  comparing. Check stage order and masks exactly, log per-channel deltas
  for the patch and ramp, and flag joint or grip drift above one screen pixel.
- [x] Exercise a deliberate stage reversal, shifted bolt and mismatched frame.
  For game and ModView comparisons record build and renderer settings, and
  classify visual differences separately from missing reference evidence.
  Keep the comparison tasks open until their named references are available.
CAP-07 covers the procedure and comparator only. ComparisonSceneTests
writes synthetic CPU probes for bind and bent poses to obj/agent/comparison.json
and exercises build, frame, backend, stage, mask, color and grip perturbations.
It runs no rendering backend. Game and ModView evidence remains outstanding.

### CAP-04 Local view presets

Store camera, exact frame, seed, target, material and optional skin and attachment
keys under a versioned profile, asset and revision identity. Round-trip two named
views and a group in a temporary directory. Test same-name assets, missing parts,
a changed revision, malformed data and a newer schema. Require explicit review
before rebinding. Preserve the prior file on failed atomic replacement. Switching
presets leaves documents clean. MV-25 extends this record with automatic scene
restore. CAP-05 owns replay, CAP-02 owns game evidence and AUD-13 checks winners.

### CAP-06 Offscreen capture

Extract context creation and teardown from [ModelShot](../../tools/Screenshots/ModelShot.cs)
behind a shared capture interface. Keep Windows EGL symbol loading platform-specific.
Reuse [ModelCapture](../../Rendering/ModelCapture.cs) for preparation. Bound dimensions
and concurrent work before allocation. Test cancellation, thread ownership, cleanup
after initialization failure and a successful retry with a fake context. Compare
a synthetic textured PNG before and after extraction on an available backend.
Record unavailable platforms under PLAT-08.

Use the same two-joint test model in CAP-06 and MV-72. Include two source
archives with identical virtual paths but visibly different skin colors.
After changing the winner, compare the resolved member and revision before
checking pixels. A stale session must fail even if the old texture is cached.
Use the same renderer for exact comparisons and record backend differences
separately.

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

### CAP-01 Rend2 comparison

Use the CAP-07 probes and comparison sheet. Someone must capture the frames
in a local game running Rend2. Without them, record the missing reference and
leave this open.

### CAP-02 Pose comparison

Use the CAP-07 joint and grip checks. Capture ModView and game frames locally
at the same animation frame and camera. Record each missing reference by
platform and leave its comparison open.

### R5 Classic and Vulkan comparison

Hold the scene, camera and light fixed and change only the game renderer.
Capture both frames locally and compare with the CAP-07 tolerances. Editor
frames alone cannot complete this.
