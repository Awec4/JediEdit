# MAP-04 Unify map and game-data editing

[Overview and dependencies](README.md#phase-sequence) · [Previous](03-map-editor.md) · [Next](05-dependencies.md)

Use MAP-11 for conversion and MAP-13 for standalone entity export. The
embedded flow integrates both results with the session and approved host.
The weather checks remain optional and do not block the migration check.

- [ ] **MAP-04.01** Inventory fields in EmBeeMap's `projectFile.ts`, `siegeExport.ts` and
  `mbtc.ts` against JediEdit templates. Cover objectives, round messages,
  team aliases, class order and subclasses. Extend generic FA tokens and
  templates for gaps. Keep unsupported constructs intact and visible in raw text.
- [ ] **MAP-04.02** Import v1 into a new directory. Preview generated paths and collisions
  with authored files. Let the user choose existing text or a new generated
  copy per conflict. Stage and verify all documents before publishing the
  manifest. Leave the original usable on failure or cancellation.
- [ ] **MAP-04.03** Replace embedded siege/team writes in `TeamConfigPanel.tsx` and
  `SiegePanel.tsx` with revision-checked field commands. Use one transaction
  for an objective and its entity links. Reject the whole edit on conflict.
  Refresh form, raw text, grid, map and diagnostics from the accepted revision.
- [ ] **MAP-04.04** Add create/duplicate character from roster, balance review and return to
  the same slot. Link NPC instances to definitions and equipment. Refresh all
  affected instances after an edit without changing their transforms.
- [ ] **MAP-04.05** Add standalone export and CLI/MCP snapshot tests. Report fields that
  cannot survive conversion and prevent silent lossy saves.

**Migration check.** Migrate and reopen twice without duplicate teams. Edit a roster
from both views, undo and verify the same class order. Confirm clean browsing
and unrelated edits preserve authored bytes. Test conflicting raw edits and
the team file byte limit using encoded output.

## Map entity and weather files

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| ENT-01 | Ready | M | — | Register the standalone .ent form and preserve reference discovery. See [acceptance](#ent-01-standalone-entity-form). |
| ENT-02 | Ready | S | — | Record how MB2 and SWGL load .ent files and which entity keys they add. See [details](#ent-02-entity-loading-in-mods). |

### ENT-02 Entity loading in mods

ENT-02 owns MAP-04.06. Place a synthetic .ent beside a small test map in each
game and record whether it replaces the BSP entities. List added keys with their
evidence. A documented unknown also completes the check. The form can ship first,
with mod-specific limits and keys shown as advisory until this is recorded.

### ENT-01 Standalone entity form

ENT-01 owns MAP-04.07–11 and the standalone tests in MAP-04.14.
Use synthetic files for unknown keys, duplicate keys, malformed limits, a
single edited value and a byte-identical browse. Record mod-specific checks
separately. Keep unverified limits advisory. MAP-04.12 uses ASSET-41 and
MAP-04.13 remains an integration step.

Keep MAP-04.07 and MAP-04.11 in the same change so template registration
cannot disable reference discovery. Include the unknown-key policy from
MAP-04.08 and reference regression tests alongside the round trips in MAP-04.14.

The `.ent` form needs only the existing template system, so it can be built and
tested before the embedded editor. Linking it to a map project requires the
[ownership rules](README.md#architecture-and-ownership).

**`.ent`** is a list of anonymous `{ "key" "value" }` blocks. OpenJK reads
`maps/<map>.ent` in place of the BSP entity lump, in SP and MP. Its MP renderer
still reads the BSP. The editor already loads these files as raw text. [ReferenceIndex](../../../Services/ReferenceIndex.cs) scans their words today.

- [ ] **MAP-04.06** Verify how MBII and SWGL load `.ent` and which entity keys they add.
- [ ] **MAP-04.07** Add an `ent.json` template with anonymous rows named by `classname`. In 78
  sampled BSPs, 80 of 192 keys cover 99.5% of all pairs.
- [ ] **MAP-04.08** Let a template accept unknown keys. The current warnings offer to remove
  or rename them, which is wrong for keys that a mod or map tool reads.
- [ ] **MAP-04.09** Show `spawnflags` as an integer first. Its bits depend on `classname`,
  so named checkboxes need per-class field definitions.
- [ ] **MAP-04.10** Report what stops the map from loading: a first entity other than
  `worldspawn` (confirmed in MP), a missing brace or value, more than 64 pairs or more than
  4096 characters in an entity. For a repeated key, explain that the game
  uses the first or the last value depending on the key.
- [ ] **MAP-04.11** Replace the `.ent` word scan in `ReferenceIndex` with template fields for
  `NPC_type`, `fxFile` and SWGL's `NPC_Weapon`. The scan stops once a template
  exists, so the reference tests must cover the change. Compare NPC, effect and
  SWGL weapon results before and after registration instead of trusting the
  word scan to agree.
### Integrated exports and weather

- [ ] **MAP-04.12** Export the entity lump of a BSP to a new `.ent` file. Few maps ship one:
  the sample has 78 BSPs and a single `.ent`.
- [ ] **MAP-04.13** In an integrated project, keep the map document authoritative for entities.
  Treat its `.ent` as an export, and warn when an `.ent` overrides a newer BSP.
- [ ] **MAP-04.14** Add round-trip and corpus tests, and measure the grid with 2300 entities,
  the size of the largest sampled map.

**`.weather`** is a binary cache that OpenJK's SP renderer writes, so it gets no
form. MP does not use it. It holds version 1 and the map checksum (4 bytes
each), then one flag byte and a bitmap of 32-unit cells per `misc_weather_zone`.
Zone sizes come from the map. This layout matches the size of all five sampled files.
Weather itself is set by `fx_rain`, `fx_snow` and `fx_wind` entities.

- [ ] **MAP-04.15** Optionally show version, checksum and size in the asset inspector.
- [ ] **MAP-04.16** Check whether changing zones through an `.ent` leaves a cache whose checksum
  still matches. If so, warn that the `.weather` file must be deleted.

**Exit check.** Pass the migration check above. Export the entities of a BSP, edit one in the form and confirm
that the game loads the change. Untouched entities keep their bytes.
