# Renderer compatibility

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Compare a fixed scene across game targets first. Native Vulkan presentation has a separate decision.
The [implementation record](../archive/model-viewer-plan.md) preserves IDs 01–13,
R1, the R2 selector, R3–R4, F1–F2, S1–S7, E1–E4, P1–P8 and C1–C3.
See [preview architecture](../preview-architecture.md) and [screen layouts](../ui-design.md#planned-preview-workspace).

## Game renderer compatibility

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| R5 | Proposed | M | R2, S7, P2 | Compare Classic and Vulkan game output. Implement only observed shader and particle differences, with settings documented. Compare matched frames for stage order, glow, alpha and depth. Record identical behaviour where applicable. |
| CAP-01 | Proposed | M | R3, R4 | Check Rend2 pass order, glow, alpha cutouts and HDR fog against matched game frames. |
| CAP-02 | Proposed | M | 10–13, C1–C3 | Check poses against ModView, then grips, blade color and combined effects against game captures. Record platform gaps. |
| CAP-03 | Proposed | S | — | Expose preview confidence beside the playback controls: game target, actual backend and fallback reason, copyable by the user. Simulate failed initialization and verify that editing and retry remain available. |
| CAP-04 | Proposed | M | CAP-02 | Save local view presets for camera, frame, seed, target and selected material, restored on the same asset revision with a warning when a skin or attachment is missing; changing presets must never mark a game document dirty. Extend this into pinned regression scenes: a named collection of models, materials and effects with expected dependency winners and allowed warnings, rerun after a package change to highlight changed winners or new fallback rendering. Keep machine-specific paths local. |
| R6 | Deferred | M | R1 | Prototype a native Vulkan editor backend independently of game targets. Evaluate Avalonia presentation, device selection, shader compilation, depth targets and swapchain lifetime. Render the 02 mesh on supported hosts. Record Windows, Linux and macOS portability requirements, DPI, resize, device loss, licensing and packaging costs. |
| R7 | Blocked | L | R6, S5 | If viable, implement native Vulkan submission for shared material passes with explicit backend reporting and OpenGL fallback. Compare identical scenes with the game target held fixed. Exercise missing drivers and failed initialization. Document the decision if deferred. |

Keep the selector experimental pending evidence. Follow the
[comparison fixtures](../archive/model-viewer-plan.md#comparison-of-openjk-and-the-mb2-renderer)
and [lookup rules](../archive/model-viewer-plan.md#mb2-renderer-lookup-rules).
Keep synthetic regressions runnable without game files. Record manual capture gaps separately.

R6–R7 do not block game renderer comparisons. Keep a target labelled
experimental until there is reference evidence.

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
