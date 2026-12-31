# EmBeeMap integration plan

Proposed, Windows first. See the [roadmap](../../ROADMAP.md#embeemap-integration)
and [workspace design](../../ui-design.md#planned-map-workspace). All seven phases
are proposed. File names and contracts introduced here are proposals.

**First playable milestone.** Open a map project, create a custom character,
assign it to a team, validate the references, compile the map, build a new
PK3 and spawn as that character in MBII. Prove this with linked applications
before making the embedded viewport a release dependency.

[Plan index](../README.md)

## Phase sequence

MAP-01.01 through MAP-01.04 deliver the linked workflow. Run the host trial
independently. Each numbered checkbox identifies a task within its phase.

| Phase | Status | Requires |
| --- | --- | --- |
| [MAP-01 Linked workflow and feasibility checks](01-linked-workflow.md) | Proposed | Baseline repositories and fixture selection |
| [MAP-02 Extract the shared .NET core](02-shared-core.md) | Proposed | MAP-01.01 and MAP-01.02 for the project session only |
| [MAP-03 Host the map editor](03-map-editor.md) | Proposed | MAP-02 and a successful MAP-01.05 host trial |
| [MAP-04 Unify map and game-data editing](04-game-data-integration.md) | Proposed | MAP-02 and MAP-03 for embedded edits |
| [MAP-05 Resolve and inspect dependencies](05-dependencies.md) | Proposed | MAP-02 for indexing, MAP-04 for links |
| [MAP-06 Build, package and play](06-build-and-play.md) | Proposed | MAP-04 and MAP-05 |
| [MAP-07 Workspace and release](07-release.md) | Proposed | MAP-06 for final acceptance |

```mermaid
flowchart TD
    A["MAP-01 Fixture and manifest"] --> B["Linked build and play"]
    A --> C["MAP-02 Project session"]
    K["Independent core extraction"] --> C
    D["MAP-01.05 host approved"] --> E["MAP-03 Embedded editor"]
    C --> E
    C --> F["MAP-05 Start indexing"]
    E --> G["MAP-04 Integrated editing"]
    G --> H["MAP-05 Complete map links"]
    F --> H
    H --> I["MAP-06 Package and play"]
    I --> J["MAP-07 Release"]
```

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

## Workflow scope

- **Linked projects** — open existing EmBeeMap projects, share project assets
  and profiles, detect conflicting edits and retain single-file editing.
- **[Map workspace](../../ui-design.md#planned-map-workspace)** — bring EmBeeMap's
  geometry, terrain, face painting, entity placement, objectives and scenario
  audio into a JediEdit tab. Preserve standalone, CLI and MCP workflows.
- **Connected authoring** — use the existing siege map support and team
  editor from the map. Create and balance a character from a roster. Open,
  duplicate or edit an NPC definition and its equipment from the viewport,
  find all instances and refresh them together.
- **Project dependencies** — extend map linkage to scripts and binary assets.
  Show missing references, stock versus custom origins, rename impact and
  potentially unused files. Navigate between issues, entities and fields.
- **Build and play** — validate, compile with external q3map2, review custom
  dependencies, produce a fresh PK3, deploy to a selected profile, launch a
  playtest and remove the test installation.

### Longer-term authoring proposals

These are separate from the first playable milestone. Reuse [format support](../format-coverage.md) and [preview infrastructure](../../preview-architecture.md)
for shaders, effects, models, animation and saber blades. Coordinate audio
playback with [ASSET-11](../audio-support.md#asset-11-inspector-playback).

- Add texture conversion, editable skin mappings and vehicle configuration
  with a synchronized 3D preview.
- Add string and localization editing and ICARUS source editing and compiler
  integration. Share resources with the [menu and HUD editor](../menu-hud-editor.md).
- Configure external model, image and audio editors with change detection
  and reload prompts for conflicting edits.
- Investigate bot navigation tools and compiled BSP inspection or partial
  reconstruction. Document which source details cannot be recovered.
- Explore opening engine and gameplay source projects in an external IDE
  and integrating their build and launch commands.
