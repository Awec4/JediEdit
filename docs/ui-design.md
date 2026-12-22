# UI design guide

This document is the reference for designing and prototyping JediEdit's interface.
Designs (wireframes, mockups, or XAML prototypes) should be judged against it so new
screens stay consistent with the shipped Avalonia app and its invariants.

## Design workflow

1. **Pick a screen and its states** from the inventory below. Design the empty,
   loaded, dirty, and error states at the same time as the happy path.
2. **Sketch low-fidelity first** (paper, Excalidraw, Figma/Penpot) for layout and
   flow. Use the palette tokens, not fixed colors.
3. **Prototype in Avalonia** against real controls and themes: add a view under
   `Views/`, a `Design.DataContext` (see `Views/MainView.axaml`), and run
   `dotnet run --project JediEdit.csproj`. This is the highest-fidelity option
   because it uses the actual Fluent controls, DataGrid, and theme dictionaries.
4. **Verify every theme** in `Settings… → Appearance` (both light and dark
   variants) and with long names, long descriptions, and diagnostic-heavy files.
5. **Update this document** when a screen's layout, states, or tokens change.

Mockup tools (Figma, HTML/Tailwind, SVG) are fine for exploration; translate the
chosen direction to XAML before treating it as a build target. Do not ask an LLM
for whole-app Avalonia XAML blind — validate anything it produces in the real
project.

## Foundations

### Application shell

- Desktop Avalonia 12 app using `FluentTheme` plus the DataGrid Fluent styles.
- Default window: `1000 × 640` (`Views/MainWindow.axaml`), minimum target layout
  width around `900` px.
- Compiled bindings are on; every view declares `x:DataType`.
- Native OS file pickers and save dialogs stay native; do not design custom file
  browsers unless a feature explicitly needs an in-app picker (asset picker, etc.).

### Color tokens

Only use the semantic brushes defined in `Themes/Themes/*.axaml`; never hard-code
hex values in views. Each palette defines the same twelve tokens:

| Token | Role |
| --- | --- |
| `BgWindow` | Window chrome and outermost background |
| `BgPanel` | Ribbon, status bar, dialog panels |
| `BgSurface` | Secondary surfaces (form panes, cards) |
| `BgField` | Editable field backgrounds |
| `FgPrimary` | Default text |
| `FgSecondary` | Hints, metadata, counts, secondary labels |
| `Accent` | Selection, active indicators, links |
| `AccentForeground` | Text on `Accent` |
| `Danger` | Errors, destructive actions, unsaved-change indicator |
| `Warning` | Validation warnings, edited-field labels |
| `EditedTint` | Background of modified fields |
| `BorderSubtle` | Dividers, list separators, subtle borders |

Built-in themes: Light, Dark (default), Star Wars, Datapad, Dwarf, Elf, Wizard,
Jedi, Sith (`Services/ThemeManager.cs`). Every theme is a palette swap plus a
Light/Dark variant; per-theme control geometry is not part of the current design
system.

### Typography

- Default Fluent UI font and sizes for chrome, labels, and buttons.
- Raw editor and multiline field values use `EditorFontFamily`
  (`Consolas, Courier New, monospace`), size `EditorFontSize` (default `13`,
  user-adjustable `9`–`20` in Settings).
- Secondary text uses `FgSecondary` or `Opacity` `0.6`–`0.7` (existing convention
  for hints and labels). Validation summary text uses `FontSize` `11`.
- Emphasize with `FontWeight="SemiBold"` or `Bold` rather than color alone.

### Spacing and sizing

- Window/dialog padding: `12`–`16`; panel padding: `4`–`8`.
- `StackPanel` spacing: `2`–`4` inside a field, `6`–`12` between groups.
- Main split: grid `2*`, `Auto` splitter (4 px hit area), editor `3*`.
- Form layout: fixed label column `190`, value column `*`; field row margin `0,2`;
  enum dropdown min width `260`; flags/levels lists scroll at max height `260`.
- Dialog sizes: Settings `560 × 560`; Game profile `440 × 230`; Confirm
  `380` wide with `SizeToContent="Height"`.
- Dialog buttons: `88` px wide, `8` px spacing, right-aligned; OK is `IsDefault`,
  Cancel is `IsCancel`; errors show inline above the buttons.

## Screen inventory

### Main window (`MainWindow` → `Ribbon` + `MainView`)

```
┌─────────────────────────────────────────────────────────────┐
│ Ribbon: New Profile | Open pk3(s) | Open File(s)… | …       │
│         Save | Overwrite | Settings…   Filter: [ext] [name] │
├──────────────────────────┬──────────────────────────────────┤
│ File-type tabs w/ counts │ Form | Raw | Diagnostics         │
│ Filter by name…          │                                  │
│ Entry grid (sortable)    │ selected tab content             │
├──────────────────────────┴──────────────────────────────────┤
│ Status bar: Working…  Unsaved files: N  StatusText          │
└─────────────────────────────────────────────────────────────┘
```

Required states:

- **No profile / no files** — grid empty; ribbon remains the entry point.
- **Busy** — ribbon and main split disabled via `IsBusy`; status bar shows
  `Working…`; form pane shows `Loading form…` while a form is parsed.
