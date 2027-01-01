# Editor improvements

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

FIX-01, EDIT-01 to EDIT-13 and EDIT-16 to EDIT-18 are done. The remaining tasks can ship independently unless a prerequisite is listed. Use synthetic profiles through TestApp and verify browsing stays byte-neutral.

## FIX-01 Concurrent form builds

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| FIX-01 | Done | S | — | Pause the worker with a barrier in a synthetic A → B → A selection test. Edit and revert A. Assert the active form writes into the current document; check for stale blocks, exceptions and lost writes. Compare with the existing snapshot path. Record the result before choosing a fix. |

### A form build can overlap edits to the same file

The [selection](../../ViewModels/MainViewModel.Selection.cs)
and [row replacement](../../ViewModels/MainViewModel.Rows.cs) paths both dispatch
form construction to a worker that reads the live document. Selection used to check
its generation after the worker read the document, which prevented stale
publication of that build but could not stop concurrent reads; compare with the
[snapshot path](../../ViewModels/MainViewModel.RowChecks.cs) in row checks. The
barrier test below reproduced the race; see the result note after the options.

- **Cause:** `BuildFormForSelectionAsync` and `ReplaceRowsAsync` in `MainViewModel` build the
  form on a worker, which reads the live `GameFile.Document` of the selected file. Selecting
  another row discards the outdated result but does not stop its worker.
- **When:** select file A, leave it, return and edit it before the first build of A has finished.
  The window is short, since a build usually takes milliseconds.
- **Possible effects:** the outdated build can fail because a token list changed while it was
  read. `Document` is also parsed on first use without a lock. After a revert, two threads can
  each parse a copy, and a form could then hold blocks that are not in the file's document.
- **Not affected:** links to other files. Workers get those from `GameProfile.MapLinks`, read on
  the UI thread.

Options, simplest first:

1. **Wait for the outdated build.** Run one build at a time and enable editing only when no
   worker still reads that file. Parse `Document` on the UI thread before the worker starts.
   Fast browsing may wait for a build that is no longer needed, unless builds can be canceled.
2. **Build forms on the UI thread.** This removes the overlap. Measure large `.mbch` files first,
   because the worker is there to keep selection responsive.
3. **Read a snapshot on the worker, then create the form on the UI thread.** `ParseCopy` alone is
   not enough: the form keeps a reference to its block and commits into the live document, so the
   block must be found again there. This is the largest change.

If the test confirms the race, try option 1 first. Measure selection latency
and retain the test as a regression case.

**Result (27 December 2026).** Confirmed, with the barrier test in
`FormBuildConcurrencyTests`: pausing the first build of A inside the worker,
selecting B then A again, and editing plus reverting A before releasing it
failed on every run before the fix — the second build of A ran concurrently
with the paused first build, and after the revert the published form's target
block was not in the current document, so a commit would have been silently
dropped by the stale-block guard in `EntryFormViewModel.Commit`. No exception
surfaced in this scenario; the generation check discarded the outdated build
but could not protect the form that had already been published. The snapshot approach used by row checks
would leave the form holding tokens from a copy unless every editable block
were rebound to the live document.

**Option 1 verification (28 December 2026).** Selection and row replacement
share a semaphore. After acquiring it, the UI thread skips stale requests,
parses the document, resolves the block and reads the current map links for
each attempt. Before publication it checks the link snapshot again because
a team or siege edit can change the links without changing the selected file.
The worker takes the same per-file lock as synchronous builds, form commits,
structural edits, diagnostic fixes, replacement and revert. It checks the
revision before reading any tokens, so a queued revert cannot trigger lazy parsing on the worker. A change before
publication causes a retry for the current selection. Construction errors
propagate. An edit can wait synchronously for construction already in progress
on that file, but the worker releases the lock before returning to the UI.

The regression tests observe the pending semaphore wait for both A → B → A
and row replacement behind a paused selection. They check that the queued
request builds only once after a revert and commits into the current document.
A separate test commits the previous form during a same-selection rebuild
and checks that the retry displays the edit. A field probe and a construction
callback verify that commits and both build paths hold the same file lock.
Changing a team reference while a class selection was queued or its row
rebuild was in flight reproduced an empty map list in both cases before the
snapshot fix. Both tests now show the linked map. The full suite passed
all 1,702 tests with no skips.

**Selection latency.** Local Windows Debug run through TestApp before the map-link snapshot fix, timing
`TrySelectRowAsync` through completion with a stopwatch. Each run used 10
warm-ups and 100 measured selections between two synthetic 11,403-character
`.mbch` files (SampleClasses.Drone plus 500 extra key/value lines each).
These timings exclude window rendering. The queued run held the first worker
at the pre-construction hook for a requested 50 ms after starting the timed
selection. Its delay includes timer scheduling and illustrates the cost of
waiting behind stale work.

| Scenario | Median | 95th percentile |
| --- | ---: | ---: |
| Original staged gate, alternating rows | 31.3 ms | 60.4 ms |
| Revised gate and file lock, alternating rows | 32.6 ms | 53.8 ms |
| Revised gate and file lock, queued behind paused selection | 83.4 ms | 95.0 ms |

