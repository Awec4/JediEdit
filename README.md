# JediEdit

JediEdit is a desktop editor for Jedi Academy and Movie Battles II text game files
(`.mbch`, `.mbtc`, `.npc`, `.veh`, `.vwp`, `.sab`, `.jkb`, `.siege`, shaders, configs, and more). It
opens loose files and `.pk3` archives, offers template-driven forms plus a raw-text
view, validates across loaded files, and saves edits back as copies or new pk3s.

Built with C#, .NET 8, Avalonia, and ReactiveUI. Tested with xUnit.

## Features

- **Profiles** per game install or mod folder (Jedi Academy base, MB2, SWGL),
  persisted in `%AppData%/JediEdit` along with settings, theme, and power-heuristic
  weights.
- **Loose files and pk3 archives** loaded into one entry grid. Click a duplicate
  badge to see exact copies and competing overrides across folders and archives.
- **Compare changes** shows changed form fields and a side-by-side raw diff.
  Revert a field, a line, a group of lines or the entire file in memory.
  Comparisons between related files in the Duplicates tab remain read-only.
- **Shader materials** with stage editing, profile-wide name lookup, override
  diagnostics and missing image warnings for individual stages and animation frames.
  Preview static stages together on a plane, sphere or cube, or isolate one
  with **Solo**. The preview supports blending, alpha tests, depth, culling
  and vertex colours.
- **Template-driven forms** for formats with a template (`.mbch`, `.mbtc`, `.npc`, `.veh`, `.vwp`, `.sab`, `.jkb`, `.shader`
  today): section tabs, typed field editors (enum, flags, levels, bitmasks, vectors,
  refs, raw block text editors), conditional and variant fields, computed values, add/remove for
  weapon/force and subclass blocks, and an mbtc nested class list with drag-to-move
  subclasses plus an icon preview grid.
- **Map/team linkage**: `.siege` `UseTeam` references resolve to `.mbtc`/`.team`
  configs and their `.mbch`/`.scl` classes, with **Used by maps** shown in the form.
- **Raw text tab** alongside the form, kept in sync with form edits.
- **Byte-exact round-trip**: untouched files serialize identically to their original
  bytes (encoding and BOM preserved). Edits only rewrite the tokens they touch.
- **Per-field dirty tracking**: focusing or switching tabs never marks a file edited;
  typed-then-reverted values are no-ops.
- **Validation and diagnostics** with per-row badges, a diagnostics pane, and a
  description generator.
- **Power estimate** for MB2 classes using the point-buy budget plus a
  configurable heuristic profile for non-custom classes.
- **Save flows**: loose files save as copies by default (overwrite requires explicit
  confirmation); files loaded from pk3s are written into a new pk3, never into the
  source archive.
- **Unsaved-changes visibility**: status-bar indicator, "Changed only" filter, and a
  close-time dialog.

## Requirements

- .NET 8 SDK (or newer SDK targeting `net8.0`)
- Windows (Avalonia desktop app; the manifest and pk3 workflows target Windows)

## Build and run

```powershell
dotnet build JediEdit.sln
dotnet run --project JediEdit.csproj
```

## Tests

```powershell
dotnet test JediEdit.sln
```

Tests that need the sample corpus under `ExampleFiles/` (gitignored) use
`[CorpusFact]` / `[CorpusTheory]` and are reported as skipped when it is absent. A
full checkout of the corpus is required for complete coverage. See
[docs/testing.md](docs/testing.md).

### Regenerating templates and enums

The `.mbch` form template and enum JSON files are generated from the schema metadata
vendored under `Vendor/mbii-foundry`:

```powershell
$env:JEDITEDIT_REGEN_ENUMS = "1"
$env:JEDITEDIT_REGEN_MBCH = "1"
dotnet test JediEdit.sln --filter "FullyQualifiedName~EnumVendoringTests|FullyQualifiedName~MbchTemplateTests"
Remove-Item Env:JEDITEDIT_REGEN_ENUMS, Env:JEDITEDIT_REGEN_MBCH
```

The regenerated outputs land in `Templates/enums/*.json` and
`Templates/formats/mbch.json`; commit them with the change.

## Project layout

| Path | Purpose |
| --- | --- |
| `Models/Fa/` | Generic FA/block-key-value parser, token model, serializer, encoding detection |
| `Models/Game/` | Profiles, files, entries, asset index, duplicate resolution, known formats |
| `Services/` | Templates, enums, diagnostics, validation, power estimate, save/load, settings, themes |
| `ViewModels/` | Main window state, entry form editors, dialogs, grid helpers |
| `Views/` | Avalonia views (main window, ribbon, entry grid/form, editor, diagnostics, dialogs) |
| `Templates/` | Generated form templates (`formats/`) and enum metadata (`enums/`) |
| `Vendor/mbii-foundry/` | Vendored mbii-foundry schemas, data, and license used by the generators |
| `Themes/` | Application themes |
| `JediEdit.Tests/` | xUnit test suite, including vendoring generators and golden round-trip tests |
| `docs/` | User guide, architecture, and testing documentation |
| `ExampleFiles/` | Local sample corpus (gitignored) |

## Documentation

- [User guide](docs/user-guide.md) — profiles, loading files, editing, diagnostics, saving, settings
- [Architecture](docs/architecture.md) — layers, data flow, invariants, diagnostics, UI patterns
- [Testing](docs/testing.md) — test corpus, regeneration, writing tests
- [Roadmap](docs/ROADMAP.md) — remaining formats, features, and platform work
- [Viewer and editor plan](docs/model-viewer-plan.md) — models, animations, shaders and effects
- [UI design](docs/ui-design.md) — interface conventions and preview mockups
- [Contributing](CONTRIBUTING.md) — setup, conventions, adding templates
- [Format template schema](Templates/formats/README.md)
- [Enum data reference](Templates/enums/README.md)
- [Changelog](CHANGELOG.md)

## Acknowledgements

Enum and template schema metadata is vendored from
[mbii-foundry](Vendor/mbii-foundry/README.md); see `Vendor/mbii-foundry/LICENSE`.

## License

JediEdit is free software. You may redistribute and modify it under the
[GNU General Public License](LICENSE) as published by the Free Software
Foundation, either version 3 or (at your option) any later version
(`GPL-3.0-or-later`). JediEdit comes without warranty, including any implied
warranty of merchantability or fitness for a particular purpose.

Third-party material retains its [own licenses](THIRD-PARTY-NOTICES.md).
