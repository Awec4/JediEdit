# MBCH replacement behavior

This is the phase 2 authoring brief. Use the observations below and independently
verified additions when rebuilding the data and services. The examples specify
editor results without prescribing a JSON layout, UI wording or implementation.
The [executable cases](../JediEdit.Tests/MbchContractTests.cs) use synthetic
input and run with `./tools/test.ps1 MbchContractTests`. They require no game
installation, archives or network access.

## Evidence and limits

| ID | Version or sample | What was observed |
| --- | --- | --- |
| M | MB2 R22.7.00, three shipped DLLs | Each identifies the same release. Static checks below use complete printable strings. A key or token in a binary supports its spelling. It does not establish runtime acceptance, limits or precedence. |
| R2 | [MB2 R22.2.00 release notes](https://community.moviebattles.org/threads/moviebattles-ii-r22-2-00-released.20108/) | The FA changes identify `MB_ATT_SLAVE` for NPC control. M corroborates its spelling. |
| R7 | [MB2 R22.7.00 release notes](https://community.moviebattles.org/threads/moviebattles-ii-r22-7-00-released.20207/) | The FA changes describe compact purchase entries, prepaid ranks, mutually exclusive groups and examples involving `FP_SUMMON`, `WP_MIRV` and `MB_ATT_IMPACT_NADE`. |
| A | 774 local MB2 character definitions, release unknown | Field and token pairings, numbered overrides, list delimiters and trailing player text. Observed counts below are files unless described as occurrences. |
| B | 3,271 local class definitions from text assets, mixed versions | 93 files contain a slot zero key in compact form by name, 82 have a four-part purchase record, 58 have a negative-one marker in a compact cost position and 7 have an exclusion key. These are separate searches and can overlap. |
| J | JA base multiplayer DLL, exact build identified by digest below | Contains `WP_BLASTER`, `FP_PUSH`, `weapon`, `weapons`, `forcepowers` and `forceRestrict`. Neither `WP_CLONERIFLE` nor `FP_DESTRUCTION` occurs. No independent patch version was available. |
| S | SWGL single-player source, individual Git blobs below | Observed weapon and power identifiers independently of JA. No SWGL runtime test was performed. |
| E | JediEdit `40fc245`, synthetic cases | Editor compatibility and preservation requirements. Arithmetic examples are hand calculated. These checks do not assert that the engine computes the same estimate. |

### Reproducing the observations

For M, read the three archive members without loading or executing them. Match
maximal ASCII runs in the range 32 through 126 of length at least three.
Compare enum spellings case sensitively. Check keys without regard to case,
including numeric format placeholders. A substring inside another token
is insufficient. For J, check the separate base game binary.

| Sample | SHA-256 |
| --- | --- |
| M server, `jampgamex86.dll` | `37598e6a76145ff4693f1a2c6395b3082ecd3e7600b0c7863202e9a7b061a2ab` |
| M client, `cgamex86.dll` | `2ccbc74a4fe6dbac43fca14283827b688b3ce5010ee641d2e85e5d510a343ef6` |
| M interface, `uix86.dll` | `afa1e7bbca69c7b89fcac28ef82b6635253ef2523f19e2ab9bdd4cd121cfcc71` |
| J server, `jampgamex86.dll` | `90e59e3258d3980efbfa8379ba535d600759560f9a834c73c3ab11834e38fc22` |
| A | `4a924e4b9105f3920e53a5422d8d87a434d69aa121525a4e4959839ec42796cf` |
| B | `c13af41c2ad2671cd507b30fba2d8f7e5cfab01f6de24b4946d46cafa2acb74c` |

For A and B, sort the raw MBCH file contents lexicographically by byte,
concatenate their binary SHA-256 digests in that order and hash the result.
Keep duplicates. Count lines beginning with optional indentation and the
field name, then check whole tokens on that line case insensitively.
These counts describe text usage, including potentially inactive content.

For S, the [weapon declarations](https://github.com/BE-Arbiter/OpenJK-SWGL/blob/swgl-master/code/game/weapons.h#L173)
at blob `9e7ff828d146b56ace4519fa528683709c03df4d` identify `WP_CLONERIFLE`.
The [NPC implementation](https://github.com/BE-Arbiter/OpenJK-SWGL/blob/swgl-master/code/game/NPC_stats.cpp#L112)
at blob `c3cccf36f9ba2de6c4b4e80b1522283063b98106` references
`FP_DESTRUCTION` and the rifle. The [power declarations](https://github.com/BE-Arbiter/OpenJK-SWGL/blob/swgl-master/code/qcommon/q_shared.h#L782)
at blob `32bf1ba89e0d105ea95a33d7ad581f7ae38d5090` corroborate the power.
Branch links may move. Compare blob IDs before repeating this check.

## Authoring requirements

### Game lists and loadouts

Resolve each field through its game profile. Keep file tokens distinct
from display labels. Write labels independently and omit unverified help.
Use the same resolved item for the form, validation and glossary. Do not
promote a profile-specific observation to a universal rule.

The following are isolated input lines for `Loadout`. Each must resolve
to a selectable option and pass single-field validation. All eight tokens
occur in every M binary and in the corresponding field in A.

| Synthetic line | Files in A | Lookup |
| --- | ---: | --- |
| `MBClass MB_CLASS_SOLDIER` | 44 | classes |
| `classflags CFL_STATVIEWER` | 34 | class_flags |
| `weapons WP_BLASTER` | 106 | weapons |
| `forcepowers FP_PUSH,2` | 226 with this power at an explicit level | force_powers |
| `attributes MB_ATT_PISTOL,1` | 200 with this attribute | attributes |
| `holdables HI_SEEKER` | 21 | holdables |
| `powerups PW_CLOAKED` | 2 | powerups |
| `saberstyle SS_FAST` | 103 | saber_styles |

- **GameLists** (J, S, M, R7, E). Resolve an NPC weapon and a saber
  restriction through their respective lists. Try `WP_BLASTER` and
  `FP_PUSH` in JA, `WP_CLONERIFLE` and `FP_DESTRUCTION` in SWGL, and
  `WP_MIRV` and `FP_SUMMON` in MB2. Keep the two SWGL examples out of
  stock JA suggestions. A JA siege class should also resolve its weapons
  and powers through those lists. Unknown authored tokens must survive.
- **R227Loadout and ReleaseAttribute** (M, R2). Look up the weapon and
  attribute independently for both `CR1_BLAST` and `ADHESIVE_NADE` using
  prefixes `WP_` and `MB_ATT_`. Include `MB_ATT_SLAVE` among MB2 attributes.
  Do not infer a general token conversion rule or a rank cap.
- **ClassMetadata** (E). Use invented classes to test the distinction
  between missing and empty defaults. An unresearched class with no
  resource or slot data gets no rate estimate or unsupported binding
  warning. An explicitly empty special list warrants a warning for an
  ability requiring a slot. A diver with fins and a swim slot needs no
  warning. Replacing that slot with flight removes the binding. A fuel
  override takes precedence over the diver's air default. M confirms
  `special1` through `special4` and `resource`, not the default assignments.

### Form and file behavior

- **ReleaseFields** (M, R7, B). Read `c_att_3 "MB_ATT_IMPACT_NADE|Arc|-1,6|^2Slow fuse"`
  as one authored value. Preserve the token, player-facing name, cost list
  and colored text. Keep `c_att_exclusive "3,5|7,8"` as two separate groups.
  Recognize `WP_BLASTERFlags HELD_PULSE` as weapon flags. M contains that
  key and A has ten files using the key. Browsing must leave the file clean.
- **OverrideEdit** (M, A). The server and client contain numbered weapon
  and Force block patterns. A has 403 occurrences of `WeaponInfo0`, 249
  of `WeaponInfo1` and 117 of `ForceInfo0`. Create all three beside
  `ClassInfo`. Change the second weapon target from saber to melee.
  The first block, the Force target, the base weapon and an unknown sibling
  must remain untouched.
- **EditingHealth and LevelEdit** (A, E). A includes 182 files with
  `maxhealth 100` and 183 with pipe-separated class flags. Open a class
  with accented text, lowercase spaced lists, mixed known and unknown
  entries and an omitted rank. Browse tabs and commit without edits.
  Require exact bytes for UTF-8 with BOM and CRLF and Windows-1252 with LF.
  Change health from 100 to 127 in the form and to 93 in raw text. Only
  the number changes and the grid and opposite editor must follow. In a
  separate edit, raise the last rank in `MB_ATT_PISTOL|LOCAL,2|MB_ATT_IMPACT_NADE,1`
  to 2 without adding a suffix to the first entry or losing the middle one.

### Estimation and player text

- **Budget** (E, R7, M). Show the price of the most expensive selection the
  class allows. With 8 points and two slots per
  archetype, slot 0 costs `-1,0,6`. Its prepaid and free ranks add nothing.
  Slot 1 has a cost but no skill. One archetype therefore uses one slot
  and leaves 2 points. A second archetype brings slot 3 with costs
  `2,invalid,3` into scope. The two numeric costs add 5, giving 11 spent
  and a deficit of 3. Slot 4 remains outside the configured range.
  Neither estimate may mutate input. R7 supports prepaid ranks. The
  malformed-cost policy and slot boundaries are editor decisions.
- **Heuristic** (E). With only the attribute component enabled, set weight
  3, default rank 2 and cap 3. `FINS|SONAR,4` contributes 15. The score
  must not consume any of an 11-point purchase allowance.
- **EmptyDescription and ExplicitGeneration** (A, E). A contains 774
  quoted descriptions and 43 with a details marker in the quoted text.
  Opening or calculating a preview must not write a summary. For an empty
  description, include the class name without inventing lore. On explicit
  regeneration keep the two user lines beginning with `^3Wait for dusk.`
  after a standalone `Details:` marker, including the color code. A second
  request must leave exactly one copy and produce the same file. The
  layout and wording of generated content are free to change. A health line
  marks generated text only below the current class name, in front of a
  generated section, or when it is the whole text. A heading counts as a
  generated section only with a bullet in its paragraph, apart from `Details:`.
  Otherwise the whole text is the author's.

### R22.7 class parser

Read from all three DLLs of M. The template and the services follow these rules.

- **Limits.** A file must stay below 16384 bytes, the `ClassInfo` text below
  8192 and a single value below 2048.
- **Numbers.** Whole numbers and decimals are read up to the first character
  that does not fit. Multipliers default to 1. Rank lists hold three values
  separated by commas, and missing ones take the matching base value.
- **Appearances.** Numbered fields run from 1 to 20.
- **Blade color.** A value with a point is a hue from 0 to 1. Otherwise it
  is the index of a fixed color.
- **Skill slots.** Slots run from 0 to 44, 15 per specialization. In each
  slot `c_att_N` wins over the four separate keys, and both forms can be mixed
  across slots. A `c_att_N` line without a title or costs stops loading with
  an error, and so does `c_att_skill_N` without costs.
- **Costs.** At most three are read, and reading stops at the first one that
  is not a number. -1 is a rank the class already owns.
- **Exclusive groups.** `|` separates up to eight groups, commas up to eight
  slots within a group.
- **Defaults of the melee specials.** The class data has separate defaults
  for `special1` to `special4` and `meleeSpecial1` to `meleeSpecial4`. The
  second group applies while melee is selected. Bounty Hunter, Wookiee,
  Sith, Jedi and ARC Trooper have melee defaults, all other classes none.
- **Attribute ranks.** A missing rank counts as 3. The parser clamps ranks to
  0 through 255, and each ability decides what higher ranks do.
- **Team files.** `Classes` holds up to six entries, and each
  `SubclassesForClassN` block runs from `Subclass1` to `Subclass41`.

### R22.7 effects of single fields

Read from the server, client and menu DLLs of M by tracing where each stored
value is used. None of it was watched in a running game.

- **Resources.** Attributes set the resource in the order Fuel, Energy,
  Stability, Stamina, Rage, Battery. Later ones win. `resource` then replaces
  the type but keeps the rank.
- **Freeze.** `held_freeze_stacks` is the time in milliseconds that a hit adds
  to the target's freeze. It comes from the attacker's class. The total stops
  at 15000.
- **Force points per blocked shot.** The loss lies between a low value, used
  from 600 units, and a high one, used up to 200 units. Holding block picks a
  lower pair. `FPMult` scales both and hides the other multipliers. It is
  applied a second time to charged shots. Otherwise the `FPBlock*` or
  `FPNoBlock*` pair applies, then `FPChargeMult` on charged shots.
- **Tracers.** 0 or less draws none, 10 or more always one. From 1 to 9 a
  random number from 0 to 10 has to reach the value.
- **Respawns.** `respawnWait` needs Full Authentic or Legends, extra lives and
  the old respawn mode. `respawnCustomTime` needs the new respawn mode and
  capture or similar objectives, and scales with the number of players.
- **Dispensers.** The health, armor, Force and block point dispensers add twice
  the rank every 250 ms. Block points stop at 100, the others at their maximum.
- **Stored but unused.** No use was found for `FPmultiplier`,
  `CorrectedWorldModel`, `disruptorBeam1` and `disruptorBeam2`.

The budget differs from the game on purpose: it still counts numbers after a
malformed cost, so the estimate is not too low.

## Decisions still requiring evidence

The removal plan tracks these as
[open points](mbii-foundry-removal-plan.md#open-points-after-phase-5).
Preserve existing support while investigating these cases. The
[review ledger](mbii-foundry-inventory.md) tracks scope and outstanding
provenance. The synthetic cases above are minimum coverage, not a complete
game schema.

- No game limit is open. Aliases, name tables, default resources and special
  slots came from M in phase 3
  ([results](mbii-foundry-inventory.md#phase-3-enum-rebuild)). Resource rates,
  rank limits and index bounds were checked against M afterwards, and the JA
  and SWGL lists against J and the SWGL source
  ([results](mbii-foundry-inventory.md#open-points-o1-to-o8)). A test in a
  running game would still add confidence, above all for the respawn fields.
- Settled in phase 5: compact and mixed skill slots, exclusive groups and
  repeated keys in the budget, and unmarked text such as `Meet at dawn.` in
  descriptions. `PowerEstimateTests` and `DescriptionGeneratorTests` hold
  the cases.
