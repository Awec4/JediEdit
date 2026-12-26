# AGENTS.md

Repository guidance for coding agents working on JediEdit.

## Project

JediEdit is a cross-platform Avalonia desktop app (C# / .NET 10 / ReactiveUI / xUnit)
for editing Jedi Academy and Movie Battles text assets. It targets `net10.0` with
nullable reference types and compiled bindings enabled.

## Build, test, run

```powershell
dotnet build JediEdit.sln
dotnet test JediEdit.sln
dotnet run --project JediEdit.csproj
```

- The test project (`JediEdit.Tests/`) references the app project directly; the app
  project excludes `JediEdit.Tests/**` from its own compilation.
- Tests must pass without game files. Only the `[CorpusFact]` scans in `CorpusScanTests` read
  the gitignored corpus, and they are skipped when it is absent.
- Edit `Templates/enums/*.json` and `Templates/formats/*.json` directly. Verify
  changes against game code and update the corresponding template tests.
- Settings persist in `%AppData%/JediEdit/settings.json`.
- Docs live in `README.md`, `docs/user-guide.md`, `docs/accessibility.md`, `docs/architecture.md`,
  `docs/preview-architecture.md`, `docs/testing.md`, `docs/ROADMAP.md`, `CONTRIBUTING.md`, and the
  `Templates/*/README.md` schema references. Keep them in sync with behavior changes.

## Keeping output small

Everything a command prints stays in context for the rest of the session.

- **Search:** list files first (`rg -l pattern ViewModels`), then search the few that
  matter (`rg -n -M 200 pattern path`). Limit broad results to about 50 lines.
- Use `rg` or `git grep`, not `grep -r`: they skip `bin/`, `obj/`, and `ExampleFiles/`
  (several GB). To search the corpus, name one of its subfolders and use `-l`
  first.
- **Read:** find the member with `rg -n`, then read that line range. Do not print whole
  files over about 300 lines, and do not re-read a file you just edited.
- **Git:** run `git diff --stat` first, then diff only the files you need.
- **Test:** while working, run only the affected classes, or everything except the corpus
  tests (`Category!=Corpus`). Run the full suite once before finishing; these commands print
  little when tests pass. If many tests fail, fix the first failure before printing the rest.
- Check many files in one test that reports a count and the first few failures, not one
  theory case per file.

```powershell
dotnet test JediEdit.sln --nologo --filter "FullyQualifiedName~SaveServiceTests"
dotnet test JediEdit.sln --nologo --filter "Category!=Corpus"
dotnet test JediEdit.sln --nologo
```

## Architecture

- `Models/Fa/`: one generic parser/serializer for all formats. `FaToken` keeps exact raw
  segments (whitespace, line endings, quoting); unknown constructs are preserved.
  `FaDocument` offers `FindBlock`, `FindBlocksByPrefix`, `SetValue`, `AddBlock`,
  `RemoveBlock`.
- `Models/Game/`: `GameProfile` owns `GameFile`s, `AssetIndex`, `MapLink`s and builds
  deduplicated `GameEntry` rows. `GameFile` holds original bytes, detected encoding/BOM,
  lazy `FaDocument`, and `HasPendingEdits`.
- `Services/`: `TemplateService` (format schema v1), `EnumDataService`,
  `GridValueResolver`, `ProfileLoader`, `FileDiagnosticsService`, `MbchValidator`, `PowerEstimate`,
  `PowerProfile`, `DescriptionGenerator`, `FileService`, `SaveService`, `AppSettings`,
  `ThemeManager`.
- `ViewModels/`: `MainViewModel` (selection, filters, rows, status, close flow),
  `SaveCoordinator` (save checks and prompts), `EntryFormViewModel` (typed field
  editors, dirty tracking, block lists), dialogs.
- `Views/`: Avalonia XAML with code-behind limited to view concerns.

Avalonia/XAML views bind via compiled bindings; keep `x:DataType` valid when adding
views or DataTemplates. DataTemplates for VM-typed content go in
`UserControl.DataTemplates`.

## Where things live

Check here before searching. Every app source file over 500 lines is listed.

| Looking for | File |
|---|---|
| Main window state, status messages, diagnostics, close and profile-switch prompts | `ViewModels/MainViewModel.cs` |
| Opening files, activating profiles / reading sources into a profile | `ViewModels/MainViewModel.Profiles.cs` / `Services/ProfileLoader.cs` |
| Grid rebuilding, filtering, file type tabs / entry selection and forms | `ViewModels/MainViewModel.Rows.cs` / `ViewModels/MainViewModel.Selection.cs` |
| Raw text edits / applying settings | `ViewModels/MainViewModel.RawEdits.cs` / `ViewModels/MainViewModel.Settings.cs` |
| Save and overwrite checks, prompts, writing | `ViewModels/SaveCoordinator.cs` (file output in `Services/SaveService.cs`) |
| Grid row / raw editor view models | `ViewModels/EntryRowViewModel.cs` / `ViewModels/EditorViewModel.cs` |
| Comparison, duplicates, filter state, row issue checks | `ViewModels/MainViewModel.{Comparison,Duplicates,Filters,RowChecks}.cs` |
| Form building, sections, visibility conditions | `ViewModels/EntryFormViewModel.cs` |
| Field editors, one file each; shared commit logic in `FieldViewModel.cs` | `ViewModels/Form/Fields/` |
| Block lists (`FormBlock*`) | `ViewModels/Form/BlockListViewModels.cs` |
| Class and subclass lists (`.mbtc`) | `ViewModels/ClassListViewModel.cs` |
| Form layout / grid behavior | `Views/EntryFormPane.axaml` / `Views/EntryGrid.axaml.cs` |
| Tokenizing / structural edits | `Models/Fa/FaParser.cs` / `Models/Fa/FaDocument.cs` |
| Template loading, `EnumDataService` | `Services/TemplateService.cs` |
| Expanding shared template sections / enum values | `Services/TemplateComposer.cs` / `Services/EnumComposer.cs` |
| Diagnostics / field validation / load-blocking errors | `Services/FileDiagnosticsService.cs` / `Services/MbchValidator.cs` / `Services/LoadErrorCheck.cs` |
| Line layout: shared lines, touching comments and braces, per game loader | `Services/LineLayout.cs` |
| 3D preview: readers and materials / drawing / design | `Services/Preview/` / `Rendering/` / `docs/preview-architecture.md` |
| Format schemas, shared sections and blocks | `Templates/formats/`, `Templates/sections/`, `Templates/blocks/` |
| Enums, shared enum values | `Templates/enums/`, `Templates/enum-values/` (some files are very large) |
| Tests | `JediEdit.Tests/<Area>Tests.cs`, such as `SaveServiceTests.cs` or `SabEditorTests.cs` |

## Invariants (do not break)

1. **Byte-exact round-trip.** Untouched files must serialize to identical bytes,
   including encoding, BOM, whitespace, and unknown tokens. Never normalize on load,
   browse, focus change, or tab switch.
2. **Clean forms never write.** Field commits must be no-ops unless the user changed
   the value (`IsDirty`) *and* the new value differs ordinally from the document value.
   `FlagsFieldViewModel` / `LevelsFieldViewModel` must not rewrite authored order,
   casing, spacing, or omitted levels unless the user edits that field.
3. **Keep raw text and form in sync.** Form commits update `Editor.Text`; raw edits
   rebuild the form and refresh grid columns.
4. **Never gate side effects on `RaiseAndSetIfChanged`'s return value.** Unconditional
   side effects or explicit old/new comparison only; the false direction gets skipped
   otherwise (this caused real uncheck bugs).
5. **Single generic FA parser.** Do not add per-format parsers; extend the token model
   and templates instead.
6. **Save policy.** Loose files save as copies by default; overwrite requires explicit
   confirmation. pk3-sourced files save into a new pk3 built from the source archive;
   never write into an existing pk3. Writes are atomic via temp file + move.
7. **Duplicate resolution.** A winning duplicate and shadowed copies are labeled; loose
   file tie-breaks use load order (`AddOrder`).
8. **Modal dialogs during close.** Cancel the close event first, await the dialog
   async, then re-close with a force flag (see `Views/MainWindow.axaml.cs`).
9. **Encoding.** Register `CodePagesEncodingProvider` before using Windows-1252 and do
   not rely on static initialization order for it.

## Testing guidance

- Add regression tests for every bug fix and behavior change; use non-canonical inputs
  (lowercase tokens, spaced flags, omitted level suffixes) in dirty-tracking and
  round-trip tests, because real corpus files are often canonical and hide normalization
  bugs.
- Never name a game file in a test. Use `SampleClasses`, `ModelFixtures` or inline text for
  expected content; corpus scans must not depend on which files are present.
- Reuse `JediEdit.Tests/Support/`: `TempFolderTests` for a temporary folder, and `TestApp` for
  view models, templates and forms. A plain `new MainViewModel(...)` can read and overwrite the
  user's real settings.
- Name tests after the behavior, not a bug number, and put them with the feature they cover.

## Conventions

- Follow existing C# style: file-scoped namespaces, `sealed` classes where used, nullable
  enabled, concise XML doc comments only where they explain invariants or non-obvious
  behavior. Do not add unnecessary comments.
- Keep comments and identifiers in English.
- Templates are JSON with `Format`, `Extensions`, `Fields`, `Grid`, `Sections`,
  `Computed`, `DynamicFields`; enum JSON holds `Id` and `Values` with `Value`, `Label`,
  `Description`, and optional `Lengths`/rank data.
- New format support should be added through a template file in `Templates/formats/`
  and diagnostics/validation hooks, not hard-coded UI.
- Do not commit secrets or machine-specific paths; `ExampleFiles/`, `corpus.local.json`, `bin/`, `obj/`,
  `.vs/`, and `.kilo/` are gitignored.
