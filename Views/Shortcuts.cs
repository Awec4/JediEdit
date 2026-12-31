using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;

namespace JediEdit.Views;

public enum ShortcutAction
{
    None, ShowShortcuts, ShowGlossary, OpenFiles, OpenFolder, Save, Filter, NextPane, PreviousPane, NextReference, PreviousReference,
    FormTab, RawTab, PreviewTab, DiagnosticsTab, DuplicatesTab, ReferencesTab, ReturnToDiagnostics,
    Undo, Redo, FieldNotes, FindSection
}

/// <summary>One row of the keyboard list. Rows with an action are app-wide shortcuts;
/// the others describe keys that a focused control handles itself.</summary>
public sealed record Shortcut(
    string Section, string Keys, string Description,
    ShortcutAction Action = ShortcutAction.None, Key Key = Key.None, KeyModifiers Modifiers = KeyModifiers.None)
{
    public bool StartsSection { get; init; }

    /// <summary>A different key on macOS, where the usual one edits text.</summary>
    public (string Keys, Key Key, KeyModifiers Modifiers)? Mac { get; init; }

    public string DisplayKeys => KeysFor(OperatingSystem.IsMacOS());

    internal string KeysFor(bool mac) => mac && Action != ShortcutAction.None
        ? Mac?.Keys ?? Keys.Replace("Ctrl", "Cmd", StringComparison.Ordinal) : Keys;

    public bool Matches(KeyEventArgs e) => Matches(e.Key, e.KeyModifiers, OperatingSystem.IsMacOS());

    internal bool Matches(Key key, KeyModifiers pressed, bool mac)
    {
        if (Action == ShortcutAction.None) return false;
        if (mac && Mac is { } own) return key == own.Key && pressed == own.Modifiers;
        var modifiers = mac && Modifiers.HasFlag(KeyModifiers.Control)
            ? (Modifiers & ~KeyModifiers.Control) | KeyModifiers.Meta : Modifiers;
        return key == Key && pressed == modifiers;
    }

    public override string ToString() => $"{Section}. {DisplayKeys}: {Description}";
}

/// <summary>The only place app-wide keys are defined: the main window's key handling, button
/// tooltips and the F1 list all read it, and a test checks docs/accessibility.md against it.</summary>
public static class Shortcuts
{
    private const string General = "General";
    private const string Move = "Move around";
    private const string Tabs = "Editor tabs";
    private const string Focused = "On the focused control";
    private const string Viewport = "In a 3D view";

