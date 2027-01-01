using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public string[] MapBuildInputs { get; set; } = [];
    public string CinematicTool { get; set; } = "";
    public string SkeletalTool { get; set; } = "";
    public string MapBuildTool { get; set; } = "";
    public string IcarusCompiler { get; set; } = "";
    /// <summary>Blank or missing arguments restore the default. The compiler needs the input path.</summary>
    public string[] IcarusArguments
    {
        get;
        set => field = value?.Any(a => !string.IsNullOrWhiteSpace(a)) == true ? value : ["{input}"];
    } = ["{input}"];
    /// <summary>Built-in or custom theme ID or the system appearance preference.</summary>
    public string Theme { get; set; } = ThemeManager.DefaultThemeId;
    internal bool SkippedInvalidEntries { get; private set; }

    public SavedGenerator[] Generators
    {
        get;
        set
        {
            field = Array.FindAll(value ?? [], g => g?.Preset?.HasValidStructure() == true);
            SkippedInvalidEntries |= field.Length != (value?.Length ?? 0);
        }
    } = [];
    public EntryTheme[] EntryThemes
    {
        get;
        set
        {
            field = Array.FindAll(value ?? [], t => t != null && t.Validate() == null);
            SkippedInvalidEntries |= field.Length != (value?.Length ?? 0);
        }
    } = EntryTheme.Examples;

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
    public Dictionary<string, PowerProfile> PowerProfiles
    {
        get;
        set => field = CreateProfiles(value, _legacyPower, out _hasMbch);
    } = CreateProfiles(null, null, out _);

    private bool _hasMbch;
    private PowerProfile? _legacyPower;

    private static Dictionary<string, PowerProfile> CreateProfiles(Dictionary<string, PowerProfile>? stored,
        PowerProfile? legacy, out bool hasMbch)
    {
        var profiles = new Dictionary<string, PowerProfile>(StringComparer.OrdinalIgnoreCase);
        if (stored != null)
            foreach (var (key, profile) in stored)
            {
                if (profile == null) continue;
                string format = key.TrimStart('.').ToLowerInvariant();
                profile.Format = format;
                profiles[format] = profile;
            }
        hasMbch = profiles.ContainsKey("mbch");
        if (!hasMbch && legacy != null) profiles["mbch"] = legacy;
        foreach (string format in new[] { "mbch", "scl", "npc", "veh", "wpn" })
            if (!profiles.ContainsKey(format)) profiles.Add(format, PowerProfile.ForFormat(format));
        return profiles;
    }

    public PowerProfile ForFormat(string extension)
    {
        string format = extension.TrimStart('.').ToLowerInvariant();
        return format is "scl" or "npc" or "veh" or "wpn" ? PowerProfiles[format] : Power;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public PowerProfile Power
    {
        get => PowerProfiles["mbch"];
        set
        {
            _hasMbch = true;
            PowerProfiles["mbch"] = value ?? new();
            PowerProfiles["mbch"].Format = "mbch";
        }
    }

    [System.Text.Json.Serialization.JsonPropertyName("Power")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PowerProfile? LegacyPower
    {
        get => null;
        set
        {
            if (value == null || _hasMbch) return;
            value.Format = "mbch";
            PowerProfiles["mbch"] = _legacyPower = value;
        }
    }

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
    public static AppSettings Load(out string? problem) => LoadFile(StorePath, out problem);

    internal static AppSettings LoadFile(string path, out string? problem) =>
        JsonStore.Load<AppSettings>(path, out problem, warning: settings => settings.SkippedInvalidEntries
            ? "Some invalid generation presets or entry themes were skipped." : null) ?? new AppSettings();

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
