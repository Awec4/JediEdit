# Changelog

All notable changes to JediEdit are documented here.

## Unreleased

### Added

- Compiled maps (`.bsp`) from loaded pk3s and loose files appear as read-only rows under a
  `.bsp` tab, labeled winner or shadowed, so maps can be browsed in the file list. Their
  bytes are not loaded or edited; saving copies them unchanged, and **Assets…** still
  exports, replaces and inspects the originals.
- **Near duplicates** are flagged in the background across the profile (95% minimum by default,
  adjustable in the filter dropdown), with an **Equivalent contents** filter, match reasons showing
  matching/changed/added fields, and **Show similar entries** in the row menu (best matches first,
  at least 70%, up to 20; Esc returns to the previous list). These suggestions never change which
  file wins or what gets saved.
- **Inspect…** plays WAV and MP3 sounds with position and volume controls, using exactly the selected
  file, archive member or staged replacement.
- **Convert sound…** in **Assets…** converts WAV and MP3 to the format their game path needs, shows what is lost and
  stages the checked result.
- **Play effect sounds** in the effect preview plays the sounds of an effect and of the effects it starts.
- **Play animation sounds** in the model viewer plays the sounds of `animevents.cfg` with the animation.
- **Assets… → Export sounds…** writes selected sounds and the documents that name them to a new PK3.
- **Assets… → Sound variants…** compares numbered sounds, plays them in order or shuffled and renumbers them.
- **Inspect…** shows the waveform, format, bitrate, peak and RMS level of a sound, with zoom and a measured selection.
- **Asset statistics** report the duration, channels and sample rate of WAV and MP3 files, also from the CLI and MCP.
- **Inspect…** switches between winning, shadowed, staged and original copies of a sound while it plays, and can
  discard the staged one.
- **Play** beside sound fields plays the copy the game uses and names its source, without changing the field.
- **Sound references…** in the Assets window lists where documents name a sound, the copy that
  plays, missing and ambiguous names, and sounds with no known use. **Go to use** opens the exact place.
- **Find unused assets** flags files with no detected incoming references (JE4026).
  Incomplete scans report skipped inputs. Review candidates for runtime uses before deleting.
- **Settings → Defaults** lets you adjust text limits for the desktop app, CLI and MCP
  (16 MiB per file and 512 MiB per archive by default). The asset inspector has a separate
  limit for editing `.map` sources (64 MiB by default).
- Damaged text members and those over either profile limit load as a **Not loaded**
  placeholder. It still wins duplicates and appears in the load message, Assets browser
  and MCP responses. Saving copies the member unchanged or refuses to save damaged data.
- PK3 and asset saves show uncompressed progress with a working **Cancel** until the finished file
  is moved into place; canceling keeps edits and staged changes.
- **Compare PK3…** compares two archives by game path (added/removed/changed, duplicates in order
  with the winner marked) and opens changed text read-only.
- **Diagnostics…** on the ribbon opens a window with the problems of every file in the profile, with
  filters, jumps and safe batch fixes. The Diagnostics tab lists only the selected file.
- **Open in editor** in **Assets** shows a member in the form, as raw text or in the 3D preview. Files without
  an editor open in the inspector.
- Saving from **Assets** now asks for the output file first and then lists each change with its paths, sizes, hash,
  conflicts and projected winner. Unsaved text can be compared with the original from there.
- **Edit model…** in **Assets** stages vehicle model edits, so they can be saved together with other changes.

### Fixed

- **Assets** now suggests `name_edited.pk3` for a new PK3. The earlier `name-edited.pk3` sorted before
  `name.pk3`, so the game kept using the original when both were installed.
- When one pk3 contains several entries at the same path, the last one is now marked as the winner and used
  in previews, as in OpenJK. JediEdit used the first.
- On Linux and macOS, files stored with backslashes in a pk3 now get the right name, form and map links.

## source-2026-12-27

First independent source snapshot. The earlier import entries below document
the development history leading up to this tag.

### Fixed

- Mixed asset saves now run the same load-error validation as ordinary Save: a text edit
  that would crash the game refuses the whole save (nothing is written, staged renames and
  dirty text stay put), and ordinary diagnostic errors ask before writing.
- Saving an edit no longer replaces several pk3 members that share a name differing only
  by case or slash; the save is refused instead of guessing. Unedited members are copied
  byte for byte.
- Unedited files keep their exact original bytes even when they contain malformed text
  (for example an invalid byte after a BOM). Editing such a file is refused with an
  explanation instead of silently rewriting untouched bytes.
