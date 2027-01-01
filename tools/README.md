# Compact project commands

Use PowerShell 7 or Windows PowerShell 5.1 with the .NET 10 SDK.
The examples run from the repository root.
Each script resolves paths relative to itself. The normal dotnet commands still work.

```powershell
./tools/build.ps1
./tools/test.ps1 SaveServiceTests
./tools/test.ps1 -Fast
./tools/test.ps1 -Full
./tools/inspect-template.ps1 mbch -Field health
dotnet run --project tools/Inspector -- Templates reference docs/reference
./tools/inspect-enum.ps1 animations -Search BOTH_RUN -Limit 3
./tools/screenshot.ps1 -Row sample.efx -View form,preview
./tools/check-tools.ps1
```

The Inspector reference command also removes obsolete Markdown pages that
match the generated title and introductory text. Use a dedicated output folder.

## Two-bone conversion check

The [ASSET-51 trial](../docs/plans/asset-authoring.md#asset-51-skeletal-build-feasibility)
uses the GPL v2 G2C CLI. To reproduce the Windows x64 build, use CMake
and Visual Studio 2022 with C++ tools. Start with an unused scratch directory.

```powershell
git clone https://github.com/DennisHerrm/G2C-toolkit.git obj/agent/g2c-source
git -C obj/agent/g2c-source checkout --detach 9fe0795aa5ea20768de954894bec0f4b83bef8a4
cmake -S obj/agent/g2c-source/g2c-toolkit -B obj/agent/g2c-build -G "Visual Studio 17 2022" -A x64 "-DG2C_COMMIT=9fe0795aa5ea20768de954894bec0f4b83bef8a4"
cmake --build obj/agent/g2c-build --config Release --target g2c
./tools/test-two-bone.ps1 -Converter ./obj/agent/g2c-build/Release/g2c-cli.exe
```

Pass only a trusted CLI executable. The helper creates two fresh game roots
under obj/agent, copies twobone.car and test_turn.xsi into each, and runs
```text
g2c-cli build <car> -basedir <game-root> -nocache -newskel -only gla,glm,cfg
```
It fails if the SHA-256 of any output differs between the two builds, then
measures the first pair. The printed folder keeps both build logs, measure.log
and the outputs.
The checked-in animation.cfg is a timing reference. Only the generated
animation.cfg participates in the trial.

To check existing outputs independently, pass the generated files to Inspector.
Each file must fit in 1 MiB.

```powershell
dotnet run --project tools/Inspector -- two-bone path/to/twobone.glm path/to/twobone.gla path/to/animation.cfg
```

Expect six positions at 0 and 50 ms. The checker verifies the animation
reference, joint order, rigid weights and clip timing. It returns a nonzero
exit code if any position differs by 0.001 game units or more.

To test the complete asset browser staging path with the same trusted CLI,
set JEDIEDIT_TEST_G2C to its absolute path for the test process. The test
archives the two sources, builds the pair, exercises undo and redo, saves
another archive and measures the reopened pair with the reference timing.
Without that variable this test is skipped. The other tests use an injected converter.
See [real external tools](../docs/testing.md#real-external-tools) for FFmpeg and q3map2.

```powershell
$env:JEDIEDIT_TEST_G2C = (Resolve-Path ./obj/agent/g2c-build/Release/g2c-cli.exe).Path
try { ./tools/test.ps1 SkeletalBuildTests }
finally { Remove-Item Env:JEDIEDIT_TEST_G2C }
```

## Asset category benchmark

Run `dotnet run -c Release --project tools/AssetCategoryBench` to list saved
profiles. Append `-- 0` to benchmark the first profile or substitute its listed
number. The tool loads saved paths and builds the grid and asset browser in
memory. It leaves the profile and its files unchanged. Empty inventories and
load failures produce a nonzero exit code.

The load breakdown reports saved path loading, template setup, effect warm-up,
entry construction and browser setup. Profile time includes all phases through
entry construction. Total time also includes browser setup. The benchmark mirrors
the profile loader's effect preparation before building entries. It omits UI
rendering, row view models and background diagnostics.

Type selection includes finding candidate rows. Cold measures the first
non-default category of each type in catalog order. The first cycle visits the
remaining categories and returns to the first. Repeat averages three more
cycles, with a different selection on each switch. Times include view-model
notifications and result arrays. They exclude profile loading and UI rendering.
Allocations cover the filtering thread. Compare several fresh processes using
the same profile and category order. After timing, the tool hashes each
category's ordered paths, sources and archive indices. Compare the digest as
well as the match counts to detect changes in membership or ordering.

## Builds and tests

The default test run and `-Fast` exclude Category=Corpus and set `JEDIEDIT_NO_CORPUS`,
so they never look for game files. A positional name filters
by fully qualified name substring across the suite, including the corpus scans, so it
leaves the variable alone. Use `-Full` for the entire suite.
A missing corpus causes the optional scans to skip.

Build summaries show up to five distinct errors, or five distinct warnings when
there are no errors. The scripts preserve dotnet failure codes. Empty selections,
missing or malformed reports and reported test failures all return a nonzero exit
code, even when dotnet exits successfully. The runner clears the previous report
for the selected filter before starting. Host errors appear alongside any failed
assertions already recorded. Test output
shows the total, failures, skipped results and elapsed time including the build.
For failures it includes up to three examples with short messages and stack traces.
Full console logs and test reports are under ignored `obj/agent/`. Each run replaces
the previous output for that command and filter.

## Verification history

Each test helper invocation also saves a separate JSON record in
`obj/agent/verification/`. Run the following from the repository root.

```powershell
./tools/test.ps1 PlanCheckerTests
Get-Content obj/agent/dependencies.md
./tools/verification.ps1 | Select-Object -First 5
./tools/verification.ps1 -Build (git rev-parse HEAD) -Platform Windows -Selection full
./tools/verification.ps1 -Selection filter:PlanCheckerTests
```

The history command returns objects, newest first. Use `-Directory` for
extracted CI JSON files. Build filtering matches both start and end revisions
exactly. A modified checkout has a `-dirty` suffix. Use the run ID and DLL
hashes to distinguish local builds. A missing repository yields `unknown`.
Platform is an OS substring. Selection is `fast`, `full` or `filter:Name`.

Records include UTC times, OS and architecture, SDK, Debug or Release,
corpus policy, totals and the hosted attempt link when available. Partial
means some tests were skipped or lacked a passing outcome. Empty, Failed,
InvalidReport and NoReport retain unsuccessful attempts. Raw reports may
contain private paths and stay local. CI uploads the JSON and generated
dependency report per OS. For retained release and manual results use the
[verification ledger](../docs/verification.md). Direct `dotnet test` bypasses
this history helper.

## Concurrent helpers and regression checks

All build, test and inspection helpers in one checkout share an exclusive file lock
under `obj/agent/`. Concurrent calls wait up to ten minutes, including calls with
different filters. The lock covers the build and use of its outputs. The OS releases
it on process exit. Leave the lock file in place. Direct dotnet and IDE builds do
not use this lock, so run them separately.

Run `./tools/check-tools.ps1` to build the solution and AssetCategoryBench. It checks
composed data, output limits, empty searches, targeted tests and an unmatched
filter. It also runs
`check-regressions.ps1` for diagnostic prioritization, concurrent helpers, paths
containing brackets, stale and incomplete reports, inconsistent exit codes,
skipped tests, an assertion failure and an early host exit. Intentional failures run in a separate
xUnit project under `obj/agent/helper-regressions/` with a 20-second session
timeout for stalled workers. The probes use the current PowerShell session.
PowerShell 7 also checks the assertion failure in Windows PowerShell 5.1 when available.

## Looking up data

The small console project in Inspector references JediEdit. The inspection scripts
build it on demand and query the working tree with TemplateService and EnumDataService.
They use the combined enum data across games. Output is a summary of loaded data.
Use the template tests to validate schema changes.

- Give a format name, extension or scoped filename such as `weapons.dat`.
  Field lookup prefers exact keys and dotted paths, then checks dynamic keys
  and case-insensitive substrings in paths or labels. Omit `-Field` to browse.
- Give an enum ID. `-Search` matches a literal substring of the value or label
  without regard to case. Omit it to browse.
- Both commands print up to 20 matches by default. Set `-Limit` from 1 to 100.
  Lines are capped at 240 characters. Unknown names and empty results return 1.

## Looking at the UI

Without `-Model`, `screenshot.ps1` draws the real views on Avalonia's headless platform and saves PNGs under
`obj/agent/screenshots/`. It prints each path and size. It never opens a window or reads
or writes the user's settings and profiles, and it does not save the files it opens.

```powershell
./tools/screenshot.ps1
./tools/screenshot.ps1 path/to/fire.efx, path/to/fire.shader -Row fire.efx -Section 'Particle 1' -View form,preview
./tools/screenshot.ps1 path/to/assets.pk3 -Row kyle -View raw,diagnostics -Theme light -Width 1000
```

- Paths are loose files or pk3s. Without any, it opens the small files in `Screenshots/Samples`.
- `-Row` selects the first row whose name contains the text. The default is the first row.
- `-Section` selects a form tab by its title.
- `-View` takes the editor tabs `form`, `raw`, `preview`, `diagnostics`, `duplicates` and
  `references`, and the windows `window` (the separate preview), `compare`, `settings`,
  `theme-editor` (draft of the chosen palette), `shortcuts`, `profile-diagnostics` and `presets`. The preset library is in memory.
- `-Theme` takes a theme ID. Add `-ReduceDecoration` for plain styling. `-Width` and `-Height` set the size of the main window.
- Each view replaces its last PNG. Copy it first to compare before and after a change.
- An unavailable view, row or section returns 1 and an unknown view or theme returns 2.

Headless UI screenshots leave OpenGL viewports empty. Playback runs in real time,
so the timeline differs between captures.
Add new windows to `CreateWindow` in `Screenshots/Program.cs`.

## Textured GLM screenshots

```powershell
./tools/screenshot.ps1 -Profile "My profile" -Model models/players/pilot/model.glm `
    -Skin models/players/pilot/model_blue.skin -Frame 15 -Yaw 90 -Pitch 5 `
    -Width 640 -Height 800 -Transparent -Output obj/agent/screenshots/pilot.png
```

Use a saved profile name or GUID, PK3 paths via `-Path`, or both. Only an explicit
`-Profile` reads saved profiles. No settings are written. Use game-relative paths.
Skin defaults to Automatic. Frame is a zero-based GLA index. Yaw and pitch are
degrees around the model, with positive pitch looking down. All three default
to zero. The Classic renderer samples materials at time zero. Omit `-Transparent`
for the preview background. The default output is `obj/agent/screenshots/model.png`.
Use `-Force` to replace an image. Capture checks every GLM level and GLA frame
before starting graphics. Binary errors identify the member, field, byte
offset, observed value and expected bounds, as in **Validate model**.
Missing required assets, invalid poses and unavailable EGL/OpenGL return a
failure without writing a fallback image.

## Giving agents a focused task

Include a reproducible symptom, relevant file or type if known, an invariant and
a way to verify the result. For example, adapt this prompt to the issue at hand.

> Switching entries reorders untouched flags. Start with FlagsFieldViewModel and
> FieldViewModel. Preserve authored casing, spacing and order. Add a regression
> test with non-canonical input. Run focused tests and then the full suite.
> Summarize the changed behavior and test results briefly.

Keep related fixes in one session and start fresh for unrelated work. Separate
broad audits from implementation. Where supported, use lower reasoning effort for
routine edits and reserve parallel agents for independent work that justifies
duplicating context. Review usage across comparable tasks to measure savings.
