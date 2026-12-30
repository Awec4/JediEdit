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
- Default window: `1000 × 640` (`Views/MainWindow.axaml`), minimum size
  `840 × 540` so the ribbon, split panes, and form header stay usable.
- Window text defaults to `13` px; `TabItem` headers are compact (`13` px,
  `MinHeight` `30`, `Padding` `10,5`) so a single tab strip does not consume the
  content area.
- Ribbon commands sit on one wrapping row in three groups (open, edit and save,
  tools) with the `Help` menu and `Settings…` pinned right. They fit two rows at
  the minimum width. Commands that need a file are disabled without a selection.
  `Save` takes the `accent` class while the selected file has unsaved edits. The
  ribbon disables while `IsBusy`.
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

`Services/ThemeControlColors.cs` derives the Fluent control colors (fields,
buttons, tabs, selection, grid headers) from these tokens, so a palette file only
defines the tokens. Text tokens need a contrast of 4.5:1 on `BgWindow`, `BgPanel`
and `BgSurface`, and `AccentForeground` needs it on `Accent`. Selected rows and
chips keep `FgPrimary` text on `SelectionFill`, the accent mixed in as far as that
text stays readable. `KeyboardAccessTests` checks every theme.

Built-in themes: Light, Dark (default), Star Wars, Datapad, Dwarf, Elf, Wizard,
Jedi, Sith (`Services/ThemeManager.cs`). Every theme is a palette swap plus a
Light/Dark variant; per-theme control geometry is not part of the current design
system.

### Typography

- Default Fluent UI font and sizes for chrome, labels, and buttons.
- Raw editor and multiline field values use `EditorFontFamily`
  (`Consolas, Courier New, monospace`), size `EditorFontSize` (default `13`,
  user-adjustable `9`–`20` in Settings).
- Secondary text uses `FgSecondary`, `FontSize` `11`–`12`, or `Opacity` `0.6`–`0.7`
  for hints, metadata, and counts. Validation summary text uses `FontSize` `12`.
- Section and file-type tab strips use compact 12 px `ListBoxItem` chips
  (`Padding` `4,3`–`6,3`, `CornerRadius` `4`, selected `Accent`). They wrap rather
  than hiding tabs off-screen.
- In a form pane under 440 px high, nine or more sections are picked from a
  **Section** dropdown instead of the strip, which would take the space of
  several fields.
- Section headings use `FontSize` `15`/`16` and `FontWeight="SemiBold"`; emphasis
  uses `FontWeight` rather than color alone.

### Spacing and sizing

- Window/dialog padding: `12`–`18`; panel padding: `4`–`12`; section cards use
  `BgSurface`, `BorderSubtle`, `CornerRadius` `6`, and `Padding` `10`–`12`.
- `StackPanel` spacing: `2`–`4` inside a field, `6`–`12` between groups.
- Main split: grid `6*`, `Auto` splitter (11 px hit area with a centered 1 px
  `BorderSubtle` divider; hover fills the strip with `FgPrimary` at `0.1`
  opacity like Fluent button hover, resize cursor; keyboard focus fills it with
  `Accent` and arrow keys move it), editor `6*`.
- Form layout: fixed label column `180`, value column `*`; field row margin `0,2`;
  enum dropdowns fill the value column up to `560`; flags/levels lists scroll at max height `260`.
- Form content sits in a `BgSurface` card (`Margin` `8,8,10,8`, `Padding` `12,8`).
  The header wraps file name and validation badges so they never collide with
  `Regenerate description` at narrow widths.
- Dialog sizes: Settings `560 × 560`; Game profile `460` wide with
  `SizeToContent="Height"`; Confirm `440` wide with `SizeToContent="Height"`.
- Dialog buttons: at least `84`–`88` px wide, `8` px spacing, right-aligned, with the
  accented main action first and Close or Cancel last. Every dialog has one `IsCancel`
  button so Escape closes it. Errors show inline above the buttons in `Danger`.
- Questions name the action on the button (`Overwrite original`, `Discard`), not Yes and No.
  An action that loses work uses the `destructive` class (`Danger` outline) and Enter cancels.
  `Danger` text is too faint on a button's own fill, so do not set it there directly.
- In lists, use the `secondary` and `danger` text classes. A local `Foreground` stays faint
  on the selected row.
