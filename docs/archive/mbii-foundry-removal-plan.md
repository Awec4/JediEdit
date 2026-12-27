# Replacing mbii-foundry material in JediEdit

Phases 1 and 2 are complete against baseline `40fc245`. See the
[inventory and review ledger](../research/mbii-foundry-inventory.md),
[independent behavior specification](../mbch-behavior.md) and
[synthetic regression tests](../../JediEdit.Tests/MbchContractTests.cs).
The phase 3 enum rebuild is done, see its
[results and open points](../research/mbii-foundry-inventory.md#phase-3-enum-rebuild).
The phase 4 template and editor work and the phase 5 services are done, see
the [results](../research/mbii-foundry-inventory.md#phases-4-and-5-template-editor-and-services).
The [open points](#open-points-after-phase-5) are closed, see the
[evidence](../research/mbii-foundry-inventory.md#open-points-o1-to-o8).
The [third review](../research/mbii-foundry-inventory.md#third-review) verified both
behavior corrections and signed off on the source replacements. Phase 6 is
complete for [source-2026-12-27](../research/mbii-foundry-inventory.md#phase-6-release-verification)
at commit `6b5ca03`.

## Goal and scope

Make the current source tree and future JediEdit releases independent of
mbii-foundry's Apache-2.0 grant. Preserve editing behavior and file fidelity.
Keep JediEdit's current license throughout this work. Any later relicensing
decision needs its own review of contributions and other dependencies.

Keep the upstream license and attribution in place until the replacement
review passes. Do not rewrite Git history or strip notices from old releases.
Define the clean release boundary with a specific commit and tag. Distribute
source snapshots from that commit if the release must exclude historical
vendor files. A full clone will still contain them.

## 1. Establish the inventory and baseline

Start a review ledger with one row per file or independently reviewable group.
Record the feature, original provenance, independent evidence and version,
decision (replace, independently verified, or unresolved), replacement commit,
tests and reviewer. Block completion on unresolved rows.

- Inspect `5f50c38` (first generated templates), `5da0e63` (vendor snapshot),
  `2f95f6d` and `dced439` (subsequent changes). Trace the old
  `JediEdit.Tests/EnumVendoring` generators, later file splits, renamed tokens,
  copied defaults, UI help, test expectations and documentation. Check
  `class_flags.json` even though its current source note has changed.
- Search tracked files for `foundry`, `desc_generator.go`, `mbch_pointbuy.go`
  and the old schema names. Follow references through `TemplateComposer` and
  `EnumComposer`. Record consumers outside the MBCH editor, including the
  glossary, grid, validators and other games.
- Run `./tools/test.ps1 -Full` and record any pre-existing failures. Capture
  functional coverage of the composed templates and resolved enums. Keep old
  wording and snapshots out of the replacement specifications.

### Evidence from the current tree

A preliminary comparison found the following matches in 13 files. Counts
are distinct matching string values per file. These are review leads, not
a determination of authorship or a complete list of affected material.

| Under `Templates/` | Files and match counts |
| --- | --- |
| `enums/` | `classes.json` (4), `weapons.json` (20) |
| `formats/` | `mbch.json` (1) |
| `blocks/mbch/` | `forceinfo.json` (1), `weaponinfo.json` (2) |
| `sections/mbch/` | `animations.json` (2), `custombuild.json` (1), `saber.json` (1), `stats.json` (2) |
| `enum-values/attributes/` | `class_abilities.json` (2), `defense.json` (1), `support.json` (1), `weapons.json` (9) |

To reproduce, read every JSON file under `Vendor/` at `5da0e63` with
`git ls-tree` and `git show`. Collect string values recursively, excluding
keys. Keep values at least 45 characters long before collapsing whitespace
and lowercasing. Intersect the resulting set with each current template's
set built the same way. Repeat after replacement. Separately review shorter
text, paraphrases, field selection and grouping, and translated code. An
empty intersection alone cannot establish independence.

## 2. Write independent specifications and tests

Use MB2 DLL behavior, versioned release notes, independently authored minimal
game files and observed results as evidence. For JA and SWGL, verify each
game separately. Record game build, observation, and a small synthetic case
for each rule. Keep game files, DLLs and local paths out of the repository.
Avoid importing another project's code, comments, descriptions or tables.

Separate the provenance review from authoring where practical. Give the
implementer behavior requirements and independently supported facts. Start
new implementations and data from those specifications. Do not paraphrase
old help text, translate existing functions line by line, or regenerate from
the old vendor inputs. If an optional description cannot be verified, omit
it. Flag uncertain parser rules for investigation before removing support.

Use small reviewable changes in the following order. Each change should
include its evidence, tests and relevant user documentation.

## 3. Rebuild the enum data

- [x] Rebuild `attributes`, `classes`, `weapons`, `holdables`, `powerups`,
  `saber_styles`, `force_powers` and `force_powers_mb2` under `Templates/enums/`.
  Review all `enum-values/attributes/` fragments, `class_flags` and its
  fragments, and `force_powers_team.json` shared with `force_powers_swgl`.
  Document independent origins for any retained material.
- [x] Verify token spelling, numeric mappings, aliases, game availability,
  level limits, defaults and ordering where meaningful. Author fresh labels,
  descriptions, rank effects and categories. Record specific evidence in
  each `Source` field and the ledger.
- [x] Check unscoped, JA, SWGL and MB2 resolution using `EnumTemplateTests`,
  `ResolvedEnumTests`, `GlossaryTests` and `./tools/inspect-enum.ps1`.
  Review semantic differences before updating `EnumFingerprints.txt`.
  Fingerprints include display text and can change intentionally.

## 4. Rebuild the MBCH template and review the editor

- [x] Write a fresh `Templates/formats/mbch.json` using JediEdit's generic
  schema. Cover every referenced section and block, including appearance,
  animations, saber, stats, custom builds, weapon flags and both override
  blocks. Derive field types, ranges, defaults, repetition, conditions,
  dynamic keys and enum bindings from independent evidence. Design the form
  layout, help and grid columns around editor workflows.
- [x] Check the composed result with `./tools/inspect-template.ps1 mbch -Field health`.
  Review `Fixtures/ShippedKeys.txt`, `MbchTemplateTests`, `MbchValidatorTests`
  and `MbchFormIntegrationTests`. Investigate each lost key or changed binding.
  Retain the generic FA parser and unknown-token handling.
- [x] Trace `ViewModels/Form/Fields/LevelsFieldViewModel.cs` and associated
  bindings. Its comment credits the upstream grid design. Determine whether
  implementation or text was carried over and replace any such portions.
  Exercise `FlagsAndLevelsFieldTests` with mixed case, unusual spacing,
  unknown tokens and omitted levels. Browsing must leave bytes unchanged.

## 5. Replace the two service implementations

| Work item | Independent specification and acceptance tests |
| --- | --- |
| `Services/PowerEstimate.cs` | Reimplement `ComputeBudget`, rank-cost handling and any derived helpers from verified custom-build rules. Hand-calculate examples for zero-cost ranks, multiple archetypes, missing slots, malformed costs, overspending and profile limits. Distinguish editor estimates from engine behavior. Review the separately documented heuristic and shared helpers before retaining them. Run `PowerEstimateTests` and `PowerProfileTests`. |
| `Services/DescriptionGenerator.cs` | Design a fresh summary format and lore-preservation algorithm from independently observed game conventions. Test empty descriptions, custom skills, duplicate fields, unknown tokens, color codes, multiline lore and repeated generation. Preserve ambiguous user text instead of discarding it. Verify existing descriptions stay untouched until explicit generation. Run `DescriptionGeneratorTests` and `EffectiveValueTests`. |

Review callers and fixtures for inherited sample data and wording. Use
synthetic examples and `TestApp` for view models. Test both form-to-raw and
raw-to-form updates, including grid refresh. Round-trip untouched files
byte-for-byte across encodings, BOMs, quoting and line endings.

- [x] Both services are replaced and tested as described above.

## Open points after phase 5

All points are closed. The [ledger](../research/mbii-foundry-inventory.md#open-points-o1-to-o8)
has the evidence. It comes from reading the DLLs, not from tests in the game.

- [x] **O1 · Melee specials of Bounty Hunter and Wookiee** (E3). The R22.7
  server has separate defaults for `meleeSpecial1` to `meleeSpecial4`.
  Bounty Hunter has `KICK` in slots 2 and 3 of the normal group and poison
  and tracking darts in the melee group. Wookiee has an empty normal group
  and Fury and Barge in the melee group. JediEdit has one default list per class.
  *Done when* class data holds both groups, `ClassSpecialBindings` uses them
  and `ClassSpecialBindingTests` covers both classes.
  *Closed:* `DefaultMeleeSpecials` holds the second group. Sith, Jedi and ARC
  Trooper have one too.
- [x] **O2 · Attribute bindings** (E3). The `SpecialBinding` entries of the
  attributes were not compared with the DLLs.
  *Done when* each binding is confirmed, corrected or removed.
  *Closed:* 17 confirmed. `MB_ATT_FLAMETHROWER` was corrected.
- [x] **O3 · Stability priority** (E3). The position of Stability among the
  resources that attributes set is an assumption.
  *Done when* the order comes from the DLL or a game test and
  `ResourceRegenerationTests` covers it.
  *Closed:* the DLL checks Stability after Energy and before Stamina.
- [x] **O4 · Help text based on inference** (T1, T2, T3). These descriptions follow
  from the parser, defaults, release notes or existing files, but the effect
  was not seen in the game:
  - Appearance: `userRGB` and `userRGB_1` to `userRGB_20`.
  - Limits: `respawnWait` and `respawnCustomTime`.
  - Weapons: `held_freeze_stacks`, including its unit and which player's class sets it.
  - Point buy: `isOnlyOneSpec`, which also affects the budget, and `defaultSpec`.
  - Stats: `FPmultiplier`, for which no use was found, and `forceregen`.
  - `WeaponInfo`: `clipSize`, `customAmmo`, `ReloadTimeModifier`, both tracer
    fields, `FPMult`, `FPChargeMult`, `hasAnimOverrides` and `typeCharge`.

  *Done when* each one is confirmed or its help is corrected or removed.
  *Closed:* each field was traced in the DLLs. No use exists for `FPmultiplier`.
- [x] **O5 · Fields without help** (T2, T3). The meaning is unknown for `uiglobal`,
  `CorrectedWorldModel`, `missile3Effect`, `PowerupShotEffect`,
  `missileMissEffectEnhanced`, `altMissileMissEffectEnhanced`, `primGore`,
  `altGore`, `disruptorBeam1` and `disruptorBeam2`. `NewHandsModel` and `NewHandModel`
  need a distinction. The labels of the four `FPBlock*` and `FPNoBlock*` fields
  only follow their names, as do `uioverlay_l`, `uioverlay_c` and `uioverlay_r`.
  Other fields without help, such as animations and sounds, have a label that says enough.
  *Done when* each has verified help or a note that its effect stays unknown.
  *Closed:* all have help. `CorrectedWorldModel` and both `disruptorBeam`
  fields say that no use is known.
- [x] **O6 · Remaining game limits.** Resource rates, rank limits, mode
  restrictions and index bounds still need checks, see the
  [behavior notes](../mbch-behavior.md#verification-results). JA and
  SWGL need their own checks.
  *Done when* the values are confirmed or the limits are removed.
  *Closed:* MB2 limits, JA lists and SWGL lists confirmed. The rank limit of
  `MB_ATT_UGL` was unfounded and is removed. The Stability drain
  in the help was wrong and is corrected.
- [x] **O7 · Fixtures and hashes** (Q1). The enum, template, description and budget
  expectations were replaced. `Fixtures/ShippedKeys.txt`, `Support/SampleClasses.cs`
  and the other fixtures of Q1 still need an origin check.
  *Done when* Q1 is no longer unresolved in the ledger.
  *Closed:* the fixtures hold game tokens and synthetic text. Six numeric
  extremes in `ShippedKeys.txt` were not found in local files.
- [x] **O8 · Old summaries in descriptions.** The first regeneration of a description
  in the previous JediEdit format keeps the old summary below **Details:**.
  It cannot be told apart from handwritten text with certainty.
  *Done when* this is accepted as is or the user is offered a choice.
  *Closed:* accepted as is. The user guide says how to remove an old summary.

The missing independent comparison is not a separate point. It is the first
step of phase 6. The author of phases 3 to 5 had seen the old text and code.

## 6. Review and release

- [x] Close O1 to O3 and O7 of the [open points](#open-points-after-phase-5).

- [x] Have a reviewer compare the replacements with the historical inputs
  and attributed implementations. Explain remaining similarities with
  independent evidence. Resolve doubtful material by rewriting or removing
  it before sign-off. Keep the notice if provenance remains uncertain.
- [x] Replace the illustrative source strings in `TemplateServiceTests.cs`
  and `Templates/enums/README.md`.
- [x] Update current documentation and add a changelog entry. Preserve accurate historical entries and this audit trail.
- [x] Once signed off, remove `LICENSE-mbii-foundry.txt`, its copy item in
  `JediEdit.csproj`, and its section and release-checklist reference in
  `THIRD-PARTY-NOTICES.md`. Retain unrelated notices and copy rules.
- [x] Run `./tools/build.ps1` and `./tools/test.ps1 -Full` from a fresh checkout
  without game files. Publish each supported release target into an empty
  directory. Inspect packaged templates, binaries, notices and source archives
  for leftover material and stale license copies. Classify remaining name
  matches as historical or investigate them.
- [x] Record the reviewed commit, evidence ledger, test results, artifact
  inventory and first independent release. Confirm that building and
  regenerating data require no historical vendor checkout.
