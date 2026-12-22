using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JediEdit.Models.Game;
using JediEdit.Services;
using ReactiveUI;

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
        set => this.RaiseAndSetIfChanged(ref _name, value);
    }

    private string _gameDirectory;
    public string GameDirectory
    {
        get => _gameDirectory;
        set
        {
            this.RaiseAndSetIfChanged(ref _gameDirectory, value);
            this.RaisePropertyChanged(nameof(GameDirectoryDisplay));
        }
    }

    public string GameDirectoryDisplay =>
        string.IsNullOrWhiteSpace(GameDirectory) ? "No game folder" : GameDirectory;

    private GameKind _kind;
    public GameKind Kind
    {
        get => _kind;
        set => this.RaiseAndSetIfChanged(ref _kind, value);
    }

    private bool _isActive;
    public bool IsActive
    {
        get => _isActive;
        set => this.RaiseAndSetIfChanged(ref _isActive, value);
    }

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
public sealed class SettingsDialogViewModel : ViewModelBase
{
    public SettingsDialogViewModel(
        AppSettings settings,
        IReadOnlyList<ProfileSettings> profiles,
        ProfileSettings? activeProfile,
        Models.Fa.FaDocument? selectedEntry = null)
    {
        ThemeId = settings.Theme;
        DefaultRootFolder = settings.DefaultRootFolder ?? string.Empty;
        SelectedDefaultKind = settings.ParsedDefaultGameKind;
        AutoLoadLastProfile = settings.AutoLoadLastProfile;
        EditorFontSize = Math.Clamp(settings.EditorFontSize, MinFontSize, MaxFontSize);
        Profiles = new ObservableCollection<ProfileListItemViewModel>(
            profiles.Select(p => new ProfileListItemViewModel(p, ReferenceEquals(p, activeProfile))));
        Power = new PowerSettingsViewModel(settings.Power ?? new PowerProfile(), selectedEntry);
    }

    public const double MinFontSize = 9;
    public const double MaxFontSize = 20;

    public IReadOnlyList<ThemeInfo> Themes => ThemeManager.All;

    private string _themeId = string.Empty;
    public string ThemeId
    {
        get => _themeId;
        set => this.RaiseAndSetIfChanged(ref _themeId, value);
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
        set => this.RaiseAndSetIfChanged(ref _editorFontSize, Math.Clamp(value, MinFontSize, MaxFontSize));
    }

    public ObservableCollection<ProfileListItemViewModel> Profiles { get; }

    /// <summary>Power-heuristic editor (M11): weights/caps/levels per component,
    /// live preview for the selected entry, reset to defaults.</summary>
    public PowerSettingsViewModel Power { get; }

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

    public AppSettings BuildSettings() => new()
    {
        Theme = ThemeManager.Resolve(ThemeId).Id,
        DefaultRootFolder = string.IsNullOrWhiteSpace(DefaultRootFolder) ? null : DefaultRootFolder.Trim(),
        DefaultGameKind = SelectedDefaultKind.ToString(),
        AutoLoadLastProfile = AutoLoadLastProfile,
        EditorFontSize = EditorFontSize,
        LastProfileId = SelectedActiveProfile?.Id,
        Power = Power.BuildProfile(),
    };
}
