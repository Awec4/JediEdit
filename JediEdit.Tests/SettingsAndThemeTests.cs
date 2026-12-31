using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Avalonia.Media;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.ViewModels;
using ReactiveUI.Primitives;
using Xunit;

namespace JediEdit.Tests;

/// <summary>
/// M5/M6: app settings store round-trip and defaults, theme palette token
/// completeness, profile-dialog kind detection rules, and settings-dialog
/// view model behavior.
/// </summary>
public class SettingsAndThemeTests : TempFolderTests
{
    private static readonly string[] PaletteFiles =
    {
        "light", "dark", "high-contrast-dark", "high-contrast-light", "paper",
        "graphite", "midnight", "starwars", "datapad", "dwarf",
        "elf", "wizard", "jedi", "sith", "imperial",
        "rebel", "retro-terminal", "art-deco", "mandalorian", "holocron",
        "tatooine", "hoth", "cyberpunk", "vampire", "synthwave",
        "goblincore"
    };

    private static readonly string[] RequiredTokens =
    {
        "BgWindow", "BgPanel", "BgSurface", "BgField",
        "FgPrimary", "FgSecondary", "Accent", "AccentForeground",
        "Danger", "Warning", "EditedTint", "BorderSubtle", "ThemePaletteMarker"
    };

    // ---- Settings store -------------------------------------------------------

    [Fact]
    public void FileLimitsAreDetachedAndPersistAcrossSettingsDialogs()
    {
        var settings = new AppSettings();
        var vm = new SettingsDialogViewModel(settings, [], null)
        {
            TextLimitMiB = 32, MapLimitMiB = 128, ArchiveLimitMiB = 4096
        };
        Assert.Equal(FileSizeLimits.Default, settings.FileLimits);
        var json = System.Text.Json.JsonSerializer.Serialize(vm.BuildSettings());
        var saved = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
        var next = new SettingsDialogViewModel(saved, [], null);
        Assert.Equal((32, 128, 4096), (next.TextLimitMiB, next.MapLimitMiB, next.ArchiveLimitMiB));
        Assert.Equal(4096L * 1024 * 1024, saved.FileLimits.ArchiveBytes);
        Assert.Equal(FileSizeLimits.Default, new FileSizeLimits { TextMiB = -1, MapMiB = 257, ArchiveMiB = 0 });
    }

    [Fact]
    public void SettingsStore_RoundTrips()
    {
        var settings = new AppSettings
        {
            Theme = "sith",
            ReduceDecoration = true,
            DefaultRootFolder = @"C:\games\jka",
            DefaultGameKind = "MB2",
            AutoLoadLastProfile = false,
            EditorFontSize = 15,
              LastProfileId = Guid.NewGuid()
        };

        // Round-trip through serialization directly (file paths use %AppData%).
        string tempFile = Path.Combine(Path.GetTempPath(), $"jediedit-settings-{Guid.NewGuid():N}.json");
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(settings);
            File.WriteAllText(tempFile, json);
            var loaded = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(tempFile));

            Assert.NotNull(loaded);
            Assert.Equal("sith", loaded!.Theme);
            Assert.True(loaded.ReduceDecoration);
            Assert.Equal(@"C:\games\jka", loaded.DefaultRootFolder);
            Assert.Equal(GameKind.MB2, loaded.ParsedDefaultGameKind);
            Assert.False(loaded.AutoLoadLastProfile);
            Assert.Equal(15, loaded.EditorFontSize);
            Assert.Equal(settings.LastProfileId, loaded.LastProfileId);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void SettingsStore_CorruptFile_FallsBackToDefaults()
    {
        // Corrupt settings text must fall back to defaults instead of throwing.
        var settings = SettingsStore.LoadFromText("{ not json !!!");
        Assert.Equal("dark", settings.Theme);
        Assert.Equal("dark", SettingsStore.LoadFromText(null).Theme); // null → defaults

        // A valid round-trip keeps every field.
        var valid = SettingsStore.LoadFromText(
            System.Text.Json.JsonSerializer.Serialize(new AppSettings { Theme = "elf", EditorFontSize = 17 }));
        Assert.Equal("elf", valid.Theme);
        Assert.Equal(17, valid.EditorFontSize);
    }

