# Editor improvements

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

FIX-01, EDIT-01 to EDIT-04 and EDIT-16 to EDIT-18 are done. The remaining tasks can ship independently unless a prerequisite is listed. Start with EDIT-05. Use synthetic profiles through TestApp and verify browsing stays byte-neutral.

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
| EDIT-05 | Ready | S | — | Show the sort direction in the column header. Verify it after pointer and keyboard sorting, filtering and edits. See [details](#edit-05-sort-indicator). |
| EDIT-06 | Ready | M | — | Save column visibility and order per profile and file type. Round-trip a layout across profile changes. See [details](#edit-06-column-layout). |
| EDIT-12 | Ready | M | EDIT-03 | Give dense forms a section finder with counts for changed, invalid and hidden fields. See [details](#edit-12-section-finder). |

Task details were checked against `fee6d51` on 28 December 2026 by reading the
code. Nothing below has been implemented.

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

Avalonia.Controls.DataGrid 12.1.2 still keeps the header's `CurrentSortingState`
internal. `DataGridColumn.Sort()` and `ClearSort()` are public but act on the grid's
own sorting, which [EntryGrid](../../Views/EntryGrid.axaml.cs) replaces. The public
`HeaderTemplate` allows a custom header without either.

- [ ] Give each column a small header model with its text, stable column ID and sort
  direction. Draw the arrow in `HeaderTemplate` and include the direction in the
  automation name. Leave room for it when measuring.
- [ ] Sort by the IDs in `_columnIds` instead of header text, so two columns with the
  same title stay separate.
- [ ] Update the arrow and the **Sort** button label together from `IsSorted`.
  `RefreshFileRows` clears the sort after an edit without resetting the rows, so the
  label can go stale. Raise a change notification there.
- [ ] Replace the outdated comment about Avalonia 11.1.
- [ ] Test pointer and keyboard sorting in both directions, a filter change, a tab
  change, an edit, and return from related files. Header edges must still resize.

Excluded: sorting by several columns.

### EDIT-06 Column layout

Widths are app-wide in `AppSettings`. Layouts belong in
[ProfileSettings](../../Models/Game/ProfileSettings.cs), keyed by file type tab ID with
an ordered list of column IDs and a set of hidden ones. Widths stay where they are.

- [ ] Store and normalize the layout. Keep unknown IDs, since a template may return.
  Put new template columns at their template position.
- [ ] Carry the layout through `ProfileDialogViewModel.BuildSettings`, which copies
  properties by hand and already loses `LastUsedUtc`. Preserve both and add a test.
- [ ] Have `RebuildColumns` add columns in stored order and skip hidden ones. **Name**
  always stays visible.
- [ ] Add a **Columns** button beside **Sort** with checkboxes, **Move left**,
  **Move right** and **Reset**. Everything must work by keyboard.
- [ ] Enable header dragging and save on `ColumnReordered`. Edge drags must still resize.
- [ ] Round-trip two file types in two profiles, edit a profile's name, hide the sorted
  column, remove and restore a template column, and load an old `profiles.json`.

Excluded: named layouts and export.

### EDIT-12 Section finder

The class template has 17 sections and the vehicle template 12, before block tabs. The
strip in the [form](../../Views/EntryFormPane.axaml) wraps with both scrollbars off, so
it takes height from the fields.

- [ ] Give all tab types a common title and field list. Count edited fields (`IsEdited`
  from EDIT-04), fields with errors and fields
  hidden by visibility rules. Include nested blocks.
- [ ] Add a **Find section** button that opens a searchable list of `AllTabs`. Match
  section titles, field labels and keys. List a fully hidden section as unavailable
  with the reason.
- [ ] Choosing a section selects it. Choosing a field also focuses it through
  `EntryFormPane.FocusField`. **Esc** returns focus to where it was.
- [ ] Limit the strip's height and let it scroll. Keep the selected tab in view.
- [ ] Register the shortcut in [Shortcuts](../../Views/Shortcuts.cs) and
  [accessibility.md](../accessibility.md), which a test compares.
- [ ] Test counts after an edit and a visibility change, related-file tabs, and opening
  the list without changing any bytes. Check by hand at 840 × 540, at 200% scaling and
  with long labels.

Excluded: searching other files, which has no task yet. [AUD-01](platform-maintenance.md#aud-01-profile-wide-problems) lists problems only.

## Authoring workflows

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| EDIT-07 | Ready | M | — | Save selected fields as a named preset and apply it to another entry. Only those fields may change after reopening. See [details](#edit-07-form-presets). |
| EDIT-08 | Ready | M | — | Create a class from a loaded one with a unique identity. The source stays unchanged. See [details](#edit-08-new-class-from-an-existing-one). |
| EDIT-09 | Ready | M | — | Open nested folders with progress and cancellation. Verify duplicate winners. See [details](#edit-09-recursive-folders). |
| EDIT-10 | Ready | M | — | Combine filters for class, model, origin and map. See [details](#edit-10-combined-filters). |
| EDIT-11 | Ready | M | — | Preview random class values under a power cap. Cancel without changes and verify the cap on apply. See [details](#edit-11-randomizer). |
| EDIT-13 | Ready | M | EDIT-02 | Step through every occurrence of a reference. Two in one block must be reachable separately. See [details](#edit-13-reference-occurrences). |
| EDIT-14 | Proposed | S | EDIT-07 | Import and export `.mbwo` weapon overrides. Split from EDIT-07. See [open questions](#split-off-work). |
| EDIT-15 | Proposed | M | EDIT-07 | Apply a preset to several entries at once. Split from EDIT-07. See [open questions](#split-off-work). |
| EDIT-17 | Done | M | — | [Index structured content](#edit-17-structural-similarity). |
| EDIT-16 | Done | M | EDIT-17 | [Rank similar entries](#edit-16-similar-entries). |
| EDIT-18 | Done | M | EDIT-17 | [Review near duplicates](#edit-18-near-duplicate-review). |

### EDIT-07 Form presets

The first version covers scalar fields of one form section or one `WeaponInfo` or
`ForceInfo` block, applied to the selected entry.

- [ ] Store presets in `presets.json` through [JsonStore](../../Services/JsonStore.cs),
  with name, template, scope (section or block name) and ordered field and value pairs.
  Pass the store into `MainViewModel` as settings are, so `TestApp` never touches real files.
- [ ] **Save as preset** lists the scope's fields and lets the user choose. Offer only
  fields present in the file. Leave out `list`, directive and per-occurrence fields,
  whose editors do not commit from `Value`.
- [ ] **Apply preset** previews old and new values. Then set `FieldViewModel.Value`,
  call `Commit` and rebuild the form. Setting `Value` alone leaves flag and level
  checkboxes outdated. This path keeps quoting and validation in one place.
- [ ] Skip fields the template or game does not have and say which. Allow rename and delete.
- [ ] Test save, reopen and compare tokens outside the preset byte for byte. Cover flags,
  levels, a hidden field, a missing block, a value already equal and an unreadable store.

Excluded: `.mbwo` files (EDIT-14) and several entries at once (EDIT-15).

### EDIT-08 New class from an existing one

The app has no way to create a file. Start from a loaded `.mbch` and write a new loose
file, which avoids inventing a blank baseline and adding unsaved files to a profile.

- [ ] Ask for the class name and the target file. Compare the name and file stem with
  `MapLink.FileAliases` of all loaded `.mbch` and `.scl` files, ignoring case. Refuse a
  match and an existing target path.
- [ ] Build the content from the source's current text with `ParseCopy`, change only
  `name` in `ClassInfo` and keep the encoding and BOM. State in the dialog when unsaved
  edits are included.
- [ ] Run the same save checks as **Save**, write atomically, open the file through
  `OpenPathsAsync` and select it.
- [ ] Test identity clashes by name and by stem, a character the encoding cannot store,
  a source inside a pk3, cancellation and a failed write. Assert that the source's bytes,
  revision and unsaved flag stay the same and that only the name token differs.

Excluded: other formats, bundled starter classes and adding the class to a team.

### EDIT-09 Recursive folders

`FileService.EnumerateLooseTextFiles` reads the top level only and returns an empty list
for any error. One unreadable subfolder would hide everything in a recursive search.

- [ ] Search subfolders with inaccessible folders skipped and links not followed. Report
  how many were skipped. Sort by full path so the load order is the same every time.
- [ ] The system folder picker has no room for an option. After picking, ask whether to
  include subfolders only when they contain recognized files, and give both counts.
- [ ] Report "Opening files: 120 of 900" in the status bar and offer **Cancel** while
  reading. A canceled load leaves the profile unchanged. `LoadLooseFiles` registers some
  assets while it reads, so move that to the final install step.
- [ ] Test nested, empty and unreadable folders, a link loop, cancellation, and reopening
  with unsaved edits. Two files with the same name in different folders must follow the
  documented rule that the later one wins, with the same result on every load.

Most loose files are identified by file name alone, so equal names in unrelated folders
count as duplicates. Recursive loading makes this more visible. Mention it in the user
guide and leave the identity rule unchanged here. Excluded: remembering the folder.

### EDIT-10 Combined filters

The tab strip, name box and [RowFilter](../../ViewModels/MainViewModel.Filters.cs) list
already combine. Format is covered by the tabs. Add class, model, origin and map.

- [ ] Add a **More filters** button with one searchable list per filter, filled from the
  loaded rows. All active filters must match. Class and model apply to rows with those
  values. Map uses `GameProfile.MapLinks`, read on the UI thread.
- [ ] Show each active filter with its own remove button, plus **Clear filters**.
- [ ] Clear all filters in one method. Use it in `OpenEntryAsync` and `ShowAllDuplicates`,
  which reset them one by one, and after a canceled close, so no changed file stays hidden.
- [ ] Keep an edited row listed until a filter changes, as **Major issues** does.
- [ ] Test every pair of filters, a value that disappears after a reload, two same-named
  files from different pk3s, and opening a hidden entry from **References**.

Excluded: saved filters and similar entries (EDIT-16).

### EDIT-11 Randomizer

This no longer waits for EDIT-07, because presets are optional inputs. Template limits
alone are not enough: none of the 24 numeric fields in the `WeaponInfo` and `ForceInfo`
templates has a minimum or maximum.

- [ ] Limit the first version to `.mbch` health, armor, Force pool and Force powers. Let
  the user choose the fields and ranges. Suggest ranges from the loaded classes and
  template limits. Respect `MaxLevel` and standalone powers such as `FP_ALL`.
- [ ] Generate on a `ParseCopy` with a visible seed. Score each candidate with
  `PowerEstimate.ComputeHeuristicScore` and the active power profile. Stop after a fixed
  number of attempts and explain when no candidate fits the cap.
- [ ] Preview old and new values and the score, labeled as an estimate. **Try again**
  changes the seed.
- [ ] Apply by setting `FieldViewModel.Value`, calling `Commit` and rebuilding the form. Check the file revision first and
  the score afterwards.
- [ ] Test a fixed seed, a cap below the unchanged class, cancellation without a revision
  change, a file edited during the preview, and changes limited to the chosen fields.

Excluded: weapons, themes such as sniper or grenades, and presets as inputs.

### EDIT-13 Reference occurrences

[ReferenceIndex](../../Services/ReferenceIndex.cs) keeps a label per match, and the pane
joins the labels per entry. Following a result selects its row, which starts a new search
for that row and loses the list. Next and previous need a list that survives selection.

- [ ] Record the start and length of each match with the scanned revision. Use the cached
  `OffsetOf` map from [PERF-02](platform-maintenance.md#perf-02-block-positions). Return positions
  from `AssetReferences.Words` for effects and entities.
- [ ] List the occurrences under each entry, each with its own button.
- [ ] On a jump, keep the origin entry, the list and the current position. Show
  "2 of 5" with **Previous**, **Next** and **Back** above the editor. Use F8 and Shift+F8.
- [ ] Jump to the span in **Raw** with the caret logic from EDIT-02. When the revision
  differs, search again before moving.
- [ ] While refreshing the same entry, keep the old list and mark it outdated. Clear it
  when another entry is selected.
- [ ] Test two references in one block, two in one value, effects and entities, a CRLF
  file with a BOM, an edit before the target, and a removed reference. Check the
  announcements and that browsing changes no bytes.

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
