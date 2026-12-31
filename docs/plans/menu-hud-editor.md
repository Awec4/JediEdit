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
| MENU-02 | Blocked | M | MENU-01 | Parse standalone JA multiplayer menu and item ranges including quoted braces, duplicate names and balanced scripts. Preserve malformed tails as opaque text. |
| MENU-03 | Blocked | S | MENU-02 | Search by literal name and jump by document and occurrence. Recheck the range after a raw edit and test two identical names. |
| MENU-04 | Blocked | S | MENU-02 | Patch one signed decimal rect operand. Keep unchanged spelling, reject expressions and assert only the selected token differs. |
| MENU-05 | Blocked | M | MENU-03 | Outline items on a 640 × 480 canvas. Verify border and parent offsets, fractional coordinates and inverse hit tests at two zoom levels. |
| MENU-12 | Blocked | M | MENU-04, AUD-18 | Use document text history for coordinate changes. Store generation, span and old spelling. Refuse stale handles after a raw edit. Undo a fractional change to exact bytes and redo. |
| MENU-06 | Blocked | M | MENU-04, MENU-05, MENU-12 | Move the focused item one virtual unit per arrow press through coordinate history. Verify focus, layout and source after four presses. |
| MENU-07 | Blocked | M | MENU-06 | Run the first deliverable. Reopen the new archive after undo and redo. Compare member bytes and verify canceled saves leave edits pending. |
| MENU-08 | Blocked | M | MENU-01 | Resolve multiplayer manifests and literal includes against the profile in load order. Test cycles, limits, missing files, shadowing and repeated loads. |
| MENU-09 | Blocked | M | MENU-08 | Trace simple defines and conditional origins. Mark unresolved and shared expansions source-only. Test two uses of one definition. |
| MENU-10 | Blocked | M | MENU-02, MENU-09 | Check known JA multiplayer action signatures and links without executing commands. Jump to an invalid argument and preserve unknown actions. |
| MENU-11 | Blocked | M | MENU-07, MENU-09, ASSET-43 | Stage a new standalone menu and its manifest reference as one reviewed change. Undo, redo and reopen both in a new archive. |
| MENU-13 | Blocked | M | MENU-07 | Drag or resize one literal rectangle. Commit once on release, cancel with Escape and undo at two zoom levels. |
| MENU-14 | Blocked | M | MENU-05, MENU-08 | Preview fonts, shaders, models, sounds and translated labels. Check a shadowed asset, missing resources and an unknown localization key. |
| MENU-15 | Blocked | M | MENU-07, MENU-09 | Add, duplicate, reorder and delete items in an existing menu. Review comment and reference changes. Restore original indentation and bytes on undo. |
| MENU-16 | Blocked | M | MENU-10, MENU-05 | Simulate a bounded set of visibility and focus states in memory. Trace a mock click and stop a cycle without touching user bindings. |
| MENU-17 | Blocked | M | MENU-13, MENU-15 | Add guides, snapping, alignment, multi-selection and aspect presets. Undo a grouped alignment and flag clipping at two aspect ratios. |

The first milestone uses a standalone HUD with literal coordinates. Manifest support can proceed independently. Apply the detailed requirements below as their corresponding tasks land.

Use the JA multiplayer dialect first. A resolved item in an included file is
editable only at a unique literal source. Cap include nesting at 32, expanded
text at 8 MiB and macro substitutions at 10,000 per root. At a limit report
the origin and retain Raw access. Test the boundary and one step beyond.
The keyboard milestone ends at MENU-07. Pointer editing and resource previews
can ship separately.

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

**MENU-13 exit test** — pass the first deliverable, plus drag at two zoom levels,
cancel, undo to byte identity and raw edits while an item is selected.

### MENU-11 Author menus and preview resources

MENU-11 owns creation. MENU-14 covers resources, MENU-15 existing items
and MENU-17 layout tools. Review each independently.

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
- Under MENU-16, offer mock health, ammo, team, cvar, language, hover and focus states.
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
