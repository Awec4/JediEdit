using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace JediEdit.ViewModels;

/// <summary>One row of the settings dialog's profile list.</summary>
public sealed class ProfileListItemViewModel : ViewModelBase
{
    public ProfileListItemViewModel(ProfileSettings settings, bool isActive)
    {
        Settings = settings;
        _name = settings.Name;
        _gameDirectory = settings.GameDirectory ?? string.Empty;
        _kind = settings.Kind;
        _isActive = isActive;
    }

    public ProfileSettings Settings { get; private set; }

    private string _name;
    public string Name
    {
        get => _name;
        set
        {
            this.RaiseAndSetIfChanged(ref _name, value);
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }

    private string _gameDirectory;
    public string GameDirectory
    {
        get => _gameDirectory;
        set
        {
            this.RaiseAndSetIfChanged(ref _gameDirectory, value);
            this.RaisePropertyChanged(nameof(GameDirectoryDisplay));
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }

    public string GameDirectoryDisplay =>
        string.IsNullOrWhiteSpace(GameDirectory) ? "No game folder" : GameDirectory;

    private GameKind _kind;
    public GameKind Kind
    {
        get => _kind;
        set
        {
            this.RaiseAndSetIfChanged(ref _kind, value);
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }

    private bool _isActive;
    public bool IsActive
    {
        get => _isActive;
        set
        {
            this.RaiseAndSetIfChanged(ref _isActive, value);
            this.RaisePropertyChanged(nameof(AccessibleName));
        }
    }

    public string AccessibleName =>
        $"{Name}, {Kind}{(IsActive ? ", active" : "")}, {GameDirectoryDisplay}";

    /// <summary>Reloads the row after the profile dialog edited the settings.</summary>
    public void ReloadFromSettings()
    {
        Name = Settings.Name;
        GameDirectory = Settings.GameDirectory ?? string.Empty;
        Kind = Settings.Kind;
        this.RaisePropertyChanged(string.Empty);
    }

    /// <summary>Replaces the row's settings with the detached copy returned by
    /// the profile dialog (the original ProfileSettings stays untouched until
    /// the settings dialog is confirmed).</summary>
    public void ReplaceSettings(ProfileSettings settings)
    {
        Settings = settings;
        ReloadFromSettings();
    }

    public void SyncToSettings()
    {
        Settings.Name = Name.Trim();
        Settings.Kind = Kind;
        Settings.GameDirectory = string.IsNullOrWhiteSpace(GameDirectory) ? null : GameDirectory.Trim();
    }
}

/// <summary>
/// Backing view model for the settings dialog (M5): theme, defaults, editor
/// options, profile management, and the power-heuristic editor (M11). Edits
/// in-memory state; persistence and application happen through
/// MainViewModel.ApplySettings after OK.
/// </summary>
public sealed partial class SettingsDialogViewModel : ViewModelBase
{
    private readonly Action<string, double> _applyPreview;
    private readonly string _originalThemeId;
    private readonly bool _originalReduceDecoration;
    private readonly double _originalFontSize;
    private readonly Dictionary<string, Dictionary<string, double>>? _gridColumnWidths;

    public SettingsDialogViewModel(
        AppSettings settings,
        IReadOnlyList<ProfileSettings> profiles,
        ProfileSettings? activeProfile,
        Models.Fa.FaDocument? selectedEntry = null,
        Action<string, double>? applyPreview = null, string? extension = null,
        Models.Fa.FaBlockToken? targetBlock = null, Models.Game.AssetIndex? assets = null, WeaponCatalog? weapons = null)
    {
        _applyPreview = applyPreview ?? ApplyPreviewToApplication;
        _originalThemeId = ThemeManager.SettingsId(settings.Theme);
        _originalFontSize = Math.Clamp(settings.EditorFontSize, MinFontSize, MaxFontSize);
        _themeId = _originalThemeId;
        _reduceDecoration = _originalReduceDecoration = settings.ReduceDecoration;
        _editorFontSize = _originalFontSize;
        DefaultRootFolder = settings.DefaultRootFolder ?? string.Empty;
        SelectedDefaultKind = settings.ParsedDefaultGameKind;
        AutoLoadLastProfile = settings.AutoLoadLastProfile;
        CinematicTool = settings.CinematicTool ?? "";
        SkeletalTool = settings.SkeletalTool ?? "";
        MapBuildTool = settings.MapBuildTool ?? "";
        MapBuildInputs = string.Join(Environment.NewLine, settings.MapBuildInputs ?? []);
        CompilerPath = settings.IcarusCompiler ?? "";
        CompilerArguments = string.Join(Environment.NewLine, settings.IcarusArguments ?? []);
        TextLimitMiB = settings.FileLimits.TextMiB;
        MapLimitMiB = settings.FileLimits.MapMiB;
        ArchiveLimitMiB = settings.FileLimits.ArchiveMiB;
        Profiles = new ObservableCollection<ProfileListItemViewModel>(
            profiles.Select(p => new ProfileListItemViewModel(p, ReferenceEquals(p, activeProfile))));
        _generators = settings.Generators;
        _entryThemes = settings.EntryThemes;
        _profilesByFormat = settings.PowerProfiles;
        _gridColumnWidths = settings.GridColumnWidths;
        Power = new(settings.Power, extension is null or ".mbch" ? selectedEntry : null);
        Siege = new(settings.ForFormat("scl"), extension == ".scl" ? selectedEntry : null);
        Npc = new(settings.ForFormat("npc"), extension == ".npc" ? selectedEntry : null, targetBlock, assets);
        Vehicle = new(settings.ForFormat("veh"), extension == ".veh" ? selectedEntry : null, targetBlock, assets);
        Weapon = new(settings.ForFormat("wpn"), extension == ".wpn" ? selectedEntry : null, targetBlock, assets, weapons);
        BalanceIndex = extension switch { ".scl" => 1, ".npc" => 2, ".veh" => 3, ".wpn" => 4, _ => 0 };
        ResetToDefaultCommand = ReactiveCommand.Create(ResetToDefault);
    }

    public const double MinFontSize = 9;
    public const double MaxFontSize = 20;
    public const double DefaultFontSize = 13;

    public ReactiveCommand<RxVoid, RxVoid> ResetToDefaultCommand { get; }

    public string? ThemeError { get; private set; }
    public bool HasThemeError => ThemeError != null;

    private bool _reduceDecoration;
    public bool ReduceDecoration
    {
        get => _reduceDecoration;
        set
        {
            if (_reduceDecoration == value) return;
            this.RaiseAndSetIfChanged(ref _reduceDecoration, value);
            RefreshGallery(true);
            ApplyPreview();
        }
    }

    private string _themeId = string.Empty;
    public string ThemeId
    {
        get => _themeId;
        set
        {
            if (_themeId == value)
            {
                return;
            }

            _themeId = value;
            RefreshGallery();
            this.RaisePropertyChanged();
            ApplyPreview();
        }
    }

    private string _defaultRootFolder = string.Empty;
    public string DefaultRootFolder
    {
        get => _defaultRootFolder;
        set => this.RaiseAndSetIfChanged(ref _defaultRootFolder, value);
    }

    public Array GameKinds { get; } = Enum.GetValues<GameKind>();

    private GameKind _selectedDefaultKind;
    public GameKind SelectedDefaultKind
    {
        get => _selectedDefaultKind;
        set => this.RaiseAndSetIfChanged(ref _selectedDefaultKind, value);
    }

    private bool _autoLoadLastProfile;
    public bool AutoLoadLastProfile
    {
        get => _autoLoadLastProfile;
        set => this.RaiseAndSetIfChanged(ref _autoLoadLastProfile, value);
    }

    private double _editorFontSize;
    public double EditorFontSize
    {
        get => _editorFontSize;
        set
        {
            var clamped = Math.Clamp(value, MinFontSize, MaxFontSize);
            if (_editorFontSize == clamped)
            {
                return;
            }

            _editorFontSize = clamped;
            this.RaisePropertyChanged();
            ApplyPreview();
        }
    }

    private void ApplyPreviewToApplication(string themeId, double fontSize)
    {
        if (Application.Current == null)
        {
            return;
        }

        ThemeError = ThemeManager.Apply(Application.Current, themeId, ReduceDecoration);
        this.RaisePropertyChanged(nameof(ThemeError));
        this.RaisePropertyChanged(nameof(HasThemeError));
        Application.Current.Resources["EditorFontSize"] = fontSize;
    }

    private void ApplyPreview() =>
        _applyPreview(ThemeManager.SettingsId(ThemeId), EditorFontSize);

    /// <summary>Restores the theme and font size that were active when the dialog opened.</summary>
    public void RevertPreview()
    {
        if (_originalThemeId.StartsWith("custom/")) Library.Reload();
        _themeId = _originalThemeId;
        _reduceDecoration = _originalReduceDecoration;
        this.RaisePropertyChanged(nameof(ReduceDecoration));
        _editorFontSize = _originalFontSize;
        RefreshGallery(true);
        this.RaisePropertyChanged(nameof(ThemeId));
        this.RaisePropertyChanged(nameof(EditorFontSize));
        _applyPreview(_originalThemeId, _originalFontSize);
    }

    private void ResetToDefault()
    {
        ThemeId = ThemeManager.DefaultThemeId;
        ReduceDecoration = false;
        EditorFontSize = DefaultFontSize;
    }

    public ObservableCollection<ProfileListItemViewModel> Profiles { get; }

    private readonly SavedGenerator[] _generators;
    private readonly EntryTheme[] _entryThemes;
    private readonly Dictionary<string, PowerProfile> _profilesByFormat;

    /// <summary>MBCH component editor with a live preview for the selected class.</summary>
    public PowerSettingsViewModel Power { get; }
    public PowerSettingsViewModel Siege { get; }
    public PowerSettingsViewModel Npc { get; }
    public PowerSettingsViewModel Vehicle { get; }
    public PowerSettingsViewModel Weapon { get; }
    public PowerSettingsViewModel Balance => BalanceIndex switch { 1 => Siege, 2 => Npc, 3 => Vehicle, 4 => Weapon, _ => Power };
    public int BalanceIndex
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(Balance));
        }
    }