- Save-on-close groups archives with the profile path comparer, so archives whose names
  differ only by case stay separate on case-sensitive volumes.
- External changes are detected before saving: a pk3 member you edited that changed on
  disk refuses the save instead of being silently merged over, an unrelated change elsewhere
  in the archive asks first, and a loose file changed while its overwrite confirmation was
  up is refused and can be retried. Explicit empty directories inside a pk3 are kept when
  saving into a new pk3.
- A validation warning (for example the ignored `f` suffix in `2f`) no longer hides a harder
  error in the same field: the error is what the form, grid, Diagnostics and save dialog show.
- Fixed-buffer length limits such as `weaponclass` now count encoded bytes in the file's
  encoding, spaces inside quotes included, instead of characters. UTF-16 files still count
  characters, and Diagnostics warns that the game probably cannot read them.

### Added

- `.efx` effects have a form with a tab for each primitive. Primitives can be added, duplicated, moved and
  removed. Ranges, vectors, colours, flags and start/end changes have their own fields.
- The **Model** tab is now **Preview**. It also plays the selected effect or material and follows edits. **Open in
  window** shows it separately, and **Pin** keeps it while you select other files. This replaces the **Preview**
  buttons in the forms and the **3D Preview** test scene on the toolbar.
- The preview plays effects, including electricity, cylinders, models and the effects they start. An optional
  floor adds impacts and decals. Every effect starts at about the same size in the window. Primitives can be hidden or shown alone, and a seed repeats the same random
  values. Sounds and camera shakes are listed but not played.
- Effect fields suggest loaded shaders, models, sounds and effects. Diagnostics reports missing ones, also
  in nested effects, and effects that start themselves, with the full path.
- SWGL `.wpn` files have a form for the weapon, its scope, ammo and sounds, and a tab for each attack
  (main, alt and the two scoped ones). Entering the first value of a missing attack creates it.
  Checks cover the value limits of the game's loader and attacks that would stop it from loading.
- SWGL `.itm` files have the same form as `items.dat`. They can add items under new names or change
  some values of a built-in item. A new item without a classname is reported.
- In SWGL profiles, a `.wpn` weapon that no loaded `.itm` file or `items.dat` has an item for gets a warning.
- In SWGL profiles, the NPC **Weapons**, `items.dat` **Tag** and `.wpn` **Base Weapon** fields offer the
  weapons of loaded `.wpn` files. **Go to** and **References** connect weapons with the files that use them.
  Weapon classes that do not start with `weapon_` get a warning, because `items.dat` cannot use them.
- A **Glossary** explains saber styles, classes, attributes, weapons, flags and the other values
  that the active game's forms offer. Search it from the toolbar, or open it at a field's value with
  the **?** button, **Shift+F1** or the right-click menu. Values without a description are marked.
- Force powers have descriptions and level effects, checked against each game's source.
- The MB2 lists include `MB_ATT_FP_DARKRAGE`, `MB_RES_STABILITY` and `PW_PSHIELD`.
- A **References** tab lists the entries that refer to the selected one, with the fields they do so in.
- Form fields that name another asset have a **Go to** button. It selects the entry in the file list,
  or shows a model, skin, sound or image in the **Assets** window.
- `spawnerNPC`, `roundNPC` and `customveh` in `.mbch` files suggest loaded NPCs and vehicles.
- Documentation: root `README.md`, `AGENTS.md`, user guide, architecture notes,
  testing guide, contribution guide, template schema reference, enum data
  reference, changelog, `.editorconfig`, and CI workflow.
- Template-driven `.mbch` form editing with section tabs, typed field editors,
  conditional/variant fields, block-list instances, validation, and description
  regeneration.
- `resources` enum for the `.mbch` `resource` field, with a dropdown and validation.
- `weapon_flags` enum and a **Weapon Flags** tab in the `.mbch` form, covering every
  `WP_*Flags` and `AB_*Flags` key in MB2 R22.7. Unknown `HELD_*` names are now reported.
- `WP_CR1_BLAST`, `WP_ADHESIVE_NADE` and their `MB_ATT_*` attributes from MB2 R22.7.
- Regeneration rates per resource, movement state and attribute rank. The `.mbch`
  form shows the calculated rates under **Resource** and updates them as you edit.
- `.mbtc` team editing: top-level template, `Classes` block, `SubclassesForClassN`
  block list, `.mbch` class-name suggestions, `time_periods` enum, and grid columns.
