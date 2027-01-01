# Format templates

One JSON file per format, loaded by `Services/TemplateService.cs` (schema v1).
Formats without a template still load in the raw editor and grid, but show no
form fields. Edit all templates directly. Alongside `mbch.json`, the files `mbtc.json`,
`npc.json`, `veh.json`, `vwp.json`, `sab.json`, `jkb.json`, `scl.json`, `team.json`,
`siege.json`, `items.json`, `weapons.json`, and `wpn.json` are authored templates
(`.mbtc` team fields and class lists, `.scl` JA siege class fields, `.team` JA siege team
class slots, `.siege` JA siege map fields with named team blocks, nested objectives,
and numbered AutoMap/HelpIcons/LevelshotDesc blocks, multi-entry `.npc` and `.veh` vehicle blocks
with typed weapon/turret fields, `.vwp` vehicle weapon blocks with effect/sound/model
refs, `.sab` lightsaber blocks with typed blade, combat, effect, and sound fields,
`.jkb` bot personality files with typed AI/chat fields, weapon-weight blocks, and
raw-text attachment/chat blocks, `vector3` fields, and asset refs; `.dat` `items.json`
and `weapons.json` are filename-scoped anonymous top-level block formats; SWGL `.wpn` weapons with one block per attack, and `.itm` items). Malformed
template and enum JSON is skipped at load time and listed in a dialog at startup;
check that edited templates deserialize and pass `MbchTemplateTests` /
`TemplateServiceTests`.

## Top-level structure

```json
{
  "Format": "mbch",
  "Source": "Provenance note",
  "Games": ["mb2"],
  "Extensions": [".mbch"],
  "EntryType": "file",
  "EntryNameField": "name",
  "Header": { "Block": "ClassInfo" },
  "Fields": [],
  "Grid": { "Columns": [] },
  "Sections": [],
  "Computed": [],
  "DynamicFields": []
}
```

| Property | Meaning |
| --- | --- |
| `Format` | Template identifier (file stem by convention). Required. |
| `Source` | Free-form provenance or generation note. |
| `Games` | Game ids the format applies to (`mb2`, etc.). |
| `Extensions` | Extensions matched case-insensitively to entries. |
| `PartialFields` | Preserve unknown keys without rename or removal diagnostics for incomplete schemas. |
| `RequireQuotedScalars` | Require one or more recognized single-token quoted values, no repeated known keys and valid integer bounds for structured editing. |
| `FileNames` | Optional file names (for example `["items.dat"]`) that scope a template when several formats share an extension. Exact names win over the longest matching pattern, then extension defaults. Equal-length patterns resolve alphabetically by pattern, then by `Format`. Use one `*` at either end or immediately before the extension (for example `holster_*.cfg`). Matched case-insensitively against the entry's file name; templates without `FileNames` keep extension-only matching. |
| `EntryType` | `file` (whole file = one row) or `block` (each top-level named block = one row, e.g. `.npc`, `.veh`; with `FileNames`, anonymous blocks too, e.g. `items.dat`, `weapons.dat`). |
| `AnonymousEntries` | Marks a `block` format whose rows are anonymous top-level blocks (`.wpn`, `.itm`). Block formats with `FileNames` always work this way. File formats such as MB2 `modeldata.cfg` use one top-level form. |
| `EntryNameField` | Key inside the header block (or entry block) used as the grid display name; block entries default to the block key. |
| `EntryNameFields` | Additional entry-name keys tried in order when `EntryNameField` is unset or empty (for example `weapons.dat` checks `weapontype`, `ammo`, then `weaponclass`). |
| `LastValue` | For `file` formats: the game uses the last of several equal keys (`.efx`). `Leading` fields still use the first. |
| `Header` | `Block` naming the main block (default `ClassInfo` if absent), or `{ "TopLevel": true }` when scalar fields live at the document root (`.mbtc`) or at the root of each entry block (`EntryType: "block"`). |
| `Fields` | Field definitions for the header block and block lists. |
| `Grid` | `Columns` shown in the entry grid. |
| `Sections` | Form tabs mapping `Title` to lists of field names. |
| `Computed` | Computed/read-only fields with a `Kind`. |
| `DynamicFields` | Regex patterns binding author-invented keys to a field prototype. |

