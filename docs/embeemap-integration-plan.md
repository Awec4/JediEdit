# EmBeeMap integration plan

Proposed, Windows first. See the [roadmap](ROADMAP.md#embeemap-integration)
and [workspace design](ui-design.md#planned-map-workspace). All tasks below
are open. File names and contracts introduced here are proposals.

**First playable milestone.** Open a map project, create a custom character,
assign it to a team, validate the references, compile the map, build a new
PK3 and spawn as that character in MBII. Prove this with linked applications
before making the embedded viewport a release dependency.

## Architecture and ownership

Avalonia owns the window, tabs, dialogs and commands. A UI-independent .NET
core owns project data, asset resolution and writes. EmBeeMap's React editor
runs in a local web view and keeps its map tools, selection, camera and undo
history. Put desktop operations behind a TypeScript interface with two
implementations, the existing Tauri host and the JediEdit bridge. Retain the
standalone editor, CLI and MCP workflows during the transition.

| Data | Authoritative source in an integrated project | Consumers |
| --- | --- | --- |
| Geometry, entities, layers, stamps, scripts, generated skies | EmBeeMap map document and editor state | Map viewport, exporters, automation |
| Authored siege, teams, classes, NPCs and equipment | JediEdit GameFile and FaDocument per virtual path | Forms, raw editor, map inspector, validation |
| Assets and duplicate winners | GameProfile and shared resolver | Pickers, previews, map, package planner |
| Build inputs and outputs | Frozen project revision and build manifest | Compiler, packer, deployment |

**Migration rule.** EmBeeMap v1 stores siege and teams inside
`.embeemap.json` and derives their text exports. During linked operation
those fields stay authoritative and their exports are read-only in JediEdit.
After explicit migration, the integrated map payload references external
documents instead. Generate a complete v1 snapshot on standalone export only
when representable. Never feed a reduced snapshot back over authored text.

## Phase 1 — Linked workflow and feasibility checks

- [ ] Record baseline commits, build instructions, third-party notices and
  test results for both repositories. Pick a small distributable fixture with
  two teams, one custom class, one stock class, an NPC and a texture.
- [ ] Define a versioned `.jediedit.json` manifest with project ID, map IDs,
  relative map source paths, content roots, target game and build settings.
  Keep install paths, compiler location and UI state local to the profile.
  Reject escaping paths and unsupported versions before writing anything.
- [ ] Add New/Open Project and Open in EmBeeMap. Support one active map first.
  Export a saved revision's siege and roster for JediEdit to inspect. Detect
  external changes and require conflict resolution for dirty documents.
- [ ] Author a project-local `.mbch` in JediEdit. Select its basename in
  EmBeeMap's Teams panel and include its bytes via the existing pack extras
  under `ext_data/mb2/character/`. Use the existing compiler and packer.
- [ ] In parallel, prototype a local React build in an Avalonia 12 web view.
  Inventory Tauri calls starting with `src/lib/tauriActions.ts`. Measure
  startup, frame times and memory against standalone on the same scene.
  Test GPU rendering, pointer capture, keyboard focus, DPI, resize, menus,
  tab suspension and recovery after a renderer crash.

**Exit check.** Reopen the project from a different folder, rebuild and
play the fixture. Record measurements and decide whether to embed, change
host or retain linked mode. A failed viewport trial must leave linked mode usable.

## Phase 2 — Extract the shared .NET core

Depends on the fixture and manifest in phase 1. Can proceed during viewport trials.

- [ ] Create a core library in `JediEdit.sln`. Exclude its sources from the
  root app's recursive compile glob and reference the library from app and tests.
  Move FA tokens, parser, game files and profile resolution first, preserving
  public behavior. Keep Avalonia, ReactiveUI and file pickers in the host.
- [ ] Move template lookup, validation and save planning behind testable
  services. Inject template roots and file access. Register code pages before
  decoding Windows-1252 in every executable entry point.
- [ ] Add a project session keyed by source identity and virtual path. Track
  current revision, saved revision, pending edits and external file changes.
  Route both single-file mode and project tabs through the same commit rules.
- [ ] Specify project overlays ahead of installed assets. Retain existing
  duplicate ordering within each tier, including loose-file AddOrder. Expose
  winner, shadowed sources and reason to callers.

**Exit check.** Run existing xUnit tests plus fixtures for BOM, mixed line
endings, unknown tokens, spaced flags, omitted levels, reverted edits and
duplicate winners. Open and close a loose file without loading map dependencies.

## Phase 3 — Host the map editor

Requires a successful embedding trial and the phase 2 session API.

- [ ] Pin a reviewed EmBeeMap revision and document how to update it.
  Separate React entry points from Tauri startup. Bundle production assets
  locally, retain notices and keep Node and Rust out of the text-only build.
- [ ] Define shared JSON fixtures for a versioned handshake, request ID,
  project ID, document ID, base revision, operation, payload and typed errors.
  Start with open map, read asset, select entity, open document, apply edit,
  save snapshot and report diagnostics. Reject stale edits and unknown operations.
- [ ] Restrict the bridge to the bundled origin and an allowlist of commands.
  Resolve asset IDs in the host. Use bounded binary reads and cancellation.
  Keep executable selection, filesystem writes and process launching in .NET.
- [ ] Mount the viewport behind a feature flag. Forward theme tokens and
  focus changes. Keep camera motion and geometry gestures local. Send only
  committed changes and selection events. Checkpoint unsaved map state for
  explicit recovery without changing the saved project.
- [ ] Test reconnects, timeouts, malformed messages, switching projects during
  a read and closing a dirty map. Offer linked mode if the runtime is unavailable.

**Exit check.** Load, edit, undo, save and reopen the fixture offline. Confirm
geometry, layers, selections and stamps survive and no late reply changes a
different project. Compare viewport performance with the phase 1 baseline.

## Phase 4 — Unify map and game-data editing

Requires phases 2 and 3 for the embedded flow. Test conversion independently.

- [ ] Inventory fields in EmBeeMap's `projectFile.ts`, `siegeExport.ts` and
  `mbtc.ts` against JediEdit templates. Cover objectives, round messages,
  team aliases, class order and subclasses. Extend generic FA tokens and
  templates for gaps. Keep unsupported constructs intact and visible in raw text.
- [ ] Import v1 into a new directory. Preview generated paths and collisions
  with authored files. Let the user choose existing text or a new generated
  copy per conflict. Stage and verify all documents before publishing the
  manifest. Leave the original usable on failure or cancellation.
- [ ] Replace embedded siege/team writes in `TeamConfigPanel.tsx` and
  `SiegePanel.tsx` with revision-checked field commands. Use one transaction
  for an objective and its entity links. Reject the whole edit on conflict.
  Refresh form, raw text, grid, map and diagnostics from the accepted revision.
- [ ] Add create/duplicate character from roster, balance review and return to
  the same slot. Link NPC instances to definitions and equipment. Refresh all
  affected instances after an edit without changing their transforms.
- [ ] Add standalone export and CLI/MCP snapshot tests. Report fields that
  cannot survive conversion and prevent silent lossy saves.

**Exit check.** Migrate and reopen twice without duplicate teams. Edit a roster
from both views, undo and verify the same class order. Confirm clean browsing
and unrelated edits preserve authored bytes. Test conflicting raw edits and
the team file byte limit using encoded output.

### Map entity and weather files

The `.ent` form needs only the existing template system, so it can be built and
tested before the embedded editor. Linking it to a map project requires the
ownership rules above.

**`.ent`** is a list of anonymous `{ "key" "value" }` blocks. OpenJK reads
`maps/<map>.ent` in place of the BSP entity lump, in SP and MP. Its MP renderer
still reads the BSP. The editor already loads these files as raw text.

- [ ] Verify how MBII and SWGL load `.ent` and which entity keys they add.
- [ ] Add an `ent.json` template with anonymous rows named by `classname`. In 78
  sampled BSPs, 80 of 192 keys cover 99.5% of all pairs.
- [ ] Let a template accept unknown keys. The current warnings offer to remove
  or rename them, which is wrong for keys that a mod or map tool reads.
- [ ] Show `spawnflags` as an integer first. Its bits depend on `classname`,
  so named checkboxes need per-class field definitions.
- [ ] Report what stops the map from loading: a first entity other than
  `worldspawn` (confirmed in MP), a missing brace or value, more than 64 pairs or more than
  4096 characters in an entity. For a repeated key, explain that the game
  uses the first or the last value depending on the key.
- [ ] Replace the `.ent` word scan in `ReferenceIndex` with template fields for
  `NPC_type`, `fxFile` and SWGL's `NPC_Weapon`. The scan stops once a template
  exists, so the reference tests must cover the change.
- [ ] Export the entity lump of a BSP to a new `.ent` file. Few maps ship one:
  the sample has 78 BSPs and a single `.ent`.
- [ ] In an integrated project, keep the map document authoritative for entities.
  Treat its `.ent` as an export, and warn when an `.ent` overrides a newer BSP.
- [ ] Add round-trip and corpus tests, and measure the grid with 2300 entities,
  the size of the largest sampled map.

**`.weather`** is a binary cache that OpenJK's SP renderer writes, so it gets no
form. MP does not use it. It holds version 1 and the map checksum (4 bytes
each), then one flag byte and a bitmap of 32-unit cells per `misc_weather_zone`.
Zone sizes come from the map. This layout matches the size of all five sampled files.
Weather itself is set by `fx_rain`, `fx_snow` and `fx_wind` entities.

- [ ] Optionally show version, checksum and size in the asset inspector.
- [ ] Check whether changing zones through an `.ent` leaves a cache whose checksum
  still matches. If so, warn that the `.weather` file must be deleted.

**Exit check.** Export the entities of a BSP, edit one in the form and confirm
that the game loads the change. Untouched entities keep their bytes.

## Phase 5 — Resolve and inspect dependencies

Start indexing after phase 2. Complete map links after phase 4.

- [ ] Extend `MapLink` and `AssetIndex` with forward and reverse edges carrying
  source field or entity, target path, resolved origin and required/optional
  status. Reuse the [preview resolver](model-viewer-plan.md) for binary assets.
- [ ] Traverse map → siege → team → class, NPCs, vehicles, weapons, sabers,
  models, skins, textures, shaders, effects, icons, audio and scripts.
  Mark dynamic references as unverified and allow explicit package additions.
- [ ] Refresh affected edges on edit, rename or profile switch. Surface missing
  targets, shadowing, rename impact and potentially unused project assets.
  Never delete assets based on reachability alone.
- [ ] Add navigation from each issue to the responsible entity or field.
  Test cycles, case differences, shared dependencies, stale cache entries and
  an installed asset overridden by a project copy.

**Exit check.** Break a texture and a class link, locate both from Problems,
repair them and verify package selection updates without reopening the project.

## Phase 6 — Build, package and play

Requires migrated ownership and dependency resolution.

- [ ] Freeze a validated revision after resolving unsaved edits. Export map
  source to staging and run a configured external q3map2 with captured logs,
  cancellation and exit checks. Mark the BSP stale when compile inputs change,
  along with any `.ent` and `.weather` file made from it.
- [ ] Compare against `src/lib/pack.ts` and `src/hooks/usePackBuild.ts`.
  Preserve arena, optional map source, scripts, generated skies, presets,
  audio and model choices. Use authored siege/team bytes exactly once.
- [ ] Show the final path, source and inclusion reason for every entry.
  Include required custom dependencies, omit installed stock files by default
  and block unresolved required assets, unsafe paths and case-folded collisions.
- [ ] Build a fresh archive in a temporary file, verify entries and atomically
  move to an unused destination. Keep ordinary SaveService copy/overwrite
  behavior separate. Never update an existing PK3 in place.
- [ ] Add explicit deployment and Play commands with target profile preview,
  unique package names and an install record. Offer removal of only the
  unchanged package installed by this run. Preserve build output on launch failure.

**Exit check.** Compare sorted paths and entry bytes with the fixture's expected
manifest. Simulate compiler failure, cancellation and an occupied destination.
On a clean MBII profile verify both teams, custom class, NPC, audio and objective
completion, then remove the test deployment.

## Phase 7 — Workspace and release

- [ ] Finish the [workspace states](ui-design.md#planned-map-workspace),
  keyboard navigation, layout persistence and async close handling. Test all
  themes at minimum size and high DPI with long paths and multiple dirty tabs.
- [ ] Run `dotnet build JediEdit.sln` and `dotnet test JediEdit.sln` with
  and without the optional corpus. Report skips and direct corpus dependencies.
  Run template and enum tests when templates or enums change.
- [ ] Run EmBeeMap's type check, Vitest, production build, Edge smoke test
  and Tauri debug build. Add a Windows integration job for bridge fixtures,
  migration, package comparisons and a packaged-app offline launch.
- [ ] Verify installation with and without the web runtime, compiler and game.
  Document prerequisites, migration, backup, recovery and linked-mode fallback
  in the user guide. Update architecture, testing, README and changelog.
- [ ] Release behind an opt-in flag until the playable fixture passes in the
  installed app. Retain integrated source files if embedding is disabled.
  Never downgrade a project by overwriting its original v1 file.

**Exit check.** A fresh installation completes the playable milestone in one
window. A text-only user can still edit and save without map tooling installed.
Record remaining platform limitations before enabling integration by default.