- `.scl` and `.team` JA siege forms: `.scl` class fields (weapons/holdables/powerups,
  force powers with `FP_ALL`/`0`, saber styles, class flags including JA-only flags,
  top-level description), `.team` top-level name/FriendlyShader and `Classes`
  slots 1-16, `.scl` class suggestions and Open/Preview support, related
  team/map lists, and the 4096-byte `.scl` / 2048-byte `.team` parser limits.
- `.siege` JA siege map forms: top-level map fields, a `Teams` tab for `team1`/`team2`,
  one tab per named team block with its fields and nested `Objective1..N` lists,
  `AutoMap`/`HelpIcons`/`LevelshotDesc` numbered block lists, `siege_help_icons`
  enum choices, `.team`/`.mbtc` `UseTeam` suggestions, and the 16384-byte `.siege`
  parser limit.
- `.vwp` vehicle weapon form editing: block-entry rows, sections for identity,
  flight/targeting, damage/ammo, size, and visuals/effects, effect/shader/sound/model
  refs, and grid columns for damage, splash, speed, homing, and lifetime.
- `.sab` lightsaber form editing: block-entry rows, identity/blades/combat/behavior/
  animation/effects/sound tabs, indexed blade fields, enum saber type/color/style,
  model/skin/shader/effect/sound/saber refs, grid columns for type, model,
  blade count, length, color, and damage scale, and `numBlades`-gated visibility
  for indexed blade length/radius/color fields and `damageScale2`.
- `.jkb` bot personality form editing: one row per file, **General**/**Personality**/
  **Force** tabs for `GeneralBotInfo` fields with an interactive OpenJK `forceinfo`
  editor (force rank, Light/Dark side, 18 power levels in `FP_*` order, point budget
  and side-mismatch warnings, live packed value),
  a `camper` mode enum (0 never, 1 tactical, 2 always), a
  `BotWeaponWeights` block tab, raw-text editors for `EmotionalAttachment` blocks
  (singular and plural) and chat groups after `BEGIN_CHAT_GROUPS`, and grid columns
  for reflex, accuracy, turn speeds, and saber specialist.
- `.siege`/`.mbtc`/`.team`/`.scl`/`.mbch` linkage graph with **Used by maps**
  shown in the form header.
- Raw-text editor tab synchronized with form edits.
- Diagnostics pane with explicit fixes for duplicate keys and blocks, unknown keys,
  invalid values, and `.mbch` size limits.
- Profile management, settings persistence, themes, and tunable power-estimate
  weights.
- Files that would crash the game can no longer be saved. This covers blank or
  missing required fields in `.mbch`, `.mbtc`, `.scl` and `.team` files, and `.sab`
  blade counts outside 1-8.
- A red **MAJOR** tag and a **Major issues** filter in the file list mark files that
  would crash the game when loaded. The **Issues** column sorts worst first.
- Safe save flows: loose copies, confirmed overwrites, and new-pk3 saves.
- Byte-exact round-trip parser and corpus-backed golden tests.

### Fixed

- The default specials of the Commander, Elite Trooper, Shock Trooper and Operative and the default resource
  of the last two match MB2 R22.7. Checks for unusable abilities and the regeneration note use them.
- Warnings about unusable abilities know the melee specials that Bounty Hunter, Wookiee, Sith, Jedi and ARC Trooper
  have by default. The wrist flamethrower needs `EAS_HI_FLAME`, other thrower specials no longer count.
- The regeneration note picks the right resource when attributes grant Stability together with another one.
- `MB_ATT_UGL` ranks above 3 are no longer reported as errors.
- Links between maps, teams and classes, including **Used by maps**, follow edits and reverts.
  They used to describe the files as they were loaded.
- Closing with unsaved edits offers **Save…** as well as **Discard** and **Cancel**.
- Loose textures, sounds and other assets opened by hand are loaded again after a restart.
- Text columns sort without regard to case, and `9/50 pts` sorts before `30/50 pts`.
- Template and enum files that cannot be loaded are listed at startup. Their forms used to be
  missing without an explanation.
- Size limits count bytes in the file's own encoding. Accented characters in Windows-1252 files
  used to count twice.
- A block written on one line, such as `ClassInfo { name "a" maxhealth 100 }`, is read correctly.
  The closing brace used to become part of the last value, which blocked saving.
- A quoted value on the line below its key is shown and edited in class, team and siege files, as
  the game reads it. Descriptions in `.scl` files written this way used to look empty.
