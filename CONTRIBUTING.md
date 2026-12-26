# Contributing to JediEdit

By submitting original contributions you agree to license them under
[GPL-3.0-or-later](LICENSE). For third-party material, document the upstream
URL, revision, files, license grant and modifications in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Preserve upstream notices.
Check compatibility before copying or porting code, including translations
between programming languages.

## Setup

- Install the .NET 10 SDK (or a newer SDK that can target `net10.0`).
- Clone the repository and restore packages:

```powershell
dotnet restore JediEdit.sln
dotnet build JediEdit.sln
dotnet test JediEdit.sln
```

No game files are needed. Optional: place some under `ExampleFiles/`, or point the tests at
installed games, to run extra scans over them (see `docs/testing.md`).

For compact build and test output, template lookups and an example agent prompt,
see [Compact project commands](tools/README.md).

## Before opening a pull request

1. Build and run the test suite.
2. Edit the JSON under `Templates/` directly for template and enum changes.
3. Add or update tests for the change, including regression tests for bug fixes.
4. Keep the change focused and avoid unrelated formatting churn.

## Coding conventions

- Target `net10.0`, with nullable reference types enabled.
- Follow the existing C# style: file-scoped namespaces, `sealed` classes where
  already used, explicit types, concise XML docs only where they explain invariants
  or non-obvious behavior.
- Keep comments and identifiers in English. Do not add comments that restate the
  code.
- Use Avalonia compiled bindings; keep `x:DataType` valid on views and
  DataTemplates. Put view-model DataTemplates in `UserControl.DataTemplates`.
- Add format support through templates in `Templates/formats/` and validation or
  diagnostics hooks, not hard-coded UI or per-format parsers.
- Never commit secrets, machine-specific paths, or files ignored by `.gitignore`
  (`ExampleFiles/`, `corpus.local.json`, `bin/`, `obj/`, `.vs/`, `.kilo/`).

## Invariants to preserve

Read `AGENTS.md` and `docs/architecture.md` before modifying editing or save code.
The critical rules are:

- Untouched files round-trip byte-for-byte.
- Clean forms never write; edits only touch changed tokens.
- Raw text and form state stay synchronized.
- Loose files save as copies by default; pk3 files save into a new pk3; writes are
  atomic.
- Do not gate side effects on `RaiseAndSetIfChanged` return values.

## Adding a format template

1. Create `Templates/formats/<format>.json` following the schema reference in
   `Templates/formats/README.md`.
2. Reference enum files by `EnumRef` instead of embedding value lists.
3. Add or extend tests for loading, grid resolution, validation, and editing.
4. Verify field names, types, and allowed values against the game parser.

## Commit and pull request style

- Write concise commit messages describing the change.
- Mention the affected subsystem in the pull request summary and list validation
  performed (build, tests, corpus availability).
