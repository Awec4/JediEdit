# Editor improvements

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

Start with a deterministic test for the possible form race. Grid and navigation changes can ship independently. Use synthetic profiles through TestApp and verify browsing stays byte-neutral.

## FIX-01 Concurrent form builds

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| FIX-01 | Ready | S | — | Pause the worker with a barrier in a synthetic A → B → A selection test. Edit and revert A. Assert the active form writes into the current document; check for stale blocks, exceptions and lost writes. Compare with the existing snapshot path. Record the result before choosing a fix. |

### A form build can overlap edits to the same file

Investigation only. The [selection](../../ViewModels/MainViewModel.Selection.cs)
and [row replacement](../../ViewModels/MainViewModel.Rows.cs) paths both dispatch
`BuildFormCore` to a worker. The suspected race has not been reproduced.
Selection checks its generation after the worker reads the live document, which
prevents stale publication but cannot stop a concurrent read; compare with the
[snapshot path](../../ViewModels/MainViewModel.RowChecks.cs) in row checks.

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

## Grid and form polish

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| EDIT-01 | Ready | S | — | Persist resized widths by file type and stable column ID. Reopen two types, verify independent widths and fall back to measured widths for new columns. |
| EDIT-02 | Ready | M | — | Make diagnostics navigable: a focusable location button, Enter to jump to the exact occurrence and a return shortcut. Target the corresponding field in another section when visible and fall back to raw selection when it is hidden. Test duplicate keys, keyboard-only operation, screen-reader announcements and a missing or hidden field without mutating text. |
| EDIT-03 | Ready | S | — | Hide section tabs when visibility rules or variant chains hide every field. Test both transitions and move selection if the active tab disappears. |
| EDIT-04 | Proposed | S | — | Explain edited, error and unmodified states in the status bar or form header. Check contrast and non-color cues. |
| EDIT-05 | Proposed | S | — | Check Avalonia 12 sort indicator support and consider a custom header. Verify direction after keyboard and pointer sorting. |
| EDIT-06 | Proposed | M | — | Save column visibility and order per profile. Round-trip a layout across profile changes before adding named, exportable presets. |
| EDIT-12 | Proposed | M | EDIT-03 | Give dense forms a section finder: a searchable list with counts for changed, invalid and hidden fields, since the wrapped tab list disables both scrollbars. Preserve related-file tabs under EDIT-03. Check minimum window size, high scaling and long labels without losing focus. |

[EntryGrid](../../Views/EntryGrid.axaml.cs) measures widths and sorts rows.
The existing comment about DataGridColumn.SortDirection describes Avalonia 11.1.
Check the current control before choosing a workaround.

For EDIT-02, start at the [diagnostics pane](../../Views/DiagnosticsPane.axaml)
and verify keyboard focus in the [form](../../Views/EntryFormPane.axaml).
For EDIT-03, [section construction](../../ViewModels/EntryFormViewModel.Sections.cs)
counts fields, related files and related siege files. Preserve tabs with visible
related or related-siege files even if every field is hidden.

## Authoring workflows

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| EDIT-07 | Proposed | M | — | Apply a named preset and verify only selected fields change after reopening. |
| EDIT-08 | Proposed | M | — | Generate a class and verify unique identity and unchanged baseline. |
| EDIT-09 | Proposed | M | — | Open nested folders with progress and verify duplicate winners. |
| EDIT-10 | Proposed | M | — | Exercise combined filters and similar-entry suggestions on duplicate names. |
| EDIT-11 | Proposed | M | EDIT-07 | Preview constrained random values, cancel without changes and verify the cap on apply. |
| EDIT-13 | Proposed | M | EDIT-02 | Retain occurrence and source span alongside grouped reference locations. Offer next/previous occurrence navigation and mark a search stale while it refreshes. Verify two references within a single block remain independently reachable. |

- **Form presets** — save, load and manage named weapon and force override
  presets and reusable field sets. Apply them across entries or use them as
  randomizer inputs. Consider `.mbwo` for importing and exporting weapon
  override presets. Apply imported values to inline `WeaponInfoN` blocks
  in `.mbch` files.
- **Generate entries from templates** — create a new `.mbch` or duplicate an
  existing entry from a template/class baseline, then edit it in the form.
- **Recursive folder loading** — optional recursive mode for **Open Folder** to
  load nested class directories, with duplicate resolution and progress reporting.
- **Advanced filters** — by class, model, origin pk3, format, and map link, in
  addition to the current extension/name/modified filters.
- **Similar-entry autocomplete** — side panel suggesting entries with shared class,
  model, weapons, or attributes, plus fuzzy name matching.
- **Randomizer** — generate form values from template constraints and presets
  (force powers only, grenade bias, sniper theme) with a power-estimate cap;
  preview before applying.