## Composing a format

Inline schema v1 files still work. Composition happens once when the format
loads. A fragment has no extension registration, grid or header of its own.
Keep the entire `Templates/` tree together when copying formats.

### Block fields

Use `FieldsRef` in place of inline child `Fields`. For example, this entry in
`mbch.json` reads [weaponinfo.json](../blocks/mbch/weaponinfo.json).

```json
{
  "Field": "WeaponInfo",
  "Label": "WeaponInfo",
  "Type": "blockList",
  "BlockName": "WeaponInfo",
  "FieldsRef": "mbch/weaponinfo"
}
```

The block file contains an object with a `Fields` array of field definitions.
Child fields may reference other blocks. Each reference is resolved relative
to `Templates/blocks/`, including nested references.

### Numbered scalar fields

```json
{
  "Field": "model_{i}",
  "Label": "Model {i}",
  "Type": "modelRef",
  "Quoted": true,
  "RefKind": "model",
  "VariantGroup": "model",
  "Repeat": { "From": 4, "To": 20 }
}
```

`Repeat` expands in place in ascending order, inclusive of both nonnegative
integer bounds, with at most 10,000 slots per range. Use `{i}` in `Field`
(required), `Label` and `Description`. Metadata is copied unchanged except for
the optional visibility range below.
Split ranges where labels, descriptions or other metadata differ. The resolved
fields exist even when the game file omits them. `Repeated` controls multiple
authored occurrences of one key and is independent of `Repeat`.

In [mbtc.json](mbtc.json), `class1` has a unique description. The remaining
classes and all 41 subclasses use ranges inside their respective parent fields.
[NPC weapons](../sections/npc/weapons.json) uses six ranges for saber slots.

### Visibility for numbered fields

On a repeated scalar, use `VisibleWhen.OneOfRange` to generate a different
list of allowed strings for each slot. For example, [SAB blades](../sections/sab/blades.json)
uses the following pattern.

```json
{
  "Field": "saberLength{i}",
  "Label": "Saber Length {i}",
  "Type": "float",
  "Min": 0,
  "Repeat": { "From": 2, "To": 7 },
  "VisibleWhen": {
    "Field": "numBlades",
    "OneOfRange": { "From": "{i}", "To": 8 }
  }
}
```

For slot 5 this produces `"OneOf": ["5", "6", "7", "8"]`. The lower bound
must be `"{i}"`. The inclusive upper bound must be an integer at least as
large as the final slot. Use either `OneOfRange` or `OneOf`. A single repeated
definition can generate at most 10,000 choices across all its slots.
SAB keeps the MB2-only eighth blade fields explicit. RGB slots retain their
SWGL restriction.

### Section fields

A section such as `{ "Title": "Saber", "FieldsRef": "mbch/saber" }` loads
[saber.json](../sections/mbch/saber.json) under `Templates/sections/`.
For a new section, a fragment with a single `Fields` array is sufficient.
Its definitions are appended to the format in section order and their expanded
names become the tab's field list.

When global field order interleaves tabs, use named `Groups` instead.
For example, a section fragment at `sections/example/stats.json` may contain

```json
{
  "Groups": {
    "health": [ { "Field": "maxhealth", "Type": "int" } ],
    "armor": [ { "Field": "maxarmor", "Type": "int" } ]
  }
}
```

Reference `example/stats` in the section and place each group exactly once in
the format's top-level `Fields` array. Group declaration order determines tab
order within the section. Placement determines global field order.
See [NPC force powers](../sections/npc/forcepowers.json) for an example
where these orders differ.

```json
[
  { "SectionPart": "example/stats#health" },
  { "Field": "name", "Label": "Name" },
  { "SectionPart": "example/stats#armor" }
]
```

Use slash-separated IDs made of letters, digits, underscores and hyphens
without the `.json` extension. Match case exactly. Missing files, linked paths,
cycles, unplaced groups, invalid ranges and duplicate field names within one
scope (case-insensitive) cause the affected format to be skipped. Other
formats still load. Omit empty child arrays and false defaults such as
`Multi`, `Quoted` and `VisibleWhen.NotEmpty` where convenient.

### Parameterized sections

Two tabs can reuse a fragment with different string parameters. For example,
[veh.json](veh.json) references [turret.json](../sections/veh/turret.json)
twice in `Sections`.

