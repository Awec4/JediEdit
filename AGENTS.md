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

## File map

- `Models/Fa/` tokens, parser, document mutations. `Models/Game/` profile, files, assets, duplicate winners.
- `ViewModels/MainViewModel.cs` state, diagnostics and close. Partials named Profiles,
  Rows, Selection, RawEdits, Settings, Comparison, Duplicates, Filters and RowChecks.
  EntryRowViewModel and EditorViewModel handle grid rows and raw text.
- `ViewModels/EntryFormViewModel.*` Commit, Visibility, Sections, RelatedFiles, Stages.
  `Form/` field binding, Fields and BlockListViewModels. ClassListViewModel handles mbtc.
- `Views/` EntryFormPane.axaml, EntryGrid.axaml.cs and MainWindow.axaml.cs.
- `Services/` ProfileLoader, TemplateService (includes EnumDataService), TemplateComposer,
  EnumComposer, GridValueResolver, FileDiagnosticsService (Scope, Fixes), MbchValidator,
  LoadErrorCheck, LineLayout. SaveCoordinator in ViewModels calls SaveService.
- `docs/` user-guide.md for UI, accessibility.md for shortcuts, architecture.md for design,
  preview-architecture.md for Services/Preview and Rendering, testing.md for tests.
  See `Templates/*/README.md` for schemas and `tools/README.md` for helper usage.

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
