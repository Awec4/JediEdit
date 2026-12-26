# Testing

`VehEditorTests` checks vehicle tag restrictions, model changes, unreadable
assets, muzzle fallback and angular diagnostics with synthetic GLMs. Optional
cases use the FAMBModels and both MOO v2.2 archives from the corpus
to check B-wing, mini_arc and trifighter animation selection and diagnostics.
`GlaReaderTests` checks compressed frame indexing, parent transforms and malformed data.
Vehicle preview tests check tag origins, muzzle vectors, region colors and
clean browsing. The MOO cases compare rest, flight, bind and intermediate frames.
The yaw advisory test verifies that Information is filterable and leaves
issue badges and sort order unchanged.
`VehicleModelEditTests` covers tag transforms, multiple LODs, byte-exact
undo, rejected names and paths, stale archives and overwrite protection.
Optional MOO tests use the B-wing's rotated pose and reopen exported ARC
and trifighter models alongside unchanged animation data.
Run `dotnet test JediEdit.sln --filter FullyQualifiedName~VehEditorTests`.

JediEdit uses xUnit. The test project lives in `JediEdit.Tests/` and references the
application project directly.

```powershell
dotnet test JediEdit.sln
```

Tests marked `[CorpusFact]` or `[CorpusTheory]` have the trait `Category=Corpus`. For a
quicker run that leaves them out, use:

```powershell
dotnet test JediEdit.sln --filter "Category!=Corpus"
```

Run the full suite before finishing a change, because only the corpus tests check real game
files. Debug builds copy native graphics libraries for the current platform only, and no build
copies their debug symbols; see `Directory.Build.targets`.

## Test corpus

Some tests cover real game files from the `ExampleFiles/` directory at the
repository root. The corpus is gitignored and not part of the repository.

- `ExampleFiles/ext_data/MB2/character/*.mbch` — MB2 class files used by form,
  diagnostics, and save tests.
- `ExampleFiles/botfiles/` — `.jkb` and related files used by parser/encoding
  tests.
- `ExampleFiles/**/*.pk3` — base game and MB2 archives used by the model, vehicle, item and
  shader tests. These can be read from installed games instead; see below.
- `ExampleFiles/TextAssets/` — optional bulk extracts of game and community packs.
  Round-trip tests read them, but the `.siege` and `.mbtc` corpus diagnostics tests and
  the `.mbch` key coverage test skip the folder because those packs contain real authoring faults.

Tests that need the corpus use `[CorpusFact]` or `[CorpusTheory]` (defined in
`JediEdit.Tests/TestAttributes.cs`). They are reported as skipped when the
directory is missing. A test that needs a specific pk3 names it, as in
`[CorpusFact(Archive = "assets1.pk3")]`, and is also skipped when that archive is missing.

`FaRoundTripTests.CorpusFiles_RoundTripByteIdentical` checks every recognized text file under
`ExampleFiles/` for parse/serialize byte identity. It is one test, and a failure lists the
number of changed files and the first 10.

To run with the corpus, place the sample files under `ExampleFiles/` in the repo
root. `TestPaths` (in `JediEdit.Tests/FaRoundTripTests.cs`) locates the repo root
by walking up from the test binary until it finds `JediEdit.sln`. CI (which has no
corpus) runs the same suite; corpus tests report as skipped there.

### Reading archives from installed games

To avoid copying large pk3 files, create `corpus.local.json` in the repo root. It is
gitignored, and tests only read from the folders it names:

```json
{
  "Folders": [
    "C:/Games/SWGL/GameData/base",
    "C:/Games/MovieBattles 2/GameData/MBII"
  ],
  "Archives": ["assets0.pk3", "assets1.pk3", "FAMBModels.pk3"]
}
```

`CorpusArchives` looks for each listed archive in `Folders`, in order, and then in
`ExampleFiles/`. Archives that are not listed are ignored in `Folders`, because the shader
and material tests scan every corpus archive. pk3 files left in `ExampleFiles/` are always
included. `ConfiguredArchives_Exist` fails when a listed archive cannot be found. A game
update can change the listed files and so the test results.

`ExampleFiles/` itself is still required for the loose text files.

## Template and enum tests

`MbchTemplateTests` checks the committed MBCH fields, types, sections, and
grid columns. With the corpus available it also checks field coverage.
`MbchTemplateTests.ResolvedTemplate_MatchesOriginalInlineSchema` and
`ResolvedTemplateTests.MatchesOriginalInlineSchema` fingerprint the complete
serialized runtime templates for all eight formats from before extraction.
These checks include game restrictions, nested fields, visibility conditions,
field order and tab order. They run without the corpus. Reformatting or moving
definitions should leave this unchanged. For intentional schema or serializer
changes, review the resolved differences and update the expected fingerprint
alongside the relevant field assertions. `TemplateServiceTests` covers fragment
resolution, independent parameterized sections, ordering, repeat boundaries,
generated visibility choices, invalid input and indexed lookup.
`SiegeEditorTests` covers the `.siege` map form, name-sourced team blocks with
nested objective lists, add/remove behavior, comparison matching, `UseTeam`
suggestions, the 16384-byte limit, and corpus diagnostics/form cleanliness.
`EnumTemplateTests` checks enum values, rank metadata, game-specific lists
and attribute hover help. The attribute fingerprint includes the reviewed
labels, descriptions and effects.
`ResolvedEnumTests` compares all 30 enum IDs across unscoped, JA, SWGL
and MB2 lookups against `JediEdit.Tests/EnumFingerprints.txt`. After the ID,
each column in that order is a SHA-256 of the serialized enum and its display
labels. A dash repeats the unscoped hash and `missing` records an unavailable
list. Review intentional changes to ordering, labels, levels and filters before
updating affected columns. The fingerprints cover the resolved data regardless
of how it is split across files.
`MbchValidatorTests` checks the separate editor-only incomplete flag, including
default visibility, toggling the filter, preserving authored levels and
validating existing files. The enum fingerprints exclude this display hint.
When the game parser changes, edit the JSON in `Templates/` directly and
update the corresponding assertions.

