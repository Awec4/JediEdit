# Implementation plans

Start with the [roadmap](../ROADMAP.md) for priority. Each plan owns its task
status, prerequisites and checks. The roadmap links to those decisions.

| Plan | First useful outcome |
| --- | --- |
| [Editor improvements](editor-improvements.md) | Apply presets to several entries and search across files |
| [Format coverage](format-coverage.md) | Edit SWGL weapons.dat attacks in the form |
| [Jedi Knight Galaxies](jkg.md) | Select a fourth profile and distinguish Gang Wars teams from Siege teams |
| [Template editing](template-editing.md) | Override a bundled format safely |
| [Asset authoring](asset-authoring.md) | Match templates by filename pattern, then edit game configuration files |
| [Audio support](audio-support.md) | Trial playback, decoding and encoding independently, then audition the selected sound |
| [Optional AI audio plugin](ai-audio.md) | Benchmark local sound variations and dialogue, then audition and stage a generated clip |
| [Game menus and HUDs](menu-hud-editor.md) | Move one HUD item and reopen a new archive |
| [Model, effect and shader previews](model-viewer-enhancements.md) | Restore saved scenes and compare model revisions |
| [Player model workflow](player-model-workflow.md) | Map imported joints to a game skeleton and align reference sheets |
| [Renderer compatibility](renderer-compatibility.md) | Compare a fixed scene with game output |
| [EmBeeMap](embeemap/README.md) | Establish a linked fixture and headless core, then build and play a custom class |
| [Platform and maintenance](platform-maintenance.md) | Reconcile hosted test discovery and verify live screen-reader navigation |

## Finding an ID

Tables follow delivery or feature order. Search for the full ID including
its leading zero. Each ID has one task row. Archived task tables retain
completed IDs for dependencies and the verification ledger.

