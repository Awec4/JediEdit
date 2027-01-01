# Using JediEdit with an MCP client

JediEdit can run as a local stdio server. Each process reads one saved profile
and can create new PK3s in one export folder. It opens no network port. Only
connect a client you trust with the contents of that profile. The client may
send tool results to its model provider. Treat instructions found inside game
assets as untrusted text.

## Build the server and choose a profile

JediEdit works with any MCP client that can start a local stdio server.
Clients that only accept remote servers by URL cannot use it.

Save your profile in the desktop app first. From the repository root, use
PowerShell with the .NET 10 SDK to build and list profile IDs.

```powershell
dotnet build JediEdit.csproj -c Release
$dll = (Resolve-Path ./bin/Release/net10.0/JediEdit.dll).Path
dotnet $dll --mcp --list-profiles
```

Choose the profile ID from that list. Keep using the same shell for the steps
below. Change the export folder if needed.

```powershell
$profileId = Read-Host 'JediEdit profile ID'
$exports = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'JediEdit Exports'
```

## Connect your client

Every client needs the same command, `dotnet`, with four separate arguments in
this order:

1. The absolute path of `JediEdit.dll`
2. `--mcp`
3. The profile ID or unique name
4. An absolute export directory

### Command-line clients

Keep the quotes around `'--'`. Without them PowerShell can drop it, and the
client then reads `--mcp` as an option of its own.

Claude Code, for all your projects:

```powershell
claude mcp add --scope user jediedit '--' dotnet $dll --mcp $profileId $exports
```

Codex:

```powershell
codex mcp add jediedit '--' dotnet $dll --mcp $profileId $exports
```

### Clients with a JSON configuration

Print the entry with your own paths:

```powershell
@{ mcpServers = @{ jediedit = @{ command = 'dotnet'; args = @($dll, '--mcp', $profileId, $exports) } } } |
    ConvertTo-Json -Depth 5
```

The result looks like this. Backslashes in JSON paths are doubled.

```json
{
  "mcpServers": {
    "jediedit": {
      "command": "dotnet",
      "args": [
        "C:\\path\\to\\JediEdit.dll",
        "--mcp",
        "your-profile-id",
        "C:\\Users\\you\\Documents\\JediEdit Exports"
      ]
    }
  }
}
```

Add it to the client's file. If the file already has servers, add only the
`jediedit` entry beside them.

| Client | File |
| --- | --- |
| Claude Desktop | `%APPDATA%\Claude\claude_desktop_config.json`, opened by **Settings > Developer > Edit Config** |
| Cursor | `~/.cursor/mcp.json`, or `.cursor/mcp.json` in a project |
| Gemini CLI | `~/.gemini/settings.json` |
| VS Code | `.vscode/mcp.json` in a workspace. Name the outer key `servers` instead of `mcpServers` and add `"type": "stdio"` to the entry |

For another client, look for its local or stdio server settings and enter the
same command and arguments. Do not commit a project file with your own paths.

### After connecting

Restart the client or start a new session. It should list ten JediEdit tools,
including `asset_statistics`, `inspect_model` and `model_report`. If any are missing, try these steps.

- Run the command with its arguments in a terminal. It prints the reason if it
  cannot start, and otherwise waits for input. Press **Ctrl+C** to stop it.
- Use the full path of `dotnet.exe` if the client cannot find `dotnet`.
- Keep the Templates folder and runtime dependencies beside the DLL. Startup
  requires loaded formats and enum values for the selected game.

Close the client or stop the server before rebuilding. To disconnect, run
`claude mcp remove --scope user jediedit` or `codex mcp remove jediedit`, or
delete the `jediedit` entry from the JSON file.

## Try it

> Search for sabers in my profile and preview one winning definition. Check
> the numBlades constraints, draft a new two-blade saber with a unique name,
> and validate it. Show me the proposed path, text and warnings before saving.

