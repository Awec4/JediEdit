# Editor themes

[Roadmap](../ROADMAP.md#editor-appearance) · [Plan conventions](../plans/README.md#working-on-a-task) · [Current design rules](../ui-design.md)

Deliver in three phases. Start with grouping, prove the styling system on one
dark and one light Fun theme, then let users make and share their own themes.
The final catalogue has 26 built-ins. Follow System is a preference and My
themes contains user files. Neither counts as a built-in palette.

## Phase 1 Foundation

Completed on the Windows working tree based on `654a682`. The .NET 10 Debug
full suite passed all 2,409 tests with no skips, including the 31 plan
checks. See the [verification ledger](../verification.md) for live platform gaps.

| Task | Status | Size | Requires | Deliverable |
| --- | --- | --- | --- | --- |
| THEME-01 | Done | S | — | Group the nine existing themes without changing their appearance. |
| THEME-02 | Done | M | THEME-01 | Validate complete palettes and apply them safely. |
| THEME-03 | Done | S | THEME-01 | Follow the operating system appearance. |
| THEME-04 | Done | L | THEME-02 | Support optional Fun styling and Reduce decoration. |

### THEME-01 Group the existing themes

[ThemeManager](../../Services/ThemeManager.cs) registers nine IDs with display
names and Fluent variants. [Settings](../../Views/SettingsDialog.axaml) binds
one list to ThemeId. Category and Light/Dark variant must remain independent.

- [x] Add category metadata. Show Standard first with Light and Dark, then Fun
  with Star Wars, Datapad, Dwarf, Elf, Wizard, Jedi and Sith. Reserve My themes
  for user entries. Keep one selected ID and skip headers in keyboard navigation.
- [x] Preserve existing IDs, case-insensitive lookup, Dark default and fallback,
  accessible names and screenshot helper arguments. Do not rewrite settings on open.
- [x] Extend [settings tests](../../JediEdit.Tests/SettingsAndThemeTests.cs)
  for exact membership, unique IDs, old settings, preview, Cancel, OK and reset.
  Check keyboard selection and reopening with Elf and Sith. Update the user guide.

Verified with 32 theme-filtered tests. Category labels travel with each
option. Headless checks cover Dark to Star Wars and reopening mixed-case
Elf and Sith IDs.

### THEME-02 Validate and apply palettes

- [x] Define a typed palette matching the twelve brushes in
  [Dark](../../Themes/Themes/dark.axaml). Keep the marker internal. Load built-ins
  from existing AXAML. Derive Fluent brushes through
  [ThemeControlColors](../../Services/ThemeControlColors.cs) for every source.
- [x] Build and check the candidate before removing the active dictionary.
  Swap variant and resources together. On failure retain the previous preview,
  explain the issue and use a known good Dark at startup. Test a missing token,
  missing resource, invalid brush and repeated dark/light switching.
- [x] Test every registered palette and flag unregistered bundled files. Check
  derived hover, pressed, focus and selection states as well as base colours.
  Allow separate focus, selection and status overrides when shared accent mixing
  fails. Give existing palettes defaults so adding a role never breaks old files.
- [x] Capture a baseline for all nine themes with the same sample and window
  size. Record existing failures against the relevant redesigns. Require the
  [shared checks](#shared-checks) for new and changed palettes.

Verified all nine palettes and derived control states in headless tests.
The original 1280 × 800 bundled sample form captures are in the ignored
theme-review folder. The original grid header foreground fell below 4.5:1
on hover and press in all nine palettes. For example, Dark measured 3.39:1
and 2.72:1. The shared header now uses primary text when secondary text
fails on the pressed fill. Tests check normal, hovered, pressed and dragged
states. Optional Focus and Selection brushes override the derived defaults.
Danger and Warning remain independent status colours. Review tests cover
field text and links at 4.5:1 and keyboard focus on normal, hovered and
pressed button fills at 3:1. Emergency Dark passes the same checks.
Inverted selection text works independently of the HighContrast flag.
A failed settings apply restores the saved preference before any settings
or profile changes are written.

Phase 2 addressed the yellow selection in THEME-17, Wizard's similar warning
and accent in THEME-14 and Sith's similar error and accent in THEME-16.

### THEME-03 Follow System

- [x] Persist a distinct system choice. Resolve it to Light or Dark at startup
  and subscribe to platform changes only while active. Use Dark if unavailable.
  Avoid listening to changes caused by applying JediEdit's own variant.
- [x] Simulate both variants, a missing signal and repeated toggles. Explicit
  choices stay fixed. Cancel returns to the current system appearance if that
  was the saved preference. Test listener cleanup and reset to explicit Dark.

Verified with 35 theme-filtered tests including simulated light and dark
changes, explicit selection, listener count, reset and Cancel. Native platform
notification delivery still needs live checks. Failure tests verify that
entering and leaving Follow System updates the listener even when loading
fails, and that a later system change preserves Reduce decoration.

### THEME-04 Fun styling and reduced decoration

- [x] Amend [UI design](../ui-design.md) alongside implementation. Standard
  retains Fluent geometry. Fun may vary heading fonts, radii, outlines, button
  silhouettes, dividers and decorative backgrounds. Preserve control locations,
  hit areas, tab order, text sizes, raw editor preferences and diagnostic labels.
- [x] Add a bundled style preset and optional decoration layer to the palette.
  Use shared dynamic resources in [App styles](../../App.axaml), the main window,
  grid, form and dialogs. Start with square and curved test presets. Verify live
  restyling of open windows, menus and popups without rebuilding the document.
- [x] Use licensed, bundled fonts with fallbacks and original vector motifs.
  Keep decoration outside text, input handling and the accessibility tree.
  Avoid per-row effects. Use static visuals initially. Preserve reduced motion
  if transitions are introduced later.
- [x] Persist Reduce decoration independently. Keep the palette and revert to
  plain geometry, fonts and backgrounds. Preview and cancel it with the theme.
  Check missing fonts, repeated switching and resource cleanup in both variants.

**Exit check.** Open existing settings, preview both preset shapes, cancel,
restart and compare with the original. No stale decoration, document edits or
changed editor font should remain.

Verified with 36 theme-filtered tests. Dwarf and Elf exercise square and
curved presets. The live headless test toggles both while the main window
and Settings are open, checks popup and menu resources, reduced styling,
font fallback, Cancel, dirty form and raw text, selection and undo availability.
It resolves Cormorant Garamond at Bold and SemiBold and IBM Plex Mono
at SemiBold on live headings.
Settings round-trip tests exercise persistence. Windows headless captures
at 1280 × 800 show both motifs and the plain Dark form. Native notifications,
screen readers and live scaling remain separate platform checks.

## Phase 2 Visual identity

Implemented seven Standard and nineteen Fun palettes. The nine existing IDs
remain valid. Follow System and Reduce decoration are independent preferences.
Verification below covers the Windows headless build. Native display checks
are tracked separately in the [verification ledger](../verification.md).

The catalogue test fixes order, category, variant, display name and file
membership. Keyboard checks reopen all 26 upper-case IDs and cross from
Midnight to Star Wars. Preview checks exercise each Fun preset with the
picker open, toggle decoration and restore the original settings. Selected
text now has a separate foreground, including hover and inactive grid states.

Compared all 26 sample forms at thumbnail size and reviewed full-resolution
divider details with decoration on and off. Paper, Jedi and Rebel were
initially too similar. Jedi now has stronger sandstone panels and Rebel uses
faded blue panels and orange selection. Star Wars uses a cool selection fill,
Wizard uses purple actions and Sith separates bright peach errors from
crimson actions. The seven Standard form pairs were byte-identical.
The 19 Fun pairs differed. Each preset uses original vector linework within
header padding. No effects run on grid rows.

### Standard themes

Both high contrast options are explicit app palettes. Follow System
continues to resolve to Light or Dark.

| Task | Status | Size | Requires | Deliverable and visual check |
| --- | --- | --- | --- | --- |
| THEME-05 | Done | S | THEME-02 | [Light](#theme-05-light) |
| THEME-06 | Done | S | THEME-02 | [Dark](#theme-06-dark) |
| THEME-07 | Done | M | THEME-02 | [High Contrast Dark](#theme-07-high-contrast-dark) |
| THEME-08 | Done | M | THEME-02 | [High Contrast Light](#theme-08-high-contrast-light) |
| THEME-09 | Done | S | THEME-02 | [Paper](#theme-09-paper) |
| THEME-10 | Done | S | THEME-02 | [Graphite](#theme-10-graphite) |
| THEME-11 | Done | S | THEME-02 | [Midnight](#theme-11-midnight) |

### THEME-05 Light

Use `light` with the Light variant. Soften large white surfaces, keep blue actions and distinguish white inputs from the surrounding panel.

- [x] Check the white field boundary and selected row in the light sample.
- [ ] Find the field boundary and selected row on a bright display.
- [x] Run the local [shared checks](#shared-checks).

### THEME-06 Dark

Use `dark` with the Dark variant. Retain neutral charcoal and blue. Increase separation between the toolbar, list, panel and field.

- [x] Compare active and inactive selections. Reset must still choose Dark.
- [x] Run the local [shared checks](#shared-checks).

### THEME-07 High Contrast Dark

Use `high-contrast-dark` with the Dark variant. Use black surfaces, white text and explicit outlines with yellow focus and cyan selection.

- [x] Use a focus outline and a filled selection so the shapes differ without colour.
- [ ] Verify the distinction on a greyscale display.
- [x] Run the local [shared checks](#shared-checks).

### THEME-08 High Contrast Light

Use `high-contrast-light` with the Light variant. Use white surfaces, black text, dark blue selection and a separate focus outline.

- [x] Check placeholders, grid lines and focused invalid fields on white.
- [x] Run the local [shared checks](#shared-checks).

### THEME-09 Paper

Use `paper` with the Light variant. Pair warm off-white with charcoal text and muted blue actions. Keep borders plain.

- [x] Compare against Light and Wizard. The editor should have no parchment ornament.
- [x] Run the local [shared checks](#shared-checks).

### THEME-10 Graphite

Use `graphite` with the Dark variant. Use slate panels, silver labels and restrained teal actions.

- [x] Keep the teal selection distinguishable from edited rows.
- [x] Run the local [shared checks](#shared-checks).

### THEME-11 Midnight

Use `midnight` with the Dark variant. Use deep blue-grey with desaturated periwinkle highlights.

- [x] Check field separation numerically and compare the panel with Datapad.
- [ ] Confirm field separation at low brightness.
- [x] Run the local [shared checks](#shared-checks).

### Existing Fun themes

Dwarf and Elf retain their square and curved silhouettes. The shared
form and Settings frames now follow the selected preset.

| Task | Status | Size | Requires | Deliverable and visual check |
| --- | --- | --- | --- | --- |
| THEME-12 | Done | M | THEME-04 | [Dwarf](#theme-12-dwarf) |
| THEME-13 | Done | M | THEME-04 | [Elf](#theme-13-elf) |
| THEME-14 | Done | M | THEME-04 | [Wizard](#theme-14-wizard) |
| THEME-15 | Done | M | THEME-04 | [Jedi](#theme-15-jedi) |
| THEME-16 | Done | M | THEME-04 | [Sith](#theme-16-sith) |
| THEME-17 | Done | M | THEME-04 | [Star Wars](#theme-17-star-wars) |
| THEME-18 | Done | M | THEME-04 | [Datapad](#theme-18-datapad) |

### THEME-12 Dwarf

Use `dwarf` with the Dark variant. Frame gunmetal panels in stepped bronze, with amber insets and engraved headings.

- [x] Keep bevels clear of the focus ring and distinguish gold actions from warnings.
- [x] Run the local [shared checks](#shared-checks).

### THEME-13 Elf

Use `elf` with the Light variant. Combine ivory, sage and emerald with curved botanical dividers and fine gold accents.

- [x] Keep leaf details out of long labels and distinguish green selection from edits.
- [x] Run the local [shared checks](#shared-checks).

### THEME-14 Wizard

Use `wizard` with the Light variant. Keep parchment, add purple ink, antique gold rules and arcane heading ornaments.

- [x] Separate purple actions from ochre warnings and verify plain backgrounds behind text.
- [x] Run the local [shared checks](#shared-checks).

### THEME-15 Jedi

Use `jedi` with the Light variant. Replace the blue wash with sandstone, ivory, brass and symmetric temple arches. Reserve luminous blue for actions.

- [x] Check that blue focus remains clear against warm borders.
- [x] Run the local [shared checks](#shared-checks).

### THEME-16 Sith

Use `sith` with the Dark variant. Use obsidian, steel and angular crimson trim. Give errors a separate bright tone, icon and label.

- [x] Show an invalid field next to a crimson action and an edited row.
- [x] Run the local [shared checks](#shared-checks).

### THEME-17 Star Wars

Use `starwars` with the Dark variant. Use black, ivory, yellow outlines and bold headings with sparse stars in unused header space.

- [x] Keep yellow highlights crisp without an olive selection wash or stars behind text.
- [x] Run the local [shared checks](#shared-checks).

### THEME-18 Datapad

Use `datapad` with the Dark variant. Use navy, cyan, segmented rules, technical ticks and monospaced headings.

- [x] Verify the ticks cannot be mistaken for interactive handles or a caret.
- [x] Run the local [shared checks](#shared-checks).

### New Fun themes

The twelve additions use the same dynamic resources and reduced mode
as the existing Fun themes.

| Task | Status | Size | Requires | Deliverable and visual check |
| --- | --- | --- | --- | --- |
| THEME-19 | Done | M | THEME-04 | [Imperial](#theme-19-imperial) |
| THEME-20 | Done | M | THEME-04 | [Rebel](#theme-20-rebel) |
| THEME-21 | Done | M | THEME-04 | [Retro Terminal](#theme-21-retro-terminal) |
| THEME-22 | Done | M | THEME-04 | [Art Deco](#theme-22-art-deco) |
| THEME-23 | Done | M | THEME-04 | [Mandalorian](#theme-23-mandalorian) |
| THEME-24 | Done | M | THEME-04 | [Holocron](#theme-24-holocron) |
| THEME-25 | Done | M | THEME-04 | [Tatooine](#theme-25-tatooine) |
| THEME-26 | Done | M | THEME-04 | [Hoth](#theme-26-hoth) |
| THEME-27 | Done | M | THEME-04 | [Cyberpunk](#theme-27-cyberpunk) |
| THEME-28 | Done | M | THEME-04 | [Vampire](#theme-28-vampire) |
| THEME-29 | Done | M | THEME-04 | [Synthwave](#theme-29-synthwave) |
| THEME-30 | Done | M | THEME-04 | [Goblincore](#theme-30-goblincore) |

### THEME-19 Imperial

Use `imperial` with the Dark variant. Use modular grey panels, black recesses, white light strips and small red indicators.

- [x] Separate ornamental lights from actual error badges.
- [x] Run the local [shared checks](#shared-checks).

### THEME-20 Rebel

Use `rebel` with the Light variant. Combine worn ivory, faded blue and orange with instrument panel brackets.

- [x] Keep wear outside inputs and orange controls distinct from warnings.
- [x] Run the local [shared checks](#shared-checks).

### THEME-21 Retro Terminal

Use `retro-terminal` with the Dark variant. Use near-black, phosphor green, monospaced headings and optional static scanlines on empty margins.

- [x] Remove scanlines with Reduce decoration and retain the user's raw font.
- [x] Run the local [shared checks](#shared-checks).

### THEME-22 Art Deco

Use `art-deco` with the Dark variant. Use midnight blue, polished gold, stepped frames and symmetric fan motifs.

- [x] Check corner details at narrow widths and distinguish frames from Dwarf bevels.
- [x] Run the local [shared checks](#shared-checks).

### THEME-23 Mandalorian

Use `mandalorian` with the Dark variant. Use brushed steel, forest green, burgundy and angled armour plates.

- [x] Ensure plate edges do not resemble selected tabs.
- [x] Run the local [shared checks](#shared-checks).

### THEME-24 Holocron

Use `holocron` with the Dark variant. Layer opaque teal planes with cyan triangular linework to suggest depth.

- [x] Keep labels readable without transparency or a GPU effect.
- [x] Run the local [shared checks](#shared-checks).

### THEME-25 Tatooine

Use `tatooine` with the Light variant. Use sunlit sand, terracotta, weathered metal and sunset orange arch details.

- [x] Compare with Jedi and verify warning labels over sand.
- [x] Run the local [shared checks](#shared-checks).

### THEME-26 Hoth

Use `hoth` with the Light variant. Use snow white, glacial blue, navy and orange instrument markers.

- [x] Keep icy field boundaries visible on white.
- [x] Run the local [shared checks](#shared-checks).

### THEME-27 Cyberpunk

Use `cyberpunk` with the Dark variant. Use violet-black, magenta, cyan and asymmetric clipped frames.

- [x] Keep offset edges outside hit targets and avoid competing focus colours.
- [x] Run the local [shared checks](#shared-checks).

### THEME-28 Vampire

Use `vampire` with the Dark variant. Use wine, black, silver filigree and Victorian serif headings.

- [x] Keep filigree clear of text and compare with angular Sith.
- [x] Run the local [shared checks](#shared-checks).

### THEME-29 Synthwave

Use `synthwave` with the Dark variant. Use purple, sunset gradients, neon pink and a horizon grid in decorative areas.

- [x] Check both ends of gradients and remove the grid in reduced mode.
- [x] Run the local [shared checks](#shared-checks).

### THEME-30 Goblincore

Use `goblincore` with the Dark variant. Use moss, oxidised copper, earth tones and irregular organic corner marks.

- [x] Maintain straight grid alignment and keep green edits distinguishable.
- [x] Run the local [shared checks](#shared-checks).

**Local exit check.** On the Windows working tree based on `654a682`, all 38
theme-filtered tests passed. The .NET 10 Debug full suite passed all 2,411
tests with no skips, including 31 plan checks. The successful rerun used
`DOTNET_PROCESSOR_COUNT=4` after an asset-search timeout on the first run.
The initial ledger format and selected-list brush identity failures were
corrected before the rerun.

The focused invalid field retained its error label and focus border in Sith and both high contrast
palettes at 840 logical pixels wide. The sample review covered 1280 × 800
form and raw captures, Settings and Shortcuts in both modes. The picker
test exercises popup recycling across the enlarged catalogue.

**Platform follow-up.** Check Light on a bright display and Midnight at low
brightness. Repeat the shared live checks at 100%, 150% and 200%, including
greyscale focus, long labels, hover, preview fidelity and scrolling against
Dark. Headless samples do not measure monitor brightness or native performance.

## Phase 3 Personalisation

The gallery and file loader share the built-in catalogue and validation rules.
Custom themes stay local to the user and independent of game profiles,
archives and project files.

| Task | Status | Size | Requires | Deliverable |
| --- | --- | --- | --- | --- |
| THEME-31 | Done | M | THEME-01, THEME-04 | Browse miniatures with keyboard and live preview. |
| THEME-32 | Done | M | THEME-04 | Load versioned local themes with safe fallback. |
| THEME-33 | Done | M | THEME-32 | Import, export, duplicate, rename and delete. |
| THEME-34 | Done | L | THEME-31, THEME-33 | Create and edit a palette visually. |
| THEME-35 | Done | M | THEME-34 | Verify end-to-end recovery, accessibility and sharing. |
| THEME-36 | Done | L | THEME-35 | Evaluate advanced controls for built-in styling options. |

### THEME-31 Gallery

- [x] Replace the grouped picker with tiles using a common sample header,
  field, selection and status label. Render from local resources without
  switching the active application theme to generate thumbnails. Cache by
  ID, revision and reduced mode. Invalidate changed entries only.
- [x] Preserve named groups, Follow System and the current selection. Announce
  name, variant and selected state. Arrow keys navigate, Space selects and
  previews, Escape cancels. Keep focus visible on scroll and when resizing.
- [x] Test a long name, empty My themes group, 100 synthetic entries, high
  scaling and a missing preview. Browsing must leave the document untouched.

### THEME-32 Local theme files

Store one UTF-8 JSON file per theme under a themes directory beside settings.
Use a generated UUID for the filename and a reserved custom/ prefix for the
settings ID. The display name never determines a path. The v1 example follows.

```json
{
  "version": 1,
  "id": "85ccbe2a-e13c-4024-9496-a16ec55deb29",
  "name": "Ocean",
  "baseTheme": "dark",
  "style": "sith",
  "colors": {
    "BgWindow": "#081822",
    "Accent": "#36D9C4"
  }
}
```

- [x] Resolve a built-in base and its variant, overlay sparse #RRGGBB values,
  select a compatible bundled style and derive Fluent states last. Omitted
  style inherits the base. Allow a plain preset. Disallow custom parents,
  executable markup, external assets and arbitrary resource keys.
- [x] Load before resolving the saved ID at startup. Refresh on explicit reload
  and library changes. Validate version, size, UUID, name, keys, colour syntax,
  base, style and contrast. Report the file and failing field. Isolate malformed,
  duplicate or unsupported files without rewriting them or hiding valid entries.
- [x] Test sparse inheritance, conflicting IDs, incompatible styles, unknown
  versions, unavailable directories and a removed active file. Retain the
  saved choice on fallback until the user explicitly chooses a replacement.
  Document the schema, directory and a tested example in the user guide.

### THEME-33 Library and sharing

- [x] Import into a preview draft, validate before saving and offer a new ID
  for collisions. Require confirmation for replacement. Export a portable file
  with resolved colours and bundled style ID. Confirm overwrites. Reimport
  into an empty library and compare all effective brushes and style.
- [x] Duplicate any theme into an independent custom entry. Rename by display
  name while keeping its ID. Protect built-ins. Confirm deletion, select Dark
  when deleting the active entry and preserve selection if deletion fails.
- [x] Make library actions explicit. Explain that saved files persist if the
  outer Settings dialog is cancelled. Restore the prior selected ID on Cancel,
  reloading its saved definition or falling back if deleted. Write via a
  temporary sibling and atomic move. Test read-only storage and failed writes.

### THEME-34 Visual editor

- [x] Create from the selected theme or edit a custom copy. Group the twelve
  colours by surfaces, text, actions and states. Pair accessible pickers with
  hex input, inherited values, per-colour reset and reset all. Offer a bundled
  style selector and a plain option. Keep drafts in memory.
- [x] Show live controls for normal, hover, disabled, selected, edited, warning
  and error states. Show computed ratios and affected pairs. Keep invalid input
  editable and the last readable preview visible. Block invalid saves and
  provide a keyboard-accessible return to the starting palette.
- [x] Save explicitly through the library. Cancel the editor to discard the
  draft. Settings OK persists the selected ID. Test nested cancellation,
  unsaved close, reset, failed save with draft retained and profile-switch
  cancellation in [MainViewModel](../../ViewModels/MainViewModel.Settings.cs).

### THEME-35 Release checks

- [x] Create Ocean from Dark, use Sith styling, change one colour, save,
  restart, export, import into a clean directory, rename and delete. Repeat
  using only the keyboard. Compare normal and reduced previews with the app.
- [x] Simulate a corrupt active theme and a missing base on upgrade. Verify
  readable startup, a useful message and recovery by restoring the file.
  Exercise [shared checks](#shared-checks) on the complete catalogue and a
  custom theme in each variant. Update architecture, accessibility and user
  documentation. Record platform evidence and outstanding gaps separately.

**Exit check.** A user can create, share and recover a theme without editing
a file or losing access to Settings. Advanced styling is optional.

### THEME-36 Advanced styling

Decide which controls merit support after testing the visual editor. Prototype
bounded corner radii, border thickness, heading fonts, button and panel presets,
patterns, glow strength and selection styling. Keep font choices bundled and
preserve editor preferences. Review layout limits and schema migration before
splitting into implementation tasks. Test extreme values, v1 imports, missing
presets and reduced mode. Preserve a plain fallback.

**Decision.** Keep compatible bundled presets and Plain in v1. The
[control prototype](../../JediEdit.Tests/KeyboardAccessTests.ThemePrototype.cs)
exercises a 0–10 DIP panel radius, 1–2 DIP border, bundled heading and button
style, a six-DIP pattern strip, 0–4 DIP shadow blur and inverted selection.
Extreme inputs clamp within the sample. Missing prototype presets and reduced
mode fall back to plain controls. File validation still rejects unknown styles.
Keep the editor font independent. A thicker border changes available content
space, glow can extend beyond clipped panels and global selection changes need
all hovered and unfocused states checked. Leave these overrides experimental.
A future v2 would need optional bounded fields, v1 defaults, variant checks
and a fresh layout and contrast review before accepting overrides.

### Phase 3 review

[Review regressions](../../JediEdit.Tests/KeyboardAccessTests.ThemeReview.cs)
cover the following cases.

- THEME-31 refreshes Follow System on platform changes while Settings is open.
  Browsing keeps focus and the current preview. A missing custom preference
  highlights Dark without replacing the saved ID.
- THEME-32 reports the problem for the saved UUID at startup, even with other
  broken files in the directory. Restoring the file recovers the preference.
- THEME-33 detects an externally changed file before deletion. Confirmation
  defaults to Cancel for deletions and replacements. Cancelling Settings after
  a nested save or deletion restores the latest definition or falls back.
- THEME-34 reports all failing contrast pairs and enforces 7:1 primary text
  against the four main high contrast surfaces. Local samples use the draft
  variant, including a plain Light preview over a decorated Dark application.
- THEME-35 exercises the startup path with a temporary library and simulated
  appearance notifications. Native checks remain separate.
- THEME-36 keeps the prototype pattern in a separate strip so the Apply
  button retains its label. Tests exercise light and dark presets.

The Windows 10 x64 headless review at `cad19b0-dirty` passed 55 focused
tests (run `ebbc500e6d6d482d8c71f207c1f7bc33`). The subsequent full Debug run
`fa2d5642bf674f2e8d227113008a457e` passed all 2,443 tests without skips on
six logical processors. The 106 captures in `obj/agent/phase3-review/` cover
Settings, the editor, form and raw views across all 26 built-ins plus two
reduced Sith views. Spot checks included Dark, High Contrast Light and
both Sith editor modes. The [verification ledger](../verification.md) keeps
native checks separate.

### Phase 3 verification

The [library and editor tests](../../JediEdit.Tests/KeyboardAccessTests.ThemeLibrary.cs)
exercise Ocean, sparse imports, both variants, malformed neighbours, recovery,
failed mutations and the gallery with 100 local files. Keyboard actions use
the real dialogs with injected local paths in place of native pickers. Restart
is simulated with a fresh library. The [profile-switch tests](../../JediEdit.Tests/UnsavedChangesBehaviorTests.cs)
cover declining a switch with a pending edit and a saved custom preference.
The Windows 10 x64 Debug run at `cad19b0-dirty` passed 49 theme-filtered
tests. The final full run (`9a0001abf0e04cf19ac26862434a16ba`, six logical
processors) passed 2,437 tests with no failures or skips. The headless
gallery checks cover 100%, 150% and 200% scaling. The screenshot helper
now accepts `-View settings,theme-editor` alongside the form and raw views.
All 26 built-ins rendered in all four views (104 captures in
`obj/agent/phase3/`). Spot checks included Light, Sith and both High Contrast
variants. The revised gallery keeps its instructions visible at 660 × 720.
See the [verification ledger](../verification.md) for native checks still
assigned to PLAT-03. Earlier results below describe the previous catalogue.

## Shared checks

Review verification passed all 41 theme-filtered tests. The full suite passed
2,414 tests with no skips using six logical processors after an unrelated
asset-search timeout on the first run.

- Use synthetic fixtures and TestApp with temporary settings. Check normal
  text against its actual backgrounds at 4.5:1 or better, including selected
  hover, placeholders, diagnostics and edited states. Target 7:1 for primary
  text in high contrast palettes and 3:1 for essential outlines and focus
  indicators against adjacent surfaces. Inspect disabled legibility separately.
  Pair state colours with text or symbols.
- Run `./tools/screenshot.ps1 -Theme dark -View form,raw` with the bundled
  samples, substituting each ID. Preserve captures under separate ignored
  directories before the next run. Inspect grid, form, raw editor, Settings,
  dialogs and popups. Use live checks for focus, hover and controls outside
  the helper. Check 100%, 150% and 200% scale, narrow windows and long labels.
- With unsaved form and raw changes, preview, cancel and reopen Settings.
  Verify unchanged text, dirty state, selection and undo history. Confirm
  that switching themes leaves preview content colours alone. Compare scroll
  responsiveness with Dark on the same synthetic grid.
- Run focused settings and keyboard tests during development and
  `./tools/test.ps1 -Full` before finishing code changes. Record the tested
  revision, OS, scale, result and remaining Windows, Linux or macOS checks
  in the [verification ledger](../verification.md). The wider
  [PLAT-03 audit](../plans/platform-maintenance.md#platform-decisions) stays separate.