    public static IReadOnlyList<Shortcut> All { get; } = MarkSections(
    [
        new(General, "F1", "Show this list", ShortcutAction.ShowShortcuts, Key.F1),
        new(General, "Shift+F1", "Open the glossary, at the focused form value if there is one", ShortcutAction.ShowGlossary, Key.F1, KeyModifiers.Shift),
        new(General, "Ctrl+Shift+N", "Open profile notes for the focused field", ShortcutAction.FieldNotes, Key.N, KeyModifiers.Control | KeyModifiers.Shift),
        new(General, "Ctrl+O", "Open files", ShortcutAction.OpenFiles, Key.O, KeyModifiers.Control),
        new(General, "Ctrl+Shift+O", "Open a folder", ShortcutAction.OpenFolder, Key.O, KeyModifiers.Control | KeyModifiers.Shift),
        new(General, "Ctrl+S", "Open save options for selected or changed files", ShortcutAction.Save, Key.S, KeyModifiers.Control),
        new(General, "Ctrl+Z", "Undo the last edit (a focused text box keeps its own undo first)", ShortcutAction.Undo, Key.Z, KeyModifiers.Control),
        new(General, "Ctrl+Y", "Redo the last undone edit (a focused text box keeps its own redo first)", ShortcutAction.Redo, Key.Y, KeyModifiers.Control),
        new(Move, "Ctrl+F", "Filter the file list by name", ShortcutAction.Filter, Key.F, KeyModifiers.Control),
        new(Move, "Ctrl+J", "Find a section or field in the open form", ShortcutAction.FindSection, Key.J, KeyModifiers.Control),
        new(Move, "F6", "Next pane: toolbar, file list, editor", ShortcutAction.NextPane, Key.F6),
        new(Move, "Shift+F6", "Previous pane", ShortcutAction.PreviousPane, Key.F6, KeyModifiers.Shift),
        new(Move, "F8", "Next reference occurrence", ShortcutAction.NextReference, Key.F8),
        new(Move, "Shift+F8", "Previous reference occurrence", ShortcutAction.PreviousReference, Key.F8, KeyModifiers.Shift),
        new(Move, "Tab / Shift+Tab", "Next or previous control"),
        new(Tabs, "Ctrl+1", "Form", ShortcutAction.FormTab, Key.D1, KeyModifiers.Control),
        new(Tabs, "Ctrl+2", "Raw", ShortcutAction.RawTab, Key.D2, KeyModifiers.Control),
        new(Tabs, "Ctrl+3", "Preview", ShortcutAction.PreviewTab, Key.D3, KeyModifiers.Control),
        new(Tabs, "Ctrl+4", "Diagnostics, when the file has any", ShortcutAction.DiagnosticsTab, Key.D4, KeyModifiers.Control),
        new(Tabs, "Ctrl+5", "Duplicates, when the file has any", ShortcutAction.DuplicatesTab, Key.D5, KeyModifiers.Control),
        new(Tabs, "Ctrl+6", "References, when other files can refer to the entry", ShortcutAction.ReferencesTab, Key.D6, KeyModifiers.Control),
        new(Tabs, "Alt+Left", "Return to the diagnostic you jumped from", ShortcutAction.ReturnToDiagnostics, Key.Left, KeyModifiers.Alt)
        {
            // Option+Left moves the caret by a word there.
            Mac = ("Cmd+[", Key.OemOpenBrackets, KeyModifiers.Meta)
        },
        new(Focused, "Up / Down", "File list: select another file"),
        new(Focused, "Menu key / Shift+F10", "Open the file menu, including Show similar entries. Esc restores the previous list."),
        new(Focused, "Enter", "Sort button: choose a column and direction"),
        new(Focused, "Enter on Columns", "Tab to a column. Space toggles visibility. Enter moves or resets."),
        new(Focused, "Alt+Down / F4", "Dropdown: show every option"),
        new(Focused, "Left / Right", "Pane divider: resize the panes"),
        new(Focused, "Enter on ≡", "Subclass handle: move it to another class"),
        new(Focused, "Esc", "Close a dropdown or menu, or return from related files"),
        new(Viewport, "Arrow keys", "Orbit"),
        new(Viewport, "Shift+arrows", "Pan"),
        new(Viewport, "+ / -", "Zoom"),
        new(Viewport, "Home", "Reset the camera"),
        new(Viewport, "Space in the model viewport", "Play or pause the pose"),
        new(Viewport, "W in the model viewport", "Toggle wireframe"),
        new(Viewport, "S in the model viewport", "Toggle shader bypass"),
        new(Viewport, "R in the model viewport", "Reset the camera")
    ]);

    /// <summary>Shows a button's shortcut in its tooltip and to assistive technology.</summary>
    public static void Describe(Control control, ShortcutAction action, bool tooltip = true)
    {
        var shortcut = All.Single(s => s.Action == action);
        if (tooltip) ToolTip.SetTip(control, $"{shortcut.Description} ({shortcut.DisplayKeys})");
        else AutomationProperties.SetHelpText(control, shortcut.Description);
        AutomationProperties.SetAcceleratorKey(control, shortcut.DisplayKeys);
    }

    private static Shortcut[] MarkSections(Shortcut[] items) =>
        items.Select((s, i) => s with { StartsSection = i == 0 || items[i - 1].Section != s.Section }).ToArray();
}
