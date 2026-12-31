# Verification by build and platform

Keep this ledger for manual checks and reviewed results worth retaining.
[Automated runs](../tools/README.md#verification-history) have separate records
for each invocation. A result applies only to the named build, platform,
runtime and check. For a release, match the exact commit and environment.
Treat an absent match as unverified. Never infer live accessibility, native
clipboard, graphics or game behavior from headless tests.

Append one row per combination below. Use a Git commit for Passed or Failed,
and give each repeat a distinct check name or run number. Link the observation
in the owning plan or a published run. Keep private fixtures and machine paths
out of the ledger. Use Historical when the tested revision was never recorded.
Skipped and Unverified indicate gaps. Every result except Passed needs a
follow-up task. Keep older evidence when newer builds pass.

| Task | Build | Platform | Runtime or backend | Check | Result | Evidence | Follow-up |
| --- | --- | --- | --- | --- | --- | --- | --- |
| PLAT-05 | 43c0f14 | Linux | .NET 10 | Initial Linux suite | Failed | [Five failures and fixes](plans/platform-maintenance.md#plat-05-test-environments) | PLAT-06 |
| PLAT-05 | unknown | Windows 10 | .NET 10 | Synthetic and corpus suites | Historical | [1,823 synthetic and 8 corpus passes](plans/platform-maintenance.md#plat-05-test-environments) | PLAT-06 |
| PLAT-05 | unknown | Ubuntu 26.04 | WSL 2 | Synthetic suite | Historical | [1,823 passes](plans/platform-maintenance.md#plat-05-test-environments) | PLAT-06 |
| PLAT-05 | unknown | Ubuntu 26.04 | WSL 2 | Corpus suite | Skipped | [Eight skips without game files](plans/platform-maintenance.md#plat-05-test-environments) | PLAT-06 |
| MV-44 | unknown | Windows | ANGLE | Textured GLM export | Historical | [Six transparent PNGs](plans/model-viewer-enhancements.md#combined-verification) | PLAT-08 |
| MV-23 | unknown | Windows | Native clipboard | Image transfer | Unverified | [Headless clipboard only](plans/model-viewer-enhancements.md#combined-verification) | PLAT-08 |
| MV-44 | unknown | Linux | Offscreen GL | Textured GLM export | Unverified | [Platform gap](plans/model-viewer-enhancements.md#combined-verification) | PLAT-08 |
| MV-44 | unknown | macOS | Offscreen GL | Textured GLM export | Unverified | [Platform gap](plans/model-viewer-enhancements.md#combined-verification) | PLAT-08 |
| EDIT-04 | unknown | Windows | Screen reader | Live announcements | Unverified | [Manual checks outstanding](plans/platform-maintenance.md#platform-decisions) | PLAT-07 |
| THEME-03 | 654a682-dirty | Windows, Linux, macOS | Native desktop | System light and dark notifications | Unverified | [Simulated changes](archive/editor-themes.md#theme-03-follow-system) | PLAT-03 |
| THEME-04 | 654a682-dirty | Windows, Linux, macOS | Native desktop | Live focus and layout at 100%, 150% and 200% | Unverified | [Headless previews](archive/editor-themes.md#theme-04-fun-styling-and-reduced-decoration) | PLAT-03 |
| THEME-30 | 654a682-dirty | Windows | .NET 10 Debug, Avalonia headless, 100% | Phase 2 exit check for THEME-05–30 on the uncommitted tree | Historical | [2,411 tests passed and 208 Skia captures](archive/editor-themes.md#phase-2-visual-identity) | PLAT-03 |
| THEME-30 | 654a682-dirty | Windows, Linux, macOS | Native desktop | Bright and dim displays, greyscale, 100%, 150% and 200% scaling, keyboard and hover, screen readers, preview colours and scroll responsiveness | Unverified | [Shared checks](archive/editor-themes.md#shared-checks) | PLAT-03 |
| THEME-35 | cad19b0-dirty | Windows | .NET 10 Debug, Avalonia headless | Phase 3 keyboard flow and recovery, gallery layout at 100%, 150% and 200% | Historical | [49 focused passes and 104 captures across four views](archive/editor-themes.md#phase-3-verification) | PLAT-03 |
| THEME-35 | cad19b0-dirty | Windows, Linux, macOS | Native desktop | File pickers, OS restart, assistive announcements, physical displays, hover and scroll performance | Unverified | [Shared checks](archive/editor-themes.md#shared-checks) | PLAT-03 |
| THEME-35 | cad19b0-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | Phase 3 review of saved-file diagnostics, appearance changes, contrast and cancellation | Historical | [55 focused passes, 2,443 full passes and 106 captures](archive/editor-themes.md#phase-3-review) | PLAT-03 |
| EDIT-21 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | Editor generation, field analysis, theme filters and MBCH estimates | Historical | [2,460 full passes](plans/editor-improvements.md#verification-of-the-generation-and-analysis-work) | PLAT-07 |
| EDIT-31 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | Preset editing, reports, single-field suggestions, siege scoring, vehicle and weapon generation | Historical | [2,468 full passes](plans/editor-improvements.md#verification-of-the-six-editor-workflows) | PLAT-07 |
| EDIT-26 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | MBTC roster batches and EDIT-29 theme and power review | Historical | [2,476 full passes](plans/editor-improvements.md#verification-of-roster-generation-and-heuristic-review) | PLAT-07 |
| EDIT-27 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | TEAM roster generation, EDIT-36 NPC and EDIT-37 vehicle estimates | Historical | [2,485 full passes](plans/editor-improvements.md#verification-of-team-rosters-and-named-entry-power) | PLAT-07 |
| FMT-02 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | FMT-01 inheritance, weapon DPS and EDIT-38 power | Historical | [2,495 full passes on rerun with `DOTNET_ThreadPool_ForceMinWorkerThreads=20`](plans/format-coverage.md#verification-of-weapon-inheritance-and-damage-estimates) | PLAT-07 |
| EDIT-31 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | EDIT-21–40 and FMT-01–02 review, default thread pool | Historical | [2,522 passes and one cancellation timeout](plans/editor-improvements.md#generation-and-analysis-review) | PLAT-07 |
| EDIT-31 | e580904-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | Review rerun with two additional regressions and `DOTNET_ThreadPool_ForceMinWorkerThreads=20` | Historical | [2,525 passes, no skips](plans/editor-improvements.md#generation-and-analysis-review) | PLAT-07 |
| PERF-04 | 7ed01e8-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | Reference cancellation fix, default thread pool, run 1 | Historical | [2,526 passes, no skips](plans/platform-maintenance.md#perf-04-searches) | PLAT-06 |
| PERF-04 | 7ed01e8-dirty | Windows 10 x64 | .NET 10 Debug, Avalonia headless | Reference cancellation fix, default thread pool, run 2 | Historical | [2,526 passes, no skips](plans/platform-maintenance.md#perf-04-searches) | PLAT-06 |
