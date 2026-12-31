# MAP-05 Resolve and inspect dependencies

[Overview and dependencies](README.md#phase-sequence) · [Previous](04-game-data-integration.md) · [Next](06-build-and-play.md)

MAP-12 owns the index and traversal below. MAP-05 connects incremental
refresh and navigation to the embedded edits from phase 4.

- [ ] **MAP-05.01** Extend `MapLink` and `AssetIndex` with forward and reverse edges carrying
  source field or entity, target path, resolved origin and required/optional
  status. Reuse the [preview resolver](../../archive/model-viewer-plan.md#01-resolve-binary-assets-on-demand) for binary assets.
- [ ] **MAP-05.02** Traverse map → siege → team → class, NPCs, vehicles, weapons, sabers,
  models, skins, textures, shaders, effects, icons, audio and scripts.
  Mark dynamic references as unverified and allow explicit package additions.
- [ ] **MAP-05.03** Refresh affected edges on edit, rename or profile switch. Surface missing
  targets, shadowing, rename impact and potentially unused project assets.
  Never delete assets based on reachability alone.
- [ ] **MAP-05.04** Add navigation from each issue to the responsible entity or field.
  Test cycles, case differences, shared dependencies, stale cache entries and
  an installed asset overridden by a project copy.

**Exit check.** Break a texture and a class link, locate both from Problems,
repair them and verify package selection updates without reopening the project.