- Display long paths through `PathText.Wrap` or trim them at the start, so the file name stays
  visible. If wrapped text can be copied, pass the copy through `PathText.Unwrap`.
- All custom dialogs use `/Assets/jedi-logo.ico`.

## Screen inventory

### Main window (`MainWindow` → `Ribbon` + `MainView`)

```
┌─────────────────────────────────────────────────────────────┐
│ Ribbon: New Profile… | Open pk3(s)… | … │ Save | Overwrite  │
│         Undo | Redo | … │ Export PK3… | …  Help  Settings…  │
├──────────────────────────┬──────────────────────────────────┤
│ File-type tabs w/ counts │ Form | Raw | Diagnostics         │
│ Filter by name… ☐ Modified│ form header / badges             │
│ Entry grid (sortable)    │ section tabs (wrapped)           │
│                          │ selected tab content             │
├──────────────────────────┴──────────────────────────────────┤
│ Status bar: StatusText                    Unsaved indicator │
└─────────────────────────────────────────────────────────────┘
```

Required states:

- **No profile / no files** — grid and editor show centered guidance
  (`EmptyGridMessage`, `EditorEmptyHint`). Without a profile the grid also offers
  `New Profile…` and `Open pk3(s)…`.
- **Busy** — ribbon and main split disabled via `IsBusy`; status bar shows
  `Working…`; the form pane keeps the previous form until the next one is ready, and
  shows `Loading file data…` only when that takes longer than 250 ms.
- **Loaded, nothing selected** — grid populated, editor tabs show
  `Select an entry from the list to view and edit it.`
- **Selected entry** — form sections or raw/diagnostics content for that row;
  formats without a template show a hint to use the Raw tab.
- **Unsaved changes** — bold `Danger` unsaved-files indicator in the status bar,
  a `Warning` dot before the name of each edited row and an accented `Save`;
  `Changed only` in the filter dropdown shows edited rows.
- **Duplicate** — winner labeled `(winner)`, shadow copies `(shadowed)` with an
  explanatory tooltip; selecting a shadowed copy adds a status-bar warning.
- **Diagnostics present** — grid badge `N!` for errors, `!` for warnings only.

### Entry grid

- File-type tab strip with per-type counts (`WrapPanel`, compact chips), name
  search, a single dropdown for changes and duplicate status, and a sortable
  read-only DataGrid. Clicking a duplicate badge or choosing **Show related files**
  temporarily replaces the filter controls with a related-entry banner and Clear.
- Columns start with Name, then template columns (class, model, skin, stats,
  power estimate, etc.), then Type, Origin, Duplicates, and Issues. The
  infrastructure Name column replaces a duplicate template `name` column.
- Column pixel widths are measured from the header and visible row text and
  locked as `MinWidth`/`MaxWidth`, so Avalonia's DataGrid scrolls horizontally
  instead of clipping cell values. No sort glyph is currently available in the
  DataGrid API. Headers cannot take focus, so the **Sort** menu covers sorting by
  keyboard, and its tooltip and accessible name give the current sort.
- Power estimate cells can read `N/M pts`, `OVER`, or a heuristic score.
- The grid shows `EmptyGridMessage` centered when no rows match.

### Editor tabs

- **Form** — panel header with file name, `Validation errors`/`Warnings` badges,
  byte/limit count, optional `Used by maps`, and `Regenerate description`;
  wrapping compact section tabs; section fields in a card; optional block-list
  tabs with `Add instance` / per-instance `Remove`; footer panel with field error
  and validation summary (scrolls at max height `68`).
- **Raw** — heading, monospace editor with no wrapping, empty-state guidance over
  a disabled editor, hint that edits apply on focus loss.
- **Diagnostics** — issue count, rows with severity label, location, message,
  and an optional fix button plus suggestion. Severity colors: `Danger` for
  errors, `Warning` for warnings, `FgSecondary` for info.
- **Duplicates** — selected location and virtualized, non-selectable cards
  with copyable paths and Compare and Go to file buttons. Show in grid opens
  the related view.

### Dialogs

- **Compare files** — Summary shows changed template fields. Raw has aligned
  line numbers, synchronized scrolling and previous/next change controls.
  **Compare changes** beside Save and on modified rows puts the loaded
  original on the left and current edits on the right. Revert controls for
  fields, individual lines, adjacent groups and the whole file appear only
  when reviewing your own changes.

