# UI design guide

Use the screen inventory for current behaviour and the conventions below
for new work. Check the [user guide](user-guide.md) for detailed workflows
and the [UI design rating guide](ui-design-rating.md) for review criteria.

## Design workflow

1. Choose a task and sketch its empty, loaded, busy, edited and error states.
2. Prototype with real Avalonia controls and long content. Run
   `dotnet run --project JediEdit.csproj` for interaction and rendering.
3. Review at minimum and default sizes, then update affected screen notes.
   Check the [roadmap](ROADMAP.md) and [plans](plans/README.md) for future work.

## Foundations

### Application shell

JediEdit uses Avalonia 12, FluentTheme and Fluent DataGrid styles. The
[main window](../Views/MainWindow.axaml) opens at 1000 × 640 and has a
minimum of 840 × 540 logical units. Use compiled bindings and typed data
templates. Keep operating system file pickers for opening and saving files.

### Color tokens

Use semantic `DynamicResource` brushes from [the palettes](../Themes/Themes)
for new controls. Check actual foreground/background combinations against
the [accessibility criteria](ui-design-rating.md#accessibility-checks).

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

[ThemeManager](../Services/ThemeManager.cs) registers seven Standard and
nineteen Fun themes. Standard retains Fluent geometry. Dark is the default.
Follow System selects Light or Dark. Each Fun preset in
[ThemeStyling](../Services/ThemeStyling.cs) supplies a static divider, frame,
corner radii and heading typography. Keep ornaments inside the bottom
padding of the ribbon and form header.

The [theme gallery](user-guide.md#custom-themes) separates keyboard focus
from the previewed choice. Repeat the group and variant on each tile and
label the current preview. Render samples from local resources. Keep the
draft editor controls readable in the active theme while its sample uses
the last validated palette.

Use `SelectedText` on `SelectionFill` and its hovered and inactive variants.
Both high contrast themes invert the selection foreground and use a separate
focus stroke. Aim for 7:1 primary text in these palettes, 4.5:1 text across
the catalogue and 3:1 for focus and field outlines.

Keep hit areas, layout, keyboard order, focus visibility, editor font choices,
diagnostic labels and contrast targets consistent. Keep original vector
decoration outside text and input handling. Exclude it from screen-reader
navigation. Use static visuals and bundled fonts with fallbacks. Reduce
decoration restores plain controls and typography while retaining the palette.

[ThemeControlColors](../Services/ThemeControlColors.cs) derives Fluent controls,
tabs, grid headers and selection colors from the palette. Check the resulting
foreground on each surface, including selected rows and hovered controls.

### Typography

- Use the Fluent UI font for chrome. Window text and compact tab headers
  use 13, section headings 15–16 semibold and secondary labels 11–12.
- Raw and multiline editors use `EditorFontFamily` and `EditorFontSize`
  (default 13, adjustable from 9 to 20 in Settings).
- Use weight and explicit labels for emphasis. Keep secondary text legible
  after opacity and background effects.

### Spacing and sizing

- Allow 12–18 units around dialogs, 4–12 inside panels, 2–4 between parts
  of a field and 6–12 between groups. Use `BgSurface` cards with
  `BorderSubtle` edges and a corner radius of 6.
- Use compact wrapping chips for sections and file types. Standard field
  rows have a 180-unit label column and a flexible value column. Below 440
  units of pane height, nine or more sections use a **Section** dropdown.
- Right-align dialog actions with 8 units between buttons. Provide
  default and cancel actions, inline validation and predictable focus return.
  Name destructive actions, outline them with Danger and default to Cancel.
  Use PathText.Wrap for long paths and PathText.Unwrap when copying them.

## Screen inventory

### Main window (`MainWindow` → `Ribbon` + `MainView`)

```text
Wrapping file, edit, save and compare commands     Help  Settings…
──────────────────────────────────────────────────────────────────────────────
File types and counts      │ [Form] Raw Preview [Diagnostics] [Duplicates] [References]
Search, filters, Sort      │ Selected tab content
Entry grid                 │
──────────────────────────────────────────────────────────────────────────────
Status and progress                  Cancel save · Duplicates · Working… · Unsaved
```

Brackets mark conditional tabs. Status items appear as applicable.
The [ribbon](../Views/Ribbon.axaml) wraps the following commands in order,
with the help and settings group on the right.

- New Profile, Open pk3(s), Open File(s)…, Open Folder…
- Save…, Undo, Redo, Compare changes
- Compare PK3…, Assets…, Diagnostics…
- Help (Glossary…, Keyboard shortcuts), Settings…

[MainView](../Views/MainView.axaml) starts with equal panes. Drag the
divider or focus it and press Left or Right. Hover highlights the divider
and keyboard focus fills the strip with `Accent`.

| State | Current feedback |
| --- | --- |
| Empty or filtered out | The grid explains why it is empty. With no selection the editor offers guidance. |
| Busy | The ribbon and split panes disable while the status bar shows **Working…** |
| Form loading | The previous form stays visible briefly. After 250 ms the pane shows **Loading file data…** |
| Background checks | Editing remains available. Issue counts, badges and filters can change as checks finish. |
| Unsaved | A dot marks modified rows. Save takes the accent while any file has changes. The status bar counts changed files once each. Changed only filters the grid. |
| Saving | Background copies allow further edits. New PK3 and Assets copy progress includes Cancel save until finalisation. |
| Overrides | Winner and shadowed labels mark precedence. Selecting a shadowed copy adds a status warning. |

### Entry grid

- [EntryGrid](../Views/EntryGrid.axaml) shows wrapping file-type counts,
  name search, a category selector for supported types, a file filter and
  **Sort**. Near duplicates adds a 70–99% similarity threshold.
- **Show related files** replaces the filters with a banner and **Clear (Esc)**.
  The status bar's **Duplicates** button spans file types.
- The read-only grid shows Name, template columns, Type, Origin, Duplicates
  and Issues. A single-type selection hides Type. Sort with a column header
  or the keyboard-accessible Sort menu. Changing filters clears sorting.
  Extra columns scroll horizontally.
- **MAJOR** flags game-stopping issues. `N!` counts errors and `!` marks
  warnings alone. Distinguish similarity and identical content from an
  override that determines which copy the game reads.

### Editor tabs

| Tab | When shown | Contents and actions |
| --- | --- | --- |
| Form | No selection or a supported format | File header, validation badges, byte count and applicable actions above wrapping sections, fields, blocks or stages. The footer reports errors and validation details. |
| Raw | Always | Unwrapped file text, scrolled to the selected block where applicable. Edits apply on focus loss. Read-only files explain the restriction. |
| Preview | Always | Model browser or selected material or effect player. See [preview controls](#preview-controls). |
| Diagnostics | Issues are present | Severity, location, message, suggestions and available fixes. The ribbon opens profile diagnostics. |
| Duplicates | Flagged entry | Selected location, copyable paths, Compare, Go to file and Show in grid. |
| References | Selected entry can be referenced | Referring entries and fields, including unsaved edits. Go to file clears obstructing filters. |

### Component patterns

- [Form](../Views/EntryFormPane.axaml) labels truncate with an ellipsis
  and expose the raw key in a tooltip. Use text or numeric fields, checkboxes,
  searchable dropdowns, flags or levels lists and nested block cards as
  appropriate. **Go to** follows an asset reference.
- Fields changed since the form opened use `EditedTint` and a semibold
  `Warning` label. Show **Edited** below the control or the validation message
  if invalid. Errors also use a `Danger` border and label. The file header
  reports pending changes independently. Use `FgPrimary` on `BgPanel` for
  file state and validation badges, with colored outlines on badges.

### Preview controls

The [Preview tab](user-guide.md#3d-preview) follows selection and edits.
**Game renderer** selects Classic, Rend2 or Vulkan as a preview target.
The editor uses OpenGL. Keep approximations and missing resources visible.

- **Models** — Search MD3 or GLM paths, choose appearance and skin, reset
  the camera and use equipment, tags, effects or animation controls where
  supported. **Browse models** switches away from a material or effect.
- **Materials** — Inspect a shape, mute passes, stop at a stage, use Solo, toggle Glow,
  tile UVs or rotate the shape. Preview Glow affects display only. The
  stage's Form checkbox edits the source.
- **Effects** — Inspect primitives, step through spawns, toggle visibility or Solo and adjust
  playback, repeat, floor, impacts and seed. These leave source data intact.
- **Open in window** follows effects, materials and models while editing.
  The model viewport moves with its controls. **Pin** holds the current preview
  until released or the profile changes.

### Dialogs

- **Settings** groups Appearance, Defaults, Balance and Profiles. Game
  profile collects name, folder and game kind with inline validation.
- **Assets…** browses profile and session files, including binary assets.
  Models, Effects and Shaders expose categories. Inspect assets, stage
  changes and [review the output](user-guide.md#reviewing-a-save) before writing.
- **Compare changes** shows the original on the left and edits on the right.
  Compare files offers a field summary and aligned Raw lines. Revert actions
  apply to the user's changes. **Compare PK3…** compares archives.
- **Save…** starts with the grid selection and can select all changed files.
  Preview a new package or loose folder with optional dependencies, copy a
  source archive with selected edits, or copy or overwrite loose originals.
- **Glossary…** explains values. **Shortcuts** lists keyboard commands.
  See [accessibility notes](accessibility.md) for keyboard workflows.

## Invariants the UI must respect

Follow the [repository rules](../AGENTS.md) and
[save behaviour](user-guide.md#unsaved-changes-and-saving).

1. Preserve untouched bytes, hidden values and unknown tokens. Browsing,
   focusing and switching tabs must leave content intact. Use the shared
   parser and template-driven editors.
2. Commit changed values only. Form updates Raw. Raw edits rebuild the
   form and refresh grid values. Keep the selected source identifiable.
3. Save loose files as copies by default. Confirm overwrites. PK3 saves
   create a new package or a source copy with selected edits. Never
   overwrite an existing PK3. Write atomically and explain blocked saves.
4. On close with pending changes offer **Save…**, **Discard** and **Cancel**.
   Cancel close before awaiting the prompt. Re-close only after resolution.
   Cancellation, failure or further edits keep the window open with
   remaining changes accessible through **Changed only**.

## Checklist for a new screen or redesign

- [ ] Use semantic brushes, compiled bindings and the shared field patterns.
- [ ] Check empty, busy, edited, invalid and long-content states. Keep
      essential actions reachable and truncated values available in full.
- [ ] Verify keyboard operation, visible focus, accessible names and
      non-colour state cues. Cover new windows in `KeyboardAccessTests`.
- [ ] Register shortcuts in `Views/Shortcuts.cs` and document them in
      [accessibility notes](accessibility.md).
- [ ] Run the [appropriate review](ui-design-rating.md#choose-the-review).
      Update the user guide and affected architecture notes.

## Planned preview workspace

The current layout uses the [Preview tab and separate window](#preview-controls).
For a future docked layout, keep editing available on preview failure.
Preserve selection, camera, frame and seed when changing views. On narrow
windows allow expansion without losing editing context. Link warnings to
the affected stage or primitive. See [preview architecture](preview-architecture.md)
and the [renderer plan](plans/renderer-compatibility.md).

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
