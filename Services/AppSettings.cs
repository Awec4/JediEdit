using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using JediEdit.Models.Game;

namespace JediEdit.Services;

public sealed record FileSizeLimits
{
    internal const int MiB = 1024 * 1024;
    internal const int DefaultTextMiB = 16;
    internal const int DefaultMapMiB = 64;
    internal const int DefaultArchiveMiB = 512;
    public static FileSizeLimits Default { get; } = new();

    public int TextMiB { get; init => field = value is >= 1 and <= 256 ? value : DefaultTextMiB; } = DefaultTextMiB;
    public int MapMiB { get; init => field = value is >= 1 and <= 256 ? value : DefaultMapMiB; } = DefaultMapMiB;
    public int ArchiveMiB { get; init => field = value is >= 1 and <= 4096 ? value : DefaultArchiveMiB; } = DefaultArchiveMiB;

    internal int TextBytes => TextMiB * MiB;
    internal long ArchiveBytes => (long)ArchiveMiB * MiB;
}

/// <summary>
/// App-level settings (M5): theme, defaults for new profiles, editor options.
/// Persisted as JSON in %AppData%/JediEdit/settings.json; a missing or corrupt
/// file falls back to defaults, and a corrupt one is kept as settings.json.bad.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Built-in or custom theme ID or the system appearance preference.</summary>
    public string Theme { get; set; } = ThemeManager.DefaultThemeId;
    public bool ReduceDecoration { get; set; }

    /// <summary>Folder prefilled as GameDirectory for new profiles.</summary>
    public string? DefaultRootFolder { get; set; }

    /// <summary>Default game kind (string to keep settings file stable across enum edits).</summary>
    public string DefaultGameKind { get; set; } = nameof(GameKind.JA);

    /// <summary>Re-activate the last used profile on startup.</summary>
    public bool AutoLoadLastProfile { get; set; } = true;

    public Guid? LastProfileId { get; set; }

    public double EditorFontSize { get; set; } = 13;

    public FileSizeLimits FileLimits { get; set => field = value ?? FileSizeLimits.Default; } = FileSizeLimits.Default;

    /// <summary>
    /// Power-heuristic weights (M11). The initializer default reproduces the
    /// pre-M11 hard-coded scores; a missing node in settings.json keeps it,
    /// and MainViewModel normalizes corrupt values back to defaults.
    /// </summary>
    public PowerProfile Power { get; set; } = new PowerProfile();

    /// <summary>Resized file-list column widths (EDIT-01), by file type tab id
    /// ("all" or an extension) and then by stable column id. A missing entry
    /// means the measured width is used. Keys are case-insensitive file type
    /// ids; MainViewModel normalizes the dictionary on load.</summary>
    public Dictionary<string, Dictionary<string, double>> GridColumnWidths { get; set; } = new();

    public GameKind ParsedDefaultGameKind =>
        Enum.TryParse<GameKind>(DefaultGameKind, out var kind) ? kind : GameKind.JA;
}

public static class SettingsStore
{
    public static string StoreDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JediEdit");

    private static string StorePath => Path.Combine(StoreDirectory, "settings.json");

    /// <summary>Loads the settings. <paramref name="problem"/> is set when the store
    /// exists but could not be read.</summary>
    public static AppSettings Load(out string? problem) =>
        JsonStore.Load<AppSettings>(StorePath, out problem) ?? new AppSettings();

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
    public static bool Save(AppSettings settings) => JsonStore.Save(StorePath, settings);
}
