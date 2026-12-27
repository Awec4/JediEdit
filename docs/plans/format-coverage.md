# Format coverage

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Start with inherited SWGL values. The [weapon template](../../Templates/formats/wpn.json)
already declares `attackDefinition` blocks. The [weapons.dat template](../../Templates/formats/weapons.json)
is separate. The existing `.wpn` and `.itm` forms remain supported.

[Weapon reference tests](../../JediEdit.Tests/WeaponReferenceTests.cs) cover
`baseweapon` suggestions and unavailable weapons. Use the existing
[resolver](../../Services/AssetReferences.cs) for FMT-01 and test the case
where a `.wpn` definition takes precedence over `weapons.dat`.

## Weapons and help

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| FMT-01 | Ready | M | — | Display inherited base weapon values. Test a missing base, cycle and explicit override. Browsing must leave omitted values absent. |
| FMT-02 | Proposed | M | FMT-01 | Estimate power from damage and rate. Verify grid and settings agree for inherited and overridden values. |
| FMT-03 | Proposed | M | — | Check the SWGL weapons.dat dialect, then cover attackDefinition blocks with named and repeated fixture cases. |
| HELP-01 | Ready | S | — | Show field tooltips from Templates/definitions/*.md and longer help in an info panel. Test missing help and existing enum glossary behavior. Cross-link entries from the generated field reference in AUD-05. |
| HELP-02 | Proposed | M | HELP-01 | Add JA and SWGL weapon, holdable, powerup and NPC class descriptions. Verify a lookup in each family. |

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
- Validate description-generator output against a broader sample of real files and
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
