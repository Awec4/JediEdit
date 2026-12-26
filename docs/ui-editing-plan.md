# Game menu and HUD editing plan

Proposed work for [asset editing](ROADMAP.md#editing-every-asset). This covers
the game UI. [JediEdit's own interface](ui-design.md) has a separate design.

## First deliverable

Open a HUD from a PK3, find a health indicator by name, move it four virtual
units with the keyboard, inspect the two views of the change, undo it and
save a second version to a new archive. Reopen the output and show the same
position. Only the changed coordinate token may differ in the member. No game
installation, existing UI editor or renderer should be required for this test.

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
the [tool review](asset-tool-review.md).

## Implementation order

### 1. Load and navigate source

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

### 2. Edit one rectangle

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

### 3. Author menus and preview resources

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

### 4. Inspect behavior without running game commands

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
source. Use [mixed asset staging](ROADMAP.md#editing-every-asset) for new
members and cross-archive exports. Show output paths and conflicts before
publishing. Keep edits pending after cancellation or failure.

Use synthetic xUnit fixtures and `TestApp` for view models. Cover UTF-8 with
and without BOM, Windows-1252, mixed newlines, same-line directives, nested
scripts with quoted braces, unknown tokens, duplicate load paths, bad input,
shadowing, stale selections and missing fonts. Check semantic positions and
byte diffs independently of screenshot tests. Keep game-based checks optional.
Update the user guide, shortcut list and supported dialect table per release.
