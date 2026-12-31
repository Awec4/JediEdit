using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using JediEdit.Services;

namespace JediEdit.Tests;

public sealed partial class KeyboardAccessTests
{
    // THEME-36 sandbox. Keep experimental overrides out of the portable v1 schema.
    private static Border Prototype(ThemeFile file, bool reduced, int radius, int thickness,
        int glow, string preset, bool patterned, bool invertSelection)
    {
        var style = file.Styles.Contains(preset) ? preset : "plain";
        var resources = (file with { Style = style }).Build(reduced);
        bool plain = reduced || style == "plain";
        var button = new Button { Content = "Apply", Resources = resources };
        var panel = new Border { Child = button };
        if (plain) return panel;

        panel.CornerRadius = new CornerRadius(Math.Clamp(radius, 0, 10));
        panel.BorderThickness = new Thickness(Math.Clamp(thickness, 1, 2));
        panel.BorderBrush = (IBrush)resources["ThemeFrame"]!;
        panel.BoxShadow = new BoxShadows(new BoxShadow
        {
            Blur = Math.Clamp(glow, 0, 4), Color = ((ISolidColorBrush)resources["Accent"]!).Color
        });
        button.FontFamily = (FontFamily)resources["ThemeHeadingFont"]!;
        button.CornerRadius = (CornerRadius)resources["ThemeTabRadius"]!;
        button.Background = (IBrush)resources[invertSelection ? "FgPrimary" : "SelectionFill"]!;
        button.Foreground = (IBrush)resources[invertSelection ? "BgWindow" : "SelectedText"]!;
        if (patterned)
        {
            // Reserve a separate strip so decoration never replaces the action label.
            panel.Child = null;
            panel.Child = new StackPanel
            {
                Children =
                {
                    button,
                    new Avalonia.Controls.Shapes.Path
                    {
                        Data = (Geometry)resources["ThemeMotif"]!, Stroke = (IBrush)resources["ThemeTrim"]!,
                        Height = 6, IsHitTestVisible = false
                    }
                }
            };
        }
        return panel;
    }

    [Fact]
    public Task ThemePrototype_BoundsDecorationAndFallsBackWithoutChangingV1() => Run(() =>
    {
        var file = Ocean();
        var library = new ThemeLibrary(_dir);
        library.Save(file, false);
        var imported = ThemeLibrary.Read(Path.Combine(_dir, file.Id + ".json"));
        foreach (var source in new[] { imported, imported with { BaseTheme = "light", Colors = new(), Style = "elf" } })
        foreach (int value in new[] { int.MinValue, int.MaxValue })
        foreach (bool inverted in new[] { true, false })
        {
            var panel = Prototype(source, false, value, value, value, source.Style!, true, inverted);
            panel.Measure(new Size(200, 80));
            Assert.InRange(panel.DesiredSize.Height, 1, 80);
            Assert.Equal(new CornerRadius(value < 0 ? 0 : 10), panel.CornerRadius);
            Assert.Equal(new Thickness(value < 0 ? 1 : 2), panel.BorderThickness);
            Assert.Equal(value < 0 ? 0 : 4, panel.BoxShadow[0].Blur);
            var stack = Assert.IsType<StackPanel>(panel.Child);
            var button = Assert.IsType<Button>(stack.Children[0]);
            Assert.Equal("Apply", button.Content);
            var pattern = Assert.IsType<Avalonia.Controls.Shapes.Path>(stack.Children[1]);
            Assert.False(pattern.IsHitTestVisible);
            Assert.Equal(6, pattern.Height);
            Assert.True(ThemeControlColors.Contrast(((ISolidColorBrush)button.Foreground!).Color,
                ((ISolidColorBrush)button.Background!).Color) >= 4.5);
            Assert.False(button.Resources.ContainsKey("EditorFontFamily"));
        }
        foreach (var (style, reduced) in new[] { ("sith", true), ("missing", false), ("plain", false) })
        {
            var panel = Prototype(imported, reduced, 10, 2, 4, style, true, true);
            Assert.Equal(default, panel.CornerRadius);
            Assert.Equal(0, panel.BoxShadow.Count);
            Assert.Equal("Apply", Assert.IsType<Button>(panel.Child).Content);
        }
        Assert.Equal("sith", imported.Style);
        return Task.CompletedTask;
    });
}
