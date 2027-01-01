# Accessibility

How to use JediEdit without a mouse, make it easier to read, and what does not
work well yet.

**Press F1 in the main window for the shortcut list**, or choose **Help → Keyboard
shortcuts** at the right of the toolbar. Toolbar tooltips also show their shortcuts.

With an `.mbch` selected, tab to **New class from selection…** and press Enter.
Focus starts in the name field. Its help text announces whether the copy includes
unsaved edits. Press Enter to choose a file or Escape to cancel.

## Keyboard shortcuts

On macOS, use **Cmd** instead of **Ctrl** for the shortcuts in the first three tables.
Returning to a diagnostic is **Cmd+[** there, because Option+Left moves the caret by a word.

### General

| Keys | Action |
|---|---|
| F1 | Show this list |
| Shift+F1 | Open the glossary, at the focused form value if there is one |
| Ctrl+Shift+N | Open profile notes for the focused field |
| Ctrl+O | Open files |
| Ctrl+Shift+O | Open a folder |
| Ctrl+S | Open save options for selected or changed files |
| Ctrl+Z | Undo the last edit (a focused text box keeps its own undo first) |
| Ctrl+Y | Redo the last undone edit (a focused text box keeps its own redo first) |

Open **Statistics...** with Enter. Focus starts on the selection list. Tab to the theme lists,
choose groups with the arrow keys and activate **Refresh**. Search filters
both the table and the export. Use the arrow keys to review a field.

In **Heuristic review…**, focus starts on the first available theme or the sample count. Use Space to toggle themes and Tab through the
thresholds. Activate **Review**, then use the search box and arrow keys
to inspect ranked fields. Esc returns to Statistics.

Press **Enter** on **Entry themes** and use the arrow keys to choose a
definition. Tab to **Apply saved** or edit the fields and activate **Save
and apply**. Enter adds a line in a conditions or membership box.

Press **Enter** on **More filters**. Choose a tab, type in its search box,
then focus a list item and press **Space** to select it. **Esc** closes the
list. Each active filter has a button named **Remove** followed by its value.

Use **Shift+Up/Down** in the grid to select a range. **Ctrl+S** includes
the field or text you are still typing in. **Tab** to **Select all changed**
to replace the selection with every changed file in the profile. **Restore
selection** returns to the grid selection. Choose the output in **Save as**.
**Overwrite loose originals** asks for confirmation for each file.

Use **Space** on the dependency checkbox and **Up/Down** in the preview to
review the files. For **New PK3 · merge with base**, use **Choose PK3…** and
review the Add and Replace labels. Tab to **Save in** or **Browse…**, then
**File name** for single outputs. If a name is taken, Tab to the suggested
name and press **Space** to use it. Tab to the save action or press **Escape**
to cancel before writing.

While a pk3 save runs, the Save window and status bar show the progress and a reachable
**Cancel save** button (operable by keyboard and pointer; it becomes unavailable
once the finished file is being moved into place). Cancelling keeps your edits.
The start, finish and a cancel are announced politely, not every progress step.

After **Ctrl+Shift+O**, if JediEdit finds recognized files in subfolders,
**Enter** defaults to **This folder only**. Use **Tab** to reach **Include
subfolders** or press **Esc** to cancel. During scanning and reading, the
status bar offers **Cancel**.

**Compare PK3…** is on the toolbar after **Compare changes**. In its dialog,
**Tab** moves between the two archive fields, **Browse…**, **Compare**,
**Show unchanged**, the differences list (**Up/Down** to select and read the
details) and **Open text comparison**. While comparing, **Cancel comparison**
is available and closing waits for it to finish or be canceled.

In a form, **Tab** from a sound field to **Play** and press **Enter**. The button becomes **Stop** and
keeps the focus. The file that plays, or the reason that nothing does, is announced.

For the asset browser, press **F6** to reach the toolbar, **Tab** to
**Assets…** and press **Enter**. Type to filter. Press **Enter** to apply the filter immediately
or wait briefly. **Tab** to **Asset type** and choose **Models**, **Effects** or
**Shaders** to reveal **Asset category**. Continue past **Staged only** to the list. Use **Up/Down** to select an asset and **Tab**
to reach the available archive and file actions. In the destination dialog
the filename is selected. Type to rename it or select the entire path to
change folders. **Enter** applies the path and **Esc** cancels. An invalid
path keeps focus in the field for correction. The error is a polite live
region and is also available as the destination field's help text.

In the asset list use **Shift+Arrow** to extend a selection. Tab to
**Asset statistics…** and press **Enter**. Tab through baseline name and release.
Use **Enter** on **Save baseline…** after a scan or **Load baseline…** to
inspect a saved release. **Clear baseline** restores the settings.
Tab through role, percentile,
minimum peers, detail, skin and candidate, then press **Enter** on
**Scan selected** or **Scan filter matches**. Use **Cancel scan** to stop.
Use the sort list and **Up/Down** or **Home/End** in the results, then
**Go to source** to return to that file. JSON and CSV export buttons follow
the results. **Esc** closes the dialog.

From the asset search box, use **Shift+Tab** to reach **Find unused assets**
and press **Enter**. Use **Space** on **0 references only** or **Include player
models** to change the results. Screen readers announce zero references as
information alongside the file's current status.

**Sound variants…** opens with the focus on **Play set**. In the list, **Enter** plays the focused sound alone.
Each item reads its duration, levels and repeats. Changes to the planned names are announced.

**Convert sound…** opens with the focus on the new format. Use **Tab** to reach **Stage replacement**. **Escape** cancels.

**Export sounds…** opens a review with the focus on **Export PK3…**. Use **Shift+Tab** to reach the files and the
list of unresolved names. **Esc** cancels.

In **Sound references…**, choose what to show, then Tab through the filter to the list.
Press **Enter** on a use to open it in its document. **Esc** returns to the asset browser.

Use **Enter** on **Full rescan** to bypass cached inputs. In **Scan coverage…**,
Tab to **Import access log…**, **Observed loads**, **Clear log** or
**Disconnected chains** and press **Enter**. Review paths and evidence with
the arrow keys, then choose **Show coverage** to return to inputs.

In **Scan coverage…**, press **Enter** on **Preview exclusions** and use
the arrow keys to review matching paths. Toggle **Ignore custom exclusions**
with **Space** to update findings without rescanning.

Clear **0 references only** to select a used or excluded file. Press **Enter**
on **Explain usage…**. Focus starts on **Close**. Press **Tab** to read or
copy the report in the read-only text box and **Esc** to close.
After a move, open **Review references…**, focus each editable checkbox and
use **Space** to toggle it. **Apply selected** becomes available when at least
one editable item is checked. Press **Esc** to cancel.
**Undo reference edits** reverses the text batch independently of **Undo asset**.
Use **Undo asset** for the entire group of accepted **Stage skin** rows.

In **Move vertices…**, choose a detail level and surface with the keyboard.
Type comma-separated vertex indices and activate **Show**. Enter the three
offsets, activate **Move selected** and step through preview frames with the
arrow keys. Tab to **Normals and UVs** or **Bone weights** and press **Space**
to expand the section. Enter the values and use **Set normal**, **Set UV**
or **Set weights**. The **Bone influence** list selects the heat map.
**Stage changes** returns to the browser. With unstaged edits, **Esc** opens
a discard confirmation. Choose **Cancel** to keep editing.
In a siege target field, move the caret to one target and use **F4** or
**Alt+Down** followed by the arrow keys and **Enter** to complete it.

Tab to **Scan coverage…** and press **Enter**. Use **Up/Down** to review
input paths and reasons. **Registrations** lists source lines, module names
and dynamic lookups for review. Tab to **Export CSV…**, **Save JSON baseline…** or
**Compare baseline…**. Read the comparison with **Up/Down** and use
**Show coverage** to return. **Retry scan** reruns the inventory check. In the
asset browser, **Undo asset** and **Redo asset** operate on the selected source.
In the grid, open a siege row's context menu and choose **Show files used by
this map**. Press **Esc** to return. In **Duplicates**, tab to **Go to winner**
and press **Enter** to select that copy.

In a model, effect or shader picker, press **Alt+C** to open the category menu.
Use **Up/Down** and **Enter** to choose a category, then **F4** or **Alt+Down**
to browse its suggestions. Choose **All categories** to clear the filter.

In the glossary, type to search and press **Down** to move to the results. Each result reads its
name, token, topic and explanation. **Tab** moves on to the explanation as text you can read line by
line. **Esc** closes the glossary and returns to the field. The **Menu** key on a dropdown or
checkbox in the form also offers **Show in glossary**.

**Open in editor** moves focus to the tab that shows the asset. When you save, the review starts in the
list of changes. Use **Up/Down** to read each change with its full paths. **Tab** reaches
**Compare text…** for an unsaved text edit, then **Save** and **Cancel**. **Esc** cancels.

In **Inspect…**, use **Tab** and **Enter** to switch between **Image** and
**Hex** or choose **Fit** and **100%**. In Hex, tab to **Previous**, **Next** or the page
number field. Press **Enter** in that field to jump to a page. For a sound, press
**Enter** on **Play** or **Stop**. The focus stays on that button. Use the arrow keys on
**Position in seconds** and **Volume**. If there are several copies, **Up/Down** in **Copy to play** switches
between them without stopping. Playback problems are announced. In **Waveform**, **Left/Right**, **Page Up/Down**,
**Home** and **End** move the cursor and **Shift** extends the selection. **+** and **-** zoom, **Ctrl+A** selects
everything and **Esc** clears the selection first. The cursor time and the levels of a selection are announced. When
**Edit as text…** opens, focus moves to the text. **Tab** to **Stage text**
and press **Enter** to return to the asset browser.

### Move around

| Keys | Action |
|---|---|
| Ctrl+F | Filter the file list by name |
| Ctrl+J | Find a section or field in the open form |
| F6 | Next pane: toolbar, file list, editor |
| Shift+F6 | Previous pane |
| F8 | Next reference occurrence |
| Shift+F8 | Previous reference occurrence |
| Tab / Shift+Tab | Next or previous control |

Ctrl+F returns from the related files view first, because the filter is hidden there.

F8 and Shift+F8 focus the matching form field. When there is no single visible
editor for the occurrence, focus moves to the exact text in Raw.

### Editor tabs

| Keys | Action |
|---|---|
| Ctrl+1 | Form |
| Ctrl+2 | Raw |
| Ctrl+3 | Preview |
| Ctrl+4 | Diagnostics, when the file has any |
| Ctrl+5 | Duplicates, when the file has any |
| Ctrl+6 | References, when other files can refer to the entry |
| Alt+Left | Return to the diagnostic you jumped from |

Focus lands on the tab itself. Press **Tab** to enter its contents. The numbers
stay the same when a tab is hidden, and the status bar says if one is unavailable.

In **Diagnostics**, each location is a button. **Shift+Enter** opens an example
for a single-file diagnostic. Press **Escape** to close it. Press **Enter** on a location to jump to
that field in the form, or to the exact line in **Raw** when the field is
hidden or has no form editor. **Alt+Left** returns to the diagnostic, or to the
editor tab when the issue is fixed. The jump is announced in the status bar.
The severity list and the text filter above the list are ordinary tab stops.

For the problems of every file, press **F6** to reach the toolbar and **Tab** to
**Diagnostics…**. Its window opens with focus in the text filter. Each location
button names its file. **Enter** moves to the main window and shows the problem,
and **Alt+Left** there returns to that file's row, opening the window again if
it was closed. **Esc** closes the window. **Fix safe issues…**
opens a preview whose fixes are checkboxes with old and new text; **Apply
fixes** is the default button and **Close** cancels without changes. While
fixes are applied, **Cancel** stops after the current one.

### On the focused control

The Sort button and sorted column header announce the sort direction.

| Keys | Action |
|---|---|
| Up / Down | File list: select another file |
| Menu key / Shift+F10 | Open the file menu, including Show similar entries. Esc restores the previous list. |
| Enter | Sort button: choose a column and direction |
| Enter on Columns | Tab to a column. Space toggles visibility. Enter moves or resets. |
| Alt+Down / F4 | Dropdown: show every option |
| Left / Right | Pane divider: resize the panes |
| Enter on ≡ | Subclass handle: move it to another class |
| Esc | Close a dropdown or menu, or return from related files |

### In a 3D view

Press **Tab** until the view has focus.

| Keys | Action |
|---|---|
| Arrow keys | Orbit |
| Shift+arrows | Pan |
| + / - | Zoom |
| Home | Reset the camera |
| Space in the model viewport | Play or pause the pose |
| W in the model viewport | Toggle wireframe |
| S in the model viewport | Toggle shader bypass |
| R in the model viewport | Reset the camera |

In **Rendering and camera**, focus **Camera projection and view** and use
the arrow keys to change view. Fixed views retain pan and zoom. Switch back
to **Perspective** to orbit again. In **Player
checks**, Tab to the reference model, weapon anchor, pose queue or export
buttons. The portrait crop sliders accept arrow keys. Escape cancels the
crop. The GLB inspector has a numeric source vertex selector.

Expand **Inspect model** and type in the search box. Tab to the tree and
use Up and Down to move, Right to expand and Left to collapse. Space selects
the focused part. In **Primitives**, use Enter on **Previous** or **Next** to
step through spawns. Space toggles **Play effect sounds**. Choose a warning source and use **Form** or **Raw** to
reach its block. Escape closes a detached preview and returns model controls
to the tab.

With a bone selected, expand **Mesh checks and UV atlas** and use Space
on **Bone weights**, then **Heat map**. The scale runs from 0 to 1.
Under **Appearance and animation**, Space toggles **Play animation effects**
and **Play animation sounds**.
Under **Attachments and colour**, choose a saber in **Body or attached item**.
Space toggles its floor contacts. Tab out of the effect field to apply a path.

The model shortcuts only apply while the viewport has focus. Text fields
keep their editing shortcuts. The tree offers the same surface and material
details as Ctrl+click. In the detached window, Tab to **Always on top** and
press Space to toggle it. Use the playback bar's **Capture** menu to save
or copy a transparent effect or material image.

In the model preview, Tab to **Capture** and press Enter. Use Space to toggle
visible markers and labels, then Tab to the PNG or clipboard action and press
Enter. Esc closes the menu.

## Easier reading

These options are under **Settings…** → **Appearance** and preview immediately.

- **Theme** — use the arrow keys to move between choices across Standard
  and Fun into My themes. Press **Space** to preview the focused tile. The
  selected label marks the active preview. Follow System responds to system
  light and dark changes, including in the open gallery. **Escape** cancels
  Settings. In theme deletion and replacement prompts, Enter defaults to
  Cancel. Focus the named action and press Space to confirm.
  Choose **High Contrast Dark** for yellow focus and cyan selection on black,
  or **High Contrast Light** for purple focus and navy selection on white.
- **New copy** and **Edit / rename** open a draft. Tab through the name,
  style, hex fields and reset buttons. Expand **Pick RGB** with Space and
  adjust sliders with arrows. **Restore start** undoes draft changes. Escape
  discards the draft. **Save theme** writes immediately, even if you later
  cancel Settings. Import and Export use the system file chooser.
- **Reduce decoration** — use plain controls and headings without changing
  your colours. The setting also applies when switching themes.
- **Editor font size** — 9 to 20 pt. It changes the Raw tab only. For larger text
  everywhere, use your system's display scaling.

## Screen readers

- **Generate classes…** on a team form opens the roster draft. Tab through
  the controls starting at **Parent folder…**. Each slot control includes its
  class number in its accessible name. Space selects a slot. Use
  Enter on **Repeat**, **Reroll** or **Preview**. Esc discards the preview.
  **Create and open** is available after a successful preview.
- On a vehicle form or a SWGL weapon form with a valid **Weapon Class**,
  Tab to **Open NPC** or **Open ITM** and press Enter to select the loaded definition.
  If no match is loaded, press Enter on **Create NPC…** or **Create ITM…** to choose
  a destination. Esc cancels the dialog.
- On an NPC or SWGL pickup form with a loaded match, Tab to **Open VEH** or **Open WPN**
  and press Enter to select the vehicle or weapon definition.
- **Randomize…** focuses the power cap for MBCH, SCL, NPC, VEH and WPN, or the seed for other formats.
  Tab to **Generation presets...** to edit a draft. **Update rule** writes
  the selected field into the draft. **Load and preview** returns to the dialog.
  Tab to the field checkboxes and press Space to select them. Enter previews
  from a text box. Esc closes the dialog without applying the preview.
- **Auto-fill...** focuses the field list. Choose the ranking and step,
  preview with Enter and use the arrow keys to choose an alternative.
  **Apply selected value** commits it. Esc cancels.
- **Presets** opens from the form header with Enter. With no file selected,
  choose **Form presets…** on the Form tab. Use Tab to reach the section list,
  arrow keys to switch sections, Space to select fields and Esc to close.
  Use Enter on **Select all** or **Unselect all** to change only the current
  section's selections. Editing a value also selects its field.
  The apply preview lists old and new values and explains each skipped field.
- **Form fields** give their label, then "Edited" and any error, then the field's
  description. Fields in a weapon, force or similar block are grouped under its name.
- **The file list** announces each row as you arrow through it, for example
  "alpha, .mbch, edited, major issue, 4 errors". The current row is read again
  when it changes, such as after an edit.
- **Flags and attributes** include their description. Level boxes are named after
  their attribute.
- **Settings, profile, vehicle editor and 3D preview windows** have named controls too.
  In Settings, each profile reads its name, game kind, whether it is active, and its
  folder. Errors in the profile and vehicle editor windows are announced.
- **Status bar messages** are announced, including save confirmations, errors and warnings.
  If a save fails or is refused, the message is read with its OK button.
- **The file comparison window** reads each line's number, whether it is modified or only
  in that file, and its text. Revert buttons include the field's name.
  **Next change** and **Previous change** announce the line they reach in both files.

## Known limitations

- The names above were checked through Windows' accessibility interface, not by
  using Narrator or NVDA. Linux and macOS are unchecked.
- The 3D views are named but have no description of what they show.
- The status bar's profile summary, "Working…" and unsaved file count are not announced.
  Questions such as "Overwrite original" announce their title, but may not read their text.
- For sighted keyboard users, some explanations, such as notes about a field, appear only
  in mouse tooltips. Press **Shift+F1** to read about a field's values in the glossary.
- Follow System switches between Light and Dark. Select either high contrast
  palette explicitly, even if your operating system uses a contrast theme.
