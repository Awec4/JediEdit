using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace JediEdit.Services;

internal interface ISystemAppearance
{
    PlatformThemeVariant? Variant { get; }
    event EventHandler<PlatformColorValues>? Changed;
}

internal sealed class PlatformAppearance(Application app) : ISystemAppearance
{
    public PlatformThemeVariant? Variant => app.PlatformSettings?.GetColorValues().ThemeVariant;

    public event EventHandler<PlatformColorValues>? Changed
    {
        add { if (app.PlatformSettings is { } settings) settings.ColorValuesChanged += value; }
        remove { if (app.PlatformSettings is { } settings) settings.ColorValuesChanged -= value; }
    }
}

internal sealed class ThemeSession(Application app, ISystemAppearance appearance,
    Func<string, ResourceDictionary> load)
{
    internal (ThemeInfo Choice, bool ReduceDecoration) Selection { get; private set; } =
        (ThemeManager.Resolve(ThemeManager.DefaultThemeId), false);

    internal ThemeLibrary Library { get; set; } = new(System.IO.Path.Combine(SettingsStore.StoreDirectory, "themes"));

    private bool Following => Selection.Choice.Id == ThemeManager.SystemThemeId;

    internal string? ApplyStartup(AppSettings settings)
    {
        Library.Reload();
        string id = ThemeManager.SettingsId(settings.Theme);
        var error = Apply(id, settings.ReduceDecoration);
        if (error != null || !id.StartsWith("custom/", StringComparison.Ordinal) || Library.Find(id) != null)
            return error;

        string file = id[7..] + ".json";
        return $"Using Dark. Restore {file} and reload in Settings. {Library.ProblemFor(file)}";
    }

    internal string? Apply(string? id, bool reduceDecoration = false)
    {
        bool wasFollowing = Following;
        Selection = (Library.Find(ThemeManager.SettingsId(id))?.Info ?? ThemeManager.Resolve(id), reduceDecoration);
        if (wasFollowing != Following)
        {
            if (Following) appearance.Changed += OnAppearanceChanged;
            else appearance.Changed -= OnAppearanceChanged;
        }

        return ApplySelection();
    }

    private string? ApplySelection()
    {
        var (choice, reduceDecoration) = Selection;
        var theme = Following
            ? ThemeManager.Resolve(appearance.Variant == PlatformThemeVariant.Light ? "light" : "dark")
            : choice;
        var dictionaries = app.Resources.MergedDictionaries;
        int index = -1;
        for (int i = 0; i < dictionaries.Count; i++)
            if (dictionaries[i] is ResourceDictionary dict && dict.ContainsKey(ThemeManager.PaletteMarkerKey))
                index = i;

        ResourceDictionary candidate;
        string? error = null;
        try
        {
            if (Library.Find(theme.Id) is { } custom)
                candidate = custom.Build(reduceDecoration);
            else
            {
                candidate = load(theme.Id);
                ThemePalette.Prepare(candidate);
                ThemeStyling.AddTo(candidate, reduceDecoration ? ThemeStyle.Plain : theme.Style);
            }
        }
        catch (Exception e)
        {
            error = $"Could not apply {theme.DisplayName}. {e.Message}";
            if (index >= 0) return error;

            // The startup fallback is independent of a failed custom or missing palette.
            theme = ThemeManager.Resolve(ThemeManager.DefaultThemeId);
            candidate = ThemePalette.EmergencyDark();
            ThemeStyling.AddTo(candidate, ThemeStyle.Plain);
        }

        if (index < 0) dictionaries.Add(candidate);
        else dictionaries[index] = candidate;
        app.RequestedThemeVariant = theme.Variant;
        return error;
    }

    private void OnAppearanceChanged(object? sender, PlatformColorValues values)
    {
        void Refresh()
        {
            if (Following) ApplySelection();
        }

        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh);
    }
}
