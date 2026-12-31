# Game menu and HUD editing

[Plan index](README.md) · [Roadmap](../ROADMAP.md)

[KnownFormats](../../Models/Game/KnownFormats.cs) excludes .menu. The
[asset inspector](asset-authoring.md#editing-every-asset) offers generic text
editing. This plan adds structured game UI editing.
[JediEdit’s interface](../ui-design.md) has a separate design.

## First deliverable

Open a HUD from a PK3, find a health indicator by name, move it four virtual
units with the keyboard, inspect the source and layout, undo the move, redo it
and save to a new archive. Reopen the output and show the same
position. Only the changed coordinate token may differ in the member. No game
installation, existing UI editor or renderer should be required for this test.

## Delivery sequence

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| MENU-01 | Ready | S | — | Register .menu across loading, filters and selector. Open a standalone loose file and a PK3 member. Verify exact bytes after browsing and saving. |
| MENU-02 | Proposed | M | MENU-01 | Identify menu and item spans with balanced scripts. Preserve unknown text and recover safely from malformed input. |
| MENU-03 | Proposed | S | MENU-02 | Find a named item and jump to its source. Resolve duplicate names by position. |
| MENU-04 | Proposed | S | MENU-02 | Change one literal rect coordinate. Assert only that token differs. |
| MENU-05 | Proposed | M | MENU-03 | Draw a basic HUD outline and check virtual coordinates against source. |
| MENU-12 | Proposed | M | MENU-04 | Add an explicit change history before keyboard movement. Store the token span, expected revision and prior spelling for each coordinate change. Test undo after a raw edit and exact restoration of a fractional coordinate. |
| MENU-06 | Proposed | M | MENU-04, MENU-05, MENU-12 | Move the focused item by keyboard through MENU-12 and verify source and layout agree. |
| MENU-07 | Proposed | M | MENU-06 | Undo, redo through MENU-12 and reopen a fresh PK3. Run the first deliverable above. |
| MENU-08 | Proposed | M | MENU-01 | Resolve manifests and includes. Test cycles, shadowing and repeated loads. |
| MENU-09 | Proposed | M | MENU-08 | Trace preprocessor origins and reject ambiguous edits. |
| MENU-10 | Proposed | M | MENU-02, MENU-09 | Diagnose scripts without executing commands. Verify unknown actions remain intact. |
| MENU-11 | Proposed | L | MENU-07, MENU-09, ASSET-43 | Expand resource previews and menu creation. Undo and redo staged creation, then reopen a new menu with its references. |

The first milestone uses a standalone HUD with literal coordinates. Manifest support can proceed independently. Apply the detailed requirements below as their corresponding tasks land.

### MENU-01 Register menu files

Check the format selector, extension filters and raw editor with a loose HUD
and a same-name archive member. Preserve comments, scripts, BOM and line
endings through browse and copy. Leave structured parsing to MENU-02.

## Learn the dialects

Track a small compatibility table of keywords, argument shapes, limits and
test cases for each target. Start with JA multiplayer. Verify single-player,
MBII and SWGL separately before labelling a preview accurate.

| Entry point | What to verify |
| --- | --- |
| [MP interface](https://github.com/JACoders/OpenJK/blob/master/codemp/ui/ui_main.c) | Follow `UI_LoadMenus` and `UI_ParseMenu` from a manifest such as `ui/jampmenus.txt`. Check the token preprocessor, load order, asset defaults and error handling. |
| [MP HUD](https://github.com/JACoders/OpenJK/blob/master/codemp/cgame/cg_main.c) | Trace `cg_hudFiles`, `CG_LoadHudMenu` and `CG_ParseMenu`. Identify named items drawn by game code and which properties the game overrides. |
| [SP interface](https://github.com/JACoders/OpenJK/blob/master/code/ui/ui_main.cpp) | Exercise `ui/ingame.txt`, repeated `loadMenu` blocks, standalone menu files and outer braces. Check parsing independently of MP. |
| [MP layout and commands](https://github.com/JACoders/OpenJK/blob/master/codemp/ui/ui_shared.c) and [SP equivalent](https://github.com/JACoders/OpenJK/blob/master/code/ui/ui_shared.cpp) | Compare item coordinate transforms, borders, focus traversal, text metrics, visibility rules and action handlers. |

Use the engines as behavior references. Write an independent implementation
with original fixtures. No borrowed editor code, SDK headers, artwork, fonts
or game menus are needed. Record provenance for any future dependencies in
the [tool review](../research/asset-tool-review.md).

## Technical requirements

### Source handling for MENU-01 to MENU-03 and MENU-08 to MENU-09

- Admit `.menu` in `KnownFormats`, loose and archive loading, filters and the
  editor selector together. Identify manifest `.txt` files by path and
  syntax. Keep unrelated text unchanged. Support opening one menu with no
  manifest. Show unreachable menus separately.
- Resolve each reference through the active profile and staged edits. Show
  the referencing file, winning source and shadowed alternatives. Preserve
  repeated loads and their order. Limit depth, total bytes and expansions,
  detect cycles and reject paths outside mounted roots.
- Keep one authoritative text buffer per physical member. Reuse existing
  encoding, dirty tracking and raw editing. Layer a menu grammar over source
  spans, reusing FA token handling where lossless. Keep the generic FA parser
  unchanged for other formats.
- Recognize wrappers, `assetGlobalDef`, `menuDef`, `itemDef`, properties and
  balanced script blocks. Retain trivia, duplicate names and keys, original
  case, quoted delimiters, escapes, comments and unknown constructs. Never
  assume one directive per line. Recover at a known boundary or mark the
  remainder opaque. Provide file, line, column and a jump to source.
- Keep includes, defines and conditionals in their original files. Build a
  separate expanded view with source locations for supported constructs.
  Unresolved expressions and shared macro values stay source-only. Link to
  the definition and show affected uses before an explicit definition edit.

**Exit test** — inspect a multi-file set with duplicate items, a missing include
and an unfamiliar script. Browsing and switching tabs leave every byte intact.

### Rectangle editing for MENU-04 to MENU-07

- Arrange the menu/item tree, zoomable canvas and property inspector around
  the existing Raw and Diagnostics views. Link selection to the corresponding
  source span. Identify items by document and occurrence, since names can
  repeat. Keep a searchable list for hidden or overlapping items.
- Start with a 640 × 480 virtual canvas. Convert item-local rectangles via
  the parent origin and border offsets, then apply the viewport transform.
  Invert those steps for hit testing and dragging. Show the selected item's
  local coordinates. Preserve fractional, negative and off-screen values.
- Support numeric input, arrow nudges, drag, resize and undo. Preview a drag
  transiently and commit once on release. Escape cancels. Provide keyboard
  selection, accessible property labels and visible focus without a GPU.
- Patch only changed literal operands after checking the current buffer
  revision. Compare values before formatting to preserve spellings such as
  `04.0`. Update `Editor.Text`, row state and diagnostics together. Reparse
  raw edits and invalidate stale handles. Disable unsafe visual edits on
  malformed or macro-derived rectangles while keeping source editable.

**Exit test** — pass the first deliverable, plus drag at two zoom levels,
cancel, undo to byte identity and raw edits while an item is selected.

### MENU-11 Author menus and preview resources

- Add, duplicate, reorder and delete items and menus. Insert using adjacent
  indentation and line endings. Show a diff for comment ownership, new files,
  manifest changes and references affected by a rename. Never silently
  rewrite script strings or shared resources.
- Add typed inspectors for colors, styles, borders, alignment, text, fonts,
  shaders, models, sounds, lists and controls. Resolve assets through the
  existing index and shader preview. Show localization keys and sample
  translations side by side. Provide missing-resource placeholders.
- Add guides, snapping, alignment, multi-selection, aspect presets and
  clipping warnings. Distinguish virtual coordinates from display pixels.
  Compare screenshots on each target before claiming widescreen parity.

### MENU-10 Inspect behavior without running game commands

- Index open/close links, groups, cvars, bindings, focus events, actions,
  feeders and owner-draw IDs. Check argument counts and broken references
  with profile-specific tables. Preserve unknown mod commands with a warning.
- Offer mock health, ammo, team, cvar, language, hover and focus states.
  Simulate only supported visibility and navigation transitions in memory
  with a step limit. Label engine-painted regions and unsupported transitions.
  Never send console commands, run scripts or change user bindings from preview.
- Trace a click to its action and destination menu, then back to source.
  Compare a representative HUD and a settings dialog against optional local
  playtests. Record differences by profile and renderer.

## Save and release checks

Use the existing save coordinator for changed members. Default loose files
to copies and confirm overwrites. Build a new archive atomically from the
source. Use [mixed asset staging](asset-authoring.md#editing-every-asset) for new
members and cross-archive exports. Show output paths and conflicts before
publishing. Keep edits pending after cancellation or failure.

Use synthetic xUnit fixtures and `TestApp` for view models. Cover UTF-8 with
and without BOM, Windows-1252, mixed newlines, same-line directives, nested
scripts with quoted braces, unknown tokens, duplicate load paths, bad input,
shadowing, stale selections and missing fonts. Check semantic positions and
byte diffs independently of screenshot tests. Keep game-based checks optional.
Update the user guide, shortcut list and supported dialect table per release.
