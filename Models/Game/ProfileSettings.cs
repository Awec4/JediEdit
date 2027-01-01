using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Services;

namespace JediEdit.Models.Game;

/// <summary>Persisted profile settings (JSON in %AppData%/JediEdit/profiles.json).</summary>
public sealed class ProfileSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public GameKind Kind { get; set; } = GameKind.JA;
    public string? LastExportFolder { get; set; }
    public string? GameDirectory { get; set; }
    public bool SuggestGameAssets { get; set; }
    public List<string> AssetSourceDirectories { get; set; } = [];
    public string AssetExclusions { get; set; } = "";
    public List<string> AssetModules { get; set; } = [];
    public List<string> Pk3Paths { get; set; } = new();
    public List<string> LoosePaths { get; set; } = new();
    public Dictionary<string, GridColumnLayout> ColumnLayouts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal Dictionary<string, GridColumnLayout> CopyLayouts()
    {
        var layouts = new Dictionary<string, GridColumnLayout>(StringComparer.OrdinalIgnoreCase);
        foreach (var (tab, layout) in ColumnLayouts ?? [])
        {
            if (!string.IsNullOrWhiteSpace(tab) && layout != null) layouts[tab] = layout.Resolve([]);
        }
        return layouts;
    }

    internal void Normalize()
    {
        NormalizePaths();
        ColumnLayouts = CopyLayouts();
    }

    internal static StringComparer PathComparer { get; } = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static IEnumerable<string> UniquePaths(IEnumerable<string> paths) =>
        paths.Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => Path.GetFullPath(path)).Distinct(PathComparer);

    internal void NormalizePaths()
    {
        Pk3Paths = UniquePaths(Pk3Paths ?? []).ToList();
        LoosePaths = UniquePaths(LoosePaths ?? []).ToList();
        AssetSourceDirectories = UniquePaths(AssetSourceDirectories ?? []).ToList();
        AssetModules = UniquePaths(AssetModules ?? []).ToList();
    }

    /// <summary>UTC time this profile was last activated, used to restore the
    /// last-used profile even when settings.json lost LastProfileId.</summary>
    public DateTime? LastUsedUtc { get; set; }
}

public static class ProfileStore
{
    public static string StoreDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JediEdit");

    private static string StorePath => Path.Combine(StoreDirectory, "profiles.json");

    // Headless checks must never trigger JsonStore's recovery backup.
    internal static List<ProfileSettings> ReadOnlyProfiles(string? path = null)
    {
        var profiles = System.Text.Json.JsonSerializer.Deserialize<List<ProfileSettings>>(
            File.ReadAllText(path ?? StorePath)) ?? throw new InvalidDataException("Empty profile store.");
        foreach (var profile in profiles) profile.Normalize();
        return profiles;
    }

    /// <summary>Loads the profile list. <paramref name="problem"/> is set when the store
    /// exists but could not be read.</summary>
    public static List<ProfileSettings> Load(out string? problem) =>
        JsonStore.Load<List<ProfileSettings>>(StorePath, out problem, profiles =>
        {
            foreach (var profile in profiles) profile.Normalize();
        }) ?? [];

    /// <summary>Persists the profile list. Returns false (instead of throwing) when
    /// the store cannot be written; callers surface the failure to the user.</summary>
    public static bool Save(IReadOnlyList<ProfileSettings> profiles)
    {
        try
        {
            foreach (var profile in profiles) profile.Normalize();
            return JsonStore.Save(StorePath, profiles);
        }
        catch (Exception)
        {
            return false;
        }
    }
}

/// <summary>
/// Detects the game kind from pk3 names (zz_mb2_*.pk3 → MB2, assets*.pk3 → JA,
/// *swgl* → SWGL) with directory-name fallback; the user can always override.
/// </summary>
public static class GameKindDetector
{
    public static GameKind Detect(string? gameDirectory)
    {
        if (gameDirectory != null && Directory.Exists(gameDirectory))
        {
            var pk3Names = SafePk3Names(gameDirectory)
                .Concat(SafePk3NamesOfSubdirectories(gameDirectory))
                .ToList();

            var kind = FromPk3Names(pk3Names);
            if (kind != null)
            {
                return kind.Value;
            }
        }

        if (gameDirectory != null)
        {
            var kind = FromDirectoryName(Path.GetFileName(gameDirectory.TrimEnd('\\', '/')));
            if (kind != null)
            {
                return kind.Value;
            }
        }

        return GameKind.JA;
    }

    private static GameKind? FromPk3Names(IReadOnlyList<string> names)
    {
        bool Any(Func<string, bool> predicate) => names.Any(predicate);

        if (Any(n => Contains(n, "swgl")))
        {
            return GameKind.SWGL;
        }

        if (Any(n => Contains(n, "mb2") || Contains(n, "mbii") || Contains(n, "moviebattles")))
        {
            return GameKind.MB2;
        }

        if (Any(n => n.StartsWith("assets", StringComparison.OrdinalIgnoreCase)))
        {
            return GameKind.JA;
        }

        return null;
    }

    private static GameKind? FromDirectoryName(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        string lower = name.ToLowerInvariant();
        if (lower.Contains("swgl"))
        {
            return GameKind.SWGL;
        }

        if (lower.Contains("mb2") || lower.Contains("mbii") || lower.Contains("moviebattles"))
        {
            return GameKind.MB2;
        }

        if (lower == "base")
        {
            return GameKind.JA;
        }

        return null;
    }

    private static bool Contains(string value, string needle) =>
        value.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> SafePk3Names(string directory) =>
        SafeFiles(directory, "*.pk3").Select(Path.GetFileName).OfType<string>();

    private static IEnumerable<string> SafePk3NamesOfSubdirectories(string directory)
    {
        try
        {
            return Directory.GetDirectories(directory)
                .SelectMany(sub => SafePk3Names(sub))
                .ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static IEnumerable<string> SafeFiles(string directory, string pattern)
    {
        try
        {
            return Directory.EnumerateFiles(directory, pattern);
        }
        catch (Exception)
        {
            return [];
        }
    }
}