```json
[
  { "Title": "Turret 1", "FieldsRef": "veh/turret", "Parameters": { "slot": "1" } },
  { "Title": "Turret 2", "FieldsRef": "veh/turret", "Parameters": { "slot": "2" } }
]
```

The group key `turret{slot}` becomes `turret1` or `turret2`. Place the groups
with `{"SectionPart":"veh/turret#turret1"}` and
`{"SectionPart":"veh/turret#turret2"}` in the format's `Fields` array.
The field `turret{slot}Weap` becomes `turret1Weap` or `turret2Weap`. Both
remain scalar keys in the vehicle entry.

Substitution applies to group keys and the direct fields' `Field`, `Label`
and `Description` strings before `Repeat` expansion. Parameter names are
case-sensitive ASCII identifiers starting with a letter or underscore and
continuing with letters, digits or underscores. The name `i` is reserved for
`Repeat`. Supply nonempty strings without braces. Missing parameters and
duplicate expanded names cause the affected format to be skipped.

## Field definition

```json
{
  "Field": "maxhealth",
  "Label": "Max Health",
  "Type": "int",
  "EnumRef": null,
  "MaxLevel": null,
  "Multi": false,
  "Quoted": false,
  "Unquoted": false,
  "StoreEnumIndex": false,
  "Leading": false,
  "Required": false,
  "AllowBlank": false,
  "RequiredWhen": null,
  "OptionalWhen": null,
  "Unique": false,
  "UniqueIgnoreWhen": null,
  "WarningLength": null,
  "MaxLength": null,
  "Default": null,
  "Min": null,
  "Max": null,
  "Regex": null,
  "Description": "Maximum health",
  "Games": null,
  "BlockName": null,
  "Marker": null,
  "SubclassesField": null,
  "HideInForm": false,
  "RefKind": null,
  "VisibleWhen": null,
  "VariantGroup": null,
  "Fields": []
}
```

