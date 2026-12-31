# MAP-01 Linked workflow and feasibility checks

[Overview and dependencies](README.md#phase-sequence) · [Next](02-shared-core.md)

- [ ] **MAP-01.01** Record baseline commits, build instructions, third-party notices and
  test results for both repositories. Pick a small distributable fixture with
  two teams, one custom class, one stock class, an NPC and a texture.
- [ ] **MAP-01.02** Define a versioned `.jediedit.json` manifest with project ID, map IDs,
  relative map source paths, content roots, target game and build settings.
  Keep install paths, compiler location and UI state local to the profile.
  Reject escaping paths and unsupported versions before writing anything.
- [ ] **MAP-01.03** Add New/Open Project and Open in EmBeeMap. Support one active map first.
  Export a saved revision's siege and roster for JediEdit to inspect. Detect
  external changes and require conflict resolution for dirty documents.
- [ ] **MAP-01.04** Author a project-local `.mbch` in JediEdit. Select its basename in
  EmBeeMap's Teams panel and include its bytes via the existing pack extras
  under `ext_data/mb2/character/`. Use the existing compiler and packer.
- [ ] **MAP-01.05** In parallel, prototype a local React build in an Avalonia 12 web view.
  Inventory Tauri calls starting with `src/lib/tauriActions.ts`. Measure
  startup, frame times and memory against standalone on the same scene.
  Test GPU rendering, pointer capture, keyboard focus, DPI, resize, menus,
  tab suspension and recovery after a renderer crash. Record a separate
  embed or retain-linked decision. MAP-10 records the trial. Only an approved host unlocks MAP-03.

**Exit check.** Reopen the project from a different folder, rebuild and
play the fixture. Verify the custom class spawns on the expected team.
The [host trial](README.md#host-decision) has a separate decision and exit.
A failed or incomplete viewport trial must leave linked mode usable.