- **Settings** — tabbed with a section heading/hint on every tab: Appearance
  (theme, editor font size, live theme preview card showing palette tokens,
  `Reset to Default`),
  Defaults (default root folder + Browse…, default game kind, re-open last
  profile + hint), Balance (explanatory hint, editable component
  weight/cap/default-level table with live preview and `Reset to defaults`),
  Profiles (list with active marker, name/kind and game-folder subtitle,
  Add/Edit/Make active/Remove buttons, active-profile footer).
- **Game profile** — heading + description, Name, Game folder + Browse…, Kind
  dropdown, inline validation error with `Danger` border on the Name field,
  hint below Kind, OK/Cancel. Validation is hidden until the user edits the name or
  attempts to submit.
- **Confirm** — app icon, single wrapped message, a button that names the action and
  Cancel (used for destructive or save-overwrite confirmations).
- **Save / Open pickers and close-with-unsaved flow** — native dialogs plus the
  Confirm dialog. The close prompt must cancel the close, await the dialog, then
  close with a force flag (`Views/MainWindow.axaml.cs`).

## Planned preview workspace

Step 04 adds **Model** beside **Raw** in the existing editor tabs. A searchable
MD3 or GLM path sits above the viewport and **Reset camera** below it. In a short
pane the other controls wait behind **Options**. The **Skin**
dropdown offers automatic, embedded and loaded overrides. **Animate materials**
appears for animated stages. The model summary shows the resolved skin path.
Compatibility warnings, missing images and backend details
appear below the viewport. The larger workspace mockups remain future work.

These mockups illustrate the [viewer implementation record](archive/model-viewer-plan.md).
Keep the existing Form, Raw and Diagnostics tabs. Dock a collapsible preview
beside the editor. On narrow windows let Expand open a larger view sharing
the same selection and clock. Keep the editing controls available when a
preview fails and show the missing path or unsupported feature in the pane.

Give all three previews a **Game renderer** selector with Classic, Rend2
and Vulkan. Show the actual editor backend separately, for example
`Game renderer [Rend2 ▾]   Backend OpenGL ES   Approximate lighting`.
Show the resolved material path and any fallback reason. Keep the same
camera, frame and effect seed when switching targets. The selector never
changes game settings or writes to the asset.

### Character and equipment

```text
┌──────────────────────────┬─────────────────────────────────────┐
│ Character                │ Model Preview      [Reset] [Expand] │
│ Model  [jedi          ▾] │ [Textured ▾] [Grid] [Skeleton]      │
│ Skin   [default       ▾] │                                     │
│ Class  [Jedi          ▾] │          3D character               │
│ Weapon [Lightsaber    ▾] │       with equipped hilt            │
│ Saber  [single_1      ▾] │                                     │
│                          ├─────────────────────────────────────┤
│                          │ Animation [BOTH_STAND1           ▾] │
│                          │ [◀] [Play] [▶] ─────●─────────────  │
│                          │ [✓ Loop] Speed [1.0× ▾]             │
└──────────────────────────┴─────────────────────────────────────┘
```

Drag to orbit, right-drag to pan and scroll to zoom. Provide keyboard
alternatives and accessible names for icon buttons. Weapons and hilts can
also open alone. Show attachment points on request.

### Animation browser

```text
┌──────────────────────────────────────┐
│ Animations  [Search animations…    ] │
│ ▾ Standing                           │
│     BOTH_STAND1                      │
│     BOTH_STAND2                      │
│ ▾ Movement                           │
│     BOTH_WALK1                       │
│   > BOTH_RUN1                        │
│     BOTH_JUMP1                       │
│ ▸ Combat                             │
├──────────────────────────────────────┤
│ Frame 24 / 60    [✓ Loop] [1.0× ▾]   │
│ [First] [◀] [Pause] [▶] [Last]       │
│ ──────────────●────────────────────  │
└──────────────────────────────────────┘
```

Open from the animation selector. Show raw frames when clip names are
unavailable. Pause on scrub and retain the selected frame until playback.

### Shader editor