| Property | Meaning |
| --- | --- |
| `Field` | Key name in the FA document (matched case-insensitively). |
| `Label` | Form label and grid header default. |
| `Type` | Editor/validation type (see below). |
| `StandaloneValues` | Optional array of enum values for an `enumLevels` field. Each replaces the entire list and takes no level. MBCH `.mbch` and JA `.scl` `forcepowers` declare `FP_ALL`; `.scl` also declares `0`. |
| `EnumRef` | Id of an enum in `Templates/enums/` for enum-typed fields. |
| `MinLevel` | Minimum level for `enumLevels`; defaults to 1. JA `.scl` `forcepowers` uses 0. |
| `OmittedLevel` | Level the game uses for an `enumLevels` token without one; defaults to 1. The form shows it for such tokens and for unused ones. `.mbch` `attributes` uses 3. |
| `MaxLevel` | Maximum level for `enumLevels`; falls back to enum `MaxRank`. |
| `Multi` | Marks a field as accepting multiple pipe-separated values. |
| `Repeated` | The key may appear as several separate lines in one block (e.g. `.npc` `weapon` / `saberStyle`). Editors bind all lines as a pipe list and commit them back as separate lines. |
| `PerOccurrence` | Create one numbered editor per authored occurrence of a key in the current scope. Each editor keeps the exact token and its quoting. Use this instead of `Repeated` for ordered directives. |
| `Collapsible` | For `enumFlags` fields: show a one-line summary that expands into the checkbox list. Use it on tabs with many flag fields. |
| `Quoted` | New values are written quoted when the field is added. |
| `Unquoted` | Overrides type-driven quoting for new values. Use on `vector3` fields whose game loader reads three space-separated tokens from one unquoted line (`items.dat` `min`/`max`, `weapons.dat` `missileLightColor`). Existing authored quote style is still preserved. |
| `Required` | The game stops loading when this value is blank or missing, so JediEdit reports an error and refuses to save the file. Applies to scalar header fields and `blockList` fields of file-entry formats, and to each block of a block-entry format. Set it only when the game code confirms it. |
| `AllowBlank` | With `Required`: the key must be present, but the game accepts a quoted blank value (`Icon ""`). |
| `RequiredWhen` | Conditional requirement using the same condition syntax as `VisibleWhen` (for example `weaponclass` is required while `ammo` is empty, i.e. on weapon blocks but not ammo blocks). |
| `OptionalWhen` | Exempts a block from `Required` / `RequiredWhen` while the condition holds (for example the stock `WP_NONE` placeholder block). |
| `Unique` | For block-entry templates: a non-empty value must be unique within the file (case-insensitive, compared across all top-level blocks). Duplicates and missing required names block saving. |
| `UniqueIgnoreWhen` | Skips a block when checking `Unique` while the condition holds (for example the stock `WP_BOT_LASER` block that reuses `weapon_bryar_pistol`). |
| `WarningLength` | Emit a warning when the measured value exceeds this count, in `LengthUnit` (for example OpenJK's warning above 31). Warnings do not block saving. Measured untrimmed when quoted, trimmed otherwise. |
| `AllowOtherValues` | For `string` fields with an `EnumRef`: the enum values are suggestions, and other values get no warning (`.itm` `itemname`). |
| `WarningPrefix` | Emit a warning when the value does not start with this text, for names that the parser accepts but later steps of the game do not handle (`.wpn` `weaponclass`). The message ends with the field's `Description`. |
| `MaxLength` | Hard limit for a fixed allocation. Exceeding it is a major error that blocks saving (for example `weaponData.classname[32]` holds 31 bytes plus the NUL terminator). Supersedes `WarningLength` when both are exceeded. Measured in `LengthUnit`. |
| `LengthUnit` | Unit of `MaxLength` / `WarningLength`: `"bytes"` counts the value encoded in the file's encoding (the C loader reads file bytes into fixed char buffers, so only these fields change meaning for non-ASCII text; UTF-16 files still count characters), `"characters"` (the default) counts UTF-16 code units. |
| `StoreEnumIndex` | For `enum` fields: the editor shows `EnumRef` tokens, but the document stores the selected option's zero-based index (profile-filtered enum order). Used by `weapons.dat` `ammotype`, which displays `AMMO_*` values and writes the numeric `ammo_t` index. |
| `Leading` | The game expects this key first in its block (`weapons.dat` `weapontype` / `ammo`). A new value is inserted before the existing keys, and diagnostics warn when another key comes first. |
| `Aliases` | Other names the game accepts for the same key or block. An edit keeps the authored one. |
| `SpaceSeparated` | For `enumFlags` fields: spaces separate the flags instead of pipes. Clearing the last box removes the key. |
| `MaxTokens` | For `enumFlags` fields: how many flags the game reads from one line. |
| `Default` | Default value metadata for new entries. |
| `Min` / `Max` | Numeric validation bounds for `int`, `float`, `vector3` components, and `bitmask`. |
| `WarningMin` / `WarningMax` | Advisory numeric bounds for limits that exist only as text (AUD-10): outside them the validator warns, never errors, and the value is kept (ForceInfo hand-shader colours 0–255). Pair them with a `Description` that states the usual range. Do not use them where shipped files author wider values (`.mbch` custom tints describe 0–1 but ship values above 1, so they stay unlimited). |
| `BladeColor` | For the dual-mode `.mbch` blade-colour `float` fields: a whole-number token names a fixed colour, while a token with a decimal point is a hue that should stay within 0–1, so only decimals outside it warn (AUD-10). `1` and `1.0` stay different tokens. |
| `NumberListCount` / `NumberListSeparator` / `NumberListAllowOmitted` | For `string` fields holding a fixed-count number list (AUD-10): siege `rect`/`mappos` (4, space), `.mbch` `rank*` fields (3, comma, omitted slots allowed) and jetpack offsets/angles (3, comma). A wrong count or a non-number component warns; `WholeNumbers` applies to components too. Extra spaces around the separator are accepted. |
| `NumericEnum` / `WarnUnknownNumericValue` | For `int` fields whose `EnumRef` values are decimal numbers stored as the token (AUD-21): the form offers the named numbers in a dropdown, unknown numbers and leading zeros (`01`) keep their authored token, and no canonical-value fix is offered. `WarnUnknownNumericValue` makes unknown numbers warn (`typeCharge`); without it they pass silently because the list is known incomplete (`MBSpecialWeapon`). |
| `Relations` | Advisory connected-field notes (AUD-22). Each relation has `When` and optional `AndWhen` conditions (`Field` omitted tests this field; `Equals`, `OneOf` — where `""` matches a missing value — `Empty`, `NotEmpty`, `GreaterThan`, `EqualsNumber`, which matches only an explicit numeric value), a `Message`, and an optional `JumpTo` field the note links to. With `FallsBackTo` (optionally `JumpTo` too) the relation instead reports the empty slots of this field's `NumberListCount` list and the base field's current value (`.mbch` `rank*` fields). Conditions resolve inside the field's own section, block or block-list instance first. Notes never write or remove values. |
| `Regex` | Pattern that the whole value must match, ignoring case. Other values are errors that quote the `Description`, so describe the format there. |
| `Description` | Tooltip/help text; copied from enum metadata where available. |
| `Games` | Optional list of game ids (`ja`, `mb2`, `swgl`) that restrict the field to matching profiles. Fields with a non-empty `Games` list (for example `["mb2"]` for Movie Battles II-only properties) stay in diagnostics and raw editing but are hidden in the form unless the active profile's game id matches. On a top-level `block` or `blockList` it hides the whole tab. |
| `BlockName` | Block prefix for `blockList` fields (e.g. `WeaponInfo`) or exact block name for `block` / `classList` fields (e.g. `Classes`). For `rawBlockList` fields without a `Marker`, the block-name prefix to list. |
| `BlockNames` / `MaxBlocks` | For `repeatedBlocks` fields: the names a block may have, and how many blocks the game keeps. |
| `AppliesTo` | For fields inside `repeatedBlocks`: the block names that use the field. Other blocks show it only if the file already has it. |
| `BlockNamesFrom` | For top-level `blockList` fields: name of a block whose key values name the listed blocks instead of matching a `BlockName` prefix (`.siege` `Teams` `team1`/`team2` name the team blocks). Those blocks cannot be added or removed from the form. |
| `HeaderValue` | For `block` fields inside an entry: the name after the block's key, such as `main` in `attackDefinition main { }`. See [Named blocks](#named-blocks-inside-an-entry). |
| `ComponentLabels` | For `vector3` fields: three names shown instead of X, Y and Z. |
| `WholeNumbers` | For `vector3` fields: the game reads integers, so decimals are errors. For `NumberListCount` fields the same applies as a warning per component. |
| `StartIndex` | For `blockList` fields: number of the first block the game reads. Defaults to 0 (`WeaponInfo0`); siege objectives start at 1. |
| `Numbering` | For `blockList` fields. Omit it when the game stops at the first missing number: removing a block renumbers the later ones, and gaps are reported. `fixed` reports gaps but never renumbers, for blocks that other files refer to by number (`Objective1`). `sparse` does neither. |
| `Marker` | For `rawBlockList` fields: top-level key or block that precedes the raw blocks to edit (e.g. `.jkb` chat groups after `BEGIN_CHAT_GROUPS`). |
| `SubclassesField` | For `classList` fields: name of the hidden `blockList` field supplying subclass block/key configuration. |
| `HideInForm` | Keeps a field (for example `SubclassesForClass`) out of its own form tab when another editor owns it; validation and diagnostics still read it. |
| `RefKind` | Asset kind for ref fields (`model` for player model names, `modelPath` for full model paths, `skin`, `shader`, `sound`, `effect`, `file`, `saber`, `npc`, `veh`, `vwp`, `weapon`, `team`, `mbch`, `scl`). Also `image`, `images` (animated maps: a frame rate, then images) and `sky` for shader directives. `mapTarget` suggests entity target names from a siege map’s .ent or BSP and completes the current pipe-separated segment. Every kind except `file` and `mapTarget` gives the field a **Go to** button, whatever its type. The References tab only searches kinds that name an entry of the file list: `mbch`, `scl`, `team`, `saber`, `npc`, `veh`, `vwp`, `weapon`, `shader` and `effect`. Enum values are not references, use `EnumRef` for them. `weapon` is the exception: with an `EnumRef`, the field takes the listed tokens and the `weaponclass` of any loaded weapon. An `enum` only takes classes that start with `weapon_`, like the game's item tags. Without `RefKind`, `modelRef`, `skinRef`, `shaderRef`, `soundRef` and `effectRef` use the kind their type implies. |
| `AssetRoles` | Optional array of [category IDs](../asset-categories/README.md) for model and effect references. For example, `"AssetRoles": ["saber", "impact"]` classifies the referenced effect under both roles. Classification reads matching raw keys at any depth in this format, including fields from composed sections and blocks. Filename-scoped templates apply only to the declared files. |
| `SharedAssetRoles` | Set to true for legacy keys whose meaning carries across all formats declaring asset roles. Format-specific roles take precedence. Leave this off for ambiguous keys such as `impactFX`, which denotes a vehicle effect in VEH and a weapon impact in VWP. |
| `RefGames` | Games in which `RefKind` applies. Elsewhere the field works as if it had none. |
| `VisibleWhen` | Conditional visibility rule for the form. |
| `VariantGroup` | Enables slot chaining (`model_2` only visible when `model_1` is filled). |
| `Fields` | Child field definitions for `block`, `anonymousBlocks`, `blockList` or `classList`. |

### Field types

| Type | Editor | Validation |
| --- | --- | --- |
| `string` | Text box | No double quotes. With `EnumRef`, a value that is not in the list or in `StandaloneValues` is a warning |
| `int` | Text box | Integer, `Min`/`Max` |
| `float` | Text box | Finite float, `Min`/`Max` |
| `vector3` | Three text boxes (`X`, `Y`, `Z`) | Exactly three space-separated finite floats, each within `Min`/`Max`; committed quoted unless `Unquoted: true` |
| `range` | Two number boxes | One or two finite floats, each within `Min`/`Max`. An omitted second value stays omitted |
| `vectorRange`, `colorRange` | Two sets of three number boxes, for colours with swatches | Three or six finite floats, each within `Min`/`Max` |
| `list` | One text box per name | The names of all matching keys and `key [ ... ]` lists, combined |
| `bool` | Checkbox | `0`, `1`, `true`, `false`, or any finite numeric qboolean token |
| `enum` | Dropdown | Value must be in `EnumRef`; with `StoreEnumIndex: true` the stored integer must be a valid index in the profile-filtered enum list |
| `enumFlags` | Checkbox list | Every pipe token must be in `EnumRef`. Unless `Repeated`, a lone `0` means none and is written when the last box is cleared |
| `enumLevels` | Checkbox list + level box | Token in `EnumRef`, level >= `MinLevel` (default 1) and <= `MaxLevel` / `MaxRank` or one standalone value |
| `bitmask` | Checkbox per numeric enum bit | Integer, `Min`/`Max`; enum values must be powers of two |
| `multilineString` | Multiline text box | No double quotes |
| `modelRef`, `skinRef`, `shaderRef`, `soundRef`, `effectRef`, `fileRef` | Text box + autocomplete | No double quotes (`vwp` suggests `.vwp` vehicle weapon names, `npc` suggests `.npc` blocks, `veh` suggests `.veh` blocks, `sab` suggests `.sab` saber blocks) |
| `directive` | Single-line argument text | Preserves existing quoting, writes new arguments unquoted and removes the line when cleared |
| `presence` | Checkbox | Checked writes a bare key, unchecked removes it |
| `block` | Form tab editing one named block's child fields | Applies child `Fields` to the exact `BlockName` block |
| `anonymousBlocks` | One numbered tab per anonymous child in document order | Applies child `Fields` within the selected entry or header scope |
| `repeatedBlocks` | One numbered tab per top-level block named in `BlockNames`, in file order, with buttons to add, copy, move and remove | Applies child `Fields`. Child fields of type `block` are single nested blocks, shown as groups |
| `blockList` | Instance list tab | Applies child `Fields` to each block with `BlockName` prefix |
| `rawBlockList` | Raw-text tab with one multiline editor per matched block | Edits the block's inner lines verbatim; untouched blocks keep their original tokens |
| `forceInfo` | Interactive `.jkb` force-power editor | Parses `rank-side-18 digits` in OpenJK `FP_*` order into rank/side/level controls and rebuilds the packed 22-character value on edits |
| `classList` | Nested class/subclass list tab plus icon preview tab | Applies child `Fields` to existing keys and links `SubclassesField` blocks; existing keys only, with add/drag/remove actions |

Empty values are allowed and skip type validation. New values are written in the
form the template specifies (`Quoted`/`Unquoted`), while existing untouched tokens retain
their authored quoting and formatting.

Anonymous top-level blocks are rows only when a `block` template sets
`FileNames`, as `items.dat` and `weapons.dat` do so both can share the `.dat`
extension, or `AnonymousEntries`, as `.wpn` does. Such a file keeps one row while it has no blocks. Row identity uses the
top-level block index; edits target the exact block and preserve surrounding
comments and whitespace.

### Anonymous stages and ordered directives

For a block-entry material template, include this field in the template's
root `Fields` list. Existing stages become Stage 1, Stage 2 and so on.

```json
{
  "Field": "Stages",
  "Label": "Stage",
  "Type": "anonymousBlocks",
  "Default": "map $whiteimage",
  "Fields": [
    { "Field": "map", "Type": "directive" },
    { "Field": "tcMod", "Label": "Modifier", "Type": "directive", "PerOccurrence": true }
  ]
}
```

Each stage numbers its own modifiers from one. Matching ignores key case.
Editing Modifier 2 keeps the first modifier, intervening lines, comments
and original key spelling intact. A `directive` with `PerOccurrence` adds a
trailing empty editor for appending another occurrence. Other per-occurrence
fields only show existing values. The optional `anonymousBlocks` default
initializes a newly added stage with one directive. Duplicating a stage
copies its actual contents.

### Conditional visibility

```json
{ "VisibleWhen": { "Field": "MBClass", "OneOf": ["MB_CLASS_JEDI", "MB_CLASS_SITH"] } }
```

`VisibleWhen` clauses all must hold when present:

- `Field` — name of the field whose current value is tested.
- `Equals` (JSON property `Equals`) — case-insensitive equality.
- `OneOf` — case-insensitive match against any listed value.
- `NotEmpty` — value must be non-blank after trimming.
- `Empty` — value must be absent or blank after trimming.

Hidden fields keep their document values and pending edits; they are not committed
unless edited.

`VariantGroup` chains numbered fields in one family: slot 1 is always visible, and
slot N is visible only while slot N-1 is non-empty (for example `model_1`,
`model_2`).

## Block and block lists

A `block` field edits a single named top-level block:

```json
{
  "Field": "Info",
  "Label": "Info",
  "Type": "block",
  "BlockName": "Info",
  "Fields": [
    { "Field": "title", "Label": "Title", "Type": "string", "Quoted": true }
  ]
}
```

### Named blocks inside an entry

In a block-entry format, `HeaderValue` binds a `block` field to a child block by the name after
its key. [wpn.json](wpn.json) has one such field per attack, all with the fields of
[attack.json](../blocks/wpn/attack.json):

```json
{
  "Field": "scoped_main",
  "Label": "Scoped Main Attack",
  "Type": "block",
  "BlockName": "attackDefinition",
  "HeaderValue": "scoped_main",
  "FieldsRef": "wpn/attack"
}
```

Each field always has a tab. Without a matching block the tab is empty, and its first value adds
the block to the entry. If a name appears more than once, the form edits the last one. Conditions
such as `VisibleWhen` look a field up by key only, so do not use them on fields that several of
these blocks share.

A `classList` field edits a class block and its numbered subclass blocks as one
nested list (`.mbtc` `Classes` / `SubclassesForClassN`):

```json
{
  "Field": "Classes",
  "Label": "Classes",
  "Type": "classList",
  "BlockName": "Classes",
  "SubclassesField": "SubclassesForClass",
  "Fields": [
    { "Field": "class1", "Label": "Class 1", "Type": "fileRef", "RefKind": "mbch", "Quoted": true }
  ]
}
```

Only keys present in the file are listed, key numbers address fixed slots so
missing classes/subclasses can be added, and subclasses can be moved between
classes. The referenced `SubclassesForClass` field remains a normal
`blockList` (for validation/diagnostics) with `"HideInForm": true` so it does not
get its own tab. A `classList` also adds a **Preview** tab showing resolved
icons for each class and subclass (`.mbch` `uishader` images from loaded pk3s or
loose game folders; TGA icons are decoded for display).

A `blockList` field describes repeated top-level blocks:

```json
{
  "Field": "WeaponInfo",
  "Label": "Weapons",
  "Type": "blockList",
  "BlockName": "WeaponInfo",
  "Fields": [
    { "Field": "WeaponToReplace", "Label": "Replace", "Type": "enum", "EnumRef": "weapons" },
    { "Field": "WeaponName", "Label": "Name", "Type": "string", "Quoted": true }
  ]
}
```

Matching blocks use the `BlockName` prefix (`WeaponInfo0`, `WeaponInfo1`, ... or
`SubclassesForClass1`, `SubclassesForClass2`, ...). The form lists existing
instances in authored order and provides add/remove actions. New instances take
the first free number from `StartIndex` and are appended, styled after the last
existing sibling. `Numbering` controls what happens to later blocks on removal.
A `blockList` may also appear inside a `block` or another `blockList` field's
`Fields`; its child blocks are matched within that parent block's direct
children (`.siege` `AutoMap0..N` inside `AutoMap`, and `Objective1..N` inside each
team block). Set `BlockNamesFrom` on a top-level `blockList` to list blocks named by
another block's values (`Teams` `team1`/`team2` → team blocks); add/remove is hidden
for those name-sourced lists.
`RefKind: "mbch"` autocompletes class slots from the names of loaded `.mbch`
files; `RefKind: "team"` autocompletes loaded `.team`/`.mbtc` file stems and names.

A `rawBlockList` field edits blocks whose contents are free-form lines rather
than fixed keys:

```json
{
  "Field": "ChatGroups",
  "Label": "Chat",
  "Type": "rawBlockList",
  "Marker": "BEGIN_CHAT_GROUPS",
  "Description": "Chat response groups after BEGIN_CHAT_GROUPS."
}
```

With `BlockName` instead of `Marker`, every top-level block whose key starts with
that prefix is listed (for example `.jkb` `EmotionalAttachment` blocks). Each
block opens as a multiline editor containing its inner text; committing a changed
editor reparses the replacement lines into that block, while clean editors never
change the document.

## Grid columns

`Grid.Columns` entries have `Field`, `Header`, and `Format`:

| Format | Behaviour |
| --- | --- |
| `plain` | Raw document value from the header block |
| `number` | Displays the value as written (used for numeric sorting) |
| `enum` | Resolves the value to its enum `Label` |
| `count` | Counts real pipe-separated loadout tokens (excludes empty, `0`, `WP_NONE`) |
| `computed` | Runs the matching computed resolver (`powerEstimate` is supported) |

## Computed fields

Each grid column with `"Format": "computed"` needs a matching `Computed`
entry. `Field` links the two, `Kind` selects the calculation and `Label`
describes it. Missing, duplicate or unsupported mappings cause a template
load error. The kinds
`mbchPower`, `sclPower`, `npcPower`, `vehPower` and `wpnPower` resolve `powerEstimate` for the grid from
`PowerEstimate`. The WPN grid also uses `mainDamage`, `mainFireTime` and
`damagePerSecond` for resolved inputs and the independent damage rate.

## Dynamic fields

`DynamicFields` bind keys invented by real-world files to an editor prototype:

```json
{
  "Pattern": "^(WP|AB)_[A-Za-z0-9_]+Flags$",
  "Field": {
    "Field": "WP_*Flags",
    "Label": "Unrecognized weapon or ability flags",
    "Type": "enumFlags",
    "EnumRef": "weapon_flags",
    "Multi": true
  }
}
```

Patterns are case-insensitive regular expressions. Matching fields show their
prototype label, type, enum references, and description, while the raw token layer
keeps the actual key and all untouched bytes intact.

## Sections

`Sections` orders the header-block fields into form tabs:

```json
{ "Title": "Stats & Balance", "Fields": ["maxhealth", "maxarmor", "forcepool"] }
```

Fields not listed in a section are not shown in the form but remain editable in
the raw tab.

## Adding or changing a template

1. Add or edit the JSON file under `Templates/formats/`.
2. Reuse `EnumRef` values from `Templates/enums/` instead of hard-coded lists.
3. Keep field names matching the game's keys exactly; matching is
   case-insensitive but diagnostics show authored keys.
4. Run `dotnet test JediEdit.sln` and include a non-canonical round-trip test for
   new field types.
5. Check types and allowed values against game code and update template tests.
