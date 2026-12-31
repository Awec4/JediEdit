using System;
using Avalonia.Controls;
using Avalonia.Media;

namespace JediEdit.Services;

/// <summary>
/// Derives the Fluent control colors from a palette's semantic tokens, so text fields,
/// buttons, tabs, selections and grid headers follow the theme as well as the views do.
/// </summary>
public static class ThemeControlColors
{
    public const double MinimumTextContrast = 4.5;

    public const string SelectionKey = "SelectionFill";

    internal static void AddTo(ResourceDictionary palette, ThemePalette colors)
    {
        Color window = colors.BgWindow, panel = colors.BgPanel, surface = colors.BgSurface, field = colors.BgField;
        Color text = colors.FgPrimary, secondary = colors.FgSecondary;
        Color accent = colors.Accent, onAccent = colors.AccentForeground;
        Color selection = colors.Selection ?? Selection(surface, accent, text);
        Color selectedText = colors.SelectionForeground ?? text;
        Color selectionHover = Mix(selection, selectedText, 0.06);
        Color inactive = Mix(selection, surface, 0.18);
        Color focus = colors.Focus ?? accent;
        Color button = Mix(panel, text, 0.10), buttonHover = Mix(panel, text, 0.17), buttonPressed = Mix(panel, text, 0.24);
        Color outline = Mix(field, text, 0.62);
        if (Contrast(outline, window) < 3 || Contrast(outline, colors.EditedTint) < 3)
            outline = secondary;
        if (colors.HighContrast) outline = text;
        // Disabled controls recede into the panel; a disabled accent keeps a muted hint of it.
        Color disabledBackground = Mix(panel, text, 0.03), disabledForeground = Mix(panel, text, 0.60),
            disabledBorder = Mix(panel, text, 0.15), accentDisabled = Mix(accent, panel, 0.55);

        SetColor("SystemAccentColor", accent);
        SetColor("SystemAccentColorDark1", Mix(accent, Colors.Black, 0.12));
        SetColor("SystemAccentColorDark2", Mix(accent, Colors.Black, 0.24));
        SetColor("SystemAccentColorDark3", Mix(accent, Colors.Black, 0.36));
        SetColor("SystemAccentColorLight1", Mix(accent, Colors.White, 0.12));
        SetColor("SystemAccentColorLight2", Mix(accent, Colors.White, 0.24));
        SetColor("SystemAccentColorLight3", Mix(accent, Colors.White, 0.36));
        SetColor("SystemRegionColor", window);
        SetColor("SystemBaseHighColor", text);
        SetColor("SystemBaseMediumHighColor", Mix(text, secondary, 0.4));
        SetColor("SystemBaseMediumColor", secondary);
        SetColor("SystemErrorTextColor", colors.Danger);

        SetBrush(SelectionKey, selection);
        palette["SelectedText"] = palette[colors.SelectionForeground.HasValue ? "SelectionForeground" : "FgPrimary"];
        SetBrush("FocusStroke", focus);
        SetBrush("SystemControlFocusVisualPrimaryBrush", focus);
        SetBrush("SystemControlFocusVisualSecondaryBrush", window);
        SetBrush("ButtonBorderBrush", colors.HighContrast ? text : colors.BorderSubtle);

        SetBrushes("TextControlBackground", field, "", "PointerOver", "Focused");
        SetBrushes("TextControlForeground", text, "", "PointerOver", "Focused");
        SetBrushes("TextControlPlaceholderForeground", secondary, "", "PointerOver", "Focused");
        SetBrushes("TextControlBorderBrush", outline, "");
        SetBrushes("TextControlBorderBrush", secondary, "PointerOver");
        SetBrushes("TextControlBorderBrush", focus, "Focused");

        // Disabled fields recede like disabled buttons.
        SetBrushes("TextControlBackground", disabledBackground, "Disabled");
        SetBrushes("TextControlBorderBrush", disabledBorder, "Disabled");
        SetBrushes("TextControlForeground", disabledForeground, "Disabled");

        SetBrushes("ComboBoxBackground", field, "", "PointerOver", "Pressed", "Unfocused");
        SetBrushes("ComboBoxBackground", disabledBackground, "Disabled");
        SetBrushes("ComboBoxForeground", text, "", "Focused", "FocusedPressed");
        SetBrushes("ComboBoxForeground", disabledForeground, "Disabled");
        SetBrushes("ComboBoxBorderBrush", outline, "");
        SetBrushes("ComboBoxBorderBrush", disabledBorder, "Disabled");
        SetBrushes("ComboBoxBorderBrush", secondary, "PointerOver", "Pressed");
        SetBrushes("ComboBoxDropDownBackground", surface, "");
        SetBrushes("ComboBoxDropDownBorderBrush", outline, "");
        SetBrushes("ComboBoxDropDownGlyphForeground", text, "", "Focused", "FocusedPressed");
        SetBrushes("ComboBoxItemBackgroundSelected", selection, "", "Pressed");
        SetBrushes("ComboBoxItemBackgroundSelected", selectionHover, "PointerOver");
        SetBrushes("ComboBoxItemForegroundSelected", selectedText, "", "PointerOver", "Pressed");

        SetBrushes("ButtonBackground", button, "");
        SetBrushes("ButtonBackground", buttonHover, "PointerOver");
        SetBrushes("ButtonBackground", buttonPressed, "Pressed");
        SetBrushes("ButtonForeground", text, "", "PointerOver", "Pressed");
        // Disabled buttons recede into the panel instead of standing out from the enabled ones.
        SetBrushes("ButtonBackground", disabledBackground, "Disabled");
        SetBrushes("ButtonForeground", disabledForeground, "Disabled");
        SetBrushes("AccentButtonBackground", accent, "");
        SetBrushes("AccentButtonBackground", Mix(accent, text, 0.12), "PointerOver");
        SetBrushes("AccentButtonBackground", Mix(accent, text, 0.2), "Pressed");
        SetBrushes("AccentButtonBackground", accentDisabled, "Disabled");
        SetBrushes("AccentButtonForeground", onAccent, "", "PointerOver", "Pressed");
        SetBrushes("AccentButtonForeground", Mix(accentDisabled, text, 0.45), "Disabled");
        SetBrushes("ToggleButtonBackground", button, "");
        SetBrushes("ToggleButtonBackground", buttonHover, "PointerOver");
        SetBrushes("ToggleButtonBackground", buttonPressed, "Pressed");
        SetBrushes("ToggleButtonBackground", disabledBackground, "Disabled");
        SetBrushes("ToggleButtonForeground", disabledForeground, "Disabled");
        SetBrushes("ToggleButtonBackgroundChecked", accent, "", "PointerOver", "Pressed");
        SetBrushes("ToggleButtonBackgroundChecked", accentDisabled, "Disabled");
        SetBrushes("ToggleButtonForegroundChecked", onAccent, "", "PointerOver", "Pressed");
        SetBrushes("ToggleButtonForegroundChecked", Mix(accentDisabled, text, 0.45), "Disabled");

        SetBrushes("TabItemHeaderForegroundUnselected", secondary, "");
        SetBrushes("TabItemHeaderForegroundUnselected", text, "PointerOver", "Pressed");
        SetBrushes("TabItemHeaderForegroundSelected", text, "", "PointerOver", "Pressed");
        SetBrushes("TabItemHeaderSelectedPipeFill", accent, "");

        // Selected list and auto-complete items. Menu hover uses the neutral list brush.
        SetBrushes("SystemControlHighlightListAccent", selection, "LowBrush");
        SetBrushes("SystemControlHighlightListAccent", selectionHover, "MediumBrush", "HighBrush");

        SetBrushes("DataGridColumnHeader", panel, "BackgroundBrush");
        SetBrushes("DataGridColumnHeader", Contrast(secondary, buttonPressed) >= MinimumTextContrast
            ? secondary : text, "ForegroundBrush");
        SetBrushes("DataGridColumnHeader", buttonHover, "HoveredBackgroundBrush");
        SetBrushes("DataGridColumnHeader", buttonPressed, "PressedBackgroundBrush", "DraggedBackgroundBrush");
        SetBrushes("DataGridRowSelected", selection, "BackgroundBrush");
        SetBrushes("DataGridRowSelected", selectionHover, "HoveredBackgroundBrush");
        SetBrushes("DataGridRowSelected", inactive, "UnfocusedBackgroundBrush");
        SetBrushes("DataGridRowSelected", Mix(inactive, selectedText, 0.06), "HoveredUnfocusedBackgroundBrush");
        foreach (string state in new[] { "", "Unfocused", "Hovered", "HoveredUnfocused" })
            palette[$"DataGridRowSelected{state}BackgroundOpacity"] = 1.0;
        palette["TextControlPlaceholderOpacity"] = 1.0;
        SetBrushes("DataGrid", colors.BorderSubtle, "GridLinesBrush", "FillerColumnGridLinesBrush");

        void SetColor(string key, Color color) => palette[key] = color;
        void SetBrush(string key, Color color) => palette[key] = new SolidColorBrush(color);
        void SetBrushes(string prefix, Color color, params string[] states)
        {
            foreach (string state in states) SetBrush(prefix + state, color);
        }
    }

    public static double Contrast(Color a, Color b)
    {
        double first = Luminance(a), second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static Color Selection(Color surface, Color accent, Color text)
    {
        // Step down to the plain surface, so the fallback is a fill that was checked too.
        for (int step = 11; step >= 0; step--)
        {
            var fill = Mix(surface, accent, step * 0.05);
            // Hovering a selected row shifts the fill a little toward the text color.
            if (Contrast(text, Mix(fill, text, 0.06)) >= MinimumTextContrast) return fill;
        }
        return surface;
    }

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        Channel(from.R, to.R, amount), Channel(from.G, to.G, amount), Channel(from.B, to.B, amount));

    private static byte Channel(byte from, byte to, double amount) => (byte)Math.Round(from + (to - from) * amount);

    private static double Luminance(Color color)
    {
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        static double Linear(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