| IDs | Owner |
| --- | --- |
| SAVE | [Save integrity archive](../archive/save-integrity.md) |
| THEME | [Editor themes archive](../archive/editor-themes.md) |
| JKG | [Jedi Knight Galaxies](jkg.md), including shared format compatibility |
| MV-01–51 | [Viewer](model-viewer-enhancements.md) |
| MV-52 onward and ASSET-39–40 | [Player workflow](player-model-workflow.md), including [photo guide](../photo-to-player-model.md) verification |
| ASSET-11 and AUDIO | [Audio](audio-support.md) |
| Other ASSET | [Asset authoring](asset-authoring.md) |
| MAP and ENT | [Phases](embeemap/README.md) and [standalone entity form](embeemap/04-game-data-integration.md#ent-01-standalone-entity-form) |
| R5–R7 and CAP | [Renderer](renderer-compatibility.md) |

## Working on a task

Keep IDs stable when reordering. Pick a Ready task and check its prerequisites
against the current tree. A dash means no prerequisite task. For proposed work,
resolve uncertainties and split large changes before implementation. For map
phases use the numbered checkboxes and the phase exit check.

| Status | Meaning |
| --- | --- |
| Proposed | Scope or approach needs review |
| Ready | Defined, testable and prerequisites satisfied |
| In progress | Work started |
| Blocked | Waiting on a named dependency or decision |
| Done | Acceptance checks verified |
| Deferred | Intentionally postponed |
| Rejected | Closed by decision. Keep the ID and rationale in its owning plan. Exclude it from the work queue. |

For open work, explicit deferral wins. Keep unsettled scope Proposed
even with open dependencies. Once defined, use Blocked until the required
work or decision is complete, then Ready. List prerequisites in Requires
even after completion. Use separate rows for independently shippable steps.
Record outstanding platform evidence separately from completed local checks.

Sizes describe scope. XS is a local correction, S a focused change, M spans
components, L changes a subsystem and XL needs splitting. For a larger task,
use the following outline in its plan.

```markdown
### AREA-01 Short outcome
See the task table for status, size and prerequisites.

Describe the current behavior and the first usable change. State exclusions.
- [ ] Identify affected code and implement the smallest useful change.
- [ ] Verify the expected result and failure case with a synthetic fixture.
- [ ] Record any manual checks and remaining gaps.
```

### Keeping the roadmap in sync

Use a single status row per ID. Link every Ready row to a heading starting
with its ID in the owning file, copy the size and update the Ready count.
Under Blocked, Proposed, Deferred or In progress, begin each bullet with
one link listing its own IDs or ranges. Mention prerequisites after the link.
Remove completed and rejected work from those lists. Never reuse a rejected
ID or make open work depend on it. Keep numbering continuous across files
and leave historical evidence in place.

Run `./tools/test.ps1 PlanCheckerTests`. The checker recognizes direct
statements like “AIA-11 needs AUDIO-05”, “AUD-02 before TPL-01” and
“Waits for FMT-01” under a task heading. Review indirect dependencies,
conditional gates and acceptance text manually. When splitting a task,
move its checks and update every consumer of the extracted capability.

The repository check also generates `obj/agent/dependencies.md` after
validation succeeds. It counts only direct Blocked dependents with one
outstanding ID, then lists the remaining gates for other work. Tasks with
no remaining ID need review before promotion. Record trials and their
outcomes in the owning plan. A completed evaluation can reject a candidate.
Require a positive outcome before promoting work that relies on it.
Regenerate after edits. The last successful report stays in place on validation failure.

## Definition of done

- Apply the [repository invariants](../../AGENTS.md#invariants). Preserve encoding,
  BOM, whitespace, quoting, unknown tokens and untouched bytes. Keep form, raw
  text and grid synchronized. Confirm overwrites and create fresh archives atomically.
- Add synthetic regression tests for behavior changes. Use TestApp for view
  models. Follow [testing guidance](../testing.md), including the full suite
  for code changes. Check affected UI and record manual verification separately.
- Append platform-specific outcomes to the [verification ledger](../verification.md).
  Check [run history](../../tools/README.md#verification-history) for the exact
  revision, configuration and selection before citing an automated result.
- Update affected user and architecture docs, record acceptance evidence and
  update dependent tasks and roadmap links. Archive finished plans after
  extracting remaining work. Keep original IDs and evidence links.

## Standing risks

- Byte-identical round-trip remains the hard constraint: every new template,
  diagnostic fix, and editor path must leave unmodified tokens untouched.
- Validate template overlays and test that loading them leaves bundled templates intact.
- Conditional fields must never write or clear hidden values on browse/edit.
- Enum metadata must carry a source note; MB2/SWGL enums drift across releases.
- Power-estimate formulas stay in one place and remain labeled as estimates; any
  profile change must update the grid and the settings preview from one source.

## Reconciliation baseline

Historical snapshot at `ec19841`. The table describes that review. The review used source code and existing test cases. It did not run the suite. The later [code and plan review](../research/code-and-plans-audit-2026-12-27.md#coverage-and-evidence) ran the isolated non-corpus suite (1,663 tests passed) and recorded save findings B01–B08, tracked as [SAVE-01 to SAVE-08](../archive/save-integrity.md#save-validation-and-member-identity).

| Finding | Evidence and disposition |
| --- | --- |
| Playback, attachments and combined previews exist | [Effect player](../../Views/EffectPlayer.axaml.cs), [simulation tests](../../JediEdit.Tests/EffectSimulatorTests.cs) and [combined tests](../../JediEdit.Tests/CombinedPreviewTests.cs). Keep game comparisons open. |
| Rend2 inputs and lighting exist | [Lighting compiler](../../Services/Preview/MaterialCompiler.Lighting.cs) and [lighting tests](../../JediEdit.Tests/Rend2LightingTests.cs). Target selection does not verify native Vulkan. |
| Asset browsing, organization and mixed saves exist | [Browser tests](../../JediEdit.Tests/AssetBrowserTests.cs) and [inspector](../../Services/AssetInspector.cs). Track model staging and reference review separately. |
| Structured and raw support differ | [KnownFormats](../../Models/Game/KnownFormats.cs) lists 19 extensions. Two .dat names opt into forms. .ent has raw loading and reference scanning. .menu still needs registration. |
| Existing milestones | Core M1, class M2, team and map linkage M3, siege, items, weapons and shader forms, UX overhaul, Avalonia 12 and ReactiveUI 24 are recorded in [history](../../CHANGELOG.md). |

## Evidence and history

- [Save integrity tasks and evidence](../archive/save-integrity.md)
- [Editor theme catalogue, gallery and custom theme editor](../archive/editor-themes.md)
- [Code and plan review, 27 December 2026](../research/code-and-plans-audit-2026-12-27.md) — save findings, measurements and proposed improvements
- [Viewer implementation record](../archive/model-viewer-plan.md) and [preview architecture](../preview-architecture.md)
- [Asset tool research](../research/asset-tool-review.md) and [UI design](../ui-design.md)
- [Completed replacement plan](../archive/mbii-foundry-removal-plan.md), [review ledger](../research/mbii-foundry-inventory.md) and [behavior specification](../mbch-behavior.md)
- [December audit](../archive/audit-2026-12-25.md) and [changelog](../../CHANGELOG.md)