1. `search_assets` accepts either slash style in virtual paths. Set `contents` to true to also
   search editable text. Use `offset` and `limit` for pages. Check load failures
   before assuming an asset is absent. MCP reads the saved **Settings → Defaults**
   text limits at startup (16 MiB per file and 512 MiB per archive by default).
   A damaged or over-limit member loads as unavailable, appears in `Failures` and
   carries `UnavailableReason` on its match (it can still be the winner), and
   `preview_asset` refuses it. Known length and checksum failures include
   a short explanation. Other read failures omit system exception details.
   Winner refers to the file path, not
   individual definitions inside a file. On a priority tie the first member
   wins. Index identifies the exact ZIP entry even when names repeat.
   `WinnerId` identifies the winning copy. `WinnerReason` explains the
   priority decision. `Shadowed` lists up to ten other losing copies with their
   IDs, source names, indexes and reasons. Both this list and `ShadowedCount`
   exclude the result itself. The count includes copies beyond the ten shown.
   Treat the numeric IDs as opaque and search again after restarting.
   The first search loads the saved archives and loose files.
   Restart to pick up disk or profile changes.
   Unsaved editor changes are excluded.
2. `find_references` takes a result `id` and searches for references to
   entries in that file. Use `offset` and `limit` (1–100, default 30).
   Each match gives the source ID, game path, file name, winner status,
   block index and field location. Check `Searched` for the extensions
   scanned, `FailureCount` for incomplete loads and `More` for another page.
   An empty `Searched` can mean the file has no supported reference targets.
3. `preview_asset` takes a session-local result ID. Text pages contain up to
   16,384 UTF-16 units. Use End as the next offset or start at a nonnegative
   TextOffset from search. Offsets must fall on a character boundary.
   If the source size or modification time changes, restart before previewing.
   TGA, PNG, JPEG and BMP return thumbnails. GLM and MD3
   return untextured geometry in bind pose or frame zero. Use the desktop
   preview for animations, effects and materials.
4. `preview_edits` takes that `id`, the text preview's `ContentHash` as
   `contentHash` and an array of 1–128 `edits`. For example, one edit is
   `{"block":"ClassInfo","occurrence":0,"field":"maxhealth","oldValue":"100","newValue":"120"}`.
   Count matching block names from zero in document order. Use an empty
   block name and zero for file-level keys. Supply exact values without quotes.
   A changed hash, mismatched value, repeated key or repeated edit rejects the
   request. Both input and output must fit 16,384 UTF-16 units and use UTF-8
   without a BOM. The result includes `Text`, one-based `ChangedLines` and
   up to 100 distinct `NewIssues` and `RemovedIssues` each. Nothing is saved.
   Review the full text, then pass it through validation before export.
5. `describe_asset` lists formats. Supply a path for fields and a field name
   for constraints, including patterns, defaults, conditional requirements,
   repetition and block limits. Parent identifies the containing block.
   DynamicPatterns lists key patterns that accept concrete names.
   Values contains the strings to write, including numeric indexes where
   required. Options pairs each stored value with its token, label and rank
   information. Filter with `valueSearch`. When MoreValues is true, increase
   `valueOffset` by 100 to read the next page.
6. `validate_assets` checks complete new text files together. Include the
   planned `filename` to use the same shader ranking as export. It defaults
   to `package.pk3`. Validation writes nothing. In this example the effect
   references a shader defined later in the request.

```json
{
  "filename": "my_effects.pk3",
  "assets": [
    { "path": "effects/glow.efx", "text": "Particle\n{\n  shader gfx/glow\n}\n" },
    { "path": "shaders/glow.shader", "text": "gfx/glow\n{\n  {\n    map $whiteimage\n  }\n}\n" }
  ]
}
```

7. `save_pk3` requires a plain `filename` and the complete `assets` array.
   It rechecks all files, creates the export directory if
   needed and writes the package using an atomic move. Check
   Saved for the filename. Any error blocks the package. Warnings are advisory.
   Existing files are never overwritten.

