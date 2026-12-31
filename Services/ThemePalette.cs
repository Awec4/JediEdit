using System;
using Avalonia.Controls;
using Avalonia.Media;

namespace JediEdit.Services;

internal sealed record ThemePalette(
    Color BgWindow, Color BgPanel, Color BgSurface, Color BgField,
    Color FgPrimary, Color FgSecondary, Color Accent, Color AccentForeground,
    Color Danger, Color Warning, Color EditedTint, Color BorderSubtle,
    Color? Focus, Color? Selection, Color? SelectionForeground, bool HighContrast)
{
    // Keep startup readable even when Dark itself cannot be loaded from AXAML.
    internal static ResourceDictionary EmergencyDark()
    {
        var resources = new ResourceDictionary
        {
            [nameof(BgWindow)] = Brush("#202020"),
            [nameof(BgPanel)] = Brush("#272727"),
            [nameof(BgSurface)] = Brush("#2B2B2B"),
            [nameof(BgField)] = Brush("#333333"),
            [nameof(FgPrimary)] = Brush("#F2F2F2"),
            [nameof(FgSecondary)] = Brush("#BCC4D1"),
            [nameof(Accent)] = Brush("#79BAFF"),
            [nameof(AccentForeground)] = Brush("#0B1B2B"),
            [nameof(Danger)] = Brush("#FF9094"),
            [nameof(Warning)] = Brush("#E8A33D"),
            [nameof(EditedTint)] = Brush("#4A4322"),
            [nameof(BorderSubtle)] = Brush("#3F3F3F"),
        };
        Prepare(resources);
        return resources;

        static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));
    }

    internal static ThemePalette Read(ResourceDictionary resources)
    {
        Color ReadColor(string key)
        {
            if (!resources.TryGetValue(key, out var value))
                throw new InvalidOperationException($"Missing theme colour {key}.");
            if (value is not ISolidColorBrush { Opacity: 1, Color.A: 255 } brush)
                throw new InvalidOperationException($"{key} must be an opaque solid brush.");
            return brush.Color;
        }

        Color? Optional(string key) => resources.ContainsKey(key) ? ReadColor(key) : null;

        return new(ReadColor(nameof(BgWindow)), ReadColor(nameof(BgPanel)), ReadColor(nameof(BgSurface)),
            ReadColor(nameof(BgField)), ReadColor(nameof(FgPrimary)), ReadColor(nameof(FgSecondary)),
            ReadColor(nameof(Accent)), ReadColor(nameof(AccentForeground)), ReadColor(nameof(Danger)),
            ReadColor(nameof(Warning)), ReadColor(nameof(EditedTint)), ReadColor(nameof(BorderSubtle)),
            Optional(nameof(Focus)), Optional(nameof(Selection)), Optional(nameof(SelectionForeground)),
            resources.TryGetValue(nameof(HighContrast), out var flag) && flag is true);
    }

    internal static void Prepare(ResourceDictionary resources, Action<string, double, double>? measure = null)
    {
        var palette = Read(resources);
        ThemeControlColors.AddTo(resources, palette);

        string? failure = null;
        void Check(string foreground, string background, double minimum = ThemeControlColors.MinimumTextContrast)
        {
            Color Brush(string key) => ((ISolidColorBrush)resources[key]!).Color;
            double ratio = ThemeControlColors.Contrast(Brush(foreground), Brush(background));
            measure?.Invoke($"{foreground} on {background}", ratio, minimum);
            if (ratio < minimum)
                failure ??= $"{foreground} on {background} has {ratio:F2}:1 contrast. Minimum {minimum}:1.";
        }

        foreach (var surface in new[] { nameof(BgWindow), nameof(BgPanel), nameof(BgSurface), nameof(BgField) })
        foreach (var text in new[] { nameof(FgPrimary), nameof(FgSecondary), nameof(Accent), nameof(Danger), nameof(Warning) })
            Check(text, surface, palette.HighContrast && text == nameof(FgPrimary) ? 7 : ThemeControlColors.MinimumTextContrast);
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            Check("ButtonForeground" + state, "ButtonBackground" + state);
            Check("FocusStroke", "ButtonBackground" + state, 3);
            Check("AccentButtonForeground" + state, "AccentButtonBackground" + state);
        }
        Check(nameof(FgPrimary), nameof(EditedTint));
        Check("SelectedText", ThemeControlColors.SelectionKey);
        foreach (string state in new[] { "", "Hovered", "Unfocused", "HoveredUnfocused" })
            Check("SelectedText", $"DataGridRowSelected{state}BackgroundBrush");
        foreach (string state in new[] { "", "Hovered", "Pressed", "Dragged" })
            Check("DataGridColumnHeaderForegroundBrush", $"DataGridColumnHeader{state}BackgroundBrush");
        Check("TextControlForeground", "TextControlBackground");
        Check("TextControlPlaceholderForeground", "TextControlBackground");
        Check("TextControlPlaceholderForeground", nameof(EditedTint));
        foreach (string surface in new[] { nameof(BgField), nameof(BgPanel), nameof(BgWindow), nameof(BgSurface), nameof(EditedTint) })
        {
            Check("TextControlBorderBrush", surface, 3);
            Check("TextControlBorderBrushFocused", surface, 3);
        }
        if (failure != null) throw new InvalidOperationException(failure);
        resources[ThemeManager.PaletteMarkerKey] = true;
    }
}