    [Fact]
    public void ThemeManager_UnknownTheme_FallsBackToDefault()
    {
        Assert.Equal("dark", ThemeManager.Resolve("does-not-exist").Id);
        Assert.Equal("dark", ThemeManager.Resolve(null).Id);
    }

    // ---- Theme palettes -------------------------------------------------------

    [Fact]
    public void FormStateText_MeetsContrastTargetInEveryPalette()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (string id in PaletteFiles)
        {
            var palette = XDocument.Load(Path.Combine(TestPaths.RepoRoot, "Themes", "Themes", id + ".axaml"));
            var colors = palette.Root!.Elements().Where(e => e.Attribute("Color") != null)
                .ToDictionary(e => e.Attribute(x + "Key")!.Value, e => Color.Parse(e.Attribute("Color")!.Value));
            foreach (string background in new[] { "BgPanel", "BgSurface", "BgWindow" })
            foreach (string foreground in new[] { "FgPrimary", "Danger" })
            {
                double ratio = ThemeControlColors.Contrast(colors[foreground], colors[background]);
                Assert.True(ratio >= 4.5, $"{id}: {foreground} on {background} measures {ratio:F2}");
            }
        }
    }

    [Fact]
    public void AllThemePalettes_DefineEveryToken()
    {
        string themesDir = Path.Combine(TestPaths.RepoRoot, "Themes", "Themes");
        foreach (string id in PaletteFiles)
        {
            string path = Path.Combine(themesDir, id + ".axaml");
            Assert.True(File.Exists(path), $"missing palette file {id}.axaml");
            string text = File.ReadAllText(path);
            foreach (string token in RequiredTokens)
            {
                Assert.True(text.Contains($"x:Key=\"{token}\"", StringComparison.Ordinal),
                    $"palette {id}.axaml is missing token {token}");
            }
        }
    }

    [Fact]
    public void DiagnosticsPane_SeverityStylesAreScopedToSeverityLabels()
    {
        string xaml = File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "Views", "DiagnosticsPane.axaml"));

        Assert.DoesNotContain("TextBlock:not(.errorSeverity)", xaml);
        Assert.Contains("TextBlock.severityLabel.errorSeverity", xaml);
        Assert.Contains("TextBlock.severityLabel.warningSeverity", xaml);
        Assert.Contains("Classes.warningSeverity", xaml);
    }

    [Fact]
    public void ThemeManager_ListsAllRequestedThemes()
    {
        var themes = ThemeManager.All;
        Assert.Equal(themes.Count, themes.DistinctBy(t => t.Id, StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(PaletteFiles, themes.Select(t => t.Id));
        Assert.All(themes.Take(7), t => Assert.Equal(ThemeCategory.Standard, t.Category));
        Assert.All(themes.Skip(7), t => Assert.Equal(ThemeCategory.Fun, t.Category));
        Assert.Equal(19, themes.Skip(7).Select(t => t.Style).Distinct().Count());
        foreach (var theme in themes)
        {
            Assert.Equal(theme.Category == ThemeCategory.Standard, theme.Style == ThemeStyle.Plain);
            Assert.Equal(theme.Id.Replace("-", "").ToUpperInvariant(), theme.DisplayName.Replace(" ", "").ToUpperInvariant());
            Assert.Equal(theme.Category + " · " + theme.DisplayName, theme.PickerLabel);
            bool light = theme.Id is "light" or "high-contrast-light" or "paper" or "elf" or "wizard"
                or "jedi" or "rebel" or "tatooine" or "hoth";
            Assert.Equal(light ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark, theme.Variant);
        }
        Assert.Equal(themes.Select(t => t.Id).Order(),
            Directory.GetFiles(Path.Combine(TestPaths.RepoRoot, "Themes", "Themes"), "*.axaml")
                .Select(Path.GetFileNameWithoutExtension).Order());
    }

    // ---- Profile dialog detection rules ---------------------------------------

    [Fact]
    public void ProfileDialog_DirectoryChange_DoesNotClobberUserKind()
    {
        var vm = new ProfileDialogViewModel(null);
        vm.Kind = GameKind.SWGL; // user explicitly picks a kind

        vm.GameDirectory = @"C:\games\some-other-folder";

        Assert.Equal(GameKind.SWGL, vm.Kind);
    }

    [Fact]
    public void ProfileDialog_DirectoryChange_AutoDetectsUntilUserChooses()
    {
        var vm = new ProfileDialogViewModel(null);
        Assert.Equal(GameKind.JA, vm.Kind); // default for empty input

        vm.GameDirectory = @"C:\games\moviebattles"; // directory name contains mb → MB2
        Assert.Equal(GameKind.MB2, vm.Kind);
    }

    [Fact]
    public void ProfileDialog_DefaultsComeFromSettings()
    {
        string root = Path.Combine(Path.GetTempPath(), "games", "jka");
        var vm = new ProfileDialogViewModel(null, defaultRootFolder: root, defaultKind: GameKind.SWGL);
        Assert.Equal(root, vm.GameDirectory);
        Assert.Equal(GameKind.SWGL, vm.Kind);
        Assert.Equal("jka", vm.Name); // name prefilled from the folder
    }

    // ---- Settings dialog view model --------------------------------------------

    [Fact]
    public void SettingsDialogViewModel_BuildsSettingsAndProfileSelection()
    {
        var keep = new ProfileSettings { Name = "keep", Kind = GameKind.MB2 };
        var other = new ProfileSettings { Name = "other" };
        var vm = new SettingsDialogViewModel(
            new AppSettings { Theme = "light", EditorFontSize = 11, AutoLoadLastProfile = true },
            new[] { keep, other },
            activeProfile: keep);

        Assert.Equal("light", vm.ThemeId);
        Assert.Equal(2, vm.Profiles.Count);
        Assert.True(vm.Profiles[0].IsActive);

        vm.ThemeId = "sith";
        vm.EditorFontSize = 30; // clamps to the max
        vm.SelectedProfile = vm.Profiles[1];
        vm.MakeSelectedProfileActive();

        var built = vm.BuildSettings();
        Assert.Equal("sith", built.Theme);
        Assert.Equal(20, built.EditorFontSize);
        Assert.Same(other, vm.SelectedActiveProfile);
    }

    [Fact]
    public void SettingsDialogViewModel_PreviewsInstantlyAndRevertsOnCancel()
    {
        var previews = new List<(string Theme, double FontSize)>();
        var vm = new SettingsDialogViewModel(
            new AppSettings { Theme = "light", EditorFontSize = 11 },
            [],
            activeProfile: null,
            selectedEntry: null,
            applyPreview: (theme, size) => previews.Add((theme, size)));

        Assert.Empty(previews);

        vm.ThemeId = "sith";
        vm.EditorFontSize = 16;
        Assert.Equal(("sith", 16), previews[^1]);

        vm.RevertPreview();
        Assert.Equal("light", vm.ThemeId);
        Assert.Equal(11, vm.EditorFontSize);
        Assert.Equal(("light", 11), previews[^1]);
    }

    [Fact]
    public void SettingsDialogViewModel_ResetToDefault_SetsDarkAnd13()
    {
        var previews = new List<(string Theme, double FontSize)>();
        var vm = new SettingsDialogViewModel(
            new AppSettings { Theme = "sith", EditorFontSize = 18, ReduceDecoration = true },
            [],
            activeProfile: null,
            selectedEntry: null,
            applyPreview: (theme, size) => previews.Add((theme, size)));

        vm.ResetToDefaultCommand.Execute().Subscribe(_ => { });

        Assert.Equal("dark", vm.ThemeId);
        Assert.False(vm.ReduceDecoration);
        Assert.Equal(13, vm.EditorFontSize);
        Assert.Equal(("dark", 13), previews[^1]);
        vm.RevertPreview();
        Assert.True(vm.ReduceDecoration);
        Assert.Equal("sith", vm.ThemeId);
    }

    [Fact]
    public void SettingsDialogViewModel_AddAndRemoveProfiles()
    {
        var existing = new ProfileSettings { Name = "first" };
        var vm = new SettingsDialogViewModel(new AppSettings(), new[] { existing }, activeProfile: existing);

        var added = new ProfileSettings { Name = "second" };
        vm.AddProfile(added);
        Assert.False(vm.Profiles[1].IsActive, "new profile must not steal active state");

        vm.SelectedProfile = vm.Profiles[0];
        vm.RemoveSelectedProfile();
        Assert.Single(vm.Profiles);
        Assert.True(vm.Profiles[0].IsActive, "remaining profile becomes active when the active one is removed");
    }

    [Fact]
    public void ProfileDialog_BuildSettings_ClonesExistingWithoutMutating()
    {
        var existing = new ProfileSettings
        {
            Name = "old",
            GameDirectory = @"C:\old",
            Kind = GameKind.JA,
            Pk3Paths = ["a.pk3"],
            LoosePaths = ["loose.txt"]
        };
        var vm = new ProfileDialogViewModel(existing)
        {
            Name = " new ",
            GameDirectory = @" C:\new ",
            Kind = GameKind.MB2
        };

        var result = vm.BuildSettings();

        Assert.NotSame(existing, result);
        Assert.Equal(existing.Id, result.Id);
        Assert.Equal("new", result.Name);
        Assert.Equal(@"C:\new", result.GameDirectory);
        Assert.Equal(GameKind.MB2, result.Kind);
        Assert.Equal(new[] { "a.pk3" }, result.Pk3Paths);
        Assert.Equal(new[] { "loose.txt" }, result.LoosePaths);
        Assert.NotSame(existing.Pk3Paths, result.Pk3Paths);
        Assert.NotSame(existing.LoosePaths, result.LoosePaths);

        // The live profile must stay untouched until the dialog is confirmed.
        Assert.Equal("old", existing.Name);
        Assert.Equal(@"C:\old", existing.GameDirectory);
        Assert.Equal(GameKind.JA, existing.Kind);
    }

    [Fact]
    public void SettingsDialogViewModel_ReplaceSelectedProfile_OnlyUpdatesRowCopy()
    {
        var original = new ProfileSettings { Name = "original", GameDirectory = @"C:\old" };
        var vm = new SettingsDialogViewModel(new AppSettings(), new[] { original }, activeProfile: original);
        vm.SelectedProfile = vm.Profiles[0];

        var edited = new ProfileSettings
        {
            Id = original.Id,
            Name = "edited",
            GameDirectory = @"C:\new",
            Kind = GameKind.SWGL
        };
        vm.ReplaceSelectedProfile(edited);

        Assert.Equal("edited", vm.Profiles[0].Name);
        Assert.Equal(@"C:\new", vm.Profiles[0].GameDirectory);
        Assert.Equal(GameKind.SWGL, vm.Profiles[0].Kind);
        Assert.Same(edited, vm.SelectedActiveProfile);

        // The live object is only updated when the dialog result is built.
        Assert.Equal("original", original.Name);
        var finalProfiles = vm.BuildProfileList();
        Assert.Single(finalProfiles);
        Assert.Same(edited, finalProfiles[0]);
        Assert.Equal("edited", finalProfiles[0].Name);
    }

    [Fact]
    public void MainViewModel_FailedThemeRestoresAppearanceBeforeAnySettingsOrProfileChanges()
    {
        var original = new AppSettings { Theme = "system", ReduceDecoration = true };
        var updated = new AppSettings { Theme = "elf" };
        var profile = new ProfileSettings { Name = "new" };
        var attempts = new List<AppSettings>();
        var vm = TestApp.CreateViewModel(original, settingsSaver: _ => throw new InvalidOperationException(),
            profileSaver: _ => throw new InvalidOperationException(), applyAppearance: settings =>
            {
                attempts.Add(settings);
                return settings == updated ? "Palette unavailable" : null;
            });

        vm.ApplySettings(updated, profile, [profile]);

        Assert.Equal([updated, original], attempts);
        Assert.Same(original, vm.Settings);
        Assert.Empty(vm.Profiles);
        Assert.Null(vm.ActiveProfileSettings);
        Assert.Contains("Palette unavailable", vm.StatusText);
    }

    [Fact]
    public void MainViewModel_ApplySettings_PersistsAndSwitchesProfile()
    {
        var vm = TestApp.CreateViewModel(new AppSettings(), [], settingsSaver: _ => true);
        var profile = new ProfileSettings { Name = "applied" };
        vm.Profiles.Add(profile);

        var updated = new AppSettings { Theme = "sith", EditorFontSize = 16, LastProfileId = profile.Id };
        vm.ApplySettings(updated, profile);

        Assert.Same(updated, vm.Settings);
        Assert.Same(profile, vm.ActiveProfileSettings);
        Assert.Equal(profile.Id, vm.Settings.LastProfileId);
    }

    [Fact]
    public void MainViewModel_ApplySettings_SyncsAndPersistsProfileList()
    {
        var first = new ProfileSettings { Name = "first" };
        var editedFirst = new ProfileSettings { Id = first.Id, Name = "first-edited", Kind = GameKind.MB2 };
        var added = new ProfileSettings { Name = "added" };
        IReadOnlyList<ProfileSettings>? saved = null;

        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [first],
            profileSaver: profiles =>
            {
                saved = profiles.ToList();
                return true;
            },
            settingsSaver: _ => true);
        vm.ActivateProfile(first);

        var finalProfiles = new List<ProfileSettings> { editedFirst, added };
        vm.ApplySettings(
            new AppSettings { Theme = "light", LastProfileId = added.Id },
            added,
            finalProfiles);

        Assert.Equal(finalProfiles, vm.Profiles);
        Assert.Same(added, vm.ActiveProfileSettings);
        Assert.Equal(added.Id, vm.Settings.LastProfileId);
        Assert.NotNull(saved);
        Assert.Equal(finalProfiles, saved!);
    }

    [Fact]
    public void MainViewModel_ApplySettings_EditedActiveProfile_KeepsActiveAndUpdatesMetadata()
    {
        var original = new ProfileSettings { Name = "original" };
        IReadOnlyList<ProfileSettings>? saved = null;

        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [original],
            profileSaver: profiles =>
            {
                saved = profiles.ToList();
                return true;
            },
            settingsSaver: _ => true);
        vm.ActivateProfile(original);

        var edited = new ProfileSettings { Id = original.Id, Name = "renamed", Kind = GameKind.SWGL };
        vm.ApplySettings(new AppSettings(), edited, [edited]);

        Assert.Same(edited, vm.ActiveProfileSettings);
        Assert.Same(edited, vm.Profiles.Single());
        Assert.Equal("renamed", vm.ActiveProfileSettings!.Name);
        Assert.Equal(edited.Id, vm.Settings.LastProfileId);
        Assert.NotNull(saved);
        Assert.Same(edited, saved!.Single());
    }

    private const string SimpleMbch =
        "ClassInfo\r\n{\r\n\tname\t\t\"saved_profile_char\"\r\n\tmaxhealth\t\t100\r\n}\r\n";

    [Fact]
    public void ActivateProfile_LoadsSavedPk3AndLoosePaths()
    {
        string loosePath = Path.Combine(_dir, "loose_char.mbch");
        File.WriteAllText(loosePath, SimpleMbch);
        string pk3Path = Path.Combine(_dir, "chars.pk3");
        using (var archive = ZipFile.Open(pk3Path, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("ext_data/mb2/character/pk3_char.mbch");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(SimpleMbch);
        }

        var profile = new ProfileSettings
        {
            Name = "saved",
            Pk3Paths = [pk3Path],
            LoosePaths = [loosePath]
        };
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [profile],
            profileSaver: _ => true,
            settingsSaver: _ => true);

        vm.ActivateProfile(profile);

        Assert.Equal(2, vm.Rows.Count);
        Assert.Contains(vm.Rows, r => r.Entry.File.EntryPath.EndsWith("pk3_char.mbch", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(vm.Rows, r => r.Entry.File.EntryPath == "loose_char.mbch");
        Assert.Same(profile, vm.ActiveProfileSettings);
    }

    [Fact]
    public async Task InitializeAsync_RestoresLastProfileFilesOnce()
    {
        string loosePath = Path.Combine(_dir, "restored.mbch");
        File.WriteAllText(loosePath, SimpleMbch);
        var profile = new ProfileSettings { Name = "last", LoosePaths = [loosePath] };
        var settings = new AppSettings
        {
            AutoLoadLastProfile = true,
            LastProfileId = profile.Id
        };
        var vm = TestApp.CreateViewModel(settings,
            [profile],
            profileSaver: _ => true);

        Assert.Empty(vm.Rows); // shell is active until InitializeAsync runs
        await vm.InitializeAsync();

        Assert.Single(vm.Rows);
        Assert.Same(profile, vm.ActiveProfileSettings);

        await vm.InitializeAsync(); // idempotent: no duplicate load
        Assert.Single(vm.Rows);
    }

    [Fact]
    public async Task InitializeAsync_RestoresMostRecentlyUsedProfile_WhenLastProfileIdMissing()
    {
        string loosePath = Path.Combine(_dir, "recent.mbch");
        File.WriteAllText(loosePath, SimpleMbch);
        var older = new ProfileSettings
        {
            Name = "older",
            LastUsedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        };
        var recent = new ProfileSettings
        {
            Name = "recent",
            LoosePaths = [loosePath],
            LastUsedUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc)
        };
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = true, LastProfileId = null },
            [recent, older], // newer entry first: selection must use LastUsedUtc, not list order
            profileSaver: _ => true);

        Assert.Same(recent, vm.ActiveProfileSettings);
        Assert.Equal(recent.Id, vm.Settings.LastProfileId);

        await vm.InitializeAsync();

        Assert.Single(vm.Rows);
        Assert.Same(recent, vm.ActiveProfileSettings);
    }

    [Fact]
    public void Startup_FallsBackToLastStoredProfile_WhenPointerIsUnknownAndNoHistory()
    {
        var first = new ProfileSettings { Name = "first" };
        var second = new ProfileSettings { Name = "second" };
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = true, LastProfileId = Guid.NewGuid() },
            [first, second],
            profileSaver: _ => true);

        Assert.Same(second, vm.ActiveProfileSettings);
        Assert.Equal(second.Id, vm.Settings.LastProfileId);
    }

    [Fact]
    public void ActivateProfile_RecordsLastUsedAndPersistsSelection()
    {
        var profile = new ProfileSettings { Name = "used" };
        IReadOnlyList<ProfileSettings>? saved = null;
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [profile],
            profileSaver: profiles =>
            {
                saved = profiles.ToList();
                return true;
            },
            settingsSaver: _ => true);

        vm.ActivateProfile(profile);

        Assert.NotNull(profile.LastUsedUtc);
        Assert.Equal(profile.Id, vm.Settings.LastProfileId);
        Assert.NotNull(saved);
        Assert.Contains(saved!, p => p.Id == profile.Id && p.LastUsedUtc != null);
    }

    [Fact]
    public async Task ActivateProfileAsync_LoadsSavedPathsOffTheUiThread()
    {
        string loosePath = Path.Combine(_dir, "async_char.mbch");
        File.WriteAllText(loosePath, SimpleMbch);
        var profile = new ProfileSettings { Name = "async", LoosePaths = [loosePath] };
        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [profile],
            profileSaver: _ => true,
            settingsSaver: _ => true);

        await vm.ActivateProfileAsync(profile);

        Assert.Single(vm.Rows);
        Assert.Same(profile, vm.ActiveProfileSettings);
    }

    [Fact]
    public void MainViewModel_ApplySettings_RemovedActiveProfile_ClearsActiveAndPersists()
    {
        var original = new ProfileSettings { Name = "original" };
        IReadOnlyList<ProfileSettings>? saved = null;

        var vm = TestApp.CreateViewModel(new AppSettings { AutoLoadLastProfile = false },
            [original],
            profileSaver: profiles =>
            {
                saved = profiles.ToList();
                return true;
            },
            settingsSaver: _ => true);
        vm.ActivateProfile(original);

        vm.ApplySettings(new AppSettings(), null, Array.Empty<ProfileSettings>());

        Assert.Empty(vm.Profiles);
        Assert.Null(vm.ActiveProfileSettings);
        Assert.Null(vm.Settings.LastProfileId);
        Assert.NotNull(saved);
        Assert.Empty(saved!);
    }
}