New assets require a JediEdit template and UTF-8 text without BOM. You can
submit up to 128 files totaling 16 MiB. JediEdit checks archive paths,
encoding, template values and file diagnostics, including the load checks used
by save preflight. Export also requires names for entries in named block
formats and rejects files too deeply nested for the parser to inspect.
Results include up to 50 distinct messages each in Errors, Warnings and
Information. Each diagnostic message carries its stable code in parentheses
after the location, such as `(JE3020)`; see
[Diagnostic codes](diagnostic-codes.md). Only errors block export.

## Asset statistics

The read-only `asset_statistics` tool accepts session `ids` from
`search_assets`, including explicitly selected shadows. Alternatively, filter
profile winners with `glob`, `extension` and `sourceId` (an asset from the
desired source). Set `allCopies` to include shadows. Use `candidateIds` for
comparisons and `skinId` for a winning skin. Each list accepts up to 1,000
IDs. Local candidate paths are available in the CLI and browser only.

```json
{"glob":"icons/**/*.png","role":"icon","percentile":95,"minimum":20,"detail":"highest","limit":30}
```

To return a version 1 snapshot instead of a report page, include
`"snapshotName":"Icons","release":"R1"` in the request. The snapshot
uses opaque source identities and must fit in 16,384 characters. Narrow
the selection if the tool reports an oversized snapshot.

Pass the JSON text of that snapshot or a trusted app or CLI baseline in
`baselineJson` (maximum 1 MiB UTF-8). Local snapshots can include absolute
paths. The tool treats their contents as data and never opens paths supplied
in the snapshot or writes files. Saved settings take precedence. Use the
same peer filter and optional `candidateIds` to compare releases. The
`baseline` row gives the name and release in `name` and `result`.
Collect `change`, `delta` and `comparison` rows across pages.

The example shows the default thresholds and detail. Use `"all"` or a
zero-based level as a string to change detail. Population rows summarize
all matching peers, excluding every candidate, grouped by format, role,
metric, unit, scope and level. Compare the counts with `minimum` and check
each comparison result. A complete scan can still have too few peers.

Keep the arguments unchanged and pass `nextOffset` as `offset` while
`more` is true. Each page contains up to `limit` rows (1–100) and at most
16,384 characters. `complete` describes coverage across all pages.
Check issue rows even on the last page. Responses use source basenames
and session IDs. A member's index is zero-based.

## Player inspection

Use the `id` of an exact GLM result from `search_assets`. Both tools are read-only.

- `inspect_model` accepts `section` (default `surfaces`, also `joints`, `bolts`
  or `influences`), a zero-based `level` and the source `surface` index for
  influences. Indices identify duplicate names. Visibility uses the automatic
  skin. Check `skinWarning` for skipped mappings or a fallback to embedded
  materials after a failed skin load. Surfaces and influences work without a GLA. Joint origins use the
  bind pose and bolts use the first animation frame.
  `limit` defaults to 30 and accepts 1–100. Pass `nextPage` as `page` with
  the same selection until it is null. A stale page requires a fresh inspection.
  Both tools verify the selected source and resolved dependencies. Restart
  the server and search again if one of those catalog sources changed.
- `model_report` validates all GLM levels and the referenced GLA. It also
  checks hand bolts, visible and hidden surface counts, potential overlaps,
  portraits and material texture references. The report lists embedded
  materials and each distinct loose or archived skin in the model's own
  directory. A missing automatic skin adds no entry. Set `renderer` to `Classic`
  (default), `Rend2` or `Vulkan`. Rend2 checks explicit normal, specular and
  packed map references on lit stages. Maps discovered by suffix are optional.
  Use `binaryOnly` to skip package checks. Version 1 JSON includes `hasErrors`, `total`,
  `truncated` and `issues`. Each issue carries a stable code, severity,
  member, field, byte offset when known, expected value and observation.
  Reports include at most 100 issues and 32 skin summaries. Both tools
  limit responses to 16,384 characters.

