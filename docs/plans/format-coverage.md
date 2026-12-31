# Format coverage

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

SWGL weapon inheritance and damage estimates are available. The [weapon template](../../Templates/formats/wpn.json)
already declares `attackDefinition` blocks. The [weapons.dat template](../../Templates/formats/weapons.json)
is separate. The existing `.wpn` and `.itm` forms remain supported.

[Weapon reference tests](../../JediEdit.Tests/WeaponReferenceTests.cs) cover
`baseweapon` suggestions and unavailable weapons. FMT-01 uses the existing
[resolver](../../Services/AssetReferences.cs) to prefer a matching `.wpn`
definition over `weapons.dat`.

## Weapons and help

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| FMT-01 | Done | M | — | Display inherited base weapon values. Test a missing base, cycle and explicit override. Browsing must leave omitted values absent. |
| FMT-02 | Done | M | FMT-01 | Estimate damage per second for `.wpn` weapons. The grid and settings agree for inherited and overridden values. See [details](#fmt-02-weapon-damage-estimate). |
| FMT-03 | Ready | S | — | Edit `attackDefinition` blocks in SWGL `weapons.dat` files through the form. See [details](#fmt-03-attacks-in-weaponsdat). |
| HELP-01 | Ready | S | — | Show longer field help in an info panel. See [details](#help-01-longer-field-help). |
| HELP-02 | Ready | M | — | Describe weapons, holdables, powerups and NPC classes for JA and SWGL. See [details](#help-02-value-descriptions). |

The original task details were checked against `43c0f14` on 29 December 2026.
The table records current status.

### FMT-01 Inherited weapon values

Resolve main attack damage and fire time through the profile winner for each
`baseweapon` link. Prefer a matching .wpn over weapons.dat. Verify the zero
sentinel per field before treating zero as inherited. Show the effective value
and its source beside the authored field and in the grid. Keep the raw token
and dirty state separate. FMT-02 owns estimates and the settings preview.

Test a three-level chain, a local override, zero, a cycle and a missing base.
Return an unavailable result for unresolved inheritance. Refresh dependents
after raw or form edits and winner changes. Browse, focus and switch tabs,
then compare original bytes. An explicit override changes only the edited field.

### FMT-02 Weapon damage estimate

Uses the resolved main attack from FMT-01. Damage and fire time each
inherit independently when omitted or zero.

- [x] Add the formula to `PowerEstimate`: damage × 1000 ÷ fire time for the main attack,
  using the resolved values. Return no result when either is unknown or fire time is 0.
- [x] Add a computed grid column to [wpn.json](../../Templates/formats/wpn.json) labeled
  "Damage/s (est.)". Show "–" without a result.
- [x] Make the settings preview choose by format, so a selected weapon shows the same
  number instead of a class score.
- [x] Refresh dependent rows when a base weapon changes.
- [x] Test an own value, an inherited one, a zero, a missing base and a cycle. Compare the
  grid with the settings preview. Browsing changes no bytes.

Excluded: bursts, charging, splash, NPC damage and adjustable weights. The timing of
`fireOptions` bursts has not been checked in the game.

### Verification of weapon inheritance and damage estimates

`WeaponPowerTests` checks three levels, case-insensitive matches, an
override in a sibling block, .wpn priority over weapons.dat, zero sentinels,
unavailable inputs, cycles and matching settings and grid results. Raw
and form edits update dependent rows. `KeyboardAccessTests` focuses an
inherited damage field and switches attacks without creating an override.
The zero rules follow the field descriptions in the [attack template](../../Templates/blocks/wpn/attack.json).

The full suite on Windows 10 x64 (.NET 10 Debug, working tree based on
`e580904`) initially timed out in the asset-reference cancellation test.
With `DOTNET_ThreadPool_ForceMinWorkerThreads=20` set for the rerun, all
2,495 tests passed with no skips. UI coverage used headless Avalonia.
Native desktop interaction and in-game firing behavior remain unverified.

The [generation and analysis review](editor-improvements.md#generation-and-analysis-review)
adds an earlier loose `.wpn` followed by a conflicting `weapons.dat`.
The test checks their load order explicitly, so the format priority is
decisive. It also checks that concurrent readers share the rebuilt catalog
and the previous snapshot retains its values. Template tests cover the
composed SCL and WPN schemas and report unsupported computed kinds.

### FMT-03 Attacks in weapons.dat

The `.wpn` form already covers named, missing and repeated attacks
([tests](../../JediEdit.Tests/WpnEditorTests.cs)). The same blocks in an SWGL `weapons.dat`
can only be edited in **Raw**.

The `weapons.dat` in SWGL's `SWGL_Weapons.pk3` was compared with the templates on 29 December
2026. It has 43 weapons and 11 ammo blocks. 42 weapons use attacks: 42 `main`, 40 `alt`,
6 `scoped_main` and 4 `scoped_alt`. No attack is repeated and no weapon mixes attacks with flat
attack keys. The [attack template](../../Templates/blocks/wpn/attack.json) already covers every key
inside the attacks. Eight weapon keys are missing in `weapons.json` but exist in `wpn.json`.

- [ ] Add the four attack blocks from `wpn.json` to `weapons.json` through
  `FieldsRef: wpn/attack`, for SWGL only and hidden on ammo blocks.
- [ ] Add `playerUsable`, `weaponCategory`, `weaponBucket`, `baseweapon`, `scopeType`, `scopeFov`,
  `readySound` and `weaponmodel2` for SWGL, with the definitions from `wpn.json`.
- [ ] Accept SWGL weapon blocks that start with `weaponclass` and have no `weapontype`.
- [ ] Keep the flat keys such as `firetime`. Do not convert between the two styles.
- [ ] Test all four attacks, a repeated one, the first attack added to a weapon, ammo
  blocks, and JA and MB2 profiles, which must not offer them. Check byte-exact round trips.
- [ ] Update the [user guide](../user-guide.md), which sends users to **Raw**.

- [ ] Check by hand with the real file in an SWGL profile: no unknown keys, all 92 attacks in the
  form, an edit that changes one line, and unchanged bytes after browsing. Keep its contents
  out of the repository.

The [corpus scans](../testing.md#corpus-scans) can cover this file when `corpus.local.json` names the
`SWGL` mod folder and `SWGL_Weapons.pk3`.

### HELP-01 Longer field help

Field descriptions already appear as tooltips in the [form](../../Views/EntryFormPane.axaml).
The missing part is longer help. `Templates/definitions/` does not exist yet, and the
project file copies only `.json` files from `Templates`.

- [ ] Read optional help from `Templates/definitions/<format>.md`, with one heading per
  field key. Copy these files to the output and the published app.
- [ ] Add an info panel for the focused field: label, key, description, limits, default
  and the long help. Without long help, show the rest.
- [ ] Open and close it by keyboard. Add the shortcut to [Shortcuts](../../Views/Shortcuts.cs)
  and [accessibility.md](../accessibility.md), which a test compares.
- [ ] Write help for a first set: `WeaponInfo` animations, rank values and blade colors.
- [ ] Test a field with help, one without, a missing file and a heading without a matching
  field. The glossary button must work as before.

Excluded: editing help in the app and links to the generated reference
([AUD-05](platform-maintenance.md#aud-05-generated-field-reference)).

### HELP-02 Value descriptions

The [glossary](../../ViewModels/GlossaryViewModel.cs) already shows descriptions, so this
is data work and does not need HELP-01.

| List | Values without a description |
| --- | --- |
| `weapons_openjk` | 49 of 49, 18 of them SWGL only |
| `weapon_types` | 43 of 43, 14 of them SWGL only |
| `powerups` | 23 of 23, 7 of them MB2 only |
| `npc_classes` | 78 of 78, 9 of them MB2 only |
| `holdables` | 13 of 18 |

- [ ] Describe what each value does, based on OpenJK code. Share text between
  `weapons_openjk` and `weapon_types` where the token means the same.
- [ ] Record the source in each file and in the [enum notes](../../Templates/enums/README.md).
  Leave a value empty when its effect is not confirmed, and list those here.
- [ ] Update the enum fingerprints after reviewing the difference.
- [ ] Test one lookup per list and game. Tokens, order and labels must not change.

For each new format cover template selection, validation, grid columns, form sections
and lossless synthetic round trips. Supplement with corpus checks when available.

`entryType: "block"` grid rows are implemented and used by `.npc`, `.veh`, `.vwp`,
and `.sab`. The same mechanism handles anonymous top-level blocks in
`items.dat` and `weapons.dat`, with `FileNames` distinguishing templates
that share the `.dat` extension.

The map formats `.ent` and `.weather` are planned with the other map features, in the
[map format plan](embeemap/04-game-data-integration.md#map-entity-and-weather-files).

See [menus and HUDs](menu-hud-editor.md) for the separate game UI grammar.
Effect playback and Rend2 input fields are covered by the [preview record](../archive/model-viewer-plan.md).

## Deferred format work

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| FMT-04 | Deferred | L | — | Simulate a point-buy build and verify the displayed budget. |
| FMT-05 | Deferred | M | — | Round-trip repeated flag blocks without changing dynamic keys. |
| FMT-06 | Deferred | S | — | Test .jkb byte counts at the limit and one byte over. |
| FMT-07 | Deferred | M | — | Verify per-file decoding leaves the original bytes untouched until edit. |
| FMT-08 | Deferred | S | — | Compare generated descriptions against additional samples and preserve manual text. |

- Full point-buy slot editor UX (archetype tabs, cost lists, points/budget
  selector, in-editor simulation). Currently `c_att_*` and `mbPoints` fields are editable
  through the form today.
- Investigate block-list binding for `WP_*Flags`. Preserve the existing
  [multi-value flag fields](../../Templates/sections/mbch/weaponflags.json)
  and the dynamic field pattern.
- `.jkb` 131072-byte size limit surfacing (the `.mbch` 16384-byte limit is already
  surfaced).
- Per-file encoding override for unusual `.dat` files (detection exists; an explicit
  override is not implemented).
- Validate [DescriptionGenerator](../../Services/DescriptionGenerator.cs) output against a broader sample of real files and
  keep a manual override path.

## Other `.dat` files referenced by OpenJK

Searched the OpenJK JA/MB2 code trees (`code/`, `codemp/`, `codeJK2/`) for `.dat`
literals and extension defines. Assessment of the remaining ones:

- **`ext_data/items.dat`, `ext_data/weapons.dat`** — implemented; flat
  key-value blocks in `{ ... }` with comment headers. **Form + raw editing**
  (now supported).
- **`ext_data/dms.dat`** (client `snd_music.cpp`) — human-readable nested brace
  groups: named music sets containing `entry` blocks and repeated `exit` blocks,
  with numbered `markerN` / `timeNN` keys and `nextfile`/`nextmark` references.
  **Suitable for raw/text editing** (generic FA tokens preserve ordering and
  whitespace), but a form needs custom nested/repeated-group UI and is lower
  priority than flat templates.
- **`ext_data/vehicles.dat`** (legacy `bg_vehicleLoad.cpp` comment) — loader path
  is commented out; current vehicles come from `ext_data/vehicles/*.veh` and
  `.vwp`. **Not worth form support**; raw/text only if a legacy mod file is found.
- **`ext_data/objectives.dat`** (`g_objectives.cpp` header comment only) — no
  active loader in OpenJK JA/MB2; stale comment from the original engine.
  **Not a current authoring format**; no editor needed.
- **`fonts/tha_codes.dat`, `fonts/tha_widths.dat`** (rd-common `tr_font.cpp`) —
  binary arrays of little-endian 32-bit glyph codes/widths (equal length; 9872
  bytes each in the base assets). **Not suitable for form/text editing**;
  binary inspector only if Thai font work is ever requested.
- **`serverbans.dat`** (default `sv_banFile`, server `sv_ccmds.cpp`) — plain text
  lines of `exception_flag address subnet` written and parsed by the dedicated
  server. **Suitable for raw/text editing**; a small line-list form could be added
  later, but it is server state outside pk3 authoring. The separate
  **`ipwhitelist.dat`** (server `sv_main.cpp`) is a binary array of 32-bit IPs and
  is **not suitable** for text/form editing.
- **Engine runtime files** — `journal.dat` / `journaldata.dat` (qcommon
  `common.cpp`), `servercache.dat` (client `cl_lan.cpp`), and the `.index.dat`
  sidecar written beside AVI captures (client `cl_avi.cpp`). Generated binary or
  runtime state, not shipped authoring assets. **Skip.**
- **Outside OpenJK** — MB2's `tutorial.dat` (`ui_local.h`,
  `ui_main.c`, behind `TUTORIAL_STUFF`) stores tutorial progress as a raw binary
  `tutorial_data_t` struct. Runtime state, **not suitable for form/text editing**.
