# mbii-foundry inventory and baseline

[Removal plan](../archive/mbii-foundry-removal-plan.md) · Phase 1 · JediEdit `40fc2459da52468e69a597e1f473f194a1ba41fd`

The [third review](#third-review) signed off on the source replacements.
The [release verification](#phase-6-release-verification) closes D2. The
baseline sections describe the tree before replacement.

## Baseline

`./tools/test.ps1 -Full` passed **1,556 tests, 0 failed, 0 skipped** in
160.3 seconds on Windows with .NET 10. The first sandboxed build could not
write Avalonia's build log. The rerun with write access completed without
source changes. No pre-existing test failures were observed. The local
reports at `obj/agent/test-full.log` and `obj/agent/test-full.trx` are
overwritten on each full run.
This was a working-tree baseline, not the clean release check in phase 6.

## Phase 2 evidence review

The [authoring brief](../mbch-behavior.md) records the independent sources,
versions and synthetic examples. The comparisons below are for reviewers
checking omissions. Do not use the existing lists as replacement inputs.
The same reviewer performed both phases, so this is not an independent
clean-room sign-off. None of the decisions below has been closed.
Phase 3 answers the open enum questions in this section.

- E1–E9. For each of the eight logical IDs, resolve `ForGame(GameKind.MB2)`
  before comparing each value to the complete printable strings of each
  R22.7.00 DLL (sample M). Of 499 entries, **489 matched in all three**.
  The other ten matched in none. Recheck these spellings against observed
  game behavior. Do not delete a token just because it was absent.

  | Review unit | Matches / total | Names without an exact match |
  | --- | ---: | --- |
  | E1 attributes | 299 / 303 | `MB_ATT_SPY_PISTOL`, `MB_ATT_IMP_PISTOL`, `MB_ATT_FP_PROJECTION`, `MB_ATT_LASERCOVER` |
  | E2 classes | 26 / 28 | `MB_CLASS_IMPMEDIC`, `MB_CLASS_REBMEDIC` |
  | E4 class flags | 24 / 24 | — |
  | E5 powers | 26 / 27 | `FP_PROJECTION` |
  | E7 weapons | 69 / 69 | — |
  | E9 holdables | 15 / 18 | `HI_AMMODISP`, `HI_HEALTHDISP`, `HI_YSALIMIRI` |
  | E9 powerups and styles | 22 / 22 and 8 / 8 | — |

  The first two missing holdable names occur inside longer `EAS_` tokens
  in M and as whole words in 5 and 2 files respectively in A. Keep the
  namespaces distinct. Both `FP_DARKRAGE` and `FP_RAGE` appear in M.
  Whether either is an alias in a particular parser remains open. E6 and
  E8 use the separate J and S checks in the brief, not the MB2 totals.
- T1–T4. Compare resolved field names case insensitively to the union of
  M strings. Count the two block containers separately. Of 734 other
  top-level names, 260 match literally and 474 match after replacing the
  trailing digits with `%i`. Both containers have numbered patterns.
  Of 103 child names, 101 match literally. The exceptions `idleAnim` and
  `firingAnim` occur as whole words in 56 and 47 files in A. Check their
  actual effect before changing support. T4 has a concrete flag key example,
  not proof of every dynamic key.
- E3, S1–S3 and U1. The new tests isolate metadata fallback, purchase
  estimates, configurable scoring, marked lore, explicit rank changes and
  byte preservation. Real class defaults, mixed purchase formats and
  ambiguous lore still need review. A passing compatibility check cannot
  establish independent authorship of the current implementations.
- Q1. `./tools/test.ps1 MbchContractTests` passed 18 synthetic cases.
  `./tools/test.ps1 -Full` passed 1,574 tests with 0 failed and 0 skipped
  in 61.3 seconds. No existing fixture or fingerprint changed.

## Phase 3 enum rebuild

The tokens now come from the parser name tables in the three M DLLs, not
from printable strings alone. All three hold the same tables: 24 class
flags, 26 classes, 8 saber styles, 68 weapons plus `NULL`, 26 powers, 15
holdables, 23 powerups and 301 attributes plus the sentinel
`MB_ATT_INVALID`. [How to read them](../../Templates/enums/README.md#mb2-name-tables).

**Provenance limits.** The replacement author had read the old text and the
vendor snapshot, so this is not a clean-room rewrite. A phase 6 reviewer
still has to compare the results. Nothing here is signed off.

- **Text.** The per-token comparison with the vendor data found inherited
  text mostly in class, weapon and saber style descriptions, about 17
  attributes and about 150 labels. The descriptions were rewritten from the
  release notes, DLL text and rank data. The other attribute text (`076f983`)
  and the class flag descriptions (`756f0e1`) had no notable overlap and
  were kept.
- **Remaining similarities.** The [per-file comparison](../archive/mbii-foundry-removal-plan.md#evidence-from-the-current-tree)
  fell from 47 matches in 13 files to 10 in 7, all in phase 4 files. None
  are in `enums/` or `enum-values/`. Shorter matches remain: labels that use
  the game's own names or spell out the token, and counts such as
  "Two grenades." Reviewers should check these.
- **Added tokens.** `MB_ATT_FP_DARKRAGE`, `MB_RES_STABILITY` and `PW_PSHIELD`
  are in the tables but were missing. `FP_DARKRAGE` (25) and `FP_RAGE` have
  separate numbers, so neither is an alias. `WP_BRYAR_PISTOL` and
  `WP_BLASTER_PISTOL` share number 5 and are aliases.
- **Unrecognized names.** The tables lack `MB_ATT_SPY_PISTOL`,
  `MB_ATT_IMP_PISTOL`, `MB_ATT_LASERCOVER`, `MB_ATT_FP_PROJECTION`,
  `FP_PROJECTION`, both medic classes and `HI_YSALIMIRI`. They stay as
  incomplete entries, so files using them still open with labels. The
  medics' default specials and resource had no evidence and were removed.
- **Scope.** The J tables contain `HI_HEALTHDISP` and `HI_AMMODISP`, the M
  tables do not. Five holdables and seven powerups are only in M. JA and
  SWGL now share the JA scope for both lists.
- **Class defaults.** 19 of 26 classes in the M server's class data matched
  exactly. Commander, Elite Trooper, Shock Trooper and Operative were
  corrected, and the R22.5 notes agree. Bounty Hunter and Wookiee followed with
  [O1](#open-points-o1-to-o8).
- **JA and SWGL.** The JA multiplayer lists match the J tables. For SWGL, all
  22 powers and all named weapons are declared in the S blobs, and the
  weapons also match `WPTable` in `Q3_Interface.cpp` at blob
  `ae0e8a464dc7a670fb1035070abc6c358a6e74bc`. `NPC_stats.cpp` handles
  `WP_CLONERANDOM` and the `weapon_*` names separately. No SWGL runtime test
  was made.

| Logical ID | Unscoped | JA | SWGL | MB2 |
| --- | ---: | ---: | ---: | ---: |
| attributes | 305 | 305 | 305 | 305 |
| holdables | 18 | 13 | 13 | 16 |
| powerups | 23 | 16 | 16 | 23 |

The other counts are unchanged from the baseline table below. Resolved old
and new lists were compared per game for tokens, order, ranks, modes and
defaults before `EnumFingerprints.txt` changed. Fingerprints leave out
defaults, bindings, regeneration and the incomplete flag, so
`EnumTemplateTests`, `ClassSpecialBindingTests` and
`ResourceRegenerationTests` check those.

## Phases 4 and 5: template, editor and services

This work is in the working tree and not committed. The author had seen the
old text and code, so this is not a clean-room rewrite. The phase 6 reviewer
should compare it with the historical inputs. The points left
open then are closed, see the [results](#open-points-o1-to-o8).

**Template.** The format, its section fragments and both override blocks were
written again from the R22.7.00 parsers in M: keys, value types, defaults,
limits and the tables each key uses. All 736 class keys, 87 weapon keys and
16 Force keys are still there under the same spelling. The resolved old and
new templates differ only in these bindings:

| Fields | Before | Now | Reason |
| --- | --- | --- | --- |
| `held_freeze_stacks` | missing | int, 0 to 15000 | Read by M |
| `special1HUD`, `special2HUD` | shader | `special_hud` list | M compares a name table |
| `meleeMoves` | text | `melee_moves` flags | M compares a name table |
| `runForward` to `walkRight` | text | `animations` names | M uses the animation table |
| On/off settings, such as `isCustomBuild` and `userRGB` | int | checkbox | M reads them as 0 or not 0 |
| `spinEnabled`, `primFireEnabled`, `altFireEnabled` | off when missing | on when missing | Default in M is 1 |

`soundset`, `idleAnim` and `firingAnim` are in no M parser. They stay
available and their help says so. Fields whose effect could not be verified
have no help text. The comparison from the plan now finds no long matching
strings in any template.

**Levels editor.** Upstream is written in Go, and only the idea of a row with
a level could have been carried over. `LevelsFieldViewModel` was rewritten.
It now keeps the exact text of every entry the user does not change.

**Point budget.** The estimate now reads compact `c_att_N` lines and honors
`c_att_exclusive` and `isOnlyOneSpec`. It prices the most expensive selection
that the class allows.

**Descriptions.** The new format marks generated text with its health line.
Everything it does not recognize is treated as the author's and kept.

## Open points O1 to O8

Closed on 2026-12-27 by reading the three R22.7.00 DLLs (M), the Jedi Academy
multiplayer DLL (J) and the SWGL source. This is static analysis. Nothing was
tested in a running game. The author had seen the old text and code, so the
phase 6 reviewer still has to compare the result.

- **O1.** The class table has a normal and a melee group. Bounty Hunter and
  Wookiee were corrected. Sith, Jedi and ARC Trooper also have melee defaults.
- **O2.** 17 of 18 bindings match the server's table of required attributes
  and the code of each special. `MB_ATT_FLAMETHROWER` was corrected: only
  `EAS_HI_FLAME` fires it. One gap stays: a Mandalorian with the wrist laser and
  the fire extinguisher but no flamethrower may lack an automatic binding, and
  JediEdit gives no warning there.
- **O3.** The order is Fuel, Energy, Stability, Stamina, Rage, Battery.
  Stability had been last.
- **O4 and O5.** Each field was traced to its use, and its help was rewritten
  or confirmed. `FPmultiplier`, `CorrectedWorldModel` and both `disruptorBeam`
  fields have no known use, and their help says so. The rules are in the
  [behavior notes](../mbch-behavior.md#r227-effects-of-single-fields).
- **O6.** All resource rates match M. Stability loses about 22% of the reduced
  damage per hit, not a third, and the help was corrected. Nine of the ten
  attributes with a `MaxRank` clamp or ignore higher ranks in M. The limit of
  `MB_ATT_UGL` was removed, since each rank adds a grenade in Open mode. Numbered class fields run to
  20, skill slots to 44 and subclasses to 41, as the templates had them. In J,
  every multiplayer power, weapon, holdable, powerup and class flag of the JA
  lists exists, except `CFL_SPEED_75`, whose help already says so. J also
  lacks `SABER_SITH_SWORD`, which both SWGL game modules have. The SWGL lists and
  their single-player marks match its source.
- **O7.** `ShippedKeys.txt` was compared with local game and community files.
  Of 4457 tokens, 6 numeric extremes were not found in them: `accuracy`,
  `hatelevel`, `WP_BRYAR_PISTOL` and `WP_DISRUPTOR` in `.jkb`,
  `respawnCustomTime` in `.mbch` and `turboRecharge` in `.veh`. None is descriptive text.
  `SampleClasses.cs` uses settings like those of community classes, with
  synthetic names, paths and text. No vendor description was found in the
  fixtures, which were added after the vendor data was removed.
- **O8.** Accepted as is. An old summary cannot be told apart from handwritten
  text with certainty, so nothing is deleted. The user guide explains how to
  remove one.

## Phase 6 comparison

**Sign-off withheld.** Codex reviewed staged tree
`ae168009a89401ae7d1916b6a5ee485776749430` over `40fc245`. This identifies
the reviewed files before these review notes. There is no replacement commit
or release tag yet. The comparison uses the earlier M, J, S and sample
observations as supporting evidence. It does not repeat the game analysis.

### Findings to resolve before sign-off

1. **T4 — weapon flag labels.** The evidence for the 64 weapon slots
   establishes the keys and IDs. It does not establish the display names.
   Extract the first `WP_\w+` from each of the first 64 descriptions in
   `sections/mbch/weaponflags.json`. Join on `id` in the vendor weapon data
   and `Value` in JediEdit's weapons enum. **57 of 64** labels equal both
   the vendor `name` at `5da0e63` and the generated `Label` at `5a8f22e`,
   `2f95f6d` and `32dfb9a^`. The generator at `5a8f22e` assigns the data
   name to the label. Only 36 of 64 match the rebuilt enum. In particular,
   lines 32 and 212 retain the old alternate name and model designation for
   `WP_WELDER` and `WP_FA3_FLECHETTE`. Reconcile the labels against E7 or
   supply independent evidence for differences. Keep the verified slot mapping.
2. **E1 — short help and labels.** Compare `MB_ATT_DISP_BLOCK` in
   `076f983^` with `enum-values/attributes/support.json` lines 36–40. The
   instruction retains the same action, target and five-word ending, with
   the amounts and interval moved to rank lines. The numbers can be game
   facts. Reword the instruction and cite the rate check. Also verify or
   replace the two training labels in `saber.json` lines 26 and 35. They
   match the generated labels at `5a8f22e` and do not follow directly from
   the two saber combo tokens. These are provenance gaps, not proof of copying.
3. **S3 — handwritten description loss.** In `DescriptionGenerator.cs`
   lines 106–113, a stats line anywhere causes the preceding line to be
   discarded as a name. With class name `Scout`, regenerating
   `Guard the door.\n50 health, 0 armor\nWait for backup.` keeps only
   the last line under Details. This contradicts the user guide and is
   separate from O8. Preserve ambiguous input or ask before discarding it.
4. **U1 — untouched spacing.** Changing only the middle level to 3 in
   ` fp_heal|FP_SPEED,2|fp_see ` removes the first and last spaces.
   `LevelsFieldViewModel.WriteValue` trims the entire joined value at
   line 98. Preserve the outer entries verbatim and test the serialized edit.
5. **E3 — `DefaultMeleeSpecials` contract.** `Templates/enums/README.md`
   line 246 says `DefaultMeleeSpecials` needs `DefaultSpecials`, and
   `Services/TemplateService.cs` line 478 documents it as null when
   `DefaultSpecials` is null. `Services/EnumComposer.cs` line 105 copies the
   property verbatim, and `ValidateSpecials` lines 176–185 does not reject
   the combination. A class entry with `DefaultMeleeSpecials` and no
   `DefaultSpecials` loads and exposes a non-null melee list; the normal
   slot path in `ClassSpecialBindings` can then skip the check before using
   it. Reject the combination in `ValidateSpecials` or normalize it to null
   when resolving, and add a composition test.

### Corrections

Made on 2026-12-27 in the working tree, on top of the reviewed staged tree. The
author had read the findings and the old labels. See the [second review](#second-review).

1. **T4.** All 64 weapon labels now equal the label of the same weapon in
   `enums/weapons.json` (E7). 28 changed. The keys and the slot mapping did not.
   `WeaponFlagsTests` compares the two lists.
2. **E1.** The block point help was rewritten from the M server
   (`jampgamex86.dll`, digest in the [brief](../mbch-behavior.md#reproducing-the-observations)).
   The routine at `0x100e4780` adds twice the rank every 250 ms and stops at 100.
   It treats health, armor and Force the same way, each with its own maximum, so
   their help follows the same new sentence. The two saber labels are now
   "Saber Combos" and "Unrestricted Saber Combos", from the token and the
   described effect. The old labels do occur in class files of sample A, but as
   "Name (rank)" lines like those of the old generator. That is no independent evidence.
3. **S3.** A health line marks generated text only when the line above it is the
   current class name. Otherwise it must be followed by a blank line, and also by a
   generated heading unless it is the first line. Anything else is kept whole. After a
   rename, a summary without lists or details is therefore kept below **Details:** too.
4. **U1.** `WriteValue` no longer trims the joined list. The test checks the serialized file.
5. **E3.** `ValidateSpecials` rejects `DefaultMeleeSpecials` without `DefaultSpecials`.

The two illustrative source names of D1 were also replaced with neutral examples.

### Comparison evidence

- **E1–E9, T1–T4, Q1.** Repeated the plan's string comparison across
  121 template JSON files. Both `5da0e63` and `2f95f6d` contain 903
  distinct normalized long values each. Neither set intersects the current
  templates. The initial `5f50c38` enum and MBCH outputs also gave zero.
  Checked shorter labels by token and compared five-word runs after
  lowercasing and splitting on punctuation. Shared runs include weapon and
  class names, a directional dash and the dispenser instruction above.
  The dash help adds resource and movement restrictions. The repeated
  grenade counts follow the ranks. The earlier example “Two grenades.”
  is not an exact string match in either vendor snapshot.
- **E2–E9.** The M, J and S tables explain the common IDs, aliases and
  game-specific lists. The normal and melee defaults and binding exceptions
  have separate evidence in O1–O3. The two medic IDs and four unrecognized
  attribute IDs appear in the local `2f95f6d` revision and are absent from
  the original vendor snapshot. Their retention as incomplete options serves
  compatibility. The profile split and team help follow the game scopes.
- **T1–T3.** The vendor ClassInfo schema uses 28 section markers. The
  current format has 17 sections, separating flags, powers and attributes
  and grouping regeneration with stats. Numbered fields, override keys and
  sound labels reflect the parser families documented above. The 90 vendor
  defaults did not become static field defaults. No additional suspect
  passage was identified in the two blocks or the section fragments.
- **S1–S3, U1.** Compared the attributed C# at `1ae4c03` with upstream
  `go_module` at `017f108a553fec8131f12217170949896f286e37` (the last
  available revision before that commit) and checked the two Go services
  at `ea9787a`. The exact checkout used by the original author is unknown.
  The 15 JSON inputs at the latter revision equal the parsed `5da0e63` inputs.
  - `mbch_pointbuy.go` takes the most expensive page. JediEdit combines
    pages unless restricted, resolves compact skills and optimizes over
    exclusive groups. CSV costs and slot limits follow the file format.
    The local heuristic and profile weights have separate history.
  - `desc_generator.go` builds colored sections including saber styles
    and filters lore by line content. JediEdit uses a stats line, enum
    lookups, bullets and a Details boundary. The shared list topics follow
    the class fields. The new recognition rule causes finding 3.
  - `attribute_grid.go` parses into a map and sorts output. The ReactiveUI
    rows preserve repeated names and omitted levels in file order. The
    common toggle and rank controls do not explain the spacing failure.
- **Q1, D1, D2.** Reviewed the synthetic service expectations and changed
  fingerprints against the enum changes, including the two new lists.
  O7 covers the fixture extremes. The tracked name search leaves two
  illustrative paths in D1, historical changelog entries, audit references,
  and the active project and notice references. No generator dependency
  surfaced. The D1 edits and D2 release checks remain open.

### Isolated verification

Exported the index with `git checkout-index` into an empty directory without
game files, Git history or a sibling vendor tree. `./tools/build.ps1` succeeded
with NU1900 (NuGet audit endpoint unavailable) and CS8602 in
`MbchContractTests.cs` line 237. `./tools/test.ps1 -Full` passed 1,630,
failed 0 and skipped all 8 corpus tests. Two additional temporary xUnit
probes in that export reproduced findings 3 and 4 after the full run.
No release packages were produced or approved.

## Second review

Codex compared staged tree `f399047805868be84a94066bff8071256e54edea` with
`ae168009` on the same `40fc245` base. The 20 changed files include the
first review notes. The earlier service comparison still applies to the
unchanged budget, profile and grid logic. **The provenance comparison
passes. Overall sign-off remains open for the behavior findings below.**

- **T4 and E1.** All 64 labels agree with E7 by weapon ID. Exactly 28
  changed. Removing the label property leaves all 72 fields identical to
  the first review. The saber labels now describe the combo tokens. The
  dispenser help uses the documented rate and cap from correction 2.
  Across 121 template JSON files, neither historical set of 903 long
  values has a match. The five-word dispenser overlap is gone. The five
  remaining shared runs concern the dash, two weapon names and Super
  Battle Droids, as covered by the first comparison.
- **E3 and D1.** The composer now rejects melee-only defaults. The
  independent length test supplies normal defaults so it still exercises
  the limit. Both illustrative paths are gone. Tracked name matches are
  confined to the changelog, audit documents and active notice and copy
  rule. The Unreleased notice status needs updating when D2 lands.
- **S3 and U1.** The original handwritten example now survives and the
  outer-space test verifies the serialized edit. Two other cases remain.

### Behavior findings

1. **High — regeneration can still discard handwritten content.** For
   class `Scout`, use `Guard the door.\n50 health, 0 armor\n\nWeapons:\nBring a rifle.`
   as the description. Only `Bring a rifle.` survives under Details. In
   `Services/DescriptionGenerator.cs` lines 151–171, a familiar heading
   suffices even without a generated bullet list. Line 114 then discards
   the preceding instruction as a former class name. A second input,
   `50 health, 0 armor\n\nWait for backup.`, loses the first line because
   index zero bypasses the heading check. Both are outside the generator's
   output format. Preserve ambiguous paragraphs when the surrounding
   structure does not match, including after a rename. Cover both inputs
   and repeated generation. The guide and changelog promise preservation.
2. **Medium — bare attributes show the wrong rank.** The shared default
   in `ViewModels/Form/Fields/LevelsFieldViewModel.cs` lines 105–114
   displays `MB_ATT_PISTOL` as 1. The [parser notes](../mbch-behavior.md#r227-class-parser)
   specify 3, consistent with `ResourceRegeneration.ParseRanks`. The
   level box is bound directly to that value. A new attribute enabled at
   the displayed 1 also emits a bare token. Use a field-specific omitted
   rank, retain 1 for Force powers and preserve bare tokens until edited.
   Verify that choosing rank 1 for a bare attribute writes an explicit suffix.

### Second verification

In a fresh index export without game files, the build succeeded with CS8602
at `MbchContractTests.cs` line 237. The full suite passed 1,639, failed 0
and skipped 8 corpus tests. Five extra temporary xUnit cases ran separately.
The original handwritten case and bare `FP_HEAL` passed. The two description
examples and bare attribute above failed. No release artifacts were built
or inspected. The reviewed identifier is a tree, not a release commit.

### Second corrections

Made on 2026-12-27 in the working tree, on top of the tree of the second
review. See the [third review](#third-review).

1. **S3.** A heading counts as generated only with a bullet in its paragraph.
   A health line on the first line needs a generated section below it, unless
   it is the whole text. Both inputs are kept whole, also when generation
   runs again and after a rename. Handwritten text in exactly the generated
   format, bullets included, still cannot be told apart after a rename.
2. **U1.** `OmittedLevel` in the field template holds the level of a bare
   token. It is 3 for `.mbch` attributes and 1 elsewhere. Bare tokens stay
   bare until edited, and choosing rank 1 writes `,1`.

## Third review

**Replacement review passed.** Codex signs off on the source replacements in
staged tree `b3a982065feee74a80c21a9306f60255b6e1960c` over `40fc245`.
This is commit `f5a8ef88d227127d89e7c2efffcb385013234a36`. The release commit, notice
changes and package inspection are separate D2 work.

Compared all 13 changed files against `f3990478`. The previous provenance
review stands. Neither set of 903 normalized long strings from `5da0e63`
and `2f95f6d` intersects the 121 current JSON templates. The tracked name
search still finds only the changelog, audit documents, project and notices.

- **S3 closed.** Both handwritten inputs from the second review survive
  generation, regeneration and a rename. A heading without a bullet in
  its paragraph no longer identifies a generated list. The recognition
  rule remains heuristic. Handwritten text that follows the same stats
  and list structure can still be treated as generated. Text after the
  generated Details marker is preserved.
- **U1 closed.** The only change to the MBCH format is `OmittedLevel` 3
  on attributes. Bare Force powers still show 1. Tests cover browsing
  without a write, setting an explicit rank 1, and adding a new attribute
  with either the implicit rank or an explicit suffix.

In a fresh index export without game files, `./tools/build.ps1` succeeded
with the existing CS8602 warning at `MbchContractTests.cs` line 237.
`./tools/test.ps1 -Full` passed 1,648, failed 0 and skipped 8 corpus tests.
All five temporary probes from the second review passed unchanged in a
separate run. This export still includes the license and copy rule.

## Phase 6 release verification

**First independent source release** — local annotated tag `source-2026-12-27`,
commit `6b5ca03d1078639d184a2599162a9293fe814c6f`. Its parent
`f5a8ef88d227127d89e7c2efffcb385013234a36` is the exact [reviewed tree](#third-review).
The release removes the old license, copy item and notice references.
The GPL and unrelated notices remain. This record follows the tag so it can
identify the actual commit and hashes. Use the tagged archives for source
distribution. Full Git history still includes the historical imports.

### Clean build and data

On Windows with .NET SDK 10.0.405, a depth-one checkout of the release
commit had no game files, earlier commits or sibling vendor checkout.
`./tools/build.ps1` succeeded with the existing CS8602 at
`MbchContractTests.cs` line 237. `./tools/test.ps1 -Full` passed 1,648,
failed 0 and skipped the 8 corpus cases. The checkout stayed clean.

The JSON files are maintained directly. There is no vendor regeneration
step. The suite recomputed the resolved fingerprints and the following
commands composed the attribute entry and its form field from the checkout.

```powershell
./tools/inspect-enum.ps1 attributes -Search MB_ATT_PISTOL -Limit 1
./tools/inspect-template.ps1 mbch -Field attributes -Limit 1
```

### Source archives

Both archives contain exactly the 524 tracked files. Every extracted file
matched its Git blob. Repeating `git -c core.autocrlf=false archive` with
`--prefix=JediEdit/` and the tag instead of the commit reproduced both hashes.

| Format | Bytes | SHA-256 |
| --- | ---: | --- |
| zip | 1,275,109 | `52beb01f40a460b3e53a436db92c7cd52fde47fcc43589568a1b35df866eee61` |
| tar.gz | 1,007,280 | `23d53f573abe4c34837e5c1ab4824e8ad871cc334faf2bce0c534ab918ea9894` |

The only source name matches were historical entries in `CHANGELOG.md`,
audit links in `docs/mbch-behavior.md`, this ledger and the removal plan.

### Publish inventory

Built from the extracted ZIP with `dotnet publish JediEdit.csproj -c Release
-r <rid> --self-contained false -o <empty-directory> -p:NuGetAudit=false`
for each row. Windows is the tested platform. Linux and macOS are additional
packaging checks. These are local verification outputs. No binaries were
distributed or run on the other platforms. The separate binary redistribution
checklist in `THIRD-PARTY-NOTICES.md` still applies.

| Target | Files | Bytes | SHA-256 of file manifest |
| --- | ---: | ---: | --- |
| `win-x64` | 168 | 35,472,388 | `0054a87d9aa123de58db0441f15bdabe7f731ddd1a0ccc7133750a0ec69721a8` |
| `win-arm64` | 168 | 34,092,570 | `65b1812d14f83ffcad54d40b5493102931cd22ab4915f831f06422e63d26ac05` |
| `win-x86` | 168 | 33,039,884 | `aea0d5b6498ee5e22ae20ec12e2e054f7151fcbbce97b9b02c3876a00ce919f8` |
| `linux-x64` | 167 | 30,526,503 | `c31494c0fd6ada4c591f7d74d333a489fd3695fea84c08f3f459b8f888143a63` |
| `linux-arm64` | 167 | 30,052,939 | `a5b00213141d25e79676ffdfaaace80b37f95a5aa8eed9b07bb3049dc14911d7` |
| `osx-x64` | 168 | 36,232,131 | `d961eeec0583a95abda820f24221fa2271bf9ac65e04b0d2dfda98cb0c8d2250` |
| `osx-arm64` | 168 | 36,268,827 | `3c1c885645064f444eb3a7e300c473f7d0878cc99243eb62f7f01902ed5e5aa4` |

Each manifest lists lowercase SHA-256, two spaces and the relative path
with forward slashes, sorted by path and encoded as UTF-8 with LF endings.
All seven outputs contained the correct runtime target, app host, managed
assembly, native libraries, GPL, notices and 121 byte-identical JSON files.
Scanned paths and file contents including binaries for the historical names
and schema paths in the baseline search, using ASCII and UTF-16LE. No publish
match was found. Neither source nor publish artifacts contained a historical
vendor blob, stale license copy, game archive or game class file. Pre-existing
ignored build folders can retain older copies and were excluded.

## Review ledger

Each ID is a review unit. **Replace** means reauthor using independent
evidence. **Unresolved** means investigate before retaining or discarding.
Passing tests establish behavior only. The phase 6 comparison above covers
the staged replacements. A reviewer entry records comparison, not release
approval. The replacement commit is the reviewed tree recorded above.

Paths below are relative to `Templates/` for JSON, `Services/` for services
and `JediEdit.Tests/` for tests. Test names omit the `Tests` suffix.

| ID and scope | Origin | Independent evidence to check | Decision | Tests or check | Replacement commit | Reviewer |
| --- | --- | --- | --- | --- | --- | --- |
| E1 · `enums/attributes.json` and all 12 `enum-values/attributes/*.json` | Schema and data merge, split in `076f983` | M attribute table, R22.0 to R22.7 notes. Text kept from `076f983` follows the MB2 game code | Replaced, verified | EnumTemplate, ResolvedEnum, FlagsAndLevelsField, Glossary | `f5a8ef8` | Codex |
| E2 · `enums/classes.json` names, labels and descriptions | Schema and data merge in initial import | M class table and class data, R22.0, R22.3 and R22.5 notes | Replaced | EnumTemplate, ResolvedEnum, GridRow | `f5a8ef8` | Codex |
| E3 · Class defaults and attribute bindings in E1/E2 | Later additions including `4a891d2` and `d3dd14d` | M server class data, R22.5 notes. Both special groups, all 18 attribute bindings and the resource order were read from the M server, see O1 to O3 | Replaced, verified | ClassSpecialBinding, ResourceRegeneration, EnumTemplate | `f5a8ef8` | Codex |
| E4 · `enums/class_flags.json` and `enum-values/class_flags/incomplete.json` | Original import, reworked in `756f0e1` | M and J flag tables. `CFL_SPEED_75` only from shipped `.scl` files. Descriptions kept from `756f0e1`, labels rewritten | Replaced | SclTeamEditor, ResolvedEnum | `f5a8ef8` | Codex |
| E5 · `enums/force_powers.json` and `force_powers_mb2.json` | Original schema, profile split in `88007d2`, help from E1 | M and J power tables, descriptions through E1 and the OpenJK multiplayer code | Replaced | EnumTemplate, ResolvedEnum | `f5a8ef8` | Codex |
| E6 · `enums/force_powers_swgl.json` and `enum-values/force_powers_team.json` | Shared team help in `88007d2` links JA and SWGL | S power declarations, J power table. Descriptions kept from `88007d2`, labels rewritten | Replaced | EnumTemplate, ResolvedEnum, Glossary | `f5a8ef8` | Codex |
| E7 · `enums/weapons.json` | Original schema and weapon data | M weapon table, R22.0 to R22.7 notes | Replaced | EnumTemplate, ResolvedEnum, NpcEditor | `f5a8ef8` | Codex |
| E8 · `enums/weapons_openjk.json` | Separate JA/SWGL provider of E7's logical ID | J weapon table, S declarations and `WPTable`. List unchanged | Independently verified | NpcEditor, ResolvedEnum | `f5a8ef8` | Codex |
| E9 · `enums/holdables.json`, `powerups.json`, `saber_styles.json` | Imported schemas, additional saber style data | M and J holdable, powerup and style tables | Replaced | EnumTemplate, ResolvedEnum, SclTeamEditor | `f5a8ef8` | Codex |
| T1 · `formats/mbch.json` | Generated from schema v2.0.0, later extended | M class parser and tables, R22.0 and R22.7 notes | Replaced | MbchTemplate, ShippedKeys, MbchFormIntegration | `f5a8ef8` | Codex |
| T2 · `sections/mbch/{animations,appearance,custombuild,saber,stats}.json` | Extracted in `27c7e4d` | M class parser, R22.0 to R22.7 notes. Now 9 fragments, with rankvalues, specials, limits and jetpack split off | Replaced | MbchTemplate, MbchValidator | `f5a8ef8` | Codex |
| T3 · `blocks/mbch/{weaponinfo,forceinfo}.json` | Extracted in `27c7e4d`, both contain text matches | M weapon and Force block parsers, R22.0 notes on block sizes | Replaced | MbchTemplate, EffectiveValue | `f5a8ef8` | Codex |
| T4 · `sections/mbch/weaponflags.json` | Later extraction/addition in `32dfb9a`, old generator also emitted flag fields | M supports the 72 keys and 64 weapon slots. Labels now come from E7, see correction 1 | Replaced, verified | MbchValidator, ShippedKeys | `f5a8ef8` | Codex |
| S1 · `PowerEstimate.ComputeBudget`, rank costs and associated helpers | Attributed point-buy port in `1ae4c03` | M point-buy parser and R22.7 notes, hand-calculated cases | Replaced | PowerEstimate, PowerProfile, GridRow | `f5a8ef8` | Codex |
| S2 · `PowerEstimate.ComputeHeuristicScore`, shared parsing and `PowerProfile` | Heuristic separately credited as local, shared assumptions with S1 | No outside source. Weights, caps and expected scores are JediEdit's own. Parsing helpers rewritten, `PowerProfile` kept | Independently verified | PowerEstimate, PowerProfile | `f5a8ef8` | Codex |
| S3 · `DescriptionGenerator.cs`, including lore extraction | Attributed Go adaptation in `1ae4c03` | Headings and bullets seen in A, format and lore rules designed for JediEdit | Replaced, verified in third review | DescriptionGenerator, EffectiveValue | `f5a8ef8` | Codex |
| U1 · `ViewModels/Form/Fields/LevelsFieldViewModel.cs` and `Views/EntryFormPane.axaml` | Grid inspiration credited in `1ae4c03`, file split in `796f77a` | Compared with attribute_grid.go. Ordered rows and unchanged XAML use JediEdit bindings | Replaced, verified in third review | FlagsAndLevelsField, UnsavedChangesBehavior | `f5a8ef8` | Codex |
| Q1 · Fixtures, assertions and hashes listed below | Generated data expectations and later hand edits | Enum, template, description and budget expectations are now synthetic or taken from M. The other fixtures hold game tokens or synthetic text, see O7 | Independently verified | Full suite | `f5a8ef8` | Codex |
| D1 · `TemplateServiceTests.cs` and `Templates/enums/README.md` illustrative source names | Literal upstream schema paths | Synthetic example sufficient | Replaced, verified | TemplateService, documentation review | `f5a8ef8` | Codex |
| D2 · Packaging and notices | License moved in `dced439`, copied by `JediEdit.csproj` | See the phase 6 release inventory | Removed and verified | Two source archives and seven publish targets | `6b5ca03` | Codex |

## How the material reached the current tree

1. `5f50c38` introduced eight enum files and a 470-field MBCH template.
   `18eabe4` added the generators under `JediEdit.Tests/EnumVendoring/`.
   `5da0e63` put the inputs inside the repository. Its subject refers to
   removing an external dependency, but this commit actually added the
   vendor snapshot.
2. `EnumVendor.cs` read schema entries, collapsed per-level IDs, generated
   labels, merged descriptions and rank metadata, filtered sentinels and
   added release tokens. Trace both spelling and grouping. For example,
   the generator maps `MB_ATT_PISTOL3` to `MB_ATT_PISTOL`, and `5a8f22e`
   changed `MB_ATT_MANDOPISTOL` to `MB_ATT_MANDO_PISTOL`. The first
   attribute list included `EAS_*` entries. Check their later use in
   `class_specials` separately from inventory tokens.
3. `MbchTemplateGenerator.cs` transformed schema properties and help,
   applied type, label, quoting and enum overrides, grouped fields and
   expanded indexed families. It also supplied extra fields and a trailing
   description. `2f95f6d` updated both inputs and generators. For example,
   `FP_ALL` moved out of the general power list into field-specific handling.
   At `dced439` the template had 678 top-level fields. That commit removed
   vendor data and generators, leaving the outputs and moving the license.
4. The initial vendor schema contains 90 JSON keys named `default`.
   Neither the first generated template nor the one at generator removal
   contains a `Default` key. No current resolved static MBCH field has a
   non-null `Default`. Review implicit behavior separately. Omitted levels
   display as 1, the level fields have caps of 3 and 5, and the budget
   profile defaults to 15 slots per archetype and at most 3 archetypes.
   In E3, 13 classes have nonempty special lists, 13 explicitly empty
   lists and 2 unspecified lists. 27 have a default resource. Empty and
   unspecified have different meanings in `ClassSpecialBindings`.

## Resolved behavior and consumers

Measured through the built JediEdit services against the checkout's
`Templates` directory. `TemplateComposer` expands `SectionPart` and
`FieldsRef` before field traversal. Of 16 loaded templates, four use
the eight affected IDs directly. Counts below include nested fields.

| Format | Static fields | Affected enum references |
| --- | ---: | --- |
| mbch | 839 | attributes 46, saber_styles 21, weapons 3, force_powers 2, classes, class_flags, holdables and powerups 1 each |
| npc | 176 | weapons 1 |
| sab | 179 | force_powers 1 |
| scl | 22 | class_flags, force_powers, holdables, powerups, saber_styles and weapons 1 each |

At the baseline, MBCH had 736 top-level fields plus 87 WeaponInfo and 16 ForceInfo children.
443 fields had descriptions and 203 referenced any enum. There were 14
sections, 9 grid columns, one computed power estimate and one dynamic
weapon/ability flag rule. Check the dynamic rule separately from static keys.

`EnumComposer` expands `ValuesRef`, label rules, compact levels and
`DescribedBy` before profile filtering. 26 MB2 power entries obtain help
through `DescribedBy`. The unscoped attribute list has 195 entries with
levels, 16 with explicit rank limits, 18 special bindings and 36 incomplete
entries. A change in one fragment can affect help across multiple lists.

| Logical ID | Unscoped | JA | SWGL | MB2 |
| --- | ---: | ---: | ---: | ---: |
| attributes | 303 | 303 | 303 | 303 |
| classes | 28 | 28 | 28 | 28 |
| class_flags | 30 | 9 | 9 | 24 |
| force_powers | 31 | 18 | 24 | 27 |
| weapons | 96 | 31 | 49 | 69 |
| saber_styles | 8 | 8 | 8 | 8 |
| holdables | 18 | 18 | 18 | 18 |
| powerups | 22 | 22 | 22 | 22 |

These are lookup counts, not evidence that every game accepts every token.
To repeat, construct `EnumDataService` over `Templates/enums` and
`TemplateService` over `Templates/formats` with that service, as in
`tools/Inspector/Program.cs`. Recursively flatten each template's `Fields`,
group by `EnumRef` and check `DynamicFields` separately. Count
`GetEnum(id).Values` on the original service and each `ForGame` service.

- `GlossaryViewModel` indexes enum references. The form's enum and levels
  editors use display labels, documentation and incomplete markers.
  `MbchValidator` checks tokens and bounds in top-level and nested fields.
- `GridValueResolver` resolves enum labels and calls both power calculations.
  `PowerSettingsViewModel` also calls both. `EntryFormViewModel` invokes
  description generation, which uses enum display names. Class metadata
  also feeds `ClassSpecialBindings` and `ResourceRegeneration`.
- Q1 covers `EnumTemplateTests` wording, label, rank and shared-help
  assertions, `ResolvedEnumTests` and `EnumFingerprints.txt` (43 IDs across
  four scopes), and the serialized template hash in `MbchTemplateTests`.
  Review `Fixtures/ShippedKeys.txt`, `Support/SampleClasses.cs`, budget
  examples and lore/layout expectations in the service tests. Hash changes
  require semantic review. Keep these baselines out of new specifications.
- Review user-facing descriptions in `docs/user-guide.md` and the service
  summary in `docs/architecture.md` when behavior changes. Preserve the
  historical import entries in `CHANGELOG.md`. D2 covers
  `LICENSE-mbii-foundry.txt`, the project copy rule and both references in
  `THIRD-PARTY-NOTICES.md`.

## Search coverage and limits

At the baseline, `git grep -ilE 'foundry|desc_generator\.go|mbch_pointbuy.go|mbch_schema|schemas/enums|EnumVendor'`
returned 17 tracked files. The [plan's per-file comparison](../archive/mbii-foundry-removal-plan.md#evidence-from-the-current-tree)
was repeated against both `5da0e63` and `dced439^`. Each yielded 903
distinct normalized vendor strings of at least 45 characters and the same
47 file/string matches in 13 JSON files. No such strings occurred verbatim
after normalization in tracked C#, AXAML, Markdown or TXT files. This
comparison misses shorter strings, translations and structural reuse.
The upstream Go implementations were not in those vendor snapshots.
The port and adaptation findings rely on the C# attribution comments.
