# Enum data

Enum JSON files in this directory are loaded by `EnumDataService` and referenced
from format templates through `FieldTemplate.EnumRef`.

Current enum ids: `attributes`, `classes`, `classes_allowed`, `class_flags`,
`force_powers`, `holdables`, `jkb_campers`, `npc_classes`, `npc_move_types`, `npc_ranks`,
`npc_saber_colors`, `npc_saber_styles`, `npc_sexes`, `npc_teams`, `powerups`,
`sab_saber_colors`, `sab_saber_styles`, `sab_saber_types`, `saber_styles`, `swgl_attributes`, `swgl_lightning_colors`,
`time_periods`, `veh_rider_anims`, `veh_types`, `weapons`.

## Shape

```json
{
  "Id": "force_powers",
  "Source": "mbii-foundry schemas/enums/force_powers.json ...",
  "Values": [
    {
      "Value": "FP_HEAL",
      "Label": "Force Heal",
      "Description": "Heals the user.",
      "MaxRank": 3,
      "Levels": [
        { "Level": 1, "Name": "Level 1", "Effect": "Heals ...", "FpCost": 10 }
      ]
    }
  ]
}
```

| Property | Meaning |
| --- | --- |
| `Id` | Enum identifier matched by `EnumRef` (case-insensitive). |
| `Source` | Provenance note for the list. |
| `Games` | Optional game ids on the whole list or on one token. |
| `Mode` | Optional OpenJK loader hint on a token, `sp` or `mp`. |
| `Values` | Allowed tokens in display/validation order. |
| `Value` | Token written into game files (e.g. `FP_HEAL`). |
| `Label` | Human-readable name shown in forms and enum grid columns. |
| `Description` | Optional long description/tooltip; may contain Markdown from the source data. |
| `MaxRank` | Optional maximum level used when a field has no `MaxLevel`. |
| `Levels` | Optional per-level documentation entries. |
| `Level` | Level number (1-based). |
| `Name` | Level title. |
| `Effect` | Level description/effect text. |
| `FpCost` | Optional force-point cost. |

Optional fields omitted from the JSON stay null.

## How enums are used

- `enum` fields validate a single value against `Values`.
- `enumFlags` fields split on `|` and validate every token.
- `enumLevels` fields split on `|`, parse optional `,level` suffixes, and validate
  levels against `MaxLevel`, then `MaxRank`.
- `bitmask` fields treat numeric `Values` as powers-of-two bits (for example
  `classes_allowed`: 1, 2, 4, ...) and render one checkbox per bit; unknown bits
  in an authored value are preserved when known bits are toggled.
- Forms show `Label` with `Description` as tooltip.
- Grid columns with `Format: "enum"` resolve the stored value to its `Label`.
- Description and power estimation use labels and level metadata.

## Maintaining enum lists

Edit the JSON directly. Check tokens and rank limits against the game code.
Keep extension abilities (`EAS_*`) out of `holdables`.

## Profiles and modes

Use `Games` on a file to replace a shared list for those profiles. For example,
`weapons_openjk.json` supplies `weapons` for `ja` and `swgl`, while
`weapons.json` supplies it for `mb2`. Within a list, `Games` on a value limits
that token to the specified games. Omit either property for shared data. Use
one replacement per game and id. Unscoped lookups combine lists by token for
mixed-game corpus checks.

`Mode` on a value can be `sp` or `mp`. This adds a label in Jedi Academy and
SWGL forms. Both modes are available for editing. MB2 uses its own multiplayer
parser and ignores OpenJK mode hints. The `force_powers` enum
supplies individual powers for `.sab` restrictions, `.mbch` overrides and class
loadouts. Only `ClassInfo.forcepowers` declares `FP_ALL` in its `StandaloneValues`.
The shorthand never belongs to the shared list.

Weapon and Force choices follow the game lookup tables. SWGL can additionally
load weapon classnames at runtime, so a custom pack can supply unlisted names.
The MB2 lists exclude sentinels and include additions documented in the
[R22.0](https://community.moviebattles.org/threads/moviebattles-ii-r22-0-00-released.20063/),
[R22.2](https://community.moviebattles.org/threads/moviebattles-ii-r22-2-00-released.20108/),
[R22.3](https://community.moviebattles.org/threads/moviebattles-ii-r22-3-00-released.20139/),
[R22.5](https://community.moviebattles.org/threads/moviebattles-ii-r22-5-00-released.20188/)
and [R22.7](https://community.moviebattles.org/threads/moviebattles-ii-r22-7-00-released.20207/)
release notes. The spelling `FP_DARKRAGE` also appears in shipped FA files.

## Adding an enum

1. Create the JSON file directly and specify the game scope where needed.
2. Set `EnumRef` in the relevant template fields.
3. Verify the tokens against game code and update the enum tests.
