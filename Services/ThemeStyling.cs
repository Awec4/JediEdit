using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace JediEdit.Services;

public enum ThemeStyle
{
    Plain, StarWars, Datapad, Dwarf, Elf, Wizard, Jedi, Sith, Imperial, Rebel, RetroTerminal,
    ArtDeco, Mandalorian, Holocron, Tatooine, Hoth, Cyberpunk, Vampire, Synthwave, Goblincore
}

internal static class ThemeStyling
{
    private const string Sans = "avares://Avalonia.Fonts.Inter/Assets#Inter";
    private const string Mono = "avares://JediEdit/Assets/Fonts/ibmplexmono#IBM Plex Mono SemiBold";
    private const string Serif = "avares://JediEdit/Assets/Fonts/cormorantgaramond#Cormorant Garamond Light";

    // The ribbon and form reserve a six-pixel strip below their controls.
    private sealed record Preset(CornerRadius Radius, string Trim, string Rule,
        string Font = Sans, FontWeight Weight = FontWeight.SemiBold);

    private static Preset Design(ThemeStyle style) => style switch
    {
        ThemeStyle.StarWars => new(new(2), "#FFE02C",
            "M0,2 h2 M14,0 v4 M12,2 h4 M31,4 h1 M45,1 h1 M58,3 h2 M78,0 v4 M76,2 h4 M95,3 h1 M119,1 h1",
            Weight: FontWeight.ExtraBold),
        ThemeStyle.Datapad => new(new(0), "#46E5FF",
            "M0,3 H26 M28,3 H35 M38,3 H45 M48,4 l3,-4 M54,4 l3,-4 M60,4 l3,-4 M66,4 l3,-4 M73,3 H82 M85,3 H120", Mono),
        ThemeStyle.Dwarf => new(new(0), "#D69556",
            "M0,4 H28 V2 H38 V0 H48 V2 H54 L56,4 H64 L66,2 H72 V0 H82 V2 H92 V4 H120 M40,4 H48 M72,4 H80",
            Serif, FontWeight.Bold),
        ThemeStyle.Elf => new(new(8), "#A37D2D",
            "M0,4 Q24,-3 50,4 Q44,-2 36,1 Q41,5 50,4 Q60,-4 70,4 Q79,5 84,1 Q76,-2 70,4 Q96,-3 120,4", Serif),
        ThemeStyle.Wizard => new(new(5,1,5,1), "#916714",
            "M0,2 H40 L44,0 L48,2 L44,4 L40,2 M51,4 L55,0 L59,4 Z M61,0 L65,4 L69,0 Z M72,2 L76,0 L80,2 L76,4 Z H120", Serif),
        ThemeStyle.Jedi => new(new(7,7,2,2), "#937038",
            "M0,4 H36 Q40,-3 44,4 H48 Q60,-4 72,4 H76 Q80,-3 84,4 H120 M54,4 Q60,0 66,4"),
        ThemeStyle.Sith => new(new(0,6,0,6), "#FF3554",
            "M0,0 H32 L42,4 H53 L48,0 H53 L60,4 L67,0 H72 L67,4 H78 L88,0 H120", Weight: FontWeight.Bold),
        ThemeStyle.Imperial => new(new(1), "#FF5047",
            "M0,2 H4 M8,2 H12 M108,2 H112 M116,2 H120", Weight: FontWeight.Bold),
        ThemeStyle.Rebel => new(new(4,4,0,0), "#B64B13",
            "M0,4 V0 H18 M22,0 H26 M36,0 H45 V4 H75 V0 H84 M94,0 H98 M102,0 H120 V4", Mono),
        ThemeStyle.RetroTerminal => new(new(0), "#48FF77",
            "M0,0 H120 M0,2 H120 M0,4 H120", Mono),
        ThemeStyle.ArtDeco => new(new(0,0,4,4), "#FFDA83",
            "M0,4 H24 V2 H36 V0 H44 L60,4 L51,0 M60,4 V0 M60,4 L69,0 M60,4 L76,0 H84 V2 H96 V4 H120", Serif, FontWeight.Bold),
        ThemeStyle.Mandalorian => new(new(6,0,6,0), "#CE6681",
            "M0,0 H34 L39,4 H0 M42,0 H78 L73,4 H47 Z M120,0 H86 L81,4 H120", Weight: FontWeight.Bold),
        ThemeStyle.Holocron => new(new(2,6,2,6), "#5DFFEF",
            "M0,4 L20,0 L40,4 L60,0 L80,4 L100,0 L120,4 Z M40,4 L50,0 L60,4 L70,0 L80,4"),
        ThemeStyle.Tatooine => new(new(10,10,1,1), "#C3551B",
            "M0,4 H44 A4,4 0 0 1 52,4 H60 A3,3 0 0 1 66,4 H120 M72,1 H92"),
        ThemeStyle.Hoth => new(new(3), "#DD5700",
            "M0,4 H33 M36,0 V4 H40 V0 Z M48,2 H72 M80,0 V4 H84 V0 Z M87,4 H120", Mono),
        ThemeStyle.Cyberpunk => new(new(0,9,0,2), "#3BF0FE",
            "M0,0 H16 L21,4 H86 L91,0 H120 M26,1 H41 M95,4 H112", Mono),
        ThemeStyle.Vampire => new(new(9,2,9,2), "#D2C9DA",
            "M0,2 C30,-4 35,9 46,2 C49,-2 40,0 44,3 M46,2 Q54,-2 60,4 Q66,-2 74,2 C77,0 69,-2 74,2 C85,9 90,-4 120,2", Serif, FontWeight.Bold),
        ThemeStyle.Synthwave => new(new(6), "#FF78CC",
            "M0,0 H120 M0,2 H120 M0,4 H120 M20,0 L8,4 M40,0 L34,4 M60,0 V4 M80,0 L86,4 M100,0 L112,4"),
        ThemeStyle.Goblincore => new(new(9,4,7,2), "#CB9667",
            "M0,2 Q11,-2 19,3 T39,2 Q43,-2 49,3 Q55,6 60,1 Q65,-1 68,3 T85,2 Q96,-2 99,3 T120,2", Serif),
        _ => throw new ArgumentOutOfRangeException(nameof(style))
    };

