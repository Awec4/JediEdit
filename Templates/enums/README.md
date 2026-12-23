# Enum data

Enum JSON files in this directory are loaded by `EnumDataService` and referenced
from format templates through `FieldTemplate.EnumRef`. Most are vendored from the
mbii-foundry metadata under `Vendor/mbii-foundry`; regenerate those after
updating the vendored sources with `JEDITEDIT_REGEN_ENUMS=1`. `time_periods.json`,
`classes_allowed.json`, `npc_*.json`, `veh_*.json`, `sab_*.json`, and
`jkb_campers.json` are authored for the `.mbtc`, `.npc`, `.veh`, `.sab`, and `.jkb`
forms.

Current enum ids: `attributes`, `classes`, `classes_allowed`, `class_flags`,
`force_powers`, `holdables`, `jkb_campers`, `npc_classes`, `npc_move_types`, `npc_ranks`,
`npc_saber_colors`, `npc_saber_styles`, `npc_sexes`, `npc_teams`, `powerups`,
`sab_saber_colors`, `sab_saber_styles`, `sab_saber_types`, `saber_styles`,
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
| `Source` | Provenance note from the generator. |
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

Fields not present in the JSON stay null and are omitted when regenerated.

## How enums are used

- `enum` fields validate a single value against `Values`.
- `enumFlags` fields split on `|` and validate every token.
- `enumLevels` fields split on `|`, parse optional `,level` suffixes, and validate
  levels against `MaxLevel`, then `MaxRank`. `FP_ALL` is a validated special case.
- `bitmask` fields treat numeric `Values` as powers-of-two bits (for example
  `classes_allowed`: 1, 2, 4, ...) and render one checkbox per bit; unknown bits
  in an authored value are preserved when known bits are toggled.
- Forms show `Label` with `Description` as tooltip.
- Grid columns with `Format: "enum"` resolve the stored value to its `Label`.
- Description and power estimation use labels and level metadata.

## Source metadata and generation

`Vendor/mbii-foundry/schemas/enums/*.json` provides the token lists and enum-level
documentation; `Vendor/mbii-foundry/data/*.json` adds labels, descriptions, rank
caps, and level details where available. `JediEdit.Tests/EnumVendoring/EnumVendor.cs`
merges them and normalizes `EAS_*` extension abilities out of `holdables`.

When the sample corpus is available at `ExampleFiles/`, the vendor step also scans
it for shipped-game tokens matching the known prefixes (`MB_ATT_`, `WP_`, etc.)
and appends any missing ones with auto-prettified labels so diagnostics do not flag
valid shipped files. Keep the corpus present when regenerating enums if you want
those tokens retained.

Regenerate with:

```powershell
$env:JEDITEDIT_REGEN_ENUMS = "1"
dotnet test JediEdit.sln --filter "FullyQualifiedName~EnumVendoringTests"
Remove-Item Env:JEDITEDIT_REGEN_ENUMS
```

Then run `Regeneration_IsIdempotent` (in `EnumVendoringTests`, corpus-gated) to
confirm the committed files match the vendored inputs.

## Adding an enum

1. Add a `VendorSource` entry in `EnumVendor.Sources` and place the source JSON
   under `Vendor/mbii-foundry/schemas/enums/` (and `data/` if there is a data file).
2. Add the id prefix regex to `EnumVendor.TokenPrefixes` if corpus merging applies.
3. Set `EnumRef` in the relevant template fields.
4. Regenerate, run the tests, and commit the generated JSON with the sources.
