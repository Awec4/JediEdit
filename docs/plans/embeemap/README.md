# EmBeeMap integration plan

Windows first. See the [roadmap](../../ROADMAP.md#embeemap-integration)
and [workspace design](../../ui-design.md#planned-map-workspace). Start with
the linked fixture and independent core extraction. The embedded editor
remains conditional on the host trial and a maintainer decision.

**First playable milestone.** Open a map project, create a custom character,
assign it to a team, validate the references, compile the map, build a new
PK3 and spawn as that character in MBII. Prove this with linked applications
before making the embedded viewport a release dependency.

[Plan index](../README.md)

## Phase sequence

The seven original phases retain their numbered checkboxes and exit checks.
The smaller tasks below own the specified steps in the linked files. Check
each step in one place. A phase consumes the completed work without repeating
it. Leave optional experiments out of its acceptance decision.

| Phase | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| [MAP-08 Fixture and manifest](01-linked-workflow.md) | Ready | M | — | MAP-01.01–02. Record both baselines and validate a relocatable project fixture. |
| [MAP-01 Linked workflow](01-linked-workflow.md) | Blocked | M | MAP-08 | MAP-01.03–04. Relocate, rebuild and play one project with its custom class through linked apps. |
| [MAP-09 Independent core](02-shared-core.md) | Ready | M | — | MAP-02.01–02 and the headless checks in MAP-02.05. Exercise parser and services outside Avalonia. |
| [MAP-02 Project session](02-shared-core.md) | Blocked | M | MAP-08, MAP-09 | MAP-02.03–04. Check revision conflicts, project overrides and loose-file ordering. |
| [MAP-10 Host trial](01-linked-workflow.md) | Blocked | M | MAP-01.01 | MAP-01.05. Compare the same fixture with standalone. Record measurements and a recommendation even if the host fails. |
| [MAP-03 Host the map editor](03-map-editor.md) | Blocked | M | MAP-02, MAP-10, pending embedding approval | Require a successful trial and a recorded host choice. Verify the offline bridge and recovery through the phase exit check. |
| [MAP-11 Standalone conversion](04-game-data-integration.md) | Blocked | M | MAP-08 | MAP-04.01–02 and standalone checks in MAP-04.05. Verify two migrations and cancellation in a new directory. |
| [MAP-12 Dependency index](05-dependencies.md) | Blocked | M | MAP-02 | MAP-05.01–02. Check cycles, missing targets and source provenance without the viewport. |
| [MAP-13 Entity export](04-game-data-integration.md) | Blocked | S | ASSET-41, ENT-01 | MAP-04.12. Export and reopen an entity lump in a new document. Refuse a corrupt lump. |
| [MAP-04 Embedded edits](04-game-data-integration.md) | Blocked | M | MAP-02, MAP-03, MAP-11, MAP-13 | Connect authoritative documents and entities. Reject conflicting edits and pass the integrated migration and export checks. |
| [MAP-05 Dependency navigation](05-dependencies.md) | Blocked | M | MAP-12, MAP-04 | MAP-05.03–04. Repair a class and a texture and observe refreshed package selection. |
| [MAP-14 Compile a saved revision](06-build-and-play.md) | Blocked | M | MAP-04, MAP-05 | MAP-06.01. Freeze inputs, run the configured compiler and reject stale results on cancellation or source change. |
| [MAP-15 Package review](06-build-and-play.md) | Blocked | M | MAP-14 | MAP-06.02–04. Verify paths and payloads against an expected manifest before publishing a new archive. |
| [MAP-06 Deploy and play](06-build-and-play.md) | Blocked | M | MAP-15 | MAP-06.05. Play both teams and exercise safe removal and failed launch. |
| [MAP-07 Workspace and release](07-release.md) | Blocked | M | MAP-06 | Verify a fresh offline installation and separate text-only use without optional tooling. |

### MAP-08 Fixture and manifest

Planning references are JediEdit `367f270` and EmBeeMap `125d553`. Record
the actual tested revisions, licenses and commands in MAP-01.01. Create a
small original two-team fixture with a custom class, stock class reference,
NPC and texture. Never redistribute installed assets. Use manifest version 1
with project-relative paths and local tool settings. Test relocation, an
escaping path and an unknown version. Skip writes on either error.

### MAP-09 Independent core

Follow [core extraction](02-shared-core.md) in order. First move the parser
and profile types, then inject template roots and file access into validation
and save planning. Run the console smoke test without initializing Avalonia.
Check the existing solution, Windows-1252 initialization, mixed line endings,
unknown tokens, failed validation and winner ties. No map session is needed.

### Host decision

Use one scene and the same machine for three cold starts and a repeatable
60-second navigation pass in each host. Record median startup, 95th percentile
frame time, peak memory and all input and recovery checks in MAP-01.05.
Any lost edit, escaped bridge operation, broken pointer capture or unrecoverable
crash rules out that host. Present the measurements and packaging cost to the
maintainer. Keep linked mode by default until embedding is approved. A failed
trial does not prevent MAP-01 acceptance.

```mermaid
flowchart TD
    A["MAP-08 Fixture and manifest"] --> B["MAP-01 Linked play"]
    A --> C["MAP-02 Project session"]
    K["MAP-09 Independent core"] --> C
    T["MAP-01.01 Fixture"] --> D["MAP-10 Host trial"]
    D -->|Approved| E["MAP-03 Embedded editor"]
    C --> E
    C --> F["MAP-12 Dependency index"]
    A --> M["MAP-11 Conversion"]
    M --> G["MAP-04 Integrated editing"]
    E --> G
    X["MAP-13 Entity export"] --> G
    G --> H["MAP-05 Navigation"]
    F --> H
    H --> I["MAP-14 Compile"]
    I --> P["MAP-15 Package"]
    P --> L["MAP-06 Deploy and play"]
    L --> J["MAP-07 Release"]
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