```text
┌─────────────────────┬──────────────────────────────────────────┐
│ Materials           │ Preview                       [Expand]   │
│ > gfx/effects/glow  │                                          │
│   gfx/effects/flash │          Animated material               │
│   gfx/effects/sparks│                                          │
│                     │ [Plane] [Sphere] [Cube] [Model] [Pause]  │
├─────────────────────┼──────────────────────────────────────────┤
│ General             │ Stage 1                       [Solo]     │
│ ▾ Stages            │ Texture       [gfx/effects/glow       …] │
│   > Stage 1         │ Blend source  [GL_ONE                 ▾] │
│     Stage 2         │ Blend dest.   [GL_ONE                 ▾] │
│                     │ RGB Gen       [Vertex                 ▾] │
│ [+] [−] [↑] [↓]     │ Alpha Gen     [Identity               ▾] │
│ [Duplicate]         │ Glow          [✓]                        │
└─────────────────────┴──────────────────────────────────────────┘
```

List each named material in the file. Stage actions change authored order.
Show repeated texture modifiers in sequence. Solo isolates a pass temporarily.
The preview's Glow control compares the halo with the base render. The stage
form's Glow checkbox edits the source. A partial preview lists skipped inputs
above the geometry and keeps the authored stage numbers.
Label approximations and link warnings to the affected stage in Diagnostics.

### Effect editor

```text
┌─────────────────────┬──────────────────────────────────────────┐
│ Components          │ 3D Preview                    [Expand]   │
│ [✓] Particle 1      │                                          │
│ [✓] Particle 2      │           Animated effect                │
│ [✓] Line 1          │                                          │
│ [✓] Light 1         │ Seed [42] [Ground plane] [Solo]          │
│ [ ] Electricity 1   │ [Play] [Pause] [Restart] [✓ Loop]        │
│     Sound 1         │ ───────────●──────────────────────────── │
│ [+ Add primitive]   │ Sound reference only                     │
├─────────────────────┼──────────────────────────────────────────┤
│ Particle 1          │ Properties                               │
│ General             │ Lifetime (ms)  [500   ] to [750   ]      │
│ Position            │ Count          [10    ] to [15    ]      │
│ Velocity            │ Start size     [4.0   ]                  │
│ Acceleration        │ End size       [16.0  ]                  │
│ Colour              │ Start alpha    [1.0   ]                  │
│ Alpha               │ End alpha      [0.0   ]                  │
│ Size                │ Interpolation  [Linear                ▾] │
│ Shaders             │                                          │
└─────────────────────┴──────────────────────────────────────────┘
```

Label component checkboxes as preview visibility. Visibility, solo, seed,
camera, ground plane and playback never change the document. Adding or
removing primitives and changing properties are explicit edits. Keep
unsupported components selectable for inspection and raw editing.

## Planned map workspace

Proposed for [EmBeeMap integration](plans/embeemap/README.md). Opening a
project adds the explorer, document tabs and map commands to the existing
Avalonia shell. Opening a loose file keeps the current grid and editor layout.