- **Loaded, nothing selected** — grid populated, editor tabs empty or disabled.
- **Selected entry** — form sections or raw/diagnostics content for that row.
- **Unsaved changes** — bold `Danger` unsaved-files indicator in the status bar;
  `Modified only` toggles the filtered view.
- **Duplicate** — winner labeled `(winner)`, shadow copies `(shadowed)` with an
  explanatory tooltip; selecting a shadowed copy adds a status-bar warning.
- **Diagnostics present** — grid badge `N!` for errors, `!` for warnings only.

### Entry grid

- File-type tab strip with per-type counts, name filter, sortable read-only
  DataGrid.
- Columns start with Name, then template columns (class, model, skin, stats,
  power estimate, etc.). No sort glyph is currently available in the DataGrid API.
- Power estimate cells can read `N/M pts`, `OVER`, or a heuristic score.

### Editor tabs

- **Form** — header row (file name, `Regenerate description`, character count,
  validation warning/error labels); section tabs; optional block-list tabs with
  `Add instance` / per-instance `Remove`; error and validation summary at the
  bottom.
- **Raw** — heading, monospace editor with no wrapping, hint that edits apply on
  focus loss.
- **Diagnostics** — issue count, rows with severity label, location, message,
  and an optional fix button plus suggestion. Severity colors: `Danger` for
  errors, `Warning` for warnings, `FgSecondary` for info.

### Dialogs

- **Settings** — tabbed: Appearance (theme, editor font size), Defaults (default
  root folder + Browse…, default game kind, re-open last profile), Balance
  (editable component weight/cap/default-level table with live preview and
  `Reset to defaults`), Profiles (list with active marker, Add/Edit/Make
  active/Remove buttons, active-profile footer).
- **Game profile** — Name, Game folder + Browse…, Kind dropdown, inline
  validation error, OK/Cancel.
- **Confirm** — single wrapped message with Yes/No (used for destructive or
  save-overwrite confirmations).
- **Save / Open pickers and close-with-unsaved flow** — native dialogs plus the
  Confirm dialog. The close prompt must cancel the close, await the dialog, then
  close with a force flag (`Views/MainWindow.axaml.cs`).

## Component patterns

- **Field state styling**: edited fields get `EditedTint` background and a
  `Warning` semi-bold label; fields with errors get a `Danger` border and label.
  Both classes can apply at once. Styles must cover every editor type, not just
  TextBox/ComboBox (checkboxes and lists currently fall through).
- **Field labels**: fixed-width left label with ellipsis and the raw key as a
  tooltip; value control in the right column.
- **Field editors by type**: text box (`string`, `int`, `float`), checkbox
  (`bool`), dropdown with label/description items (`enum`), checkbox list
  (flags/levels, optional level box), multiline monospace box, autocomplete box
  for asset refs.
- **Validation messaging**: inline label at the bottom of the form, plus a
  header flag (`validation issues` in `Warning`, `validation ERRORS` in bold
  `Danger`). Do not rely on color alone — keep the text.
- **Block lists**: bordered cards with a bold title, Remove button, and nested
  field rows using the same 190-px label grid.
- **Diagnostics rows**: divider-separated entries with severity, location,
  wrapped message, and fix action.

## Invariants the UI must respect

Designs must not imply behavior that violates `AGENTS.md`:

1. **Byte-exact round-trip** — no formatting, normalization, or auto-rewrite
   controls. Clean fields never write.
2. **Hidden fields are not discarded** — collapsed or conditional fields keep
   their values; do not design a "clear hidden values" affordance.
3. **Save policy** — loose files save as copies by default; overwrite is an
   explicit, confirmed action and unavailable for pk3-sourced files. pk3 edits
   always go to a new pk3 that must not already exist. Do not design an in-place
   pk3 save.
4. **Form and raw stay in sync** — designs for one pane must account for the
   other updating.
5. **Template-driven** — new format UI comes from templates and generic field
   editors, not format-specific hard-coded screens.
6. **Modal close flow** — confirmation dialogs during window close require the
   cancel → await → force-close pattern; do not design synchronous close prompts.
7. **Single generic parser** — no per-format parsing UI or format-specific text
   hacks.

## Checklist for a new screen or redesign

- [ ] All text and controls use theme tokens (`DynamicResource`), not literals.
- [ ] Works in at least Light, Dark, and one heavily tinted theme.
- [ ] Covers empty, busy/disabled, dirty, warning, error, and long-content states.
- [ ] Layout survives the default window size and narrow widths without clipping
      essential controls; long text truncates with a tooltip.
- [ ] Compiled bindings valid (`x:DataType` on views and DataTemplates); VM-typed
      DataTemplates live in `UserControl.DataTemplates`.
- [ ] Complies with the invariants above and the save/close policies.
- [ ] Keyboard reachable: tab order, default/cancel buttons, focus visibility.
- [ ] User-facing behavior is reflected in `docs/user-guide.md`; architecture
      changes in `docs/architecture.md`.

## Open design targets

See `docs/ROADMAP.md` for the full list. UI-heavy items that need design passes
before implementation include: background-parse progress, field-state legend,
template editor window and JSON preview, map/linkage browsing, image/audio
viewers and thumbnails, advanced filters, configurable grid columns, similar-entry
autocomplete, randomizer preview, and the help/info panel.