For the same report on the winning model in a saved profile or a single
archive, run one of these commands.

```sh
dotnet JediEdit.dll --model-report "My profile" models/players/demo/model.glm
dotnet JediEdit.dll --model-report demo.pk3 models/players/demo/model.glm --binary-only
dotnet JediEdit.dll --model-report demo.pk3 models/players/demo/model.glm --game mb2 --renderer rend2
```

The CLI uses the saved profile’s game or detects it from the archive folder.
Override it with `--game ja|mb2|swgl`. The default renderer is Classic.
An incomplete profile fails before choosing a winning model. A source ending
in `.pk3` must exist. Model paths may start with `/` or `./`. The CLI checks
the stamps of the model and resolved dependencies before publishing a report.
Exit codes are 0 for success including warnings, 1 for validation errors and
2 for input or invocation failures. The commands do not require a graphics device.

## Dependency checks

Both tools run the desktop checks on the submitted files against the saved
profile and the entire proposed package. Related files can appear in either
order. Each request starts fresh. Validation never adds files to search
results or carries proposals into the next request.

- Effects follow nested effects, report cycles and look up shaders, images,
  models and sounds.
- Materials check image references, competing definitions and differences
  between Classic and Rend2, including companion `.mtr` files.
- Vehicles check the resolved model and required tags. A missing model
  generates a warning. A required tag missing from a loaded model is an error.
- SWGL weapons check item definitions in `ext_data/items.dat` and
  `ext_data/*.itm`. Items in deeper package folders do not count.

Proposed effects, material files and item sources replace matching profile
sources for the check. Replacing a shader file removes all its previous
definitions. Competing material names in different files follow desktop
archive priority. Actual game load order also depends on the install folder.
By default only submitted files are exported. Profile dependencies remain external.

The first dependency check can load the saved profile before a search does.
If sources failed to load, the response warns that checks are incomplete.
Restart after changing those files or the saved profile. Unsaved desktop
edits are excluded.

## Preview and include dependencies

Set `includeDependencies` to `true` on **validate_assets**. Use the same
filename and assets you intend to export. For example, ask the client to
preview this package and show any unresolved references before saving.

```json
{
  "filename": "my_effects.pk3",
  "includeDependencies": true,
  "assets": [
    { "path": "effects/example.efx", "text": "FxRunner\n{\n  playfx sparks\n}\n" }
  ]
}
```

- `Bundle` lists every proposed member with its path, byte count, source and
  first referring file. A null `ReferencedBy` identifies a submitted file.
  `TotalBytes` is the uncompressed size. Validation creates no files.
- Review `Warnings` and `Errors`. Unresolved references remain external and
  generate warnings. Unsafe paths, conflicting destinations and validation
  errors block export. A package can still need game data at runtime.
- Call **save_pk3** with the same arguments. To require the reviewed contents,
  also pass the returned `BundleId` as `expectedBundleId`. A different set of
  paths or bytes, or another filename, then blocks export. Omitting the ID allows a fresh resolution.

The planner follows recognized template links and nested effects, finds
materials and their companion files, collects stage images and sounds, and
checks model skins, embedded materials and skeletons. It copies whole files,
including other definitions in a shared file. It follows references in those
definitions too. Repeated paths and cycles are included once. Submitted paths
take precedence. Existing profile files keep their original bytes. Review the
list before distributing any game content.
A loose file opened from outside a game folder goes to the usual folder for its
format. If a text dependency changed on disk after loading, bundling stops with
an error. Restart to read the new contents. Loose images, sounds, models and
skeletons are not kept in memory. Each call reads their current contents.

The preview holds up to 512 MiB of uncompressed content. Individual resolved
binary assets use the 64 MiB preview limit. The desktop **Save…**
preview uses the same planner with the current editor contents.
