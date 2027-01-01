# Testing

| Kind | What it needs | How to run it |
| --- | --- | --- |
| Synthetic | Nothing but the checkout. Covers nearly all tests, including the headless UI. | `./tools/test.ps1 -Fast` |
| Corpus | Real game files. Skipped without them. See [Corpus scans](#corpus-scans). | `./tools/test.ps1 -Full` runs both kinds |
| Manual | A window, a GPU or a game. The checks are described with the tests below. | By hand, recorded in the owning plan |

CI runs the synthetic tests on Windows and Linux.

Use [verification history](../tools/README.md#verification-history) to
compare local and hosted runs by build and platform. Record manual evidence
and skipped checks in the [ledger](verification.md).

## Running without game files

Set `JEDIEDIT_NO_CORPUS` to `1` to run as if there were no game files. A filter alone is not enough,
because the corpus attribute looks for files while the tests are discovered. `-Fast` and CI set it.

```powershell
$env:JEDIEDIT_NO_CORPUS = '1'
dotnet test JediEdit.sln
```

## Real external tools

Most build tests inject a converter. One test per tool runs the real program through the same
code as the editor. It is skipped unless its variable holds the absolute path of a trusted executable.
Run these after changing the arguments or output checks of a tool, or before relying on another version of it.

| Variable | Tool | Test class |
| --- | --- | --- |
| `JEDIEDIT_TEST_G2C` | [G2C CLI](../tools/README.md#two-bone-conversion-check) | `SkeletalBuildTests` |
| `JEDIEDIT_TEST_FFMPEG` | FFmpeg with the `roqvideo` encoder | `CinematicTests` |
| `JEDIEDIT_TEST_Q3MAP2` | q3map2 with the `ja` game | `MapBuildTests` |

## Running on Linux with WSL

Use a copy in the Linux file system. A Windows folder under `/mnt` is not case-sensitive by default,
and both systems would share `bin` and `obj`. With the .NET 10 SDK installed in WSL, run this there.
A clone contains only committed changes.

```bash
git clone /mnt/c/path/to/JediEdit ~/jediedit-test
cd ~/jediedit-test
JEDIEDIT_NO_CORPUS=1 dotnet test JediEdit.sln
```

Do not run the tests as root. Root ignores the read-only folder that some save tests use.

- Archive paths can contain backslashes, which `System.IO.Path` only splits on Windows. Use
  `EntryPaths` for them.
- An open file handle does not stop a file from being replaced on Linux. See `FileLock` in
  `SaveSafetyTests`.

## Tests by area

Run `./tools/test.ps1 PlanCheckerTests` after changing the roadmap or plans.
The synthetic cases and repository check share the [plan conventions](plans/README.md#keeping-the-roadmap-in-sync).


PowerShell users can run `./tools/test.ps1 VehEditorTests` for a class,
`./tools/test.ps1 -Fast` to exclude corpus scans and `./tools/test.ps1 -Full`
for the complete suite. See [Compact project commands](../tools/README.md)
for log locations and helper checks. The DatEditorTests, MbtcEditorTests and
KeyboardAccessTests partial files share their original class filters.

Run `./tools/test.ps1 Asset` for asset authoring, including synthetic model,
image and BSP inputs, literal ranges, staged history, scan recovery and
keyboard tests. For duplicate decisions also run the renderer and grid
coverage in `Rend2MaterialTests` and `DuplicateDetectionTests`.

`AssetAuthoringTests.Progress.cs` checks map source priority and stale reads,
selective rename batches, scan explanations, vertex offsets across two poses,
image and animation measurements, surface rankings, package totals and peer
thresholds. `KeyboardAccessTests` exercises middle-target completion, usage
reports, rename acceptance, GLM staging and separate undo actions.

The `AssetAuthoringTests` partials for model edits, skins and reports cover
verified archive publication and retry, coincident seam vertices, packed
weights and poses, staged token ranges, grouped history, locale-independent
statistics exports and incomplete usage baselines. Headless checks exercise
invalid indices, Show, frame stepping, offset reset, discard confirmation,
the heat map and comparison list. Coverage actions run via Enter with
temporary files supplied in place of the platform dialogs. Synthetic tests
exercise the 32 MiB cache, 16 MiB log and 128 MiB statistics baseline
limits and reject altered percentile summaries. Native file pickers and
live game rendering require separate manual checks.

`./tools/test.ps1 Asset` includes the statistics and registration partials of
`AssetAuthoringTests`. These exercise CLI filters, MCP response bounds and
coverage, offline baseline comparison, source lines, renamed modules and
game-specific registration catalogs. `KeyboardAccessTests.Assets.cs` uses
headless Avalonia to scan selected and filtered rows, navigate to a source,
clear a cancelled comparison and handle an empty filter.

For changes to the PowerShell helpers, also run `./tools/check-tools.ps1`
in Windows PowerShell 5.1 or PowerShell 7.
Its isolated regression checks include intentionally failing and aborted test runs.

`VehEditorTests` checks vehicle tag restrictions, model changes, unreadable
assets, muzzle fallback and angular diagnostics with synthetic GLMs. Animated
fighters from `ModelFixtures` check flight and idle pose selection and diagnostics.
`GlaReaderTests` checks compressed frame indexing, parent transforms and malformed data.
`GlbTests` checks interchange, malformed data and atomic export. Run
`PlayerPoseTests` for orthographic scale, joints, grip angles, UVs and crops,
`PlayerWorkflowTests` for file watching, team selection and run notes, and
`McpTests` for paged inspection and matching CLI and MCP diagnostics.
For a manual check, pause at a pose, inspect a textured sleeve, compare the
UV image with the checker and cancel a portrait replacement. Test game
loading separately on the recorded build.

`PreviewInspectionTests` checks level switching, binary error locations, pose
highlights, sampled events, stage ordering and warning targets. The matching
`KeyboardAccessTests` cases exercise the model tree, detached window and
effect and material controls. `StagedModelTests` also validates staged GLAs.
`ModelToolsTests` exercises skin, visibility and LOD restoration, GLA
overrides, split joints, attachments, entity stages and triangle picking.
`PlayerInspectionTests` covers input channels, UV addressing, synthetic
lighting, nested spawns, paused guides and capture clock restoration.
`ModelInspectionToolsTests` checks track queues, animated attachments,
equipped sabers, mesh edges, posed weight colours and material restoration,
bulge, texture reloads, shader overrides and package reports.
`MotionPlaybackTests` checks GLA event lookup, skipped frames, independent
tracks, reverse queues, swept saber contacts and pause and seek behaviour.
`PreviewMotionTests` checks wall and slope
contacts, mounted effects, sampling rates and texture inspection. The
headless frozen-reference tests inject a PNG to exercise an edit, resize,
recapture, profile switch and both sequence locks without requiring a GPU.
`PlaybackClockTests` checks playback after a held preview becomes shorter.
Vehicle preview tests check tag origins, muzzle vectors, region colors and
clean browsing. They compare rest, flight, bind and intermediate frames.
The yaw advisory test verifies that Information is filterable and leaves
issue badges and sort order unchanged.
`VehicleModelEditTests` covers tag transforms, multiple LODs, byte-exact
undo, rejected names and paths, stale archives and overwrite protection.
Animated cases use a rotated pose and reopen exported models alongside unchanged
animation data.
Run `dotnet test JediEdit.sln --filter FullyQualifiedName~VehEditorTests`.

JediEdit uses xUnit. The test project lives in `JediEdit.Tests/` and references the
application project directly.

```powershell
dotnet test JediEdit.sln
```

Tests marked `[CorpusFact]` have the trait `Category=Corpus`. To leave
them out of the results, use:

```powershell
dotnet test JediEdit.sln --filter "Category!=Corpus"
```

The filter alone still looks for game files. See [Running without game files](#running-without-game-files).

Run the full suite before finishing a change, because only the corpus scans check real game
files. Debug builds copy native graphics libraries for the current platform only, and no build
copies their debug symbols; see `Directory.Build.targets`.

## Fixtures and helpers

No test depends on a particular game file or on your JediEdit settings. A checkout without
any game files runs everything except the corpus scans, which are reported as skipped.
Shared setup is in `JediEdit.Tests/Support/`:

- `TempFolderTests` is a base class with a temporary folder (`_dir`, `_root`) that is removed
  after each test, and `WriteText` to put a file in it.
- `TestApp` creates view models, templates, enums and forms. Use `TestApp.CreateViewModel()`
  instead of `new MainViewModel(...)`, which reads and saves the real settings and profiles
  unless every store is replaced.
- `SampleClasses` holds two valid MB2 classes, one with a weapon block and one without.
- `ModelFixtures` builds small GLM and GLA models and a pk3 with three fighters: one whose
  flight pose turns the muzzles forward, one whose pose turns them away, and one with only an
  idle pose and unmapped meshes.
- `TestPaths` finds the repository root and `JediEdit.Tests/Fixtures/`.

`Fixtures/ShippedKeys.txt` lists the keys and values used by the game's own files, by format
and block, including `items.dat` and `weapons.dat`. Enum keys list every value used, and number
keys the smallest and largest. `ShippedKeysTests` checks that the templates accept all of them
in the right block, so removing a field or narrowing its values fails without game files. Its
`MinimalFiles_HaveNoErrors` cases catch new requirements that shipped files do not meet. Add a
line when a template gains a key that shipped files use.

Keep byte-exact samples in C# strings or built bytes, not fixture files, because Git can
change line endings.

## Corpus scans

`CorpusScanTests` runs over whatever real game files are available and only checks rules that
do not depend on which files they are:

- text files parse and save back to identical bytes;
- editable files open in a form, and a commit without edits changes nothing (an even sample
  of loose files per format and of entries per file, plus `items.dat` and `weapons.dat` from
  archives);
- most files of a format have no errors: when there are at least 20, no more than half may have
  an error and no more than a tenth an error that stops the game loading them. Each block of
  `items.dat` and `weapons.dat` counts as a file;
- models load or are rejected as invalid;
- effects play until no copy is left, and every copy has finite values;
- effects that start others also finish with a floor (an even sample per archive);
- material rows agree with shader lookup.

A failure lists the number of files and the first 10. Do not add file names, expected values
or lists of known bad files here. Reproduce the case in a fixture test instead.

The scans read everything under the gitignored `ExampleFiles/` folder in the repository root.
To include pk3 files from installed games without copying them, create `corpus.local.json` in
the repository root. It is also gitignored, and tests only read from the folders it names:

```json
{
  "Folders": [
    "C:/Games/SWGL/GameData/base",
    "C:/Games/MovieBattles 2/GameData/MBII"
  ],
  "Archives": ["assets0.pk3", "MBAssets.pk3"]
}
```

`Archives` is optional and limits what is taken from `Folders` to those file names. Archives
in `ExampleFiles/` are always scanned. Folders and archives that do not exist are ignored. When
two archives have the same name, the first one found is used, starting with `ExampleFiles/`.

## Template and enum tests

Run `./tools/test.ps1 AssetCategory` to check the shipped classifications, browser
and grid filters, and temporary category definitions. The tests cover shared rules,
invalid input, multi-role matches beyond 64 categories, reference scopes, duplicate
winners, named evidence, staged links and cache refresh after edits and reverts.
They also exercise concurrent reads during loading, effect cache reuse, inferred
reference kinds and picker filters across context changes.
A synthetic 1,000-declaration shader checks allocations after the first lookup to
catch repeated block list construction. A browser test switches categories over
2,000 images, checks allocations, and verifies declaration edits and reverts.
No game files are required. For real profiles, use the optional
[Release benchmark](../tools/README.md#asset-category-benchmark).

The browser cache comparison used five fresh Release processes per version,
259 archives, 36,134 grid entries and 121,242 browser rows. Both versions
returned the same ordered rows for every category. The table gives median
milliseconds per operation before and after caching. The first type selected
(Models) pays for grouping the inventory. These figures describe one local
profile and are unsuitable as timing assertions.

| Type | Select type | First category | Repeated switch |
| --- | ---: | ---: | ---: |
| Models | 45.08 → 32.72 | 153.41 → 55.72 | 28.33 → 0.19 |
| Effects | 19.80 → 0.16 | 254.96 → 198.46 | 13.83 → 0.05 |
| Shaders | 15.43 → 4.36 | 110.39 → 118.90 | 27.35 → 1.33 |

Cold shader filtering remained variable and its median rose by 8.51 ms.
Allocations for that pass fell from 31.5 to 15.1 MiB. Repeated switches
allocated at most 41 KiB on average per type, down from 10–12 MiB.

A follow-up benchmark on the same inventory compared the cached browser above,
the concurrency and picker fixes with effect warm-up, and the final shader and
mask changes. Each column gives the median in milliseconds for five fresh
Release processes. The runs alternated version order. All 15 runs loaded
without errors and returned the same digest of ordered matches.

| Operation | Cached browser | With warm-up | Final |
| --- | ---: | ---: | ---: |
| Load profile through entry construction | 3024.83 | 3059.94 | 2671.57 |
| Effect preparation within profile load | 0.00 | 293.94 | 251.84 |
| Load profile and browser | 3360.33 | 3407.47 | 3101.99 |
| Models, first category | 71.60 | 40.37 | 37.88 |
| Models, repeated switch | 0.26 | 0.27 | 0.20 |
| Effects, first category | 211.71 | 1.41 | 1.33 |
| Effects, repeated switch | 0.05 | 0.08 | 0.03 |
| Shaders, first category | 123.80 | 142.60 | 64.55 |
| Shaders, repeated switch | 2.03 | 1.76 | 1.40 |

Profile times varied widely (2.08–3.95 seconds for the final version alone).
The load medians do not establish a startup speedup. Effect work moved into
loading, with first selection taking 0.91–11.22 ms afterward. Reusing directory
matches for eligible shader rules reduced first-selection allocations from
15.2 to 3.9 MiB and kept repeated allocations at about 40 KiB per switch.
The benchmark excludes UI rendering and diagnostics.

`MbchTemplateTests` checks the committed MBCH fields, types, sections, and
grid columns.
`MbchTemplateTests.ResolvedTemplate_MatchesReviewedFingerprint` fingerprints the
complete serialized MBCH runtime template.
`ResolvedTemplateTests.MatchesOriginalInlineSchema` does the same for the other
formats that were split into fragments.
These checks include game restrictions, nested fields, visibility conditions,
field order and tab order. They run without the corpus. Reformatting or moving
definitions should leave this unchanged. For intentional schema or serializer
changes, review the resolved differences and update the expected fingerprint
alongside the relevant field assertions. `TemplateServiceTests` covers fragment
resolution, independent parameterized sections, ordering, repeat boundaries,
generated visibility choices, invalid input and indexed lookup.
`SiegeEditorTests` covers the `.siege` map form, name-sourced team blocks with
nested objective lists, add/remove behavior, comparison matching, `UseTeam`
suggestions and the 16384-byte limit.
`EnumTemplateTests` checks enum values, rank metadata, game-specific lists
and attribute hover help. The attribute fingerprint includes the reviewed
labels, descriptions and effects.
`ResolvedEnumTests` compares all 45 enum IDs across unscoped, JA, SWGL
and MB2 lookups against `JediEdit.Tests/EnumFingerprints.txt`. After the ID,
each column in that order is a SHA-256 of the serialized enum and its display
labels. A dash repeats the unscoped hash and `missing` records an unavailable
list. Review intentional changes to ordering, labels, levels and filters before
updating affected columns. The fingerprints cover the resolved data regardless
of how it is split across files.
`MbchValidatorTests` checks the separate editor-only incomplete flag, including
default visibility, toggling the filter, preserving authored levels and
validating existing files. The enum fingerprints exclude this display hint.
`WeaponFlagsTests` checks the `WP_*Flags` and `AB_*Flags` keys, and that each weapon
key has the same label as its weapon in `weapons.json`. Change both labels together.
`MbchContractTests` holds synthetic cases for the rules in
[mbch-behavior.md](mbch-behavior.md).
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

NPC files from different games are often mixed. Test profile-specific acceptance
with `EnumDataService.ForGame`.

## Writing tests

`ModelMaterialTests` checks skin and shader precedence across archives,
hidden surfaces, loose UTF-16 skins, direct image fallback, missing paths,
ordered alpha-tested and glowing passes, animation, shared images and
reopening a dirty shader. Run
`dotnet test JediEdit.sln --filter FullyQualifiedName~ModelMaterialTests`.

`GlmReaderTests` covers v6 hierarchy and mesh offsets, cycles, visibility,
bolt retention, packed weights, local-to-global bone mapping, malformed
data, cancellation and loose GLM selection. The same shape stored as MD3 and GLM
must give the same preview after the Ghoul2 root rotation. Run
`dotnet test JediEdit.sln --filter FullyQualifiedName~GlmReaderTests`.

Run `./tools/test.ps1 GlaReaderTests` for skeleton links, bind matrices,
compressed samples, missing assets, profile cache invalidation, joint pivots,
weighted normals and fixed camera fit. `./tools/test.ps1 GlmPlayback` checks
scrubbing and fallback for a corrupt second frame in the headless Preview tab.

Run `./tools/test.ps1 Md3` for the reader, fake-clock interpolation and
headless timeline checks. `PlaybackClockTests` covers midpoint and loop
samples, tag rotation, pause, stepping, the last frame and single-frame
models. `KeyboardAccessTests` checks scrubbing, hiding and switching models.

`Md3ReaderTests` uses a synthetic two-frame model with two surfaces to
verify vertex scaling, packed normals, UVs, winding and rotated attachment
axes. It checks truncated files, invalid counts and offsets, non-finite
values, out-of-range indices and models that only have tags. Synthetic surfaces test both
game and format warning thresholds. `ModelPreviewTests` covers framing,
late completions, missing assets, loose files, profile changes and browsing
clean and dirty saber definitions. Run the focused tests with
`dotnet test JediEdit.sln --filter "FullyQualifiedName~Md3ReaderTests|FullyQualifiedName~ModelPreviewTests"`.

`FileComparisonTests` covers lazy duplicate details, filtered navigation,
same-file shader definitions, line alignment, encoding differences, dirty
state preservation and cancellation.

`ComparisonRevertTests` exercises template field matching, repeated fields
and shader stages, exact raw reverts, stale comparisons, read-only duplicate
comparisons and updates to the form, grid and changed-only filter.

`RandomEditTests` (AUD-20) generates documents from a fixed seed (nested and
one-line blocks, comments, quotes, empty values, mixed line endings, several
encodings) and applies random edits — set, clear, add and remove keys and
blocks, add a shader stage, revert — checking after each step that the text
round-trips, the reparsed values match, untouched tokens keep their raw text
(only neighbours of the edit may borrow a lent line ending or indent, or join the
brace line), that the edited tokens equal a fresh parse, and a
final revert restores the original bytes. Failures report the seed and
step log. Set `JEDIEDIT_RANDOM_EDIT_SEEDS` and `JEDIEDIT_RANDOM_EDIT_STEPS`
for a longer run; the default stays well under five seconds of test time.

`UndoRedoTests` (AUD-18) covers per-file undo and redo across form, raw,
fix, batch and block edits: byte-exact restores, same-field coalescing, redo
clearing, two files, save-copy and reload behavior, BOM and mixed line
endings, and the 100-step and 16 MiB limits.

`AnonymousStageTests` covers exact occurrence edits, duplicate diagnostics
and stale form commits.

`ShaderResolverTests` checks whole-file replacements, material precedence,
shader suggestions, selection after raw edits, reverts and image warnings. Run the focused tests with
`dotnet test JediEdit.sln --filter FullyQualifiedName~ShaderResolverTests`.

`Rend2MaterialTests` covers `.mtr` files that replace a `.shader` file across
archives, empty and orphan files, omitted materials, comparisons after edits
and switching the renderer of material and model previews.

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

`Rend2LightingTests` covers which stages Rend2 lights, its texture inputs, maps found
by name, tangents and the light. It does not run the GPU program. After changing
`OpenGlBackend.Lighting.cs`, open a lit material on Rend2 and move the light.

`EffectSceneTests` covers how copies move and fade, sprites, lines and tails while orbiting, hidden
primitives, lights, flashes and their materials. `EffectSimulatorTests` covers effect timing, defaults, replay with the same seed and the limits
for extreme counts. It needs no viewport. `EffectShapeTests` covers electricity, cylinders, models and decals.
`EffectNestedTests` covers effects that start others, missing ones, cycles and impacts on the floor. `EffectViewTests` measures
how much of the window an effect fills. All three build effects with
`Support/EffectFixtures`.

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
- Create view models with `TestApp.CreateViewModel`, which accepts injected
  confirmation/file-picker callbacks for dialog flows.
- Name tests after the behavior, not a bug number, and put them with the feature they cover.
- Use a fixture for expected content. `[CorpusFact]` is only for rules that do not
  depend on which files are present.