## Grid and form polish

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| EDIT-01 | Done | S | — | Persist resized widths by file type and stable column ID. Reopen two types, verify independent widths and fall back to measured widths for new columns. Done: `AppSettings.GridColumnWidths` by file type tab id and stable column id (template fields as `field:<field>`); the grid handles header edge drags itself, because the locked column bounds block DataGrid's own, and saves once per drag. Verified in `GridColumnWidthTests` and `KeyboardAccessTests.GridColumnWidths_ApplyPerFileType_AndResizingPersists`. |
| EDIT-02 | Done | M | — | Make diagnostics navigable: a focusable location button, Enter to jump to the exact occurrence and a return shortcut. Target the corresponding field in another section when visible and fall back to raw selection when it is hidden. Test duplicate keys, keyboard-only operation, screen-reader announcements and a missing or hidden field without mutating text. Done: Enter jumps to the visible field showing the reported occurrence (tab switch + focus), else to the exact token in Raw; Alt+Left returns to the same location button; jumps are announced. Verified in `DiagnosticNavigationTests` and `KeyboardAccessTests.DiagnosticLocation_*`. |
| EDIT-03 | Done | S | — | Hide section tabs when visibility rules or variant chains hide every field. Test both transitions and move selection if the active tab disappears. Done: `VisibleTabs` drives the tab strip; a section with no visible field and no related files drops out and returns, moving selection to the next (else previous) visible tab. Verified in `ConditionalFieldTests` (`SectionTab_*`). |
| EDIT-04 | Done | S | — | Show edited, error and unsaved states in words in the form. Check contrast in all nine themes. See [details](#edit-04-field-and-file-state). |
| EDIT-05 | Done | S | — | Show the sort direction in the column header. Verify it after pointer and keyboard sorting, filtering and edits. See [details](#edit-05-sort-indicator). |
| EDIT-06 | Done | M | — | Save column visibility and order per profile and file type. Round-trip a layout across profile changes. See [details](#edit-06-column-layout). |
| EDIT-12 | Done | M | EDIT-03 | Give dense forms a section finder with counts for changed, invalid and hidden fields. See [details](#edit-12-section-finder). |

Task details were checked against `fee6d51` on 28 December 2026 by reading the
code. Completed tasks record subsequent verification below.

### EDIT-04 Field and file state

Done. The [form](../../Views/EntryFormPane.axaml) shows **Edited** or the
field error below the control. The header reports **Unsaved changes** or
**No unsaved changes** from `GameFile.HasPendingEdits`. The status bar still
counts files. Validation badges use primary text and colored outlines.

- [x] Capture the initial field value in `EndInit`. Use `IsEdited` for tint and
  accessible help. Keep `IsDirty` for committing a previously written value.
- [x] Verify typing back before and after a commit, Form/Raw synchronization,
  invalid input, correction, reselect and revert all in
  `KeyboardAccessTests.FormState_DistinguishesLocalEditsFromPendingFileChanges`.
  `AnonymousStageTests` also covers returning a raw block to its initial value.
- [x] Verify a copy leaves the header pending and overwriting clears it in
  `SaveSafetyTests`.
- [x] Read all nine palettes in `SettingsAndThemeTests`. Header text on
  `BgPanel` measures at least 8.16:1 and inline errors on `BgSurface` at
  least 4.56:1 (rounded).

All 2,216 tests passed on Windows, including the asset category checks.
Headless review at 1000 × 640 in Dark confirmed that Maximum Health shows
**Edited** at 51, an inline error at abc and no tint on return to 50. At
840 × 540 in Dwarf the file state and byte count wrap without obscuring
either Identity field. Live assistive technology and higher display scales
remain unchecked.

Excluded: other palette changes, which belong to [PLAT-03](platform-maintenance.md).

### EDIT-05 Sort indicator

[EntryGrid](../../Views/EntryGrid.axaml.cs) sorts by stable column ID and uses a
header template with space for a direction arrow. The grid owns its row order,
so the arrow and accessible names follow the visible sort instead of Avalonia's
internal sorting state. Edits notify the view even without a row reset.

**Verification.** Headless [KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.Grid.cs)
exercise pointer and keyboard sorting in both directions, check the rendered
arrows and automation names, and distinguish matching template and built-in
titles. They cover filtering, tab changes, an edit, a separate related-files
sort and return, and resizing from both sides of a header edge. Browsing
keeps the synthetic files clean. The full suite passed all 2,283 tests with no
skips. No manual screen-reader check was performed.

Excluded: sorting by several columns.

### EDIT-06 Column layout

Done. [ProfileSettings](../../Models/Game/ProfileSettings.cs) stores column order and
hidden IDs per tab. **Name** stays visible. Widths remain app-wide. **Columns**
allows keyboard changes and reset. Header drags save on `ColumnReordered`.
**Sort** identifies hidden columns and preserves the active sort.

**Verification.** [GridColumnLayoutTests](../../JediEdit.Tests/GridColumnLayoutTests.cs)
round-trip two tabs in two profiles, check a detached rename with `LastUsedUtc`,
load legacy and partial JSON, and exercise missing, new and returning fields.
Headless [KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.Grid.cs)
cover switching profiles and tabs, hiding the sorted column, moving both ways,
resetting, dragging a header and resizing from either side of an edge.
The full suite passed all 2,288 tests with no skips. An 840 × 540 screenshot
confirmed that the filter controls, **Sort** and **Columns** fit side by side.
Keyboard and pointer checks used headless input. No manual screen-reader
check was performed.

Excluded: named layouts and export.

### EDIT-12 Section finder

**Find section** (Ctrl+J or Cmd+J) lists all tabs with edited, invalid and hidden
field counts. Searching matches titles, labels and keys. Unavailable results explain
why they cannot be selected. Selecting a field calls `EntryFormPane.FocusField`.
The wrapping strip scrolls within 90 logical pixels and the compact picker remains
available in short windows.

[ConditionalFieldTests](../../JediEdit.Tests/ConditionalFieldTests.cs) cover
visibility transitions, edits and related files. [SiegeEditorTests](../../JediEdit.Tests/SiegeEditorTests.cs)
cover nested objective counts and matches. [KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.Design.cs)
exercise the button and shortcut, Esc focus restoration, unchanged bytes, field
focus, long titles and scrolling to the selected section. The shortcut table in
[accessibility.md](../accessibility.md) is checked against `Shortcuts`.

Visually inspected headless Skia renders at 840 × 540 and a narrow finder with a
long section title at 200% scaling in the dark theme. Keyboard input used the
headless driver, including Down followed by Enter in the results. The full suite
passed all 2,291 tests with no skips.

Excluded: searching other files (EDIT-19). [AUD-01](platform-maintenance.md#aud-01-profile-wide-problems) lists problems only.

## Authoring workflows

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| EDIT-07 | Done | M | — | Save selected fields across sections as a named preset, with or without a file. Apply to one entry and verify only those fields change after reopening. See [details](#edit-07-form-presets). |
| EDIT-08 | Done | M | — | Create a class from a loaded one with a unique identity. The source stays unchanged. See [details](#edit-08-new-class-from-an-existing-one). |
| EDIT-09 | Done | M | — | Open nested folders with progress and cancellation. Verify duplicate winners. See [details](#edit-09-recursive-folders). |
| EDIT-10 | Done | M | — | Combine filters for class, model, origin and map. See [details](#edit-10-combined-filters). |
| EDIT-11 | Done | M | — | Preview random class values under a power cap. Cancel without changes and verify the cap on apply. See [details](#edit-11-randomizer). |
| EDIT-13 | Done | M | EDIT-02 | Step through every occurrence of a reference. Two in one block must be reachable separately. See [details](#edit-13-reference-occurrences). |
| EDIT-14 | Rejected | S | EDIT-07 | The standalone weapon override format is deprecated. Keep its ID retired. No registration, import or export. |
| EDIT-15 | Ready | M | EDIT-07, AUD-06, AUD-18 | Preview and apply one preset as a reversible batch across selected entries. |
| EDIT-17 | Done | M | — | [Index structured content](#edit-17-structural-similarity). |
| EDIT-16 | Done | M | EDIT-17 | [Rank similar entries](#edit-16-similar-entries). |
| EDIT-18 | Done | M | EDIT-17 | [Review near duplicates](#edit-18-near-duplicate-review). |
| EDIT-19 | Ready | M | EDIT-12, EDIT-13, PERF-04 | Search literal field names and values across the profile and jump to exact matches. |
| EDIT-20 | Done | M | EDIT-13 | Focus the exact control for a reference or select its current Raw range. |

### EDIT-07 Form presets

Presets combine scalar fields from multiple sections and `WeaponInfo` or
`ForceInfo` blocks, applied to the selected entry.

- [x] Store presets in `presets.json` through [JsonStore](../../Services/JsonStore.cs),
  with name, category, template and ordered groups of field and value pairs.
  Pass the store into `MainViewModel` as settings are, so `TestApp` never touches real files.
- [x] **Save as preset** lets the user select and edit fields across sections using
  a separate draft, with or without a file. Leave out `list`, directive and per-occurrence fields,
  whose editors do not commit from `Value`.
- [x] **Apply preset** previews old and new values. Then set `FieldViewModel.Value`,
  call `Commit` and rebuild the form. Setting `Value` alone leaves flag and level
  checkboxes outdated. This path keeps quoting and validation in one place.
- [x] Skip fields the template or game does not have and say which. Allow rename and delete.
  Filter the library by name, category and included section.
- [x] Test save, reopen and compare tokens outside the preset byte for byte. Cover flags,
  levels, a hidden field, a missing block, a value already equal and an unreadable store.

Verified with `FormPresetTests`. Saved presets were reloaded and applied to a
second class. Its reopened copy matched the expected bytes, including comments,
CRLF, unknown keys and unselected values. Tests also cover the raw editor and
grid, rebuilt flags and levels, hidden and game-specific fields, missing blocks,
repeated block names matched by occurrence, unchanged values, rename, delete
and unreadable JSON backup. `KeyboardAccessTests.Presets_KeyboardSavePreviewAndApply`
exercised selection, save, Escape, preview and apply in headless Avalonia.
The expanded tests cover migration of single-section presets, category and section
filtering, independent edits and one application across two sections and both
override types. `Presets_EditAcrossSectionsAndFilterWithoutAnOpenFile` exercises
the empty Form tab and editable overrides. Headless screenshots of a synthetic
class at 1000 × 640 and its 900 × 650 preset dialog confirmed that the buttons
share the header, the section strip uses the full width and both override
blocks are listed. No manual desktop check was run. Two unrelated asynchronous
tests timed out on the initial Release run. With `DOTNET_PROCESSOR_COUNT=4`,
`dotnet test JediEdit.sln --nologo -c Release` passed all 2,300 tests with no skips.

The section selection follow-up passed all 2,301 tests under the same settings.
`Presets_SelectAndUnselectAllOnlyAffectTheCurrentSection` checks both buttons
by keyboard, including the selection count, retained draft values and selections
in another block. A headless screenshot confirmed both controls sit above the field list.

Multi-entry application belongs to EDIT-15.

### EDIT-08 New class from an existing one

- [x] Ask for the class name and the target file. Compare the name and file stem with
  `MapLink.FileAliases` of all loaded `.mbch` and `.scl` files, ignoring case. Refuse a
  match and an existing target path.
- [x] Build the content from the source's current text with `ParseCopy`, change only
  `name` in `ClassInfo` and keep the encoding and BOM. State in the dialog when unsaved
  edits are included.
- [x] Run the same save checks as **Save**, write atomically, open the file through
  `OpenPathsAsync` and select it.
- [x] Test identity clashes by name and by stem, a character the encoding cannot store,
  a source inside a pk3, cancellation and a failed write. Assert that the source's bytes,
  revision and unsaved flag stay the same and that only the name token differs.

`NewClassTests` verified loose and edited pk3 sources, byte preservation, alias
collisions, encoding refusal, cancellation, failed writes and a target created
during validation. Headless keyboard tests verified focus and Escape. The native
file picker was simulated. With `DOTNET_PROCESSOR_COUNT=4`, `./tools/test.ps1 -Full`
passed all 2,316 tests with no skips.

Excluded: other formats, bundled starter classes and adding the class to a team.

### EDIT-09 Recursive folders

- [x] Walk folders in isolation, count skipped links and inaccessible folders,
  and sort recognized files by full path.
- [x] Offer both counts and a scope choice only when subfolders add files.
- [x] Show progress and Cancel while reading. Stage files and asset registrations
  until the final cancellation check.
- [x] Verify nested and empty results, unreadable folders, a link loop,
  cancellation, unsaved edits and deterministic duplicate winners.

`FolderOpeningTests` used synthetic files, a simulated access denial and a
Windows junction loop. Headless `KeyboardAccessTests` exercised the scope
dialog and canceled through the status bar. The native picker was bypassed.
With `DOTNET_PROCESSOR_COUNT=4`, `./tools/test.ps1 -Full` passed all 2,323
tests with no skips. After correcting the scan label, all seven focused
tests passed again, including an assertion on both progress labels.
Existing loose-file identity and reload priority are unchanged. Profiles
remember individual paths, not the folder.

### EDIT-10 Combined filters

- [x] **More filters** offers searchable class, model, origin and map lists.
  All choices intersect with the tab, name, category and file status. The map
  query uses `GameProfile.MapLinks` on the UI thread and follows winning copies.
- [x] Each active filter can be removed individually. **Clear filters**, hidden
  entry navigation, duplicate review and canceled close share one reset. Navigation
  retains a typed tab by switching to the target format. Canceled close shows all changes.
- [x] Edits keep their previous class, model and map matches until filters change.
- [x] `CombinedFilterTests` checks 21 pairs across the four lists, tab, name and
  status, missing values on reload, archive copies, map links, edits, canceled close
  and hidden References targets. `KeyboardAccessTests.CombinedFilters_SearchSelectAndRemoveWithKeyboard`
  exercises the flyout, search, choice and removal in headless Avalonia.

All 2,328 tests passed on Windows with no skips. UI verification was headless.

Excluded: saved filters and similar entries (EDIT-16).

### EDIT-11 Randomizer

This no longer waits for EDIT-07, because presets are optional inputs. Template limits
alone are not enough: none of the 24 numeric fields in the `WeaponInfo` and `ForceInfo`
templates has a minimum or maximum.

- [x] Limit the first version to `.mbch` health, armor, Force pool and Force powers. Let
  the user choose the fields and ranges. Suggest ranges from the loaded classes and
  template limits. Respect `MaxLevel` and standalone powers such as `FP_ALL`.
- [x] Generate on a `ParseCopy` with a visible seed. Score each candidate with
  `PowerEstimate.ComputeHeuristicScore` and the active power profile. Stop after a fixed
  number of attempts and explain when no candidate fits the cap.
- [x] Preview old and new values and the score, labeled as an estimate. **Try again**
  changes the seed.
- [x] Apply by setting `FieldViewModel.Value`, calling `Commit` and rebuilding the form. Check the file revision first and
  the score afterwards.
- [x] Test a fixed seed, a cap below the unchanged class, cancellation without a revision
  change, a file edited during the preview, and changes limited to the chosen fields.

`ClassRandomizerTests` verifies seeded replay, loaded ranges, the 100-attempt
limit, active weights, stale previews, standalone powers, level limits and
raw text after a selective commit. In headless Avalonia,
`KeyboardAccessTests.Randomizer_EscapeDiscardsPreviewWithoutEditingTheClass`
checks focus, preview, cap edits and cancellation. All 2,333 tests passed
on Windows with no skips. UI verification was headless only.

Excluded: weapons, themes such as sniper or grenades, and presets as inputs.

### EDIT-13 Reference occurrences

[ReferenceIndex](../../Services/ReferenceIndex.cs) records a decoded range and revision for each
match. The References tab groups numbered buttons by entry. Jumps retain the original search.

- [x] Record the start and length of each match with the scanned revision. Use the cached
  `OffsetOf` map from [PERF-02](platform-maintenance.md#perf-02-block-positions). Return positions
  from `AssetReferences.PositionedWords` for effects and entities.
- [x] List the occurrences under each entry, each with its own button.
- [x] On a jump, keep the origin entry, the list and the current position. Show
  "2 of 5" with **Previous**, **Next** and **Back** above the editor. Use F8 and Shift+F8.
- [x] Jump to the span in **Raw** with the caret logic from EDIT-02. When the revision
  differs, search again before moving.
- [x] While refreshing the same entry, keep the old list and mark it outdated. Clear it
  when another entry is selected.
- [x] Test two references in one block, two in one value, effects and entities, a CRLF
  file with a BOM, an edit before the target, and a removed reference. Check the
  announcements and that browsing changes no bytes.

[AssetReferenceTests](../../JediEdit.Tests/AssetReferenceTests.cs) covers byte preservation,
refreshes, removals, word positions, announcements and cross-entry navigation.
[WeaponReferenceTests](../../JediEdit.Tests/WeaponReferenceTests.cs) checks repeated names in
one value. The headless `KeyboardAccessTests.GoToButton_ReachesEntriesAndReferencesTabLeadsBack`
checks Enter, Raw focus and selection, both F8 directions and Back.
The full suite passed 2,338 tests. After refining the refresh notice and Back behavior,
the focused Reference run passed all 64 tests. UI verification was headless.

Excluded: jumping to the form field (EDIT-20) and canceling outdated scans
([PERF-04](platform-maintenance.md#perf-04-searches)).

### EDIT-17 Structural similarity

- [x] Cache parsed snapshots of edited files and definitions, index shared fields by format.
- [x] Ignore filenames and formatting. Preserve unknown fields, repeated values and ordered stages.
- [x] Test equivalence, changed and missing fields, weak evidence and cache invalidation.

[EntrySimilarityTests](../../JediEdit.Tests/EntrySimilarityTests.cs) verifies revision changes,
ordered shader stages, repeated unknown keys, differently named NPC definitions and
the automatic evidence threshold on synthetic files.

### EDIT-16 Similar entries

- [x] Add **Show similar entries** to the row menu across text formats, including unchanged rows.
- [x] Rank by structural similarity in the background and explain matches with field counts.
- [x] Show at most 20 matches, best first with a stable order for ties. List shadowed
  copies of one entry once, through the winner.
- [x] Test entries with the same name but different content, identical copies, no match,
  a changed selection during the search, and return to the previous list.

EntrySimilarityTests covers ranking, the 20-result limit and restoration of filters.
The headless [KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.cs)
exercise selection cancellation and Esc in the temporary grid.

### EDIT-18 Near duplicate review

- [x] Flag high-confidence matches across a profile at an adjustable 95% default.
- [x] Filter equivalent and near matches, explain scores and reuse Compare.
- [x] Verify edits, exact copies, winners and shadowed entries remain independent of similarity.

EntrySimilarityTests checks an inclusive 95% boundary, mixed exact and equivalent groups,
read-only comparison, override priority and removal after an unsaved edit. The headless
grid test changes the threshold from 95% to 80% and verifies the resulting rows.
The cutoff lasts for the session. Verification for EDIT-17, EDIT-16 and EDIT-18
with `./tools/test.ps1 -Full` passed all 2,146 tests with no skips. UI checks
ran in Avalonia headless mode. No manual desktop check was performed.

### EDIT-15 Batch presets

Extend [single-entry presets](#edit-07-form-presets) to explicitly selected
entries of one template. Preview per-entry changes, skipped hidden or missing
fields, unchanged values and validation failures on copies of current text.
Identify each source and shadow. No implicit inclusion of filtered-out rows.

- [ ] Group patches per physical file. Recheck all revisions and pending input
  before applying. An invalid patch, stale file or cancellation changes nothing.
- [ ] Reuse [batch undo](platform-maintenance.md#aud-06-batch-fixes) for one
  all-or-nothing restore. Refuse stale undo. Refresh form, grid, Raw and diagnostics.
  Leave files unsaved and binary staging alone.
- [ ] Test two entries in one file and one in a second file, one invalid value,
  a prior raw edit, an unchanged flag spelling and byte-exact undo.

### EDIT-19 Profile field search

Search parsed field keys, values or both by literal ordinal case-insensitive
substring. Use the current edited document for every loaded source, including
shadowed copies. Label source, winner, block, field and occurrence. List skipped
files. Exclude comments, binary members, regex and replacement.

- [ ] Reuse the cancellable search pattern in [References](../../ViewModels/MainViewModel.References.cs).
  Discard superseded results. Recheck the file revision before selecting the
  matched range in Raw. Never force a pending form edit to commit for a search.
- [ ] Test repeated keys, dirty text, a shadow containing the same value, a
  mid-search profile change and an edit before the target. Browsing stays clean.

### EDIT-20 Exact reference field

[Reference navigation](../../ViewModels/MainViewModel.References.cs) resolves the
current range against the owning block and the token each visible editor displays.

- [x] Revalidate or rescan first. Focus and scroll to a visible bound control.
  For hidden, ambiguous or unmapped controls, retain the current Raw selection.
  If the occurrence disappeared, report it and leave the caret alone.
- [x] Exercise keyboard navigation, Back, two equal references in different
  blocks, a hidden field and a stale result. Never reveal a hidden value by
  modifying its condition. Verify no dirty or rejected input is committed.

[AssetReferenceTests](../../JediEdit.Tests/AssetReferenceTests.cs) covers equal
muzzle effects in main and alternate attacks, stale results and pending or rejected input.
[KeyboardAccessTests](../../JediEdit.Tests/KeyboardAccessTests.Form.cs) exercises
Enter, both F8 directions, Back, hidden variants and shadowed scalar values headlessly.
Removing a reference in Raw left the caret in place. On Windows 10 x64, the
Reference filter passed 82 tests and the full Debug suite passed 2,723 with
no skips. UI verification was headless only.

## Generation and field analysis

| Task | Status | Size | Requires | Outcome |
| --- | --- | --- | --- | --- |
| EDIT-21 | Done | M | EDIT-11 | Extract shared generation logic and randomize `.scl` classes. |
| EDIT-22 | Done | M | EDIT-11 | Randomize one `.npc` definition and its optional equipment. |
| EDIT-23 | Done | M | EDIT-11 | Generate `.jkb` personalities and legal Force combinations. |
| EDIT-24 | Done | S | EDIT-11 | Prototype `.veh` and `.wpn` generation separately. |
| EDIT-25 | Done | M | EDIT-11 | Sample abilities and values using preset weights and numeric steps. |
| EDIT-26 | Done | M | EDIT-08, EDIT-25, EDIT-31 | Generate `.mbch` files and link them to an `.mbtc`. |
| EDIT-27 | Done | M | EDIT-21, EDIT-26, EDIT-35 | Generate `.scl` files and link them to a `.team`. |
| EDIT-28 | Done | M | — | Compute reusable field distributions for selected entries. |
| EDIT-29 | Done | M | EDIT-28, EDIT-32, EDIT-33 | Compare themes and flag potential scoring changes for review. |
| EDIT-30 | Done | M | EDIT-11, EDIT-28, EDIT-32 | Suggest a field value from peers and available power estimates. |
| EDIT-31 | Done | M | EDIT-07, EDIT-25 | Manage reusable generation presets and starter examples. |
| EDIT-32 | Done | M | EDIT-10 | Define overlapping themes with filters and membership overrides. |
| EDIT-33 | Done | M | EDIT-28, EDIT-32 | Explore, compare and export field distributions. |
| EDIT-34 | Done | M | EDIT-11 | Separate power profiles by format and preserve existing `.mbch` scoring. |
| EDIT-35 | Done | M | EDIT-21, EDIT-34 | Score siege classes and enforce optional generation caps. |
| EDIT-36 | Done | M | EDIT-22, EDIT-29, EDIT-34 | Estimate combat power per named NPC. |
| EDIT-37 | Done | M | EDIT-29, EDIT-34 | Estimate vehicle power independently of generation support. |
| EDIT-38 | Done | M | FMT-02, EDIT-29, EDIT-34 | Estimate weapon power from effective values. |
| EDIT-39 | Done | M | EDIT-24 | Expose vehicle durability and movement generation. |
| EDIT-40 | Done | M | EDIT-24 | Expose weapon overrides with attack-specific bounds. |

A theme selects comparable entries. A generation preset controls sampling.
A power profile scores the result. Keep each independently usable. A preset
may reference a saved theme for peer ranges when available. A missing theme
must be reported before generation. Never compare scores across formats.

### Verification of the generation and analysis work

`GenerationTests` covers JA levels, standalone zero, exact size boundaries,
NPC isolation and missing hilts, bot ranks and alignment, both feasibility
prototypes, preset constraints, steps and fixed-seed Duelist sampling.
`ClassRandomizerTests` retains MBCH replay and cap checks. `EditorAnalysisTests`
covers repeated fields, shadow inclusion, distribution arithmetic, inheritance,
theme overlap, persistence, overrides, changed entries and power migration.
`PowerProfileTests` retains the original score and budget fixtures. The
entry theme flyout and randomizer focus checks use headless Avalonia.

Windows 10 x64, .NET 10 Debug on the uncommitted tree based on `e580904`:
the full suite passed all 2,460 tests with no skips. The 32 plan checks
also passed in isolation. Live assistive technology and native displays
remain outside these checks.

### EDIT-21 Siege class generation

- [x] Extract seeded sampling, bounded retries, preview and revision checks
  from `ClassRandomizer`. Keep format rules separate and replay existing
  MBCH fixtures. Other generators can start against the EDIT-11 workflow
  independently and reuse the shared implementation as it lands.
- [x] Offer maximum and starting health and armor, weapons, Force powers,
  saber styles and class flags. Keep starting values within maxima without
  changing unselected fields. Preserve omitted defaults.
- [x] Test levels 0–5, standalone `0` and `FP_ALL`, impossible constraints,
  and the strict 4096-byte limit. Use ranges until SCL scoring is available.

### EDIT-22 NPC generation

- [x] Generate health, reactions, movement and combat settings for the
  selected definition. Default to preserving identity, appearance, sounds
  and scripts. Make equipment opt-in and restrict references to compatible
  assets available in the profile.
- [x] Start with ranges and relationship checks. Test two NPCs in one file,
  missing equipment and unchanged bytes in the other block. Enable a cap
  only when a dedicated NPC score is available.

### EDIT-23 Bot generation

- [x] Select combat traits (accuracy, reflexes, turning), personality
  (camping, saber specialization), weapon weights, Force powers and chat
  frequency or ability independently. Preserve chat text and attachments.
- [x] Reuse the Force editor's rank, side and budget rules to generate legal
  packed values. Round-trip boundary ranks, reject incompatible choices and
  verify unselected groups stay unchanged. Keep personality and difficulty
  independently configurable without a composite JKB score.

### EDIT-24 Vehicle and weapon feasibility

- [x] Prototype vehicle armor with malfunction thresholds. Assess shields,
  acceleration, handling and speed while preserving models, animations,
  sounds and weapon references.
- [x] Prototype a bounded weapon value. Assess damage, ammunition, firing
  intervals and spread. Preserve base references, models, effects, animations
  and omitted inherited values unless the user selects an override.
- [x] Replay one valid and one conflicting synthetic case per format. Record
  separate feasibility decisions and file implementation tasks for viable
  formats. Scoring remains useful even if generation is ruled out.

Both formats are viable for bounded explicit edits. `GenerationTests` replays
armor above and below the malfunction threshold and low-ammo counts inside
and outside 0–200. The prototypes were internal until the vehicle and weapon tasks below. Vehicle shields and
acceleration can use nonnegative ranges. Handling needs vehicle-specific
turn rates and speed needs ordered reverse, idle and forward values. For
weapons, ammo pools affect other weapons. Scope overrides to the selected
attack. Damage, fire time and spread all use zero for inheritance.
Keep omitted values untouched.

### Verification of the six editor workflows

`EditorWorkflowTests` exercises the optional SCL cap and independent settings,
vehicle type ranges and cancellation, and nested main and alternate attacks
with an unchanged neighboring weapon. The preset test saves at both scopes,
reopens a custom seed and compares the resulting preview. It rejects name
collisions, incompatible fields, invalid JSON and unsupported versions.
Report fixtures check overlaps, ties, sparse values and empty exports.
Auto-fill fixtures check explicit broadening, target ranking, unavailable
steps, changed settings, peer revisions and a one-field raw and grid update.
`KeyboardAccessTests` opens the three dialogs, edits a starter, duplicates
it, searches the report and cancels without writing game data.

The full Windows 10 x64 suite passed all 2,468 tests with no skips on the
uncommitted tree based on `e580904` (.NET 10 Debug). UI checks used headless
Avalonia. Native file pickers, live assistive technology and other desktop
platforms were outside this run.

### EDIT-39 Vehicle generation

- [x] Expose the prototype in vehicle forms. Add shield and movement ranges
  by vehicle type and enforce speed ordering and malfunction thresholds.
- [x] Verify a seeded preview and cancellation with unchanged assets, weapon
  links, sounds, animations and neighboring definitions.

### EDIT-40 Weapon generation

- [x] Expose low-ammo warnings and opt-in main and alternate attack overrides
  for damage, firing interval and spread. Explain zero and inherited values.
- [x] Test absent attacks, bounded intervals, inherited fields, references
  and unchanged neighboring weapons. Keep shared ammo pool edits separate.

### EDIT-25 Weighted generation

- [x] Add a versioned preset model and sampler to the existing generator.
  Support required, excluded and optional abilities, inclusion probabilities,
  relative weights for choices, values and ranges, and mutually exclusive
  groups. Zero weight excludes a choice. Reject negative weights, empty
  required pools and conflicting constraints before sampling.
- [x] Extend MBCH coverage to abilities, saber modifiers and ammunition.
  Support decimal steps such as 0.05 and integer steps such as 10 HP or
  ammo. Sample valid multiples directly before scoring. For step 10 test
  83–105 yielding 90 or 100 and 91–99 explaining why no value fits.
- [x] Compare a Duelist preset with uniform sampling over fixed seeds.
  Verify more frequent saber attributes and modifiers, deterministic replay,
  relationship checks and final cap compliance. Keep profile weights intact.

### EDIT-31 Generation preset editor

- [x] Reuse form preset management controls with a distinct generation
  preset type. Create, edit, duplicate, remove, import and export readable
  versioned JSON at global and game-profile scope. Show the active scope.
- [x] Offer editable copies of Duelist, Marksman, Tank and Support. Expose
  probabilities, weights, steps, ranges and exclusions for supported fields.
  Preview on a copy and flag incompatible fields before applying.
- [x] Round-trip a custom preset and seed across restart. Test invalid JSON,
  unsupported versions, name collisions, profile switching and cancellation
  without losing saved presets or changing fixed-value form presets.

### Verification of roster generation and heuristic review

`RosterTests` reopens a team built with Tank and Marksman presets, checks
independent rerolls and preserves an unknown class token, untouched slot,
subclass reference and both source files. It rejects incompatible encoding,
alias and destination collisions, stale source and power revisions and an
impossible cap. An injected second-write failure leaves no staged directory.
`HeuristicReviewTests` checks overlapping and correlated samples, sparse and
noisy fields, categorical separation, rare combinations, outliers, near-zero
means and unchanged weights. Headless `KeyboardAccessTests` covers cancelling
a roster preview and rerunning review after changing a threshold.

On the uncommitted tree based on `e580904`, all 2,476 tests passed with
no skips on Windows 10 x64 (.NET 10 Debug). UI coverage used headless
Avalonia. Native file pickers, live assistive technology and other
desktop platforms remain unverified.

### EDIT-26 MBTC rosters

- [x] Add **Generate classes…** to the team editor. Choose source classes
  or starter templates, repeat a preset across slots and edit each name,
  filename, preset and cap. Suggest unique identities and paths.
- [x] Derive independent slot seeds from a master seed. Preview files,
  reference changes, individual estimates and a team total. Reroll one slot
  without affecting others. Leave automatic team balancing out of scope.
- [x] Default to new files. Preflight the entire batch including aliases,
  paths, revisions, encoding and save checks. Stage writes, publish links
  only after classes succeed and recover from partial failures. Preserve
  unrelated slots, subclass links and existing files.
- [x] Reopen a team with two different presets. Test cancellation, collisions,
  stale inputs, impossible caps and a failed second write without leaving
  partial links or orphaned output.

### EDIT-27 TEAM rosters

- [x] Reuse the roster editor with SCL presets and caps. Accept slots 1–16,
  omit subclass controls and require SCL and TEAM sizes below 4096 and
  2048 bytes respectively. Resolve all generated references before acceptance.
- [x] Repeat the batch failure checks with a synthetic TEAM. Reopen slot 16,
  reject slot 17 and test both exact byte limits.

### EDIT-28 Field statistics

- [x] Build a read-only service for parsed fields alongside the
  [asset measurements](asset-authoring.md#asset-17-asset-statistics).
  Accept all entries of a type, selections, filters, archives, profiles,
  teams or maps. Group by format and template path. Count repeated block
  occurrences separately and report distinct entry counts. Default to
  winners with an explicit option to include shadows.
- [x] Report sample size, coverage, missing, invalid, inherited and explicit
  default counts. Separate authored and effective views where defaults or
  inheritance are known. Keep unknowns distinct from zero.
- [x] Compute numeric mean, median, all modes, range, percentiles, IQR,
  population variance and standard deviation. Report boolean proportions,
  enum frequencies, flag combinations and per-flag rates, ability inclusion
  and levels, and distinct counts and common text or references.
- [x] Verify 10, 10, 20, 20 gives mean and median 15, both modes and variance
  25. Test empty groups, missing versus zero, inherited overrides, repeated
  fields and duplicate sources without requiring game files.

### EDIT-32 Theme filters

- [x] Save reusable named filters by format, including equipment, abilities
  and field conditions. Allow overlapping themes and explicit membership
  inclusions and exclusions that override filter matches.
- [x] Offer editable Duelist, Marksman, Heavy and Force user examples.
  Reopen saved definitions, test a class matching two themes and verify
  manual overrides, changed entries and missing references across profiles.

### EDIT-33 Statistics reports

- [x] Provide a searchable field table, distribution charts, side-by-side
  theme comparisons and CSV/JSON export. Show selection, coverage, counting
  rules and authored or effective mode with each report.
- [x] Verify exports match the displayed values for overlapping groups,
  tied modes, empty selections and sparse fields. Count each entry once in
  a combined selection even if it matches multiple themes.

### EDIT-29 Heuristic review

- [x] Start with configurable thresholds of 20 valid samples per group,
  80% coverage, at least two groups, numeric coefficient of variation at
  most 10% where meaningful and categorical dominance of at least 90%.
  Flag near-zero means and unsuitable scales for separate review.
- [x] Rank stable fields with large differences between themes above fields
  constant everywhere. Show sample counts, distributions, overlap and
  defining filter fields so users can spot circular comparisons.
- [x] Surface potential new categories, frequent defaults or omissions,
  outliers, unusual combinations, correlations, possible double-counting
  and weights worth reviewing where a profile exists. Never change weights
  automatically. Test noisy, sparse, correlated and theme-specific fixtures.

### EDIT-30 Single-field auto-fill

- [x] Offer **Typical value**, **Target power** and **Balanced** on supported
  fields. Use same-format, same-theme peers excluding the current entry and
  shadows. With insufficient data, explain the gap and offer to broaden
  selection explicitly. Without scoring, offer Typical value only.
- [x] Rank legal values by peer frequency or proximity to the median for
  Typical value, and by absolute score error for Target power. Default to
  Balanced when scored, combining both ranks equally. Start with the median
  peer score under the active format profile and allow a custom target.
  Respect configured steps when available without requiring a preset.
- [x] Score on copies. Preview alternatives, sample count, typical range,
  rounding, target and estimated before/after scores. Require acceptance.
  Test changed themes and weights, no legal fit, cancellation and stale
  previews. Commit only the selected field and verify raw text and grid.

## Format-specific power estimates

Use independent component definitions, defaults, weights and caps for each
format. Expose each in **Settings → Balance** with a contribution breakdown,
preview and reset for that format alone. Use the same estimate in the grid,
generation and auto-fill wherever supported. Label estimates by format and
report missing inputs. Never substitute another format's score.

### EDIT-34 MBCH power heuristic

- [x] Dispatch scoring by format and selected entry. Migrate existing
  `Power` settings to MBCH without changing custom weights, caps, omitted
  levels, multiplier defaults or scores. Keep point-buy budgets separate.
- [x] Test legacy and corrupt settings, per-format reset, unchanged seeded
  MBCH caps and unsupported formats returning no estimate. Verify profile
  changes invalidate stale previews without editing game data.

### EDIT-35 SCL power heuristic

- [x] Define JA-specific weights for health, armor, loadout, Force levels,
  styles and flags. Account for starting values without counting maximum
  resources twice. Handle omitted defaults, `0` and `FP_ALL` explicitly.
- [x] Enable optional SCL generation caps. Test a hand-calculated score,
  impossible cap and different MBCH and SCL weights on matching field names.

### EDIT-36 NPC power heuristic

- [x] Use field analysis to calibrate combat contributions for health,
  reactions, movement, abilities and equipment. Exclude cosmetic traits.
  Score each named definition independently and enable NPC generation caps.
- [x] Verify two NPCs in one file have independent breakdowns, stronger
  combat settings change the expected contribution and a missing equipment
  reference is explained. Test cap rejection without edits.

### EDIT-37 VEH power heuristic

- [x] Calibrate durability, shields, mobility and armament separately by
  vehicle role using field analysis. Document units and avoid counting
  linked weapon contributions twice. Handle unresolved references explicitly.
- [x] Compare synthetic vehicles differing in one component. Check zero
  shields, missing armament and independent tuning without a generator.

### Verification of TEAM rosters and named entry power

`RosterTests` reopens class16, rejects gaps and out-of-range slots, checks
both exact byte limits, and covers conflicts, caps, changed settings and
a failed second write. `KeyboardAccessTests` cancels a TEAM preview.

The local field sample contained 284 NPC blocks. Authored medians included
150 health (175 samples), reactions and movement 3 (205), run speed 200
(200) and push rank 2 (70). Vehicle armor and speed baselines use medians
for 78 fighters, 10 walkers, 13 speeders and 10 animals. Sparse shield
data uses a 150-point reference outside fighters. Deka and flier use the
generator's role groupings. Weights and caps are editorial starting values.

`EditorWorkflowTests` compares two NPCs in one document, repeated weapons,
unresolved equipment, cap rejection, role-normalized vehicles, zero shields,
shared mounts and independent reset. See the [units and baselines](../user-guide.md#power-estimate).

The full .NET 10 Debug run on Windows 10 x64 passed all 2,485 tests
with no skips on the working tree based on `e580904`. UI checks used
headless Avalonia. Native desktop and in-game behavior remain unverified.

### EDIT-38 WPN power heuristic

- [x] Reuse [FMT-02](format-coverage.md#fmt-02-weapon-damage-estimate) for
  resolved main-attack damage per second. Keep that metric visible separately
  from the weighted estimate. Include
  ammunition economy and spread. Document units, firing modes and how
  sustained output avoids counting damage and rate twice.
- [x] Verify equivalent inherited and explicit values score alike without
  writing omitted fields. Test missing bases, inheritance cycles, zero
  intervals and a single override changing only expected contributions.

`WeaponPowerTests` compares inherited and explicit weapons, checks separate
energy and spread overrides, rejects unscorable or stale capped previews
and applies a target-power suggestion without copying inherited timing.
See the [scoring units and exclusions](../user-guide.md#power-estimate).
The [shared verification run](format-coverage.md#verification-of-weapon-inheritance-and-damage-estimates)
passed all 2,495 tests on Windows 10 x64 after the initial timeout with
`DOTNET_ThreadPool_ForceMinWorkerThreads=20` on the rerun.

### Generation and analysis review

The review of EDIT-21–40 added checks for rejected commits on detached
forms, SWGL weapon draws replacing repeated NPC weapons, movement and saber
constraints, vehicle role ranges, extreme weights and zero regeneration.
The sampler test compares applied values across fixed seeds. Preset coverage
includes a failed save and retry, search during rename, SCL starters and
recovery of malformed settings. Statistics checks include CSV formula
prefixes, empty distributions and a target below the current value in a
wide auto-fill range. Headless tests cover initial focus and slot names.

The first full review run on Windows 10 x64 (.NET 10 Debug, working tree
based on `e580904`) passed 2,522 of 2,523 tests. The asset-reference
cancellation test timed out waiting for the first scan. After adding zero
regeneration and partial settings backup checks, the full rerun with
`DOTNET_ThreadPool_ForceMinWorkerThreads=20` passed all 2,525 tests
with no skips. The run used SDK 10.0.405 and headless Avalonia. Native
file pickers, screen reader announcements and in-game behavior remain
unverified.
