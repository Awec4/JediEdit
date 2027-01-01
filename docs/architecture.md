# Architecture

JediEdit is a single-process Avalonia desktop application using MVVM with
ReactiveUI. This document describes the main layers, data flow, and the rules that
keep edits byte-stable.

## Layers

- **`Models/Fa/` — generic text grammar.**
  - `FaParser` tokenizes block/key-value text into `FaToken` instances.
  - Token types (`FaBlockToken`, `FaKeyValueToken`, `FaListToken`, `FaUnknownToken`, raw tokens)
    keep exact raw segments: leading whitespace, quoting, separators, and line
    endings.
  - `FaSerializer` writes tokens back verbatim. Untouched files are therefore
    byte-identical after a parse/serialize cycle.
  - `FaDocument` provides structural helpers (`FindBlock`, `FindBlocksByPrefix`,
    `SetValue`, `AddBlock`, `RemoveBlock`, rename/remove operations used by
    diagnostics).
  - `EncodingDetector` detects BOM and encoding (UTF-8, UTF-16, Windows-1252). Plain
    ASCII counts as Windows-1252, because the game shows one character per byte.
- **`Models/Game/` — profile and file model.**
  - `GameProfile` owns loaded `GameFile`s, the `AssetIndex`, and `MapLink`s.
  - `GameProfile.MapLinks` is rebuilt on access when a linked file was loaded, edited or reverted.
    Read it on the UI thread and pass the result to workers, which must not read other files' documents.
  - `MapLink` tracks `.siege` `UseTeam` → `.mbtc`/`.team` → `.mbch`/`.scl`
    references and resolves the maps that use a selected entry.
    `FilesForMap` follows the winning copies using per-file team and class names
    and the class aliases captured by linked diagnostics. It returns missing names
    alongside resolved teams and classes without reading live documents.
  - `GameFile` holds original bytes, encoding/BOM, a lazily parsed `FaDocument`,
    and the dirty flag. `RevertToOriginal()` drops the document so the next access
    reparses the original bytes. It also holds the per-file undo history (AUD-18):
    every edit path ends in `MarkEdited()` (or `RevertToOriginal()`), which records
    the step from the text change, and restores reparse the recorded text through
    the raw-edit path. Reloading replaces the `GameFile`, clearing the history.
  - `AssetIndex` indexes model, skin, shader, sound, effect, saber, class, map, team,
    and other asset names from archives and loaded files for autocomplete.
    The optional `GameFolderScan` uses the same path rules without adding names
    or sources to this index. A separate `FolderSuggestions` instance survives
    index rebuilds. Reference and list pickers merge its snapshots with opened
    names for display only. Profile changes cancel pending scans.
  - `DuplicateResolver` and `Pk3Ordering` implement the game's load-priority rules.
  - `KnownFormats` lists editable text extensions, browsable binary extensions
    (`.bsp`, listed as read-only rows without loading their bytes), the structured
    `.dat` file names that opt into forms/raw editing (`items.dat`, `weapons.dat`),
    and `GameKind`.