    private ProfileListItemViewModel? _selectedProfile;
    public ProfileListItemViewModel? SelectedProfile
    {
        get => _selectedProfile;
        set => this.RaiseAndSetIfChanged(ref _selectedProfile, value);
    }

    public string ActiveProfileName =>
        Profiles.FirstOrDefault(p => p.IsActive)?.Name ?? "(none)";

    /// <summary>Replaces the settings' default root folder after a directory pick.</summary>
    public void PickDefaultRootFolder(string folder)
    {
        DefaultRootFolder = folder;
    }

    public void AddProfile(ProfileSettings settings)
    {
        var item = new ProfileListItemViewModel(settings, Profiles.All(p => !p.IsActive));
        Profiles.Add(item);
        SelectedProfile = item;
    }

    public void RemoveSelectedProfile()
    {
        if (SelectedProfile == null)
        {
            return;
        }

        bool wasActive = SelectedProfile.IsActive;
        Profiles.Remove(SelectedProfile);
        SelectedProfile = null;
        if (wasActive && Profiles.Count > 0)
        {
            Profiles[0].IsActive = true;
        }
    }

    public void MakeSelectedProfileActive()
    {
        if (SelectedProfile == null)
        {
            return;
        }

        foreach (var item in Profiles)
        {
            item.IsActive = ReferenceEquals(item, SelectedProfile);
        }

        this.RaisePropertyChanged(nameof(ActiveProfileName));
    }

