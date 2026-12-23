# Testing

JediEdit uses xUnit. The test project lives in `JediEdit.Tests/` and references the
application project directly.

```powershell
dotnet test JediEdit.sln
```

## Test corpus

Some tests cover real game files from the `ExampleFiles/` directory at the
repository root. The corpus is gitignored and not part of the repository.

- `ExampleFiles/ext_data/MB2/character/*.mbch` — MB2 class files used by form,
  diagnostics, and save tests.
- `ExampleFiles/botfiles/` — `.jkb` and related files used by parser/encoding
  tests.
- `ExampleFiles/base/` — pk3 archives used by game-kind detection tests.

Tests that need the corpus use `[CorpusFact]` or `[CorpusTheory]` (defined in
`JediEdit.Tests/TestAttributes.cs`). They are reported as skipped when the
directory is missing. Golden round-trip tests enumerate every recognized text file
under `ExampleFiles/` and assert parse/serialize byte identity.

To run with the corpus, place the sample files under `ExampleFiles/` in the repo
root. `TestPaths` (in `JediEdit.Tests/FaRoundTripTests.cs`) locates the repo root
by walking up from the test binary until it finds `JediEdit.sln`. CI (which has no
corpus) runs the same suite; corpus tests report as skipped there.

## Regeneration tests

Template and enum outputs are generated from `Vendor/mbii-foundry/`:

```powershell
$env:JEDITEDIT_REGEN_ENUMS = "1"
$env:JEDITEDIT_REGEN_MBCH = "1"
dotnet test JediEdit.sln --filter "FullyQualifiedName~EnumVendoringTests|FullyQualifiedName~MbchTemplateTests"
Remove-Item Env:JEDITEDIT_REGEN_ENUMS, Env:JEDITEDIT_REGEN_MBCH
```

- `EnumVendoringTests.VendorStep` rewrites `Templates/enums/*.json` when
  `JEDITEDIT_REGEN_ENUMS=1`.
- `MbchTemplateTests` rewrites `Templates/formats/mbch.json` when
  `JEDITEDIT_REGEN_MBCH=1`.
- `Regeneration_IsIdempotent` tests (corpus-gated) verify that regenerating from
  the vendored sources matches the committed JSON. Run them after changing either
  the vendored metadata or the generators.

The enum vendor step can also merge corpus-attested tokens for known enum prefixes
when the corpus is present; keep the corpus available when regenerating so shipped
game tokens are retained.

## Writing tests

`FileComparisonTests` covers lazy duplicate details, filtered navigation,
same-file shader definitions, line alignment, encoding differences, dirty
state preservation and cancellation without requiring the corpus.

`ComparisonRevertTests` exercises template field matching, repeated fields
and shader stages, exact raw reverts, stale comparisons, read-only duplicate
comparisons and updates to the form, grid and changed-only filter.

`AnonymousStageTests` covers exact occurrence edits, duplicate diagnostics
and stale form commits. Its corpus test reads loose and archived `.shader`
and `.mtr` files through `GameFile` and verifies byte equality and reparse
stability with anonymous nested blocks enabled.

`ShaderResolverTests` checks whole-file replacements, material precedence,
shader suggestions, selection after raw edits, reverts and image warnings.
Its corpus test compares effective material rows with the profile index and
checks byte equality after diagnostics. Run the focused tests with
`dotnet test JediEdit.sln --filter FullyQualifiedName~ShaderResolverTests`.

`MaterialCompilerTests` covers pass order, image fallback, shared checkerboard
pixels, UVs and triangle winding. `PreviewSessionTests` checks textured frames
across device loss. For a graphics smoke test, use two stages referencing
the same checkerboard via `map` and `clampMap`. Select **Preview**, enable
**2× UVs** and switch stages on each shape. The first repeats outside the
central image and the second extends its edges. Check the missing path and
fallback by changing the image name and clicking **Preview** again.

- Add a regression test for every bug fix and behavior change.
- Use non-canonical inputs (lowercase tokens, spaces around `|`, omitted level
  suffixes) for dirty-tracking and round-trip tests. Real corpus files are often
  canonical and will not catch normalization bugs.
- Keep tests independent of absolute machine paths: use `TestPaths.RepoRoot` and
  temporary directories.
- `MainViewModel` accepts a templates base directory in its constructor for tests;
  it also accepts injected confirmation/file-picker callbacks for dialog flows.
- Test helpers for vendoring live in `JediEdit.Tests/EnumVendoring/`; corpus skip
  attributes live in `JediEdit.Tests/TestAttributes.cs`.