- **`Services/` — stateless or file-backed logic.**
  - `TemplateService` loads `Templates/formats/*.json` and resolves fields, enums,
    and dynamic-field patterns.
  - `AssetCategoryCatalog` reads [category definitions](../Templates/asset-categories/README.md)
    with the format templates. It compiles matchers and indexes field roles by filename
    or extension. Each type assigns its own category bits in a `BigInteger`. Only IDs
    are stable across definition changes. The grid, asset browser and pickers share the
    same definitions. Each `AssetIndex` captures category sources under the profile
    file lock and replaces the snapshot when the inventory changes. Before a
    source replacement, the retiring index retains its own file list for old pickers.
    Each snapshot serializes cache access. Profile and browser loading warm winning
    effects on a worker before filters run. Failed primitive analysis falls back
    to name and reference roles. A shared edit counter lets picker predicates skip
    revision scans between edits. Changed material files discard
    their cached block lists and invalidate shader results. Effect edits invalidate
    the edited definition and derived links while reusing other primitive analyses.
    Reference edits rebuild roles and links. Primitive analyses survive when their
    effective roles are unchanged and they used no role-dependent profile facts.
    Map evidence depends only on inventory names. Role and material edits invalidate
    derived folder and shader matches. Browser edits, moves and deletions recompute
    winners for affected paths in a separate view of effect definitions
    and links, leaving profile classifications intact. The browser caches rows of
    each type in inventory order and builds their category masks on demand.
    For sorted shader names the resolver keeps one directory result when every
    rule through the first match is constant across siblings. Accumulating rules,
    filename-dependent tests and fallback materials still resolve per name.
    A shader file can match several categories. Its scan pauses at the first match
    and resumes for a category the file has yet to match. Inventory changes,
    staging and profile source revisions invalidate browser results.
    Effect analysis skips unrelated fields when the configured rules identify all
    relevant keys. Unrestricted value tests still examine every field.
  - `EnumDataService` loads `Templates/enums/*.json`. `ForGame` returns a cached view for
    the profile so background row builds and forms share the same choices without
    changing another profile's lookups.
  - `GridValueResolver` computes grid cell values and entry display names.
  - `MbchValidator` validates field values and the 16384-byte `.mbch` and JA
    `.siege`, 32768-byte MB2 `.siege`, 4096-byte `.scl`, and 2048-byte `.team` parser limits.
  - `FileDiagnosticsService` scans a document for structural and value issues and
    applies explicit fixes.
  - `PowerEstimate.Estimate` dispatches MBCH, SCL, NPC, VEH and WPN scoring. Legacy
    `Power` settings migrate into `PowerProfiles.mbch`. `SiegePower` uses
    its own catalog under `PowerProfiles.scl`. `CombatPower` scores the selected
    NPC or vehicle block with separate catalogs. Preview copies preserve the
    block index, including duplicate names. Grid checks, settings preview,
    generation and auto-fill share these calculations. MBCH point-buy
    budgets remain separate. Settings create all five profiles before workers
    run and normalize keys and formats to lowercase. Scores saturate at
    the integer limits before conversion.
  - `FieldStatistics` groups selected entries by format and template path.
    `AnalyzeProfile` resolves profile, archive, team, map and predicate filters.
    `Analyze` accepts an arbitrary row selection. Both default to winners.
    Callers can supply known inherited values for omitted fields. Statistics
    keep authored and effective samples separate and use linear interpolation
    between adjacent sorted observations for percentiles.
    `StatisticsReport` builds the two theme groups and their union from one
    selection. Both exporters use the displayed fields and distribution bins.
  - `HeuristicReview` compares stable groups within each format using the
    largest relative mean gap or categorical total variation distance.
    Near-zero means and signed or identified non-ratio scales need separate
    review. Numeric outliers use 1.5 IQR fences. Flag combinations at or
    below 5% and defaults or omissions at or above 50% are highlighted.
    `FieldStatistics` supplies validated numeric values keyed by entry.
    Pearson correlations use the distinct union of matching entries, omit
    repeated values without an unambiguous pairing and flag absolute r of
    at least 0.9. Aligned weighted contributions suggest double-counting.
    Correlations describe associations across the sample, including group
    effects. No profile settings are written.
  - `AutoFill` uses authored peer values and candidate copies from
    `EntryGeneration`. It ranks candidates by normalized dense ranks and
    checks profile, theme, source revisions and field bindings before commit.
    Numeric ranges of up to 200 steps are exhaustive. Wider ranges use
    neighbors of the 45 most frequent observations and the median, endpoints
    and a binary search around the target score.
  - `EntryTheme` stores named conditions and explicit path overrides in app
    settings. Grid membership is re-evaluated against parsed entry values.
  - `ResourceRegeneration` calculates a class's resource regeneration per movement state.
  - `DescriptionGenerator` builds `.mbch` descriptions.
  - `FileService` loads pk3 entries and loose files into a profile. `ProfileLoader` loads
    many sources at once and collects what failed. A text member that cannot be loaded
    (default limits of 16 MiB each and 512 MiB per archive in `AppSettings.FileLimits`) becomes an unavailable `GameFile` placeholder
    (JE5014) reported in `Pk3LoadResult.Failures`; it keeps its duplicate place but is
    never indexed or edited. Its bytes are empty, so check `IsUnavailable` before treating
    them as contents. Only members that are read count toward the archive limit. A `.bsp`
    member instead becomes a browsable binary placeholder (`IsUnloadedBinary`): listed for
    browsing with its declared size, never read, parsed or edited, and not an error.
  - `FolderScan` walks each directory separately, skips reparse points and
    inaccessible directories, and sorts recognized paths before scope selection.
    For interactive loose-file opens, `FileService.ReadLooseFiles` stages text,
    maps and asset paths. After checking cancellation and profile identity on
    the UI thread, `MainViewModel` installs the batch on a worker and persists
    accepted paths. Reloads retain each source's original `AddOrder`.
  - `SaveService` writes loose copies/overwrites atomically and builds new pk3s. It throws
    when an edited file has no entry in the source pk3 or has text its encoding cannot
    store. Archive writes accept a token and `ArchiveProgress` (uncompressed bytes), one
    `ArchiveSaveSession` per write because writes can overlap;
    untouched members copy through the checked CRC copy (AUD-07), so a damaged member
    refuses the save while an oversized one copies unchanged.
  - `Pk3Comparison` compares two archives by game path without a profile: size and CRC
    first, bytes only for same-size text, stamps verified so a replaced archive is refused.
  - `JsonStore` reads and writes `settings.json`, `profiles.json` and `presets.json` atomically, and copies
    an unreadable file to `.bad` before anything replaces it.
  - `MainViewModel` accepts a `PresetStore` (in memory for tests). The store
    loads legacy single-section presets as one group. `PresetDraft` builds
    independent editors from template defaults or current field values.
    `FieldEditorHost` shares Avalonia templates between the form and draft.
    The form matches each group by format and section title or block key and occurrence.
    It resolves canonical field names against the current editors, previews
    skips and differences, then commits once and rebuilds the composite editors.
  - `RosterDraft` edits detached copies of team and class documents.
    TEAM uses SCL presets and checks serialized links through the last generated
    slot, including gaps and strict byte limits. MBTC retains subclass links. Each
    selected slot runs a preset with a seed derived from master, slot and
    reroll count. Alias, membership, revision and settings checks guard
    the preview across save confirmation. `RosterWriter` encodes all outputs,
    stages classes before the team in a sibling directory and publishes by
    one directory rename. Failed writes clean up only the staged outputs.
  - `ClassRandomizer` compiles selected ranges and versioned sampling rules
    before seeded draws. `GenerationSampler` handles weighted choices and
    step multiples. Format rules provide fields and relationship checks.
    `EntryGeneration` tries up to 100 candidates on parsed copies. Apply checks revisions,
    field identities, equipment and the active format power profile. It
    first commits to a detached form and reparses the result to check the
    estimate and SCL size. Only a successful check reaches the live form
    and its undo history.
  - `GenerationPreset` stores sampler settings separately from fixed form
    presets. `SavedGenerator` adds a profile ID or global scope in settings.
    Import validates version, fields and rules against a disposable draft.
    JSON exchange omits the local scope. Settings load skips structurally
    invalid presets and themes, warns the user and backs up the original
    settings before replacement. A failed settings save restores
    the previous library. Weapon attack rules use main or alt as a prefix.
  - `ThemeManager` keeps the saved preference separate from the active palette.
    One `ThemeSession` per application listens for platform changes only in
    Follow System mode. `ThemePalette` validates solid brushes and derived Fluent
    states before replacement. Optional SelectionForeground and Focus tokens
    let selections invert text independently of keyboard focus. The HighContrast
    flag separately strengthens field outlines and button borders.
    `ThemeStyling` adds preset resources to the same dictionary. Reduced mode
    uses plain frames and omits decorative paths and heading fonts.
    A failed preview leaves the previous dictionary and variant active. The
    session follows the latest requested preference and reuses its decoration
    setting on platform changes. Settings checks the theme before saving or
    switching profiles and reports failures, including failed restores, in
    the status bar.
  - Each application session owns a `ThemeLibrary` beside its settings.
    Startup and explicit reload validate each v1 file independently. Only
    built-in IDs reach the AXAML loader. `ThemeFile.Build` overlays twelve
    allowed roles, derives control states, checks contrast and applies the
    compatible style. Missing UUIDs resolve visually to Dark while retaining
    the saved preference. Startup reports the error for the requested file.
    Gallery samples cache unchanged revisions by ID
    and reduced mode. Settings listens for system appearance changes until
    it closes. A local variant scope separates the draft sample from the
    active palette. Contrast evaluation collects every pair before rejecting
    a draft, leaving the last readable sample in place.
    Atomic sibling moves commit library saves and exports independently of
    Settings. Cancelling the dialog or a profile switch restores appearance.
  - `AppSettings` / `SettingsStore`, `ThemeManager`, and `Pk3Ordering` cover
    persistence and presentation.
