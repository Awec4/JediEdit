# Jedi Knight Galaxies

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Add Jedi Knight Galaxies (JKG) alongside JA, MB2 and SWGL. The first playable
data change is an edited Gang Wars team in a fresh PK3. The next milestone
links an inventory item to its equipment. Finish with weapons, progression,
combat tables and UI references. These are planned outcomes. No in-game
compatibility is implied by the inventory.

## Format evidence

Compared OpenJK `e0d2d8ed` (JA `code`, `codemp` and `shared`) with
JediKnightGalaxies `15ba39e0`, four base assets archives and loose files,
and 15 JKG archives plus loose files. Counts use distinct case-insensitive
virtual paths per installation layer, before mounting base beneath JKG.
All 569 JKG `ext_data` members in `zz_JKG_Assets5.pk3` matched the checkout
after ignoring CR bytes. This comparison is for inventory only. Never strip
CR bytes in the editor. Source references below are relative to `codemp`
unless indicated. Keep installation paths and assets out of fixtures.

### Shared formats

| Format | Base | JKG archives | OpenJK reader and scope |
| --- | ---: | ---: | --- |
| .npc | 120 | 118 | game/NPC_stats.c:3576 enumerates NPCs. Reuse the NPC template and audit JKG keys and enums. |
| .efx | 376 | 663 | client/FxScheduler.cpp:309–369 loads effects. Keep the shared parser and preview. |
| .shader | 68 | 178 | rd-rend2/tr_shader.cpp:4870 scans shaders. Retain stage order and renderer-specific warnings. |
| .arena | 4 | 4 | game/g_bot.c:317 loads scripts. Preserve multiple maps per file. |
| .str | 204 | 15 | qcommon/stringed_ingame.cpp:924,1214 loads language packages. Make localization a shared service. |
| .skin | 305 | 114 | ui/ui_main.c:9739 and rd-dedicated/tr_skin.cpp:209 handle skins. Reuse [MV-70](player-model-workflow.md#textures-and-skins). |
| .menu | 86 | 27 | ui/ui_main.c:1347,1416 parses referenced menus. Reuse the [menu plan](menu-hud-editor.md) and its manifest support. |
| .team | 10 | 9 | game/bg_saga.c:1347 reads ext_data/Siege/Teams. JKG game/jkg_gangwars.cpp:246 reads ext_data/gangwars. Different forms. |
| netf_overrides.txt and psf_overrides.txt | 2 | 2 | qcommon/msg.cpp:1906–1912 selects these ext_data/mp files. Preserve shared raw handling. |

Shared means there is base evidence. Verify each derivative's supported fields
before widening a template's Games list. Base also has CFG and DAT files,
but neither named JKG file below. OpenJK Rend2 reads `cubemaps/<map>/env.json`
in rd-rend2/tr_bsp.cpp:3132 even though this base installation has no JSON.
Never register a catch-all JKG JSON form.

### JKG paths and readers

Each row below had **zero** corresponding base paths and no matching OpenJK
JA loader in the source search. Scope these schemas to JKG until another
profile supplies evidence. Paths are relative to `ext_data/` unless marked
root. C++ game readers are in `game/`. Numbers identify parser or discovery
sites. SWGL already uses unrelated anonymous FA blocks for
[.itm](../../Templates/formats/itm.json) and [.wpn](../../Templates/formats/wpn.json).

| Path | Count | JKG evidence |
| --- | ---: | --- |
| items/*.itm | 213 | bg_items.cpp:1326,1523. One additional .itm in ammo/ is outside discovery. |
| weapons/*.wpn | 106 | bg_weapons_load.cpp:889,1054. Exclude generated weapcache.bin. |
| armor/*.arm | 63 | bg_armor.cpp:235,337 |
| shields/*.shield | 17 | bg_shields.cpp:103,248 |
| jetpacks/*.jet | 6 | bg_jetpacks.cpp:130,223 |
| ammo/*.ammo | 8 | bg_ammo.cpp:812–816,875,912. Multiple named records per file. |
| hilts/*.hilt | 16 | bg_saberLoad.cpp:670,994 |
| stances/*.stance | 2 | bg_saberLoad.cpp:1788,2375 |
| tables/crystals.json | 1 | bg_saberLoad.cpp:1149,1288 |
| tables/buffs.json | 1 | bg_buffs.cpp:484,511 |
| tables/constants.json | 1 | bg_constants.cpp:66,188 |
| tables/meansOfDamage.json | 1 | bg_damage.cpp:207,229 |
| tables/loadingTips.json | 1 | cgame/cg_info.cpp:180,208 reads tips |
| treasure/*.json | 3 | g_main.cpp:536 and jkg_treasureclass.cpp:262–287 read classes |
| root ui/styles/*.iss | 1 | ui/ui_stylesheets.cpp:19,47 and ui/ui_shared.cpp:10788 |
| root minimaps/*.mmd | 1 | cgame/jkg_minimaps.cpp:144–170 reads areas by map name |
| root trueview.cfg | 1 | cgame/cg_view.cpp:2637,2674 pairs model and eye offset |
| root npc_names_list.dat | 1 | bg_npcnames.cpp:32 onwards reads lines and strips // comments |
| root glua/**/*.lua | 138 | JKGalaxies/glua/init.lua includes scripts. Lua itself is general purpose. |
| root glua/resources/dialogues/*.dlg | 1 | GDLG binary signature observed. No confirmed binary reader. The Lua dialogue manager loads script definitions. |
| root server/ranks.json and server/accountlist.json | 1 each, loose | JKGalaxies/glua/admin/accounts.lua:125,196. Exclude account data from automatic loading, indexing, logs and packaging. |

Recheck by enumerating loose and archive paths separately, grouping by folded
virtual path, then comparing directory filters and literal opens in both trees.
Retain original spellings for display. Of 442 archived JSON-family files
(including the misplaced item, stylesheet and minimap), 325 parsed as strict
JSON and 117 parsed after allowing comments. Use the JKG cJSON implementation
to settle edge cases. Counts describe this snapshot, never test expectations
for other installations.

## Delivery order

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| JKG-01 | Ready | M | — | Select and persist JKG. Test mixed base and mod paths, extension collisions and profile switches. |
| JKG-02 | Ready | M | — | Provide shared .str lookup and editing. Reopen a translated reference and preserve a second language. |
| JKG-03 | Blocked | M | JKG-01 | Audit .npc, .efx, .shader and .arena against JKG readers. Reopen one edit per format, preview effect and material, retain unknown fields and shared network TXT files. |
| JKG-04 | Blocked | S | JKG-01 | Add a Gang Wars file form. Resolve reference, messages, icon, model lists, defaultModel, useTeamColors and quoted RGBA. Edit one channel, retain trailing commas and leave Siege Classes untouched. |
| JKG-05 | Blocked | S | JKG-01 | Match root trueview.cfg only. Edit a signed decimal offset by model, retain duplicate occurrences and flag malformed pairs. |
| JKG-06 | Blocked | S | JKG-01 | Opt root npc_names_list.dat into line editing. Preserve spaces, duplicate names, inline comments and blank lines. Keep other DAT restrictions. |
| JKG-07 | Blocked | L | JKG-01 | Read comment-bearing JSON with lossless spans, ordered pairs, arrays and diagnostics. Verify malformed input remains available in Raw. |
| JKG-08 | Blocked | L | JKG-07 | Bind templates to scalar and collection edits. Save and reopen nested edits without formatting unrelated text. |
| JKG-09 | Blocked | M | JKG-08 | Index loader-visible records. Test sorted discovery, shadowed paths, duplicate identifiers, stale edits and a misplaced item. |
| JKG-10 | Blocked | M | JKG-09 | Edit armor ref, slot, protection, movement and nested visuals. Resolve model and skin separately and flag an unknown slot. |
| JKG-11 | Blocked | S | JKG-09 | Edit shield ref, capacity, cooldown, regeneration and effect sounds. Test missing audio and zero values against loader defaults. |
| JKG-12 | Blocked | S | JKG-09 | Edit jetpack ref, fuel, consumption and movement. Reopen a fractional rate with comments intact. |
| JKG-13 | Blocked | M | JKG-09, JKG-02 | Bind items by internal name and itemtype. Edit price, weight, icon and localized name. Switch variants without clearing hidden properties. |
| JKG-14 | Blocked | M | JKG-09 | Edit named ammo members and basedOn links. Resolve overrides without writing inherited fields. Test missing base and cycle termination. |
| JKG-15 | Blocked | L | JKG-14 | Edit weapon identity, fire modes, damage, ballistics and visuals. Resolve ammunition, test two variations and change only one mode. |
| JKG-16 | Blocked | M | JKG-10–13, JKG-15 | Navigate items to equipment and back. Check broken links, duplicate variations and comparison values after Raw edits and revert. |
| JKG-17 | Blocked | M | JKG-09 | Edit hilt identifiers, models, sounds and blade settings plus named crystal records. Verify asset references and distinguish JA .sab files. |
| JKG-18 | Blocked | M | JKG-09 | Edit stance names, combat settings and nested move data. Preserve unsupported moves and test two independent stance files. |
| JKG-19 | Blocked | M | JKG-09 | Edit named buffs, cancellation rules and means of damage. Check categories, priorities and verified damage references without assuming filename case. |
| JKG-20 | Blocked | M | JKG-08, JKG-02 | Edit typed constants and ordered loading tips through distinct templates. Check localized tips, literal tips, limits and missing values. |
| JKG-21 | Blocked | M | JKG-13 | Edit treasure and vendor classes, pick bounds and weights. Show item uses, warn on unresolved picks and terminate cyclic traversal. |
| JKG-22 | Blocked | M | JKG-08, MENU-02 | Resolve stylesheet names from menus to .iss and edit named styles. Edit .mmd area bounds, priority and map references. Check missing style, inverted bounds and overlapping areas. |
| JKG-23 | Blocked | M | JKG-03–06, JKG-16–22, MV-70 | Verify the complete profile with shared skin staging, menu lookup, linked gameplay edits and mixed archive export. Publish compatibility limits. |
| JKG-24 | Proposed | S | JKG-08 | Evaluate explicit ranks.json review using fabricated roles only. Require a decision on permissions and safe export before editing. |
| JKG-25 | Proposed | S | JKG-01 | Evaluate read-only GLua navigation. Follow literal includes within the profile, handle cycles, never run scripts. |
| JKG-26 | Deferred | M | — | Establish binary .dlg provenance and a verified decoder before offering a structured view. Keep original bytes opaque. |

### JKG-01 Fourth game profile

- [ ] Append GameKind.JKG in [KnownFormats](../../Models/Game/KnownFormats.cs).
  Use stable id `jkg` and display name Jedi Knight Galaxies. Exercise the
  profile wizard, settings reload, file filters, CLI and MCP selectors, enum
  composition and validation. Keep existing serialized values stable.
- [ ] Mount selected base and mod roots through ProfileLoader and GameProfile.
  Retain winning and shadowed sources, loose AddOrder ties and archive member
  identity. Test base alone, mod alone, both and an absent optional base.
- [ ] In [TemplateService](../../Services/TemplateService.cs) FindForGame,
  extension fallback currently precedes the named Games check. Audit its
  callers and template cache keys. Support distinct format IDs per dialect,
  include normalized virtual directory constraints and validate overlaps.
  Order eligible matches by exact path, scoped pattern, filename and extension.
  Preserve unambiguous legacy behavior including profile-less opens. For an
  ambiguous loose basename with no root, expose Raw and allow explicit selection.
- [ ] Route discovery, parsing, grid, diagnostics and forms through the same
  selection. Clear caches on switch. Test identical basenames in other folders,
  mixed separators and case, SWGL item and weapon blocks, JA Siege vs Gang Wars,
  a base Siege file mounted under JKG and unrelated JSON. Distinguish base
  assets available for editing from files actually read by JKG. Suppress
  unrelated estimates, Siege links and validators. Until a new syntax is
  supported, keep it out of FA mutation paths.

### JKG-02 Shared StringEd catalogs

- [ ] Register strings under language directories independently of JKG.
  Confirm package and REFERENCE composition, LANG tokens, escapes, fallback
  and encoding against SE_LoadLanguage. Preserve flags and unknown directives.
- [ ] Index by language, package, key and winning source. Show resolved text
  beside the stored token, including @ references. Editing a translation
  touches only the selected occurrence. Preserve unresolved tokens verbatim.
- [ ] Test two languages, duplicate packages, missing keys, comments, escaped
  quotes, non-ASCII and a failed lookup after removing a staged winner.
  Expose the same lookup to menus, inventory and future map tools.

### JKG-07 Lossless JSON reading

- [ ] Extend the generic [FA document layer](../../Models/Fa/) with a syntax
  mode selected by template metadata. Share source storage, token ranges,
  mutation history and serialization. Avoid a parser per extension.
- [ ] Track braces, brackets, separators, string escapes, numbers, literals,
  leading and trailing trivia, repeated keys and source positions. Distinguish
  comment markers inside strings. Keep raw lexemes alongside decoded values.
  Check accepted comments, trailing commas, case matching, duplicate selection,
  coercions and size limits against JKG cJSON and individual loaders.
- [ ] Bound nesting and report bad escapes, truncation and unexpected tokens
  at their spans. Disable unsafe form writes until reparsing succeeds.
  Test BOM, Windows-1252 with provider registration, UTF-8, mixed line endings,
  isolated CR, missing final newline and a clean byte-for-byte round trip.

### JKG-08 Template mutations

- [ ] Extend the [schema](../../Templates/formats/README.md) for a single
  root record, keyed children and ordered arrays. Address a specific occurrence
  within a parent. Validate incompatible bindings and overlapping template
  selectors before accepting overlays. Keep bundled defaults intact.
- [ ] Start with scalar replacement through EntryFormViewModel and grid
  bindings. Preserve quoted numbers, exponent spelling on untouched values,
  false transitions, null versus absent, escaped keys and hidden fields.
  Compare dirty values ordinally. Never materialize defaults on focus.
- [ ] Add insert, remove and reorder operations with local comma and indentation
  handling. Preserve comments and refuse ambiguous edits. Verify first, last,
  sole and empty members, undo, stale ranges and invalid Raw followed by repair.
  Refresh Editor.Text, forms, grid and diagnostics from one revision.

### JKG-09 Record identity and references

Keep virtual file winners separate from collisions between logical IDs.
Verify Q_FSGetFileListSorted, per-loader caps, defaults and duplicate behavior
before choosing a record. Store path, source, occurrence and revision on each
target. Show all candidates when unresolved. Test the same item under items/
and ammo/. Only the first participates in inventory. Rebuild affected links
on replacement, undo, profile changes and failed parsing.

### JKG-15 Weapons and linked equipment

- [ ] Derive field names, bounds, units, enums and conditional layouts from
  bg_weapons_load.cpp and bg_ammo.cpp. Record source symbols with templates.
  Start with identity and primary fire, then secondary damage, projectile,
  grenade, visual and sound groups. Leave unsupported properties in Raw.
- [ ] Follow bg_items.cpp:1433–1498 for weapon plus variation and armor,
  shield and jetpack references. Do not infer links from matching filenames.
  Offer Go to, Used by, preview and side-by-side values using existing services.
  Test a missing variation without falling back to another one.
- [ ] Keep derived loot probabilities disabled until the treasure selection
  algorithm, repeats and nested picks are verified. Display authored weights
  and pick counts independently. Do not reuse SWGL damage estimates.

### JKG-23 Release checks

- [ ] Each task ships synthetic xUnit fixtures without game files. Use TestApp
  for view models. Check loose and PK3 browsing, explicit edits, invalid data,
  no-op saves, undo and reopening. Verify original bytes outside edited ranges.
- [ ] Exercise all four profiles in sequence. Stage a skin, change a Gang Wars
  color and an item-linked weapon, follow a localized label and a menu style,
  then reopen a fresh PK3. Verify unchanged siblings, shadowed entries, original
  archive identity, loose copy defaults, overwrite confirmation, atomic move
  and failed-save recovery. Check keyboard navigation and accessible labels.
- [ ] Run focused tests during development and `./tools/test.ps1 -Full` before
  finishing code changes. Separately compare an optional local inventory and
  smoke-test a disposable JKG profile, accounting for weapon cache behavior.
  Record actual results, skipped runtime checks and revision here. Update
  README, user guide, architecture, testing, template docs and verification ledger.

## Optional tools

Ranks, scripts and binary dialogue are outside the release gate. Keep account
files out of the feature even if ranks are approved. Do not assume a Lua
dialogue has an equivalent binary representation. Record a sample provenance
and reader before changing the deferred scope.