### Wide layout

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ File   Edit   Project   View   Tools   Build   Play               Settings…  │
│ Imperial Assault ▾                 Validate    Compile    Pack    ▶ Play     │
├──────────────────┬──────────────────────────────────────┬────────────────────┤
│ Project          │ Assault *  │ Stormtrooper.mbch │ Teams│ Inspector          │
│ ▾ Maps           ├──────────────────────────────────────┤ NPC spawn #24      │
│   ▾ Assault      │ Select  Brush  Terrain  Paint  Place │                    │
│     Objectives   │                                      │ NPC   stormtrooper │
│     Teams        │                                      │ Team  Imperial     │
│ ▾ Characters     │                                      │                    │
│   Stormtrooper   │           3D map viewport            │ Edit definition    │
│   Officer        │                                      │ Edit equipment     │
│ ▸ NPCs           │                                      │ Preview model      │
│ ▸ Weapons        │                                      │ Find instances     │
│ ▸ Vehicles       │                                      │                    │
│ ▸ Sabers         │                                      │ Position  X  Y  Z  │
│ ▸ Models         ├──────────────────────────────────────┴────────────────────┤
│ ▸ Textures       │ Problems (2) │ Dependencies │ Build output │ Console      │
│ ▸ Sounds         │ Warning   Missing texture                 Brush 17        │
│ ▸ Scripts        │ Error     Unresolved character            Imperial team   │
│ ▸ Packages       │                                                           │
├──────────────────┴───────────────────────────────────────────────────────────┤
│ MBII profile         1 modified document                1 error   1 warning  │
└──────────────────────────────────────────────────────────────────────────────┘
```

### Navigation and editing

- **Ribbon** — group project and build actions in the existing shell. Keep
  Settings pinned right. Show the active map even while editing a class.
  Disable unavailable commands with a visible reason and a setup action.
- **Explorer** — filter by name, type, origin or active map. Expand maps to
  objectives and rosters. Show winner and shadowed sources on demand.
  Opening an already edited source focuses its tab.
- **Documents** — keep Form and Raw Text within one asset tab. Preserve
  scroll, selection and map camera across switches. Show an asterisk and
  accessible modified state only for real changes.
- **Inspector** — distinguish instance position and team from shared NPC
  properties. Show the affected instance count before editing a definition.
  Offer Duplicate and reassign for a change confined to one spawn.
- **Roster** — Teams → side → Create character opens a draft with a name,
  template and project destination. Review equipment and power estimate.
  Add to roster returns to the originating slot. Cancel leaves it unchanged.
- **Bottom drawer** — selecting a problem focuses its entity or field.
  Dependencies shows both Uses and Used by. Pack opens a review of included
  paths, origins, exclusions and collisions. Play shows the target profile
  and deployment destination before installing anything.

### Layout, input and recovery

- Use resizable panes. At the default 1000 × 640 start with the drawer
  collapsed. At 840 × 540 show one side pane at a time, move secondary
  commands into overflow and let the viewport fill the remaining space.
  Persist pane sizes per profile and offer Reset layout.
- Pass semantic theme tokens to React. Keep text labels alongside diagnostic
  colors. Test pointer capture, high DPI, keyboard-only navigation and focus
  return after dialogs. Escape releases viewport capture. Route undo to the
  focused editor and handle project shortcuts once in the shell.
- **Empty or unavailable** — offer New Project, Open Project and Open File.
  If embedding fails, offer linked mode and keep text tabs available.
- **Dirty or conflicted** — show the changed source and offer compare,
  reload or save a copy. Cancel close before awaiting the grouped unsaved
  changes dialog. Keep tabs open on cancel or save failure.
- **Building or failed** — show stage, progress and Cancel outside disabled
  ribbon controls. Keep logs and link to the failing input. Flag stale
  output and block deployment until the selected revision builds successfully.

## Component patterns

- **Field state styling**: edited fields get `EditedTint` background and a
  `Warning` semi-bold label; fields with errors get a `Danger` border and label.
  Both classes can apply at once. Styles cover TextBox, FilterableDropdown (an AutoCompleteBox extension with a visible drop-down arrow), ComboBox,
  and CheckBox editors.
- **Field labels**: fixed-width `180` px left label with ellipsis and the raw key
  as a tooltip; value control in the right column.
- **Field editors by type**: text box (`string`, `int`, `float`), checkbox
  (`bool`), dropdown with label/description items (`enum`), checkbox list
  (flags/levels, optional level box), multiline monospace box, autocomplete box
  for asset refs.
- **Validation messaging**: inline footer panel at the bottom of the form, plus a
  outlined header flag (`Warnings` in `Warning`, `Validation errors` in `Danger`). Do not
  rely on color alone — keep the text.
- **Block lists**: `BgSurface` cards with a bordered inner instance card, a bold
  title, Remove button, and nested field rows using the same 180-px label grid.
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
- [ ] Every control has an accessible name, and state shown by color is in its help
      text (`AccessibleHelp`). `KeyboardAccessTests` checks most windows;
      add new windows there.
- [ ] New keys are in `Views/Shortcuts.cs` and `docs/accessibility.md`, never hidden.
- [ ] User-facing behavior is reflected in `docs/user-guide.md`; architecture
      changes in `docs/architecture.md` or `docs/preview-architecture.md`.

## Open design targets

See the [roadmap](ROADMAP.md) for priorities and the [plan index](plans/README.md)
for details. UI-heavy items that need design passes
before implementation include: background-parse progress, field-state legend,
template editor window and JSON preview, map/linkage browsing, image/audio
viewers and thumbnails, advanced filters, configurable grid columns, similar-entry
autocomplete, randomizer preview, and the help/info panel.