- **`ViewModels/` — presentation state.**
  - `MainViewModel` owns profiles, rows, filters, selection, editor tabs, status
    messages, diagnostics, and the close flow.
  - `SaveCoordinator` checks files, asks the save and overwrite questions, and calls
    `SaveService`. `MainViewModel` commits pending edits first and shows the result.
  - `MainViewModel.Filters` snapshots class, model, origin and map matches when
    filters or loaded rows change. Issue and duplicate refreshes reuse those matches
    so editing a field does not hide its row.
  - `MainViewModel.NewClass` checks both proposed identities against `MapLink.FileAliases`
    and edits a separate parse of the current class. The copy uses the source bytes
    as its encoding baseline. After an atomic write with overwrite disabled,
    `OpenPathsAsync` loads the loose file and `OpenEntryAsync` reveals its row.
    Copies and new pk3s capture the bytes first, then write in the background with the
    panes enabled. Overwrite locks the panes, because it changes the file's baseline.
    `MainWindow` waits for `MainViewModel.Saving` before it closes.
  - `EntryFormViewModel` builds and commits typed field editors, block lists,
    conditional visibility, validation summaries, and description regeneration.
    Each `IFormTab` exposes a title and recursively enumerates its `TabFields`.
    The section finder searches `AllTabs` and checks `VisibleTabs` for availability
    so related-file sections follow the same rules as the strip. It reads field
    state on opening and filtering without creating editors or changing selection.
  - Dialog view models drive profile and settings dialogs.
- **`Views/` — Avalonia XAML.** Views use compiled bindings and keep code-behind
  limited to view concerns (dialog wiring, focus/lost-focus hooks, window closing).

## Data flow

1. **Load.** `FileService` reads bytes from a pk3 entry or loose file and creates a
   `GameFile`. The open commands commit pending editor changes and confirm
   replacement of dirty sources before loading. Profiles identify sources by
   full path. `FileService` stages archive reads before installation, and
   `GameProfile` retains archive entry names to rebuild indexes on refresh
   without rereading unrelated files. Load several sources inside
   `GameProfile.InstallTogether`, which rebuilds the indexes once at the end.
2. **Build rows.** `GameProfile.BuildEntries()` resolves duplicates. For each row,
   `EntryRowViewModel` resolves template grid columns through `GridValueResolver`.
   After loading, the grid shows these rows at once. `MainViewModel.RowChecks.cs`
   then scans diagnostics for the row badges on worker threads:
   - Workers parse their own copy of each file, because the user can already edit.
     Results are applied on the UI thread, and only if `GameFile.Revision` has not
     changed. Otherwise the file is checked again.
   - Await `StopRowChecksAsync` before changing the profile's files or settings.
   - Rebuilds after an edit reuse the rows of unchanged files. Loading more sources
     rechecks shader and vehicle rows, whose issues depend on other files.
   - Each grid caches text widths until the profile changes. Saved widths bypass
     measurement and automatic sizing stops at the column maximum.
   - Widths live in app settings. `ProfileSettings.ColumnLayouts` stores order
     and hidden IDs by file type tab. `GridColumnLayout.Resolve` keeps missing
     template IDs for later and inserts new columns at their template positions.
     The grid adds only visible columns but keeps all available IDs for sorting.
   - Tests can await `MainViewModel.RowChecks`.
   - Each check also stores its issues on the row (`RowIssues.Issues`). The
     profile diagnostics window (AUD-01) aggregates them per file
     behind a 10,000-issue cap. It and the selected-file Diagnostics tab share
     `DiagnosticsPane`, each with its own `DiagnosticListViewModel`. The profile
     list has rows only while its window is open; stored tokens come from a worker's copy, so
     jumping or fixing a profile issue re-scans its file and matches a fresh
     issue first. Batch safe fixes (AUD-06, `MainViewModel.BatchFixes.cs`)
     preview from a live scan, apply one fix at a time with a re-scan of its
     entry before each, and undo from per-file pre-batch snapshots of up to ten batches. Items match by
     token or block identity, never by equal text. The work runs on the UI thread in
     short slices so that it can show progress and be canceled.
