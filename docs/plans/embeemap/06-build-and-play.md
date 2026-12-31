# MAP-06 Build, package and play

[Overview and dependencies](README.md#phase-sequence) · [Previous](05-dependencies.md) · [Next](07-release.md)

Use MAP-14 for compilation, MAP-15 for verified packaging and MAP-06 for
deployment and the play check. Keep the output of each independently testable.

- [ ] **MAP-06.01** Freeze a validated revision after resolving unsaved edits. Export map
  source to staging and run a configured external q3map2 with captured logs,
  cancellation and exit checks. Mark the BSP stale when compile inputs change,
  along with any `.ent` and `.weather` file made from it.
- [ ] **MAP-06.02** Compare against `src/lib/pack.ts` and `src/hooks/usePackBuild.ts`.
  Preserve arena, optional map source, scripts, generated skies, presets,
  audio and model choices. Use authored siege/team bytes exactly once.
- [ ] **MAP-06.03** Show the final path, source and inclusion reason for every entry.
  Include required custom dependencies, omit installed stock files by default
  and block unresolved required assets, unsafe paths and case-folded collisions.
- [ ] **MAP-06.04** Build a fresh archive in a temporary file, verify entries and atomically
  move to an unused destination. Keep ordinary SaveService copy/overwrite
  behavior separate. Never update an existing PK3 in place.
- [ ] **MAP-06.05** Add explicit deployment and Play commands with target profile preview,
  unique package names and an install record. Offer removal of only the
  unchanged package installed by this run. Preserve build output on launch failure.

**Exit check.** Compare sorted paths and entry bytes with the fixture's expected
manifest. Simulate compiler failure, cancellation and an occupied destination.
On a clean MBII profile verify both teams, custom class, NPC, audio and objective
completion, then remove the test deployment.
