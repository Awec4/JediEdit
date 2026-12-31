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

Excluded: searching other files, which has no task yet. [AUD-01](platform-maintenance.md#aud-01-profile-wide-problems) lists problems only.

## Authoring workflows

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| EDIT-07 | Done | M | — | Save selected fields across sections as a named preset, with or without a file. Apply to one entry and verify only those fields change after reopening. See [details](#edit-07-form-presets). |
| EDIT-08 | Done | M | — | Create a class from a loaded one with a unique identity. The source stays unchanged. See [details](#edit-08-new-class-from-an-existing-one). |
| EDIT-09 | Done | M | — | Open nested folders with progress and cancellation. Verify duplicate winners. See [details](#edit-09-recursive-folders). |
| EDIT-10 | Done | M | — | Combine filters for class, model, origin and map. See [details](#edit-10-combined-filters). |
| EDIT-11 | Done | M | — | Preview random class values under a power cap. Cancel without changes and verify the cap on apply. See [details](#edit-11-randomizer). |
| EDIT-13 | Done | M | EDIT-02 | Step through every occurrence of a reference. Two in one block must be reachable separately. See [details](#edit-13-reference-occurrences). |
| EDIT-14 | Proposed | S | EDIT-07 | Import and export `.mbwo` weapon overrides. Split from EDIT-07. See [open questions](#split-off-work). |
| EDIT-15 | Proposed | M | EDIT-07 | Apply a preset to several entries at once. Split from EDIT-07. See [open questions](#split-off-work). |
| EDIT-17 | Done | M | — | [Index structured content](#edit-17-structural-similarity). |
| EDIT-16 | Done | M | EDIT-17 | [Rank similar entries](#edit-16-similar-entries). |
| EDIT-18 | Done | M | EDIT-17 | [Review near duplicates](#edit-18-near-duplicate-review). |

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

Excluded: `.mbwo` files (EDIT-14) and several entries at once (EDIT-15).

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

Excluded: jumping to the form field and canceling outdated scans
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

### Split-off work

- **EDIT-14** — the four `.mbwo` samples in the local MB2 assets hold the body of a
  `WeaponInfo` block without its braces. Decide whether to register the format or only
  import and export it. Check the full key list against the `WeaponInfo` template and
  whether the game reads these files itself.
- **EDIT-15** — decide how to preview many entries, what happens to entries that fail
  validation and how to undo the whole operation.
