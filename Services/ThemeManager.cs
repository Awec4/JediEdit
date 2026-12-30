using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace JediEdit.Services;

/// <summary>Metadata for one selectable theme palette.</summary>
public sealed record ThemeInfo(string Id, string DisplayName, ThemeVariant Variant)
{
    // Screen readers get a dropdown's value from here.
    public override string ToString() => DisplayName;
}

/// <summary>
/// Applies theme palettes (M6): each theme is a ResourceDictionary of semantic
/// brush tokens (BgWindow, Accent, …) merged over the Fluent theme, plus a
/// Light/Dark ThemeVariant so the native controls follow along.
/// </summary>
public static class ThemeManager
{
    public const string DefaultThemeId = "dark";

    /// <summary>Marker resource key present in every palette dictionary.</summary>
    public const string PaletteMarkerKey = "ThemePaletteMarker";

    public static IReadOnlyList<ThemeInfo> All { get; } = new[]
    {
        new ThemeInfo("light", "Light", ThemeVariant.Light),
        new ThemeInfo("dark", "Dark", ThemeVariant.Dark),
        new ThemeInfo("starwars", "Star Wars", ThemeVariant.Dark),
        new ThemeInfo("datapad", "Datapad", ThemeVariant.Dark),
        new ThemeInfo("dwarf", "Dwarf", ThemeVariant.Dark),
        new ThemeInfo("elf", "Elf", ThemeVariant.Light),
        new ThemeInfo("wizard", "Wizard", ThemeVariant.Light),
        new ThemeInfo("jedi", "Jedi", ThemeVariant.Light),
        new ThemeInfo("sith", "Sith", ThemeVariant.Dark),
    };

    public static ThemeInfo Resolve(string? id) =>
        All.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? All.First(t => t.Id == DefaultThemeId);

    /// <summary>Swaps the active palette dictionary and theme variant. Missing or
    /// unknown ids fall back to the default theme.</summary>
    public static void Apply(Application app, string? themeId)
    {
        var theme = Resolve(themeId);
        app.RequestedThemeVariant = theme.Variant;

        var dictionaries = app.Resources.MergedDictionaries;
        for (int i = dictionaries.Count - 1; i >= 0; i--)
        {
            if (dictionaries[i] is ResourceDictionary dict && dict.ContainsKey(PaletteMarkerKey))
            {
                dictionaries.RemoveAt(i);
            }
        }

        var palette = LoadPalette(theme.Id);
        if (palette != null)
        {
            ThemeControlColors.AddTo(palette);
            dictionaries.Add(palette);
        }
    }

    private static ResourceDictionary? LoadPalette(string id)
    {
        try
        {
            return AvaloniaXamlLoader.Load(new Uri($"avares://JediEdit/Themes/Themes/{id}.axaml"))
                as ResourceDictionary;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