3. **Select.** Selecting a row loads `GameFile.Document` (parsing on first access),
   fills the raw editor from `CurrentText`, builds the form, and refreshes
   diagnostics.
4. **Edit.**
   - `FieldViewModel.IsEdited` compares the current value with its value at
     `EndInit` for field feedback. Commits use `IsDirty` and compare against the
     stored value so typing back an earlier value can undo a committed change.
     The form header reads `GameFile.HasPendingEdits` across form rebuilds.
   - A block commit shares a block index and duplicate field values across row checks,
     the diagnostics pane and form validation. Unaffected siblings retain their columns
     and issues while advancing their revision and modified flag. Pending diagnostics
     stay in the background. Stage edits update the renderer comparison for the
     affected material across both files.
   - `FaDocument.OffsetOf` indexes token positions under the document lock on first use.
     Indexed tokens share a weak reference to the document. Token value methods and
     block child operations invalidate positions before collection notifications.
     Code that writes raw properties or lists directly must invalidate offsets before
     mutation. Positions count UTF-16 code units after indentation and exclude the BOM.
   - Raw edits replace the `FaDocument` with a newly parsed one.
   - Form commits push the serialized text back to the raw editor; raw edits
     rebuild the form and refresh grid columns.
5. **Save.** `GameFile.ToBytes()` returns the original bytes untouched while the
   document is unedited; edits serialize with the original encoding and BOM and are
   refused when the original bytes do not decode losslessly. Before writing, ordinary
   and mixed asset saves run the same `SavePreflight` load check over the exact pending
   documents included in the output. For renames and duplicates that carry editor
   changes, the asset writer parses the captured bytes under each destination name
   and checks them before asking for confirmation. `SaveService` writes copies, overwrites loose
   files, or rebuilds a new pk3 with the selected edits from one source archive,
   refusing edits whose normalized member name is ambiguous. The close flow still
   groups all edits by source. For selected files across sources, the Save dialog
   uses one reviewed `PackageBundle` snapshot for a new PK3, a merge or a loose folder.
   `PackageMerge` checks the base directory and records replacements. The archive
   writer rechecks the base stamp and path decisions before copying and appending.
   `DestinationEditor` checks availability in advance. Atomic moves enforce
   exclusive creation even if another process takes the name during the save.
   Folder export checks for collisions before writing each file atomically.

### Profile checks and diagnostic examples

`ConflictSearch` partitions optional packages by group and replays delta
debugging from cached verdicts. Filtering the original path sequence preserves
order even for nonadjacent group members. `ProfileLoader` builds temporary
profiles without activating them. Their previews own separate model state.

`WinnerPins` stores snapshots in `winners-{profileId}.json` through `JsonStore`.
`WinnerTarget` uses the path, shader or model resolver as appropriate.
`PackageBundle` supplies the root bytes and missing references for text and
model roots. A failed check cannot silently accept a removal.

`IssueExample` reduces a private parse, checking each candidate with
`FileDiagnosticsService`. It retains the file encoding and BOM, then scans
the bytes in a fresh file before publishing with overwrite disabled.

## Preview architecture

See [planned preview architecture](preview-architecture.md) for asset resolution,
materials, model readers, rendering, and the Preview tab.

## References

MCP assigns opaque numeric IDs when building the session's `McpCatalog`. The
catalog ranks path copies with `AssetMember.PriorityAgainst`, which also supplies
the explanation. `find_references` expands the chosen file into entry targets and
queries a session-local `ReferenceIndex`. The source ID distinguishes copies
without disclosing local directories.

