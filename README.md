# JediEdit

JediEdit is a desktop editor for Jedi Academy and Movie Battles II text game files
(`.mbch`, `.mbtc`, `.scl`, `.team`, `.npc`, `.veh`, `.vwp`, `.sab`, `.jkb`, `.siege`, shaders, configs, and more). It
opens loose files and `.pk3` archives, offers template-driven forms plus a raw-text
view, validates across loaded files, and saves edits back as copies or new pk3s.

Built with C#, .NET 10, Avalonia, and ReactiveUI. Tested with xUnit.

## Features

- **Model preview** in the Preview tab. Inspect MD3 first frames and GLM
  bind poses, switch skins and play animated materials. Compare vehicle
  flight and rest poses with tag labels,
  muzzle arrows and color-coded fighter damage regions.
- **Vehicle model editor** in **Model → Edit model**. Move and rotate GLM
  tags, align muzzles, assign hit regions and export to a new PK3.

- **Profiles** per game install or mod folder (Jedi Academy base, MB2, SWGL),
  persisted in `%AppData%/JediEdit` along with settings, theme, and power-heuristic
  weights.
- **Loose files and pk3 archives** loaded into one entry grid. Click a duplicate
  badge to see exact copies and competing overrides across folders and archives.
- **[Assets](docs/user-guide.md#asset-browser)** lists every loose file and PK3
  member, including unknown formats. Export original bytes or stage replacements.
  Add, duplicate, rename, move and delete PK3 members, then write a new archive
  with pending text edits. Loose files save as copies.
- **Compare changes** shows changed form fields and a side-by-side raw diff.
  Revert a field, a line, a group of lines or the entire file in memory.
  Comparisons between related files in the Duplicates tab remain read-only.
- **Shader materials** with stage editing, profile-wide name lookup, override
  diagnostics and missing image warnings for individual stages and animation frames.
  Preview stages together on a plane, sphere or cube, or isolate one with
  **Solo**. Scrub animated maps, texture modifiers and colour or opacity
  waves alongside blending, alpha tests, depth, culling and vertex colours.
  Toggle approximate glow and inspect warnings for skipped map effects,
  deformations and surface sprites.
- **Template-driven forms** for formats with a template (`.mbch`, `.mbtc`, `.scl`, `.team`, `.siege`, `.npc`, `.veh`, `.vwp`, `.wpn`, `.itm`, `.sab`, `.jkb`, `.shader`, `.mtr`
  today): section tabs, typed field editors (enum, flags, levels, bitmasks, vectors,
  refs, raw block text editors), conditional and variant fields, computed values, add/remove for
  weapon/force, objective and subclass blocks, and a team/class list with drag-to-move
  subclasses (`.mbtc`) or plain class slots (`.team`) plus an icon preview grid.
- **Map/team linkage**: `.siege` `UseTeam` references resolve to `.mbtc`/`.team`
  configs and their `.mbch`/`.scl` classes, with **Used by maps** shown in the form.
- **Raw text tab** alongside the form, kept in sync with form edits.
- **Byte-exact round-trip**: untouched files serialize identically to their original
  bytes (encoding and BOM preserved). Edits only rewrite the tokens they touch.
- **Per-field dirty tracking**: focusing or switching tabs never marks a file edited;
  typed-then-reverted values are no-ops.
- **Vehicle model checks** for missing GLM tags, muzzle direction, weapon
  assignments and fighter wing hit surfaces. The **Information** filter
  finds advisory notes without increasing issue counts.
- **Validation and diagnostics** with per-row badges, a diagnostics pane, and a
  description generator.
- **Power estimate** for MB2 classes using the point-buy budget plus a
  configurable heuristic profile for non-custom classes.
- **Save…** exports selected or changed files together to a new PK3 or a folder.
  Loose files default to copies. Overwriting originals requires confirmation.
  A full archive copy preserves unselected members from the source PK3.
- **Unsaved-changes visibility**: status-bar indicator, "Changed only" filter, and a
  close-time dialog that can save, discard or cancel.

## Requirements

- .NET 10 SDK (or newer SDK targeting `net10.0`)
- Windows, the only platform JediEdit is tested on. The code is cross-platform (Avalonia), but
  running it on Linux or macOS is untested.

## Build and run

```powershell
dotnet build JediEdit.sln
dotnet run --project JediEdit.csproj
```

## Local MCP server

[Connect an MCP client to JediEdit](docs/mcp.md) to search a saved profile,
trace references, explain file priority, preview field edits, text, textures and models, inspect templates, check dependencies
across the profile and proposed assets, and export new text assets to a PK3.
The desktop [Save dialog](docs/user-guide.md#unsaved-changes-and-saving) combines
selected or changed files in a new PK3 or exports them as loose files.
Both MCP and the desktop can preview and include dependencies recursively.

## Tests

```powershell
dotnet test JediEdit.sln
dotnet test JediEdit.sln --filter "Category!=Corpus"  # quicker, no game files
```

No game files are needed. If some are available under `ExampleFiles/` (gitignored) or in
installed games listed in a local `corpus.local.json`, extra scans run over them;
otherwise those are reported as skipped. See
[docs/testing.md](docs/testing.md).

### Editing templates and enums

Edit the [format templates](Templates/formats/README.md) and
[enum lists](Templates/enums/README.md) directly. Check changes against the
game parser and run `dotnet test JediEdit.sln`. MBCH keeps its block definitions
in [blocks/mbch](Templates/blocks/mbch/). Larger tabs for MBCH, NPC, SAB and
VEH live in [sections](Templates/sections/), grouped by format. The shared
saber colors and ordered attribute lists are in [enum-values](Templates/enum-values/).

## Project layout

| Path | Purpose |
| --- | --- |
| `Models/Fa/` | Generic FA/block-key-value parser, token model, serializer, encoding detection |
| `Models/Game/` | Profiles, files, entries, asset index, duplicate resolution, known formats |
| `Services/` | Templates, enums, diagnostics, validation, power estimate, save/load, settings, themes |
| `ViewModels/` | Main window state, entry form editors, dialogs, grid helpers |
| `Views/` | Avalonia views (main window, ribbon, entry grid/form, editor, diagnostics, dialogs) |
| `Templates/` | Formats, block and section fragments, and enum metadata |
| `Themes/` | Application themes |
| `JediEdit.Tests/` | xUnit test suite, including template checks and golden round-trip tests |
| `docs/` | User guide, architecture, and testing documentation |
| `ExampleFiles/` | Local sample corpus (gitignored) |

## Documentation

- [User guide](docs/user-guide.md) — profiles, loading files, editing, diagnostics, saving, settings
- [Accessibility](docs/accessibility.md) — keyboard shortcuts, easier reading, known limitations
- [Architecture](docs/architecture.md) — layers, data flow, invariants, diagnostics, UI patterns
- [Preview architecture](docs/preview-architecture.md) — asset resolution, model readers, materials, rendering
- [Testing](docs/testing.md) — test corpus, template checks, writing tests
- [Roadmap](docs/ROADMAP.md) — priorities and next tasks
- [Implementation plans](docs/plans/README.md) — task IDs, dependencies and verification
- [Renderer comparisons](docs/plans/renderer-compatibility.md) — remaining preview work
- [Viewer implementation record](docs/archive/model-viewer-plan.md) — models, animations, shaders and effects
- [UI design](docs/ui-design.md) — interface conventions and preview mockups
- [Contributing](CONTRIBUTING.md) — setup, conventions, adding templates
- [Format template schema](Templates/formats/README.md)
- [Enum data reference](Templates/enums/README.md)
- [Changelog](CHANGELOG.md)

## Acknowledgements

See [third-party notices](THIRD-PARTY-NOTICES.md) for template and enum attribution.

## License

JediEdit is free software. You may redistribute and modify it under the
[GNU General Public License](LICENSE) as published by the Free Software
Foundation, either version 3 or (at your option) any later version
(`GPL-3.0-or-later`). JediEdit comes without warranty, including any implied
warranty of merchantability or fitness for a particular purpose.

Third-party material retains its [own licenses](THIRD-PARTY-NOTICES.md).