- `100//note` is read as a value and a comment in the formats where the game does so.
- Diagnostics compares line layout with how the game reads each format. Layout that still loads
  correctly is a warning. Ignored keys, cut-off values and lost closing braces are errors, and a
  brace that touches a value blocks saving where it stops the game. **Split lines** and
  **Add space** fix the layout.
- Diagnostics reports a comment between a block's name and its `{` in class, team and siege files,
  which makes the game ignore the block. A missing closing quote there blocks saving, because it
  stops the game.
- A key or block added after a line without a line break starts its own line. It used to merge
  with that line or disappear into its comment. New lines use the file's own line endings.
- A character that the file's encoding cannot store blocks saving and is named with its line,
  instead of becoming `?`. Plain ASCII files are saved as Windows-1252, so an added `é` shows
  correctly in the game.
- A missing closing brace is reported in every format.
- Saving into a new pk3 fails with an explanation when the source archive changed and no longer
  contains an edited file. The edit used to be left out silently.
- After **Overwrite**, comparing and reverting use the overwritten file as the original.
  Overwrite also warns when another program changed or deleted the file in the meantime.
  Choosing the original file in **Save as copy** works the same way.
- The warning about errors before a save covers every file going into a new pk3 and every entry
  of a file. It used to cover only the selected entry.
- A copy or new pk3 that cannot be written, for example because access is denied, is reported in a
  dialog. Some failures used to show only briefly in the status bar.
- Saving a large pk3 no longer freezes the window. Closing the window waits for the save.
- A loose file that cannot be read no longer stops the other files from opening.
- Suggestions insert values the game can use: effects by their path below `effects/`, hilts, pickups
  and projectiles by full model path, and vehicles, NPCs and vehicle weapons by block name.
- Unreadable `settings.json` and `profiles.json` files are kept as `.bad` copies and reported,
  instead of being replaced silently. Both are now written atomically.
- `.mbch` checks cover `WeaponBasedOff`, custom skill attributes, animation names and negative
  health or armor. `.sab` checks cover animation names.
- `//` inside a quoted value is reported in formats where the game cuts the value off there.
- No fix is suggested for a misspelled value when several names are equally close.
- The winning duplicate follows the game's folder order: files in the mod folder win over
  `base`, whatever the pk3 names are. `dl_` pk3s rank last, because the game loads them only
  on servers that use them. Previews and shader lookups use the same order.
- **Remove duplicates** keeps the value the game uses. In class, team, siege and bot files that
  is the first one, not the last. The form and grid now show and edit that value in every format.
- **Apply value** changes the line the issue is about, not the first line with the same key.
- Clearing a number or an attribute list removes the line. It used to leave a key without a
  value, so the game read the next line as the value. Existing keys like that are reported.
- Removing a key, by a fix or by clearing a field, keeps the comment on its line and the
  indentation and line break of other keys on the same line.
- Removing a `WeaponInfo`, `ForceInfo`, `AutoMap` or `desc` block renumbers the later ones, which the
  game would otherwise skip. **Add instance** fills gaps and starts siege objectives at 1.
  Diagnostics report gaps.
- The `.mbch` specialization fields appear when `hasCustomSpec` is 2 or 3, not only 1.
- Clicking the **Duplicates** column header sorts the list again.
- Selecting another file no longer flashes **Loading form…**. Asset suggestion lists are
  now kept between forms, and the previous form stays until the next one is ready.
- A blank `NewWorldModel`, `NewViewModel` or `Icon` (`Icon ""`) in `WeaponInfo` or `ForceInfo`,
  or a blank custom skill name or rank, no longer counts as a **MAJOR** issue. MB2 only stops when the line is missing.
- `.siege` files: all 24 `HLP_*` help icons, the missing `HelpIcon` keys (`start0`-`start3`,
  `end2`, `end3`, custom icons, `dynamic`, `parent`, `childradius`, `icontint`) and the
  32768-byte limit in MB2 profiles. Fields and tabs that only MB2 reads (radar bounds, `AutoMap`,
  `HelpIcons`, `LevelshotDesc`) are hidden in other profiles. Added `preround_state`.
- Class flags are limited to the games that support them, and their descriptions
  match the game source. `CFL_FASTFORCEREGEN` is no longer accepted for MB2.
- Flag checkboxes show their description as a tooltip, and saber style,
  weapon and attribute descriptions no longer contain Markdown markup.
- Clearing the last flag of an authored `.mbch` or `.scl` list writes `0` instead of
  a blank value, which the game could misread.
- `.scl` Force power level 0 is accepted, matching the JA parser.
- Untouched forms no longer mark files edited or rewrite authored token order,
  casing, spacing, or omitted levels.
