using System;
using System.IO;
using System.Text.Json;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>
/// App-level settings (M5): theme, defaults for new profiles, editor options.
/// Persisted as JSON in %AppData%/JediEdit/settings.json; a missing or corrupt
/// file falls back to defaults.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Id of the active theme (ThemeManager.Ids).</summary>
    public string Theme { get; set; } = ThemeManager.DefaultThemeId;

    /// <summary>Folder prefilled as GameDirectory for new profiles.</summary>
    public string? DefaultRootFolder { get; set; }

    /// <summary>Default game kind (string to keep settings file stable across enum edits).</summary>
    public string DefaultGameKind { get; set; } = nameof(GameKind.JA);

    /// <summary>Re-activate the last used profile on startup.</summary>
    public bool AutoLoadLastProfile { get; set; } = true;

    public Guid? LastProfileId { get; set; }

    public double EditorFontSize { get; set; } = 13;

    /// <summary>
    /// Power-heuristic weights (M11). The initializer default reproduces the
    /// pre-M11 hard-coded scores; a missing node in settings.json keeps it,
    /// and MainViewModel normalizes corrupt values back to defaults.
    /// </summary>
    public PowerProfile Power { get; set; } = new PowerProfile();

    public GameKind ParsedDefaultGameKind =>
        Enum.TryParse<GameKind>(DefaultGameKind, out var kind) ? kind : GameKind.JA;
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string StoreDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JediEdit");

    private static string StorePath => Path.Combine(StoreDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(StorePath))
            {
                return new AppSettings();
            }

            return LoadFromText(File.ReadAllText(StorePath));
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    /// <summary>Deserializes settings text, falling back to defaults on corrupt input.</summary>
    public static AppSettings LoadFromText(string? json)
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(json ?? string.Empty) ?? new AppSettings();
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    /// <summary>Persists the settings. Returns false (instead of throwing) when the
    /// store cannot be written; callers surface the failure to the user.</summary>
    public static bool Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(StoreDirectory);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(settings, JsonOptions));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
