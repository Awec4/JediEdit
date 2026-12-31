using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace JediEdit.Services;

/// <summary>Metadata for one selectable theme palette.</summary>
public sealed record ThemeInfo(string Id, string DisplayName, ThemeVariant Variant,
    ThemeCategory Category = ThemeCategory.Fun, ThemeStyle Style = ThemeStyle.Plain)
{
    public string PickerLabel => $"{Category} · {DisplayName}";

    // Screen readers get a dropdown's value from here.
    public override string ToString() => DisplayName;
}

public enum ThemeCategory { Standard, Fun, Custom }

/// <summary>
/// Applies theme palettes (M6): each theme is a ResourceDictionary of semantic
/// brush tokens (BgWindow, Accent, …) merged over the Fluent theme, plus a
/// Light/Dark ThemeVariant so the native controls follow along.
/// </summary>
public static class ThemeManager
{
    public const string DefaultThemeId = "dark";

    /// <summary>Marker resource key present in every palette dictionary.</summary>
    internal const string PaletteMarkerKey = "ThemePaletteMarker";
    internal const string SystemThemeId = "system";
    private static readonly ConditionalWeakTable<Application, ThemeSession> Sessions = new();

    public static IReadOnlyList<ThemeInfo> All { get; } = new[]
    {
        new ThemeInfo("light", "Light", ThemeVariant.Light, ThemeCategory.Standard),
        new ThemeInfo("dark", "Dark", ThemeVariant.Dark, ThemeCategory.Standard),
        new ThemeInfo("high-contrast-dark", "High Contrast Dark", ThemeVariant.Dark, ThemeCategory.Standard),
        new ThemeInfo("high-contrast-light", "High Contrast Light", ThemeVariant.Light, ThemeCategory.Standard),
        new ThemeInfo("paper", "Paper", ThemeVariant.Light, ThemeCategory.Standard),
        new ThemeInfo("graphite", "Graphite", ThemeVariant.Dark, ThemeCategory.Standard),
        new ThemeInfo("midnight", "Midnight", ThemeVariant.Dark, ThemeCategory.Standard),
        new ThemeInfo("starwars", "Star Wars", ThemeVariant.Dark, Style: ThemeStyle.StarWars),
        new ThemeInfo("datapad", "Datapad", ThemeVariant.Dark, Style: ThemeStyle.Datapad),
        new ThemeInfo("dwarf", "Dwarf", ThemeVariant.Dark, Style: ThemeStyle.Dwarf),
        new ThemeInfo("elf", "Elf", ThemeVariant.Light, Style: ThemeStyle.Elf),
        new ThemeInfo("wizard", "Wizard", ThemeVariant.Light, Style: ThemeStyle.Wizard),
        new ThemeInfo("jedi", "Jedi", ThemeVariant.Light, Style: ThemeStyle.Jedi),
        new ThemeInfo("sith", "Sith", ThemeVariant.Dark, Style: ThemeStyle.Sith),
        new ThemeInfo("imperial", "Imperial", ThemeVariant.Dark, Style: ThemeStyle.Imperial),
        new ThemeInfo("rebel", "Rebel", ThemeVariant.Light, Style: ThemeStyle.Rebel),
        new ThemeInfo("retro-terminal", "Retro Terminal", ThemeVariant.Dark, Style: ThemeStyle.RetroTerminal),
        new ThemeInfo("art-deco", "Art Deco", ThemeVariant.Dark, Style: ThemeStyle.ArtDeco),
        new ThemeInfo("mandalorian", "Mandalorian", ThemeVariant.Dark, Style: ThemeStyle.Mandalorian),
        new ThemeInfo("holocron", "Holocron", ThemeVariant.Dark, Style: ThemeStyle.Holocron),
        new ThemeInfo("tatooine", "Tatooine", ThemeVariant.Light, Style: ThemeStyle.Tatooine),
        new ThemeInfo("hoth", "Hoth", ThemeVariant.Light, Style: ThemeStyle.Hoth),
        new ThemeInfo("cyberpunk", "Cyberpunk", ThemeVariant.Dark, Style: ThemeStyle.Cyberpunk),
        new ThemeInfo("vampire", "Vampire", ThemeVariant.Dark, Style: ThemeStyle.Vampire),
        new ThemeInfo("synthwave", "Synthwave", ThemeVariant.Dark, Style: ThemeStyle.Synthwave),
        new ThemeInfo("goblincore", "Goblincore", ThemeVariant.Dark, Style: ThemeStyle.Goblincore),
    };

    public static IReadOnlyList<ThemeInfo> Choices { get; } =
        [new(SystemThemeId, "Follow System", ThemeVariant.Default, ThemeCategory.Standard), .. All];

    public static ThemeInfo Resolve(string? id) =>
        Choices.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? All.First(t => t.Id == DefaultThemeId);

    internal static ThemeSession Session(Application app) =>
        Sessions.GetValue(app, a => new ThemeSession(a, new PlatformAppearance(a), LoadPalette));

    internal static string SettingsId(string? id) =>
        id?.StartsWith("custom/", StringComparison.OrdinalIgnoreCase) == true &&
        Guid.TryParseExact(id[7..], "D", out var guid) ? $"custom/{guid:D}" : Resolve(id).Id;

    public static string? Apply(Application app, string? themeId, bool reduceDecoration = false) =>
        Session(app).Apply(themeId, reduceDecoration);

    internal static ResourceDictionary LoadPalette(string id) =>
        AvaloniaXamlLoader.Load(new Uri($"avares://JediEdit/Themes/Themes/{id}.axaml")) as ResourceDictionary
        ?? throw new InvalidOperationException($"Missing palette for {id}.");
}