- Unsaved-changes dialogs and revert flows behave correctly on close and profile
  switch.
- Unchecking boolean and filter toggles now applies both directions.
- The Diagnostics tab is hidden when there are no issues to show, the Form tab is
  hidden for `.txt` files and for `.dat` files other than `items.dat` and `weapons.dat`,
  and the redundant Type column is hidden while a file type tab is selected.
- `.dat` raw text is read-only except in `items.dat` and `weapons.dat`, binary `.dat`
  files are not loaded as text entries, and deeply nested malformed input falls back to
  a round-tripping raw token instead of overflowing the parser stack.

### Changed

- The `.mbch` form has new labels and help and separate tabs for **Rank Values**, **Lives & Limits** and
  **Jetpack**. The HUD icons of the class specials and the melee moves are lists, on/off settings are checkboxes,
  and **Freeze Strength** (`held_freeze_stacks`) is new.
- Help for the respawn, player color, icon overlay and `WeaponInfo` fields of `.mbch` files says what MB2 R22.7 does with
  them, and names the ones it does not use.
- Editing one attribute or Force power no longer changes the spelling of the others or drops repeated entries.
- The point budget of `.mbch` classes includes `c_att_N` lines and shows the most expensive selection the
  class allows, taking exclusive skills and single specializations into account.
- **Regenerate description** has a new format and no longer discards text without a **Details:** line. It also keeps
  text around a handwritten health line and handwritten sections without a list.
- The `.mbch` form shows attributes without a rank as rank 3, which is what the game uses, instead of 1. Choosing
  rank 1 now writes it to the file.
- Changing one level in a list keeps the spaces at the start and end of the list.
- The **Weapon Flags** tab names weapons the same way as the weapons list.
- MB2 classes, weapons, items, powerups, saber styles and many attributes have new names and
  descriptions, checked against the R22.7 game files and release notes. Rank limits without evidence
  were removed.
- The `.mbch` template, the MB2 value lists, the point budget and the description generator were rewritten from the
  R22.7 game files, release notes and JediEdit's own rules. They replace material adapted from mbii-foundry.
  The corresponding notice and license were removed after review.
- Items and powerups are only offered in games that recognize them. The health and ammo dispensers are not
  in the MB2 list, and MB2-only items are not in the JA and SWGL lists. Medic classes and `HI_YSALIMIRI`
  are marked **(incomplete)**, because the game does not recognize them.
- JediEdit now targets .NET 10, because support for .NET 8 has ended. Building it needs the .NET 10 SDK.
- Large profiles load much faster. The file list appears first, and files are checked
  for issues in the background while you work. Adding or renaming blocks in **Raw**,
  discarding edits and applying settings no longer freeze the window. Reopening
  many archives that are already loaded is faster too.
- JediEdit's original work moves from Apache-2.0 to GPL-3.0-or-later.
  Previously distributed Apache-2.0 copies retain their grants. Third-party
  licenses remain unchanged.

- Vendored the mbii-foundry schema and data under `Vendor/mbii-foundry` so the
  repository builds and regenerates templates without a sibling checkout.
- Async loading of files and archives with busy-state handling and corpus-driven
  enum token merging.

## Milestone summaries

### M1 — parser and file model

- Adopted one generic FA parser for all block/key-value formats, with raw token
  preservation so unrecognized text round-trips byte-identically (validated over
  the corpus).
- Added encoding/BOM detection, lazy document parsing, pk3 and loose-file loading,
  duplicate resolution, asset indexing, map-link parsing, and template/enum
  loading with a raw-text editor fallback.
- Deferred `.menu` script parsing (not listed as an editable format; preserved raw),
  excluded `.c`/`.h` reference code, and left form editing, grid template columns,
  vendored enums, and map-link UI for later milestones.

### M2 — templates, forms, and validation

- Generated the full `.mbch` template from the vendored mbii-foundry schema,
  including variant families (`_1.._20`), corpus-only fields, dynamic `WP_*Flags`
  / `AB_*Flags` fields, block-list extras, and the description field.
- Vendored enum metadata and added typed form editors, block-list instance lists,
  template grid columns, field validation, diagnostics, description generation,
  and both power-estimate modes (point-buy budget and tunable heuristic).
- Fixed dirty tracking, raw/form synchronization, close-time unsaved dialogs,
  revert flows, and the "Modified only" filter toggle.
- Deferred the full point-buy slot editor, advanced grid filtering, image pickers,
  and `WP_*Flags` block-list binding.
