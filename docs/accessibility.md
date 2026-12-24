# Accessibility

How to use JediEdit without a mouse, make it easier to read, and what does not
work well yet.

**Press F1 in the main window for the shortcut list**, or choose **Shortcuts**
at the right of the toolbar. Toolbar tooltips also show their shortcuts.

## Keyboard shortcuts

On macOS, use **Cmd** instead of **Ctrl** for the shortcuts in the first three tables.

### General

| Keys | Action |
|---|---|
| F1 | Show this list |
| Ctrl+O | Open files |
| Ctrl+Shift+O | Open a folder |
| Ctrl+S | Save the selected file as a copy or new pk3 |

Ctrl+S includes the field or text you are still typing in. It never overwrites
the original. **Overwrite** has no shortcut: press **F6** until you reach the
toolbar, then **Tab** to it. It asks for confirmation.

### Move around

| Keys | Action |
|---|---|
| Ctrl+F | Filter the file list by name |
| F6 | Next pane: toolbar, file list, editor |
| Shift+F6 | Previous pane |
| Tab / Shift+Tab | Next or previous control |

Ctrl+F returns from the related files view first, because the filter is hidden there.

### Editor tabs

| Keys | Action |
|---|---|
| Ctrl+1 | Form |
| Ctrl+2 | Raw |
| Ctrl+3 | Model |
| Ctrl+4 | Diagnostics, when the file has any |
| Ctrl+5 | Duplicates, when the file has any |

Focus lands on the tab itself. Press **Tab** to enter its contents. The numbers
stay the same when a tab is hidden, and the status bar says if one is unavailable.

### On the focused control

| Keys | Action |
|---|---|
| Up / Down | File list: select another file |
| Menu key / Shift+F10 | File list: open the menu for a changed or duplicated file |
| Enter | Sort button: choose a column and direction |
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

## Easier reading

Both options are under **Settings…** → **Appearance** and preview immediately.

- **Theme** — for stronger contrast, try **Star Wars** first. Elf, Jedi and
  Wizard have the weakest secondary text.
- **Editor font size** — 9 to 20 pt. It changes the Raw tab only. For larger text
  everywhere, use your system's display scaling.

## Known limitations

- JediEdit has not been tested with a screen reader. Many form fields have no
  accessible name yet, so a reader may announce only the kind of control.
- Some explanations, such as flag descriptions, appear only in mouse tooltips.
- Edited fields are marked by color and bold labels only.
- Several themes fall below 4.5:1 contrast for some text, and there is no
  dedicated high-contrast theme.
