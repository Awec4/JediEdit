# Asset categories

JediEdit loads these definitions alongside the format templates at startup. Edit the
JSON and restart the application. In a source checkout, build again to copy changes
to the output folder. Filters affect browsing and suggestions only. A field can still
hold a value that doesn't match its selected category.

## Adding a category

For example, to classify models under `models/droids/`, add this item to
`Categories` in [models.json](models.json).

```json
{ "Id": "droid", "Label": "Droids" }
```

Add this rule before the shared folder include if it should win over a map folder.

```json
{ "Category": "droid", "When": { "PathPrefix": "models/droids/" } }
```

To classify shader names the same way, declare the ID in [shaders.json](shaders.json)
and put the rule in [shared/model-folders.json](shared/model-folders.json) instead.
Each type can give the same ID a different label.

## Definition files

Each top-level JSON file defines one supported type. Use the bundled files as examples.
Property names and IDs are case-sensitive.

| Property | Meaning |
|---|---|
| `Version` | Schema version 1. |
| `Id` | Selects the analysis code for `model`, `shader` or `effect`. A new analysis type requires code. |
| `Label`, `Order` | Unique browser type label and numeric sort order. The browser adds **All assets**. |
| `RefKinds` | Reference kinds that offer these categories in pickers. `model` accepts bare player or vehicle folders. `modelPath` accepts paths. |
| `EntryExtensions` | Lowercase extensions with a leading dot for grid entries and browser documents. Use an empty array for models. |
| `PathExtensions` | Optional browser extensions for model files or shader images classified by path. |
| `Categories` | Ordered array of unique IDs and labels. The UI adds **All categories** first. |
| `MatchMode` | `First` stops at the first matching primary rule. `Accumulate` combines all matches. |
| `Fallback` | Category ID for an unclassified asset. |
| `Rules` | Primary rules in evaluation order. |
| `FallbackRules` | Optional first-match rules for unresolved models and shaders. |
| `SharedFields` | Optional map from extra raw field names to role ID arrays. Used for legacy spellings without an editable field. |

An include such as `{"Include":"shared/model-folders"}` expands the named file's
`Rules` in place. The name after `shared/` accepts ASCII letters, digits, hyphens and
underscores. Each included category must exist in every type that uses the file.

## Conditions

A rule has one `Category`, a nonempty `When` object and optionally an `Unless` object.
Every condition in `When` must match. A matching `Unless` excludes the rule.
A string array within a condition means any listed value. Use separate rules to
express alternatives across different conditions.

Paths are trimmed, lowercased and use forward slashes without a leading slash.
Effect paths also drop `effects/` and `.efx`. Use lowercase comparison strings.

| Condition | Input |
|---|---|
| `PathEquals`, `PathPrefix`, `PathSuffix`, `PathRegex` | Normalized full path. |
| `NameEquals`, `NamePrefix`, `NameSuffix`, `NameContains`, `NameRegex` | Last path component. |
| `ModelFolder`, `ModelFolderSuffix` | First component below `models/`. |
| `GraphicsPrefix` | Path beginning at the first nested `gfx/` directory if present, otherwise the full path. |
| `Primitive`, `Field` | Effect block type and field key. Plural resource fields use `shader`, `model` and `sound`. |
| `ValueEquals`, `ValuePrefix`, `ValueContains` | Normalized field or list value. Shader paths drop image extensions and `emitfx` uses the effect path convention. |
| `ResourceEquals`, `ResourcePrefix`, `ResourceSuffix`, `ResourceContains` | Last component of the normalized field value. |
| `Fact` | One named check supplied by profile or document analysis. |

Regex conditions take one .NET non-backtracking pattern with a 100 ms match timeout.
Use JSON escaping for backslashes. A timed-out match contributes no evidence.

The `primitive` fact matches the block itself and skips its fields. Other supported facts are `vehicleFolder`, `mapFolder`, `lightmap`, `terrainMask`,
`hasMuzzleSibling`, `hasSaberSibling`, `vehicleModel`, `bounce`, `useModel` and
`unclassified` (no reference or earlier primary match). Use `mapProp` only in
`FallbackRules` because archive discovery itself checks primary model rules.

## Evidence and precedence

- Direct weapon model references take priority over folders. Vehicle references
  distinguish vehicle and player directories. Unresolved static models can use
  companion files in the same archive without opening binary files.
- A shader path takes priority over fallback rules and stage images. The resolver
  follows stage images once. Conflicting stage categories yield the fallback.
- [effects.json](effects.json) combines reference roles and primary matches.
  `ContentRules` accumulate hints from each primitive and its fields in the winning
  effect definition. `ShaderHints` and `EmitterHints` use the first matching rule
  per shader or emitter model. Only `SupplementalRoles` can augment a known role
  with content hints. Direct effect links can supply roles one hop away.

## Combining effect evidence

`EvidenceRules` use `Id`, `When` and optional `Unless`. Matching observations are
collected across all primitives and fields of one effect. Multiple rules can set
the same ID. A rule with `"Fact": "primitive"` runs at block level.

`Combinations` run in order after collecting content hints. Each requires a
`Category` and a nonempty `All` array of observation IDs. Optional `None` excludes
a match if any listed observation is present. Optional `Hints` requires all listed
category IDs in the accumulated hints. `Exclusive` replaces those hints and stops
the combinations. The supplemental role filter still applies afterward.

For example, the shipped charge rule requires both a glow texture and a warmup
name. To recognize another glow suffix, edit the `glow` observation in
[effects.json](effects.json). To add a second way of recognizing warmups, add
another observation with ID `warmup`. Custom effects can omit these sections
and use their own category IDs.

`Links` assigns a `Category` to an effect named by a field. `When` must include
`Field`. Optional `FromRoles` matches any listed primary or reference role of
the caller. `FromNameSuffix` limits callers by normalized name. A linked target
must have a loaded definition and no primary or reference role. Links never chain.

## Map and stage settings

- In [models.json](models.json), `Maps.FolderMinimum` and `ArchiveMinimum` set
  minimum map suffix lengths for folder matching and same-archive evidence.
  `LightmapMarker` identifies external lightmaps under `maps/`. Defaults are
  5, 3 and `/lm_`. Shader map checks share these settings.
- In [shaders.json](shaders.json), `StageDefaults` maps special stage inputs to
  category IDs used when no ordinary stage supplies a category. A null value
  ignores the input. `TerrainShader` substitutes the root image stem for
  `{name}` when checking the `terrainMask` fact. Limit the image extension with
  `PathSuffix` in the rule.
- Keep extension mappings unique across types. Category labels must be unique
  within a type. Effect sections, shader settings and model settings are checked
  against the declared type.

Use [format field roles](../formats/README.md) to describe what a reference means.
The loader reports invalid roles, duplicate IDs, malformed patterns, unknown conditions,
missing includes and cycles through the startup template diagnostics. A failed type
doesn't prevent ordinary browsing. Run `./tools/test.ps1 AssetCategory` for synthetic
classification and catalog tests.