```powershell
dotnet test JediEdit.sln --filter "FullyQualifiedName~Template|FullyQualifiedName~ResolvedEnum"
```

To compare enum loader allocations locally, warm up eight loads and measure
50 new `EnumDataService` instances on one thread using
`GC.GetAllocatedBytesForCurrentThread()` and `Stopwatch`. Keep the same SDK,
configuration and machine. During migration the original loader averaged
1.54 MB and 4.0 ms per load, composition alone averaged 0.73 MB and 5.2 ms,
and sharing read-only lists brought this to 0.67 MB and 5.1 ms. These are
local observations. File I/O and timing vary across machines.

The NPC corpus intentionally mixes games. Test profile-specific acceptance
with `EnumDataService.ForGame`.

## Writing tests

`ModelMaterialTests` checks skin and shader precedence across archives,
hidden surfaces, loose UTF-16 skins, direct image fallback, missing paths,
ordered alpha-tested and glowing passes, animation, shared images and
reopening a dirty shader. Run
`dotnet test JediEdit.sln --filter FullyQualifiedName~ModelMaterialTests`.

`GlmReaderTests` covers v6 hierarchy and mesh offsets, cycles, visibility,
bolt retention, packed weights, local-to-global bone mapping, malformed
data, cancellation and loose GLM selection. With `base/assets1.pk3` present,
the saber comparison checks both visible surfaces against MD3 coordinates
after the Ghoul2 root rotation. Run
`dotnet test JediEdit.sln --filter FullyQualifiedName~GlmReaderTests`.

`Md3ReaderTests` uses a synthetic two-frame model with two surfaces to
verify vertex scaling, packed normals, UVs, winding and rotated attachment
axes. It checks truncated files, invalid counts and offsets, non-finite
values and out-of-range indices. With `ExampleFiles/base/assets1.pk3`
present, the corpus test scans every MD3 and resolves the saber and a
tag-only blaster hand through the profile. Synthetic surfaces test both
game and format warning thresholds. `ModelPreviewTests` covers framing,
late completions, missing assets, loose files, profile changes and browsing
clean and dirty saber definitions. Run the focused tests with
`dotnet test JediEdit.sln --filter "FullyQualifiedName~Md3ReaderTests|FullyQualifiedName~ModelPreviewTests"`.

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
**2× UVs** and **Solo**, then switch stages on each shape. The first repeats outside the
central image and the second extends its edges. Check the missing path and
fallback by changing the image name and clicking **Preview** again.

`StageStateTests` covers blend factors, depth defaults, alpha tests, visible
faces, vertex colours, cancellation and temporary isolation. For a compositing
check, create two `map $whiteimage` stages with `blendFunc blend` and
`alphaGen const 0.5`. Use `rgbGen const ( 1 0 0 )` on the first and
`rgbGen const ( 0 0 1 )` on the second. Blue should dominate. Reverse the
stages and refresh to see red dominate. Toggle Solo and confirm the raw text
and dirty state stay unchanged.

`MaterialAnimationTests` checks frame selection, missing frames, backward
seeks, modifier order and waveforms at fixed times. To check the viewport,
use `animMap 2` followed by two distinct image paths. Disable **Rotate shape**
and seek to 0, 0.5, 1 and 0.5 seconds. The image and frame label should
alternate together. With `rgbGen wave sin 0.5 0.5 0 1` on `$whiteimage`,
expect white at 0.25 seconds and black at 0.75 seconds.

`ShaderGlowTests` covers glow flags, isolation, fallback frames and unsupported
map inputs. For the GPU check, use a red texture with an opaque left half
and transparent right half. Apply `clampMap`, `alphaFunc GE128` and `glow`.
Toggle **Glow** in the preview. A halo should extend into the transparent
side only when enabled. Set `alphaGen const 0` or cover the emitter with
an opaque black stage and verify the halo disappears. Resize and repeat.

`KeyboardAccessTests` opens the real views on Avalonia's headless platform and
uses only key presses to sort, resize panes, open dropdowns, clear related
files and move subclasses. It also checks that every control in the main,
Settings, profile, vehicle editor, 3D preview and file comparison windows
has a readable accessible name. Keep view tests in its non-parallel `Headless UI`
collection because the app owns the process-wide UI dispatcher.

- Add a regression test for every bug fix and behavior change.
- Use non-canonical inputs (lowercase tokens, spaces around `|`, omitted level
  suffixes) for dirty-tracking and round-trip tests. Real corpus files are often
  canonical and will not catch normalization bugs.
- Keep tests independent of absolute machine paths: use `TestPaths.RepoRoot` and
  temporary directories.
- `MainViewModel` accepts a templates base directory in its constructor for tests;
  it also accepts injected confirmation/file-picker callbacks for dialog flows.
- Corpus skip attributes live in `JediEdit.Tests/TestAttributes.cs`.