    /// <summary>Applies the profile dialog's detached result to the selected row.</summary>
    public void ReplaceSelectedProfile(ProfileSettings settings)
    {
        SelectedProfile?.ReplaceSettings(settings);
        this.RaisePropertyChanged(nameof(ActiveProfileName));
        this.RaisePropertyChanged(nameof(SelectedActiveProfile));
    }

    /// <summary>Copies list-row edits back into the ProfileSettings objects.</summary>
    public void SyncProfileListToSettings()
    {
        foreach (var item in Profiles)
        {
            item.SyncToSettings();
        }
    }

    /// <summary>Returns the final profile list after copying row edits into
    /// each ProfileSettings object.</summary>
    public IReadOnlyList<ProfileSettings> BuildProfileList()
    {
        SyncProfileListToSettings();
        return Profiles.Select(p => p.Settings).ToList();
    }

    public ProfileSettings? SelectedActiveProfile =>
        Profiles.FirstOrDefault(p => p.IsActive)?.Settings;

    public string CinematicTool { get; set; }
    public string SkeletalTool { get; set; }
    public string MapBuildTool { get; set; }
    public string MapBuildInputs { get; set; }
    public string CompilerPath { get; set; }
    public string CompilerArguments { get; set; }
    public int TextLimitMiB { get; set; }
    public int MapLimitMiB { get; set; }
    public int ArchiveLimitMiB { get; set; }

    public AppSettings BuildSettings() => new()
    {
        CinematicTool = CinematicTool.Trim(),
        SkeletalTool = SkeletalTool.Trim(),
        MapBuildTool = MapBuildTool.Trim(),
        MapBuildInputs = MapBuildInputs.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        IcarusCompiler = CompilerPath.Trim(),
        IcarusArguments = CompilerArguments.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries),
        FileLimits = new FileSizeLimits
        {
            TextMiB = TextLimitMiB,
            MapMiB = MapLimitMiB,
            ArchiveMiB = ArchiveLimitMiB
        },
        Theme = ThemeManager.SettingsId(ThemeId),
        ReduceDecoration = ReduceDecoration,
        DefaultRootFolder = string.IsNullOrWhiteSpace(DefaultRootFolder) ? null : DefaultRootFolder.Trim(),
        DefaultGameKind = SelectedDefaultKind.ToString(),
        AutoLoadLastProfile = AutoLoadLastProfile,
        EditorFontSize = EditorFontSize,
        LastProfileId = SelectedActiveProfile?.Id,
        Generators = _generators,
        EntryThemes = _entryThemes,
        PowerProfiles = new(_profilesByFormat)
        {
            ["scl"] = Siege.BuildProfile(),
            ["npc"] = Npc.BuildProfile(),
            ["veh"] = Vehicle.BuildProfile(),
            ["wpn"] = Weapon.BuildProfile()
        },
        Power = Power.BuildProfile(),
        // The dialog does not edit grid widths; carry them over unchanged.
        GridColumnWidths = _gridColumnWidths ?? new Dictionary<string, Dictionary<string, double>>(),
    };
}
