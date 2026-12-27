# JediEdit

Cross-platform Avalonia, C#/.NET 10, ReactiveUI, nullable, compiled bindings and xUnit.
Follow existing file-scoped namespaces, sealed types and English naming. Keep comments
for non-obvious behavior. Read relevant directory guidance before editing.

## Commands

PowerShell helpers work from the repo root. Full logs go to ignored `obj/agent/`.

- `./tools/build.ps1` or `dotnet build JediEdit.sln`
- `./tools/test.ps1 SaveServiceTests` or `./tools/test.ps1 -Fast` while developing
- `./tools/test.ps1 -Full` or `dotnet test JediEdit.sln --nologo` once before finishing code changes
- `dotnet run --project JediEdit.csproj`
- `./tools/inspect-template.ps1 mbch -Field health` and `./tools/inspect-enum.ps1 animations -Search BOTH_RUN`
- `./tools/screenshot.ps1 path/to/file.efx -View form,preview` saves PNGs of the UI without opening the app

Add regression tests for fixes and behavior changes. Tests must work without game
files. Use `JediEdit.Tests/Support/TestApp` for view models. Constructing MainViewModel
directly can overwrite real settings in %AppData%/JediEdit/settings.json.

## Keep context small

- Use the map below, then `rg -l`, then `rg -n -M 200` on relevant files.
  Start with 30 matches and 40–100 lines around a member. Avoid rereading unchanged code.
- Query large JSON and fixtures. Never dump logs or corpus data. Scope searches in
  ignored ExampleFiles to a named subfolder. Keep local files and paths out of git.
- Run `git diff --stat` before targeted diffs. Report concise results and first failures.
  Avoid unrelated refactoring. Read only relevant doc headings, skip historical audits
  and plans unless needed. Update affected docs with behavior changes.

## Planning

Use [the roadmap](docs/ROADMAP.md) for priorities and the [plan index](docs/plans/README.md)
for task conventions and verification. For a named task, read its plan and relevant
dependencies. Keep IDs stable, record verified outcomes in the owning plan and
update affected links when moving work. Historical audits describe their revision.

## File map

- `Models/Fa/` tokens, parser, document mutations. `Models/Game/` profile, files, assets, duplicate winners.
- `ViewModels/MainViewModel.cs` state, diagnostics and close. Partials named Profiles,
  Rows, Selection, RawEdits, Settings, Comparison, Duplicates, Filters and RowChecks.
  EntryRowViewModel and EditorViewModel handle grid rows and raw text.
- `ViewModels/EntryFormViewModel.*` Commit, Visibility, Sections, RelatedFiles, Stages.
  `Form/` field binding, Fields and BlockListViewModels. ClassListViewModel handles mbtc.
- `Views/` PreviewPane (EffectPlayer, MaterialPlayer; chosen by SelectionPreviewViewModel), EntryFormPane.axaml, EntryGrid.axaml.cs and MainWindow.axaml.cs.
- `Services/` ProfileLoader, TemplateService (includes EnumDataService), TemplateComposer,
  EnumComposer, GridValueResolver, FileDiagnosticsService (Scope, Fixes), MbchValidator,
  LoadErrorCheck, LineLayout. SaveCoordinator in ViewModels calls SaveService.
- `docs/` user-guide.md for UI, accessibility.md for shortcuts, architecture.md for design,
  preview-architecture.md for Services/Preview and Rendering, testing.md for tests.
  See `Templates/*/README.md` for schemas and `tools/README.md` for helper usage.

## Source references

Moviebattles-III (also MBIII or Movie Battles III) is the upstream MB2 game source cited
by template, test and diagnostic notes. Do not mention Moviebattles-III, MBIII or
Movie Battles III in any future change outside AGENTS.md; use the MB2 .dlls.
Moved provenance:

- `source/game/bg_saga.c`: `bgSiegeClassFlagNames` (class flags), `gEntityActionSkillTable`
  and `WP_SkillAction` in `w_force.c` (class specials), `resourceTable` (mbch resource),
  `NPC_stats` ClassTable (npc classes), and `BG_SiegeParseClassFile`, `ParseWeaponOverrides`,
  `ParseForceOverrides`, `BG_SiegeParseTeamFile` (mbch/mbtc; `ClassesAllowed` is not read
  by the current team parser).
- `source/game`: `bgWeaponClassFlagNames` and `G_DoWeaponFlagEffects` (weapon flags,
  release notes through R22.7).
- `NPC_stats.c` and `TranslateSaberColor` (npc classes, npc/sab saber colors); `saberStyle`
  1-8 bounds and `saber_styles_t` (npc saber styles); `bg_saberLoad.c` `.sab` tokens and
  saber type bounds; `bg_vehicleLoad.c` `VehicleTable`, `vehicleFields` and `vehWeaponFields`.
- R22.7 saber style perks (`SSPERK_*`) are absent from the checked source.
- `tutorial.dat` (`ui_local.h`, `ui_main.c`, `TUTORIAL_STUFF`) stores `tutorial_data_t`.
- Rend2 revision `3c48e1f`: default Rend2 in `CMakeLists.txt`, vanilla
  `codemp/client/cl_main.cpp`; `shared/rd-rend2/tr_shader.cpp` lookup rules lines
  4897-4930 and 3101-3185 and HDR fog conversion near line 2771;
  `glsl/lightall.glsl` `u_EnableTextures.x`; `CollapseStagesToGLSL`/`FinishShader`
  blend and depth differences; stage parsers agree on blend shortcuts and implicit
  depth writes.
- `LineLayout` rules match OpenJK, this source and MB2's shipped `jampgamex86.dll`.

## Invariants

1. Preserve untouched bytes including encoding, BOM, whitespace, quoting, unknown tokens
   and line endings. Never normalize on load, browse, focus or tab change. Register
   CodePagesEncodingProvider before Windows-1252 use, independent of static init order.
2. Commit only dirty fields whose values differ ordinally. Preserve flags and levels
   order, casing, spacing and omitted suffixes until explicitly edited.
3. Form commits update Editor.Text. Raw edits rebuild forms and refresh grid columns.
4. Never gate side effects on RaiseAndSetIfChanged's return. Compare old/new explicitly
   or run unconditionally so false transitions work.
5. Use one generic FA parser and templates for all formats.
6. Loose files default to copies. Confirm overwrites. Build a new pk3 from the source
   archive, never write into an existing pk3. Use atomic temp file + move.
7. Label winning and shadowed duplicates. Break loose-file ties by AddOrder.
8. Cancel close before awaiting modal dialogs, then re-close with a force flag.