    internal static void AddTo(ResourceDictionary resources, ThemeStyle style)
    {
        var preset = style == ThemeStyle.Plain ? null : Design(style);
        resources["ThemeTabRadius"] = preset?.Radius ?? new CornerRadius(4);
        resources["ThemePanelRadius"] = preset?.Radius ?? new CornerRadius(6);
        resources["ThemeHeadingWeight"] = preset?.Weight ?? FontWeight.SemiBold;
        resources["ThemeDecorationVisible"] = preset != null;
        resources["ThemeFrame"] = resources["BorderSubtle"];
        if (preset == null) return;

        resources["ThemeHeadingFont"] = HeadingFont(preset.Font, preset.Weight);
        resources["ControlCornerRadius"] = preset.Radius;
        resources["OverlayCornerRadius"] = preset.Radius;
        resources["ThemeMotif"] = Geometry.Parse(preset.Rule);
        var trim = new SolidColorBrush(Color.Parse(preset.Trim));
        resources["ThemeFrame"] = style switch
        {
            ThemeStyle.Imperial => Brushes.White,
            ThemeStyle.Hoth or ThemeStyle.Rebel => new SolidColorBrush(Color.Parse("#577C99")),
            ThemeStyle.Cyberpunk or ThemeStyle.Mandalorian => resources["Accent"],
            _ => trim
        };
        resources["ThemeTrim"] = style == ThemeStyle.Synthwave
            ? new LinearGradientBrush
            {
                StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = new()
                {
                    new(Color.Parse("#55F3FF"), 0), new(Color.Parse("#FF78CC"), 0.45),
                    new(Color.Parse("#FFAF57"), 0.65), new(Color.Parse("#FF78CC"), 1)
                }
            }
            : trim;
    }

    internal static FontFamily HeadingFont(string family, FontWeight weight)
    {
        var font = new FontFamily(family);
        var typeface = new Typeface(font, weight: weight);
        return FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs) && glyphs.FamilyName == font.Name
            ? font : FontManager.Current.DefaultFontFamily;
    }
}