`preview_edits` checks the source stamp, payload and SHA-256 hash and edits a
private parse. It resolves each named block occurrence and field, verifies the
old value, then reparses the serialized result before reporting a diagnostic
diff. The catalog stays unchanged. See [MCP tools](mcp.md#try-it).

`inspect_model` keeps the selected member and the native surface, joint and
vertex indices. Its page token covers model bytes, selected level and query.
Joint and bolt pages also cover GLA bytes. Surface pages include automatic
skin mappings. `model_report` and `--model-report`
share `PlayerReport`, including structured binary errors from `ModelValidation`
and optional skin and material checks. See [player inspection](mcp.md#player-inspection).

`AssetReferences` turns a field value into `AssetReference` records using the template's
`RefKind`, or the field type when it has none. The form's **Go to** buttons and the References
tab share it. `MainViewModel.OpenReferenceAsync` looks for an entry first and then for an asset
source, which the view shows in the asset browser.
`AssetTarget.Choose` decides which editor an asset opens in. `AssetBrowserViewModel.Review` describes a save as
data, including the projected winners, while `SaveService.PrepareAssets` still validates and writes it.

`ReferenceIndex.ScanLiterals` resolves explicit paths against the profile and
records individual decoded ranges, source member identities, revisions and
ambiguous copies. Consumers call `CanPropose` to recheck spelling, revision,
source and winner. Coverage gaps include dynamic and unsupported inputs.
An empty result cannot establish safe deletion.
`SoundReferencesViewModel` groups the sound literals of one scan by their winner and adds sounds
without a use. A jump returns an `AssetTarget` with the occurrence, and `MainViewModel` checks
`LiteralOccurrence.IsCurrent` before and after opening the document.

`SoundVariants` groups paths by the text around one number. `SoundVariantsViewModel` measures a set, keeps one
device open while it plays and plans names. `RenameAll` validates all names together, since each can pass to the next
file, and records one undo step per source.

`SoundBundle` exports selected sounds with the winning documents whose scanned literals name them, in either sound
format. It holds the reviewed bytes, and `SaveNewPackage` compares the temporary PK3 with them before the move.

The browser checks the staged rename, same-source document identities and
every selected occurrence again before applying a batch. Detached copies
preflight the serialized text and encoding. The live documents use the main
editor's batch refresh path and a separate revision-checked undo stack.
The asset save review already includes pending text for the chosen source.

`ReferenceIndex.ScanSkinLiterals` reads the staged payload or exact archive
member and shares mapping syntax with `SkinResolver`. It locates direct
image names in the original decoded text. The browser checks the captured
skin revision and winner again before staging. A history group holds all
affected row deltas and validates them together before undo or redo.

`AssetUsage` merges names and their source records only after successful input
verification. Its explanation path visits every applicable lookup, retaining
literal spellings, module patterns and built-in registration lists. Loader
exclusions and browser filters are reported separately from incoming uses.
Optional profile roots supply C and C++ registrations. `AssetLookup` skips
comments and tracks line numbers, while module input uses the streaming
literal reader and game markers even for explicitly configured renamed files.
`GameAssetNames` identifies built-in matches and accepts numeric and letter
filename patterns. Unsupported dynamic lookups stay in the review report
without contributing an incoming edge.

`UsageCache` keeps up to 32 MiB of serialized reference data per live
profile or standalone asset browser. The key includes source, member,
game path, size and timestamp, archive CRC, input mode, game, text limit and
scanner version. ZIP hits also check the central directory. The scanner
re-enumerates external roots, bypasses pending edits, verifies cached bytes
by CRC and rebuilds the incoming index in scan order. Only a completed scan
publishes its replacement cache. A full scan bypasses all previous entries.

`RuntimeLoad` parses successful opens as session evidence keyed by game path.
`UsageChains` uses the same lookup routes as explanations to build directed
edges. It traverses from trusted roots, then groups remaining edges by weak
connectivity so cycles survive even without a zero-reference node. It folds
duplicate paths together and retains the source member in each explanation.
Runtime changes make finding comparisons provisional.

`AssetUsageReport` snapshots scan settings and every active member, including
excluded rows, then constructs evidence and coverage off the UI thread.
The browser compiles profile exclusions with the statistics glob matcher
and includes shared rules from other saved profiles. It retains the original
zero-reference candidates so toggling custom exclusions only reapplies the
filter. Reports snapshot active rules and origins alongside player settings.
Version 1 JSON serves as the comparison baseline. Within each physical source,
comparison matches game paths by occurrence so inserting a different member
does not shift every identity. Changed rules and incomplete coverage put
finding changes in a separate review category.

`StatisticsInventory` resolves profile IDs separately from local candidate
paths. `AssetStatistics.Measure` retains known sizes even when geometry cannot
be read. It reads each GLM level independently and counts MD3 topology once.
It ranks surfaces per level, computes reductions against level zero, decodes
image dimensions, counts the decoded samples of sounds and validates GLA playback. Package measurement resolves
visible skin mappings and material passes and deduplicates winning files by
physical identity. Peer summaries exclude all candidates and group valid values
by format, role, unit, scope and level. Partial package totals cannot set
package guidelines. `StatisticsExport` produces version 1 UTF-8 JSON and CSV
from one ordered set of selection, measurement, summary, comparison and
issue rows. Null measurements are empty in CSV. Both report types share
invariant CSV formatting, quoting and formula protection.

`AssetStatistics.Run` shares selection, detail, role, skin, minimum and
percentile handling across `--stats`, `asset_statistics` and the asset
browser. It groups reads by physical source and closes each archive before
opening the next. Population summaries cover the entire peer selection.
The MCP adapter resolves session IDs before scanning, strips local paths and
pages the finished rows. Scan coverage is independent of paging and sample
sufficiency. The browser snapshots selected and filtered identities and
reads staged payloads through `SaveService.ReadMember`. Added rows use
temporary negative indices within the report.

`StatisticsBaseline` stores versioned peer rows and settings in an atomic
new JSON file. Loading limits input to 128 MiB and recomputes the saved
summaries from peer measurements before using them. Offline comparisons pair virtual paths and roles, retain
source identities for winner changes and compute P90, P95 and selected
threshold differences by format, role, metric, scope and level. Game,
units, detail, skin and percentile must be compatible. When a baseline is
active, the current population supplies release deltas while saved summaries
drive candidate comparisons. The CLI alone maps inconclusive results and
exceedances to opt-in CI exits. CLI and MCP snapshots hash source identities
and omit the command line. MCP accepts bounded inline JSON and resolves dependencies through
the current catalog.

`BspEntityReader` validates a bounded entity range before allocating, then
retains only the exact member identity and entity bytes. For PK3 members it
streams the entire entry to verify its length and CRC before returning.
`MapTargetIndex` prefers a matching entity file, verifies the winning source
before publishing and caches names by member and stamp. The selected siege
form loads suggestions asynchronously. `mapTarget` supports free text and
segment completion without participating in reference navigation.

The inspector caches complete compressed pages and verifies stamps on hits.
Image decoding uses the current payload on a worker. Asset history holds
per-source before and after edits, with stamped file replacements and shared
memory payloads. Restore checks conflicts before moving the history cursor.
Document undo stays independent.

For staged GLMs in a PK3, the asset writer records expected output paths,
lengths and SHA-256 digests. It hashes unchanged members as they stream out
of the original archive. After closing the temporary ZIP, it checks each
output member by index, verifies payloads and validates edited GLMs across
all levels. The source stamp and cancellation gate still precede publication.

`AssetBrowserViewModel.Formats` checks the inventory in the background, grouping
members by source and reading each archive by index. `AssetFormatCheck` uses
the destination extension and up to 64 KiB of the original or staged bytes.
The [OpenJK loader rules](plans/asset-authoring.md#asset-05-image-and-sound-checks)
distinguish WAV music's fixed chunk positions from the effect loader's chunk
search. The destination path selects the music rules for WAV and MP3.
The browser discards stale results when an edit changes and cancels scans on
close. These warnings are independent of save validation and the preview decoder.

`AssetInspector.ReadSound` supplies the verified bytes of the selected copy. `SoundClip` decodes them
with SoundFlow's miniaudio codec, always from memory because its native code crashes on a stream
that cannot seek. It decodes once up front to find the real length. `ISoundOutput` pulls samples on
the audio thread and `DefaultSoundOutput` is the only class that opens a device. `SoundPlayerViewModel`
opens and releases devices on workers, guards the shared state with one lock and detects a lost
device from missing callbacks, since SoundFlow reports none. Tests replace the output and clock.
`SoundConversion` decodes with `SoundSamples`, resamples with `SoundResampler` and encodes WAV itself or MP3 through
LAME. It compares the decoded result before returning it. `SoundReplacement` stages the bytes.

`SoundSamples` is the separate path for analysis. It keeps the rate and channels of the file, read from its
header, and streams blocks that `SoundLevels` turns into peak and RMS. `SoundMeasurement` does both in one pass.
`SoundWaveform` turns the same stream into a bounded outline by merging pairs of buckets. `SoundWaveformViewModel`
holds the zoom and the selection in frames of the file and decodes a selected range again for exact levels.
`SoundComparisonViewModel` switches one player between `AssetInspector.SoundCopies`. The old clip plays until
the new one is decoded, then both change places under the player's lock. Only the previous clip stays cached.
`FieldSoundViewModel` plays the sound a form field names, using the lookup behind **Go to**. The form pane
stops it once its button is out of sight and skips the focus-loss commit when the focus moves to that button.
One `SoundOptions` per main window holds the volume and keeps a second player from overlapping the first.

`AssetBrowserViewModel.Usage` runs a cancellable inventory scan on request.
It groups reads by source, using staged payloads and pending editor text ahead
of original bytes. Inventory refresh pairs BSP and siege rows by case-insensitive
stem. `AssetUsage` indexes names from tokenized text, FA declarations and
printable strings in BSP, model, script and game module binaries. It also checks
loose modules beside inventory sources and in profile roots without executing
them. Each name retains its sole source path or a marker for multiple paths,
so a file's own declarations cannot keep it alive. This is a conservative
file-level search for incoming names. It does not prove reachability from game
entry points. JE4026 is confined to the browser and has no automatic fix.

`GameAssetNames` loads embedded [virtual names](../Services/GameAssets)
for partial inventories. OpenJK multiplayer names apply to every profile.
Jedi Academy and SWGL also load the shared single-player catalog.
MB2 and SWGL each load their own additional registrations. A session
without a profile uses only the common catalog.
Each module's strings are buffered
until its identity is known. Outside MB2, a module containing the Movie
Battles II product string contributes no names, even when renamed or
packed alongside base modules. Outside SWGL, SWGL module filenames, embedded
DLL names and SP/MP version banners identify modules to skip. Other modules
can still establish their own references. Numeric and letter placeholders match within one filename.
The scanner never treats an arbitrary `%s` as a wildcard. Map, skybox and
weapon variants use specific rules in [AssetUsage](../Services/AssetUsage.cs).
The scanner streams readable map source lines independently of the inspector
limit. Unavailable profile text and failed reads count toward the incomplete
scan warning. A staged replacement takes precedence over unavailable text.
Individual inputs contribute names only after streaming, length, archive
checksum and stamp checks succeed. The browser publishes coverage and results
together after the scan finishes. Retry rebuilds both from verified input facts.
It resolves bot routes relative to the map path and joins `dms.dat` level
tracks with their transition names using the FA parser.

`ReferenceIndex` scans files on workers when the References tab is first opened. Workers parse
their own copy of each document. Outside occurrence navigation, changing the selection or leaving the tab cancels
queued searches and stops workers between files. Completed scans survive cancellation.
Results are kept per file and `Revision`, so later searches read only edited files. Fields for other games are skipped as in the form, so changing the
profile's game reads all files again. `.efx` effects and `.ent` files are searched for a few
known keys.

Each occurrence carries the scanned revision and a character range in decoded Raw text.
Template values use the document offset map. Effect and entity words keep their source
positions as the scanner skips comments and quotes. During navigation the view model
retains the origin row and ordered matches across deliberate jumps. It applies pending Raw
edits and waits for refreshed matches before requesting a selection from the editor.
Reference and diagnostic jumps share the form's block and field enumeration.
A reference range must lie inside the value of one visible field's bound token.
The view scrolls that editor into focus and falls back to the prepared Raw selection
if the control cannot take focus. Pending or rejected form input stops the jump
before focus loss can commit it.

`EffectDependencies` finds missing assets and cycles behind effects. `GameProfile.Effects` creates it on the UI
thread and hands it to the row checks. It parses its own copies, so workers can share it. After an edit,
`AffectedSince` names the other effects whose checks can change. Loading files or assets discards its caches.

`RefGames` limits a field's `RefKind` to some games. SWGL weapon fields use it: they combine an
`EnumRef` of built-in `WP_*` tokens with `"RefKind": "weapon"`, which adds the `weaponclass` names of loaded
`.wpn` files and `weapons.dat`. `WeaponNames` holds the game's lookup rules for the options, checks and references.
`WeaponItems` lists the weapons that an `items.dat` or `.itm` item gives. `GameProfile` caches it by file
`Revision`; background row checks take it on the UI thread, and editing an item file rechecks the `.wpn` rows.

`WeaponCatalog` snapshots the winning main attacks in loaded .wpn files and
weapons.dat. It uses `AssetReferences.FindEntry` for class lookup and the same
FA parser with named blocks enabled for a read-only view of weapons.dat.
Each file supplies its own snapshot under the document lock. The profile
rechecks the file list and revisions before publishing the catalog and its
source revisions together under the inventory lock.
Each missing or zero input follows the base chain until resolved or unavailable.
Form notes stay separate from editable values. Changes invalidate the snapshot
and refresh weapon rows, including siblings. Workers discard results from an
old snapshot. The grid, Balance, generation and auto-fill share unrounded
main damage per second and `WeaponPower` contributions.

## Invariants

1. **Byte-exact round-trip.** Untouched files serialize to identical bytes,
   including encoding, BOM, whitespace, and unknown tokens. Loading, browsing,
   focus changes, and tab switches must never normalize anything.
2. **Clean forms do not write.** Field commits are no-ops unless the field is dirty
   and the new value differs from the document value. Flags and levels editors
   preserve authored order, casing, spacing, and omitted level suffixes until the
   user edits that field.
3. **Raw text and form stay synchronized** to prevent stale edits from overwriting
   newer ones.
4. **Side effects are never gated on `RaiseAndSetIfChanged` return values.** Run
   them unconditionally or compare old/new explicitly; the false direction would
   otherwise be skipped.
5. **One generic parser.** Per-format behavior belongs in templates and validation
   hooks, not separate parsers.
6. **Save policy.** Loose files default to "Save as copy"; overwrite needs explicit
   confirmation, also when the copy's target is the original file. pk3 files
   always save into a new pk3; writing into an existing pk3 is refused. All
   writes are atomic (temp file + move).
7. **Duplicate policy.** Files group by length, then cached hash and exact
   bytes regardless of name, using original bytes until edited and serialized
   bytes thereafter. Model files retain the virtual path under `models/`.
   Rows share a representative file for each exact match and references to
   their path and material override groups. Filters use these references
   without rereading files. An edit updates the old and new byte-length
   groups and any overrides affected by those changes.
   `EntrySimilarity` separately caches fingerprints by file and revision.
   The UI captures edited text before a worker parses private copies. The
   worker indexes fields by format, scope and occurrence, starting with the
   rarest shared fields until the unmatched remainder cannot reach the cutoff.
   The score divides matching weight by combined distinct field-path weight.
   Ordinary fields weigh four, names, descriptions and block/list headers one.
   Order must also agree for equivalence. File and definition comparisons use
   separate indexes. A debounced profile scan updates row badges and filters,
   while a selected-row search uses a 70% cutoff and shows up to 20 results.
   Neither pass mutates documents or override groups.
   The Duplicates tab builds details only while selected. The comparison
   dialog runs `FileComparison` on demand on a worker thread. It trims matching
   prefixes and suffixes, uses longest common subsequences for small spans,
   and switches to forward matching to bound memory for large rewrites.
   `CompareOriginal` uses `RawBytes` (as loaded or last overwritten) as the baseline for the entire
   file, independently of duplicate resolution and pending-save status.
   `TemplateComparison` matches fields in private FA parses by scope, key
   and occurrence. Raw reverts splice the comparison's source strings using
   line offsets so display markers never enter the document. The view model
   rejects stale comparisons, refreshes affected rows and rebuilds the form.
   Block-entry templates rebuild rows to account for structural changes.
   Priority applies only within each lowercase normalized path and is
   mod folder > `base`, then pk3 > loose file, then last-sorted pk3 or later-loaded
   loose file. `dl_` pk3s rank last. `Pk3Ordering` holds these rules.

## Diagnostics and validation

`Program.Main` dispatches `--check`, `--list` and `--stats` to `CommandLine`
before Avalonia startup. Checking and listing use `ProfileLoader` and
`GameProfile.BuildEntries` for grid parity.
Checks share `EntryRowViewModel.ScanFileRows` with save error counting and
`SavePreflight.FindBlockingProblems` with the save gate. Listing reads profiles
without the recovery writes of `JsonStore.Load`. See [command-line checks](user-guide.md#command-line-checks).

- `MbchValidator.ValidateValue` checks quotes, numeric parse/range, enum tokens,
  `StoreEnumIndex` numeric indexes, flag tokens, level bounds, `bool`/numeric qboolean
  values, `vector3` components, `WarningLength` / `MaxLength` string limits (in the
  template's `LengthUnit`: file-encoded bytes for fixed C buffers, characters otherwise and in UTF-16 files;
  quoted values measured untrimmed), and
  field-specific `StandaloneValues` such as `FP_ALL`. Single-result callers select major,
  then error, then warning, so a warning never hides a harder problem; list callers
  (Diagnostics) return every issue.
- `ClassSpecialBindings` warns when an `.mbch` class has an ability that only a
  class special can trigger but no slot binds it. Omitted slots use the defaults
  of the `MBClass`, separately for the normal and the melee slots. The rules come
  from `SpecialBinding`, `DefaultSpecials` and `DefaultMeleeSpecials`
  in the enum data (see `Templates/enums/README.md`).
- `FileDiagnosticsService.Scan` adds structural checks: duplicate keys, duplicate
  block instances, unknown keys with closest-match suggestions, unrecognized
  top-level text, blank keys, gaps in numbered blocks, and the `.mbch` byte limit.
  `FormatTemplate.LastValueWins` decides which duplicate key counts; use
  `FaDocument.FindEffective` for reads and writes. Each issue carries a fix kind; fixes
  are explicit user actions and go through `FaDocument` so untouched bytes stay
  stable.
- `MbchValidator.Validate` (the form summary) and `FileDiagnosticsService.Scan` both run `LineLayout`
  before checking a value, so they report the same code for it.
- `LineLayout` compares line layout with the loader of each format (`BG_SiegeGetPairedValue`,
  or `COM_ParseExt` with or without `COM_Compress`). A layout the game reads as intended is a
  warning; lost or changed values are errors. The rules match OpenJK and the
  functions in MB2's shipped `jampgamex86.dll`. `GameFile` tells `FaParser` whether `//` ends a word.
- `LoadErrorCheck` finds values that make the game stop loading or crash: fields
  marked `Required` in the templates, blank class slots, incomplete custom skills,
  a trailing key without a value, a missing closing brace, a closing brace that touches
  a value or a missing closing quote in a class or siege file, illegal blade counts,
  and block-entry rules: required/conditional names, duplicate `Unique` names
  within one file, and fixed-allocation `MaxLength` overflow. Only these set
  `IsMajor`, which drives the **MAJOR** tag and **Major issues** filter, and
  `SaveCoordinator` refuses to save or overwrite any file that has one.
- Save warns when other errors remain.

## Templates and enum data

  - `Templates/formats/*.json` implement schema v1 (see
    `Templates/formats/README.md`). Templates are block-scoped by default
    (`Header.Block`), or `Header.TopLevel` for root-key files such as `.mbtc` and
    anonymous top-level block files such as `items.dat`/`weapons.dat`, `.wpn` and `.itm` (`AnonymousEntries`).
    Filename-scoped templates (`FileNames`) resolve through `TemplateService.FindForFile`
    so formats can share an extension. Exact names take precedence over the
    longest wildcard match and extension defaults. Bot declarations also
    require a supported game path. Positional configuration controls use
    source offsets and check the editor snapshot before applying a change.
    Map links use the winning BSP and arena rows. `block` fields bind one named block
    (with `HeaderValue`, a block inside the entry such as `attackDefinition main`),
    `blockList` fields bind numbered
    families, and `classList` fields own a nested class/subclass list plus its
    icon `Preview` tab (using `ClassIconResolver` and `GameImageDecoder`).
- `TemplateComposer` resolves block and section fragments and expands numbered
  fields during format loading. It substitutes section parameters before
  expanding repeated fields. Each instance of the VEH turret section owns its
  field definitions. SAB blade visibility ranges expand into ordinary `OneOf`
  lists for the existing visibility evaluator. Section group declaration order
  determines the order of controls within each tab, while `SectionPart` placement
  preserves the global field order. The resulting `FormatTemplate` contains ordinary
  ordered field definitions and tab names. Consumers treat it as immutable.
  `EntryFormViewModel` reuses its lazy, case-insensitive scalar index for section
  binding. Block children remain scoped to their parent. Composition has no
  access to FA documents or game files.
- `EnumComposer` expands `Templates/enums/*.json` using ordered fragments in
  `Templates/enum-values/`, label rules and level documentation shortcuts
  (see `Templates/enums/README.md`). Its fragment cache lasts for one service
  load. `EnumDataService` applies list replacements and token restrictions
  after composition. Profiles reuse read-only value lists when no token has
  game restrictions or mode hints. The mixed-game union is built separately
  so it cannot change a profile's choices.
- The JSON files under `Templates/` are maintained directly and checked against game code.

## UI patterns and pitfalls

The point-buy table adapts the custom-build section's existing field editors.
Packed rows change a single pipe-separated component. Separate rows bind to
the matching field. The normal form commit refreshes the budget using the
active power settings and records the edit in file history.

Field notes are local metadata. `MainViewModel.CreateFieldNotes` checks the
unfiltered rows for saved targets and builds only the relevant forms. Keys
include the source, archive member, entry name and position, block scope and
field occurrence. `FieldNoteStore` uses `JsonStore` and disables writes on a
damaged load. Saving or assigning a note never invokes the game-file edit path.

- Modal dialogs during window close: cancel the close event first, await the
  dialog, then re-close with a force flag (`Views/MainWindow.axaml.cs`).
- DataTemplates for view-model content live in `UserControl.DataTemplates`.
- DataGrid sorting is tracked manually because Avalonia does not expose per-column
  sort direction on the event args. Header clicks and the Sort menu share
  `EntryGrid.SortBy` and use stable column IDs so titles can repeat. The grid
  tracks directions separately for the main and related lists. `IsSorted` describes
  the visible list and notifies the view even when edits leave the rows in place.
  The header arrow, automation name and Sort button reflect that same state.
- Field view models expose `AccessibleName` and `AccessibleHelp`, which every editor
  template binds. The file list keeps focus on the grid, so `RowAnnouncer` in
  `EntryGrid.axaml` is a live region that tells screen readers the selected row.
  `StatusAnnouncer` in `MainView.axaml` does the same for `ShowTransientStatus` messages.
- `GlossaryViewModel` reads the active game's enum data directly, limited to the lists its
  templates use, so there is no second copy of the text. Fields carry a `GlossaryId` set by
  `FieldViewModelFactory`. It is unrelated to `RefKind` and **Go to**, which are for assets.
- `Views/Shortcuts.cs` defines every app-wide key. `MainWindow`, button tooltips and
  the F1 list read it. Add new keys there and to `docs/accessibility.md`; a test
  compares the two. Save commands commit pending edits themselves, because a
  shortcut does not move focus.
- Register `CodePagesEncodingProvider` before using Windows-1252 encodings.

## Testing

The test suite covers the parser, round-trips, form/edit
dirty tracking, diagnostics, save flows, templates, enum data, and settings.
See `docs/testing.md`.
