using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

/// <summary>Applies and stores the application settings.</summary>
public sealed partial class MainViewModel
{
    private async Task OpenSettingsAsync()
    {
        // The selected entry's document feeds the power editor's live preview (M11).
        var result = await InteractionHelper.ShowSettingsDialogAsync(
            Settings, Profiles, _activeProfile?.Settings, _selectedRow?.Entry.File.Document);
        if (result == null)
        {
            return;
        }

        bool switchingProfile = result.Value.ActiveProfile?.Id != _activeProfile?.Settings.Id;
        if (switchingProfile && !await ConfirmProfileSwitchAsync())
        {
            if (Application.Current != null)
            {
                ThemeManager.Apply(Application.Current, Settings.Theme);
                Application.Current.Resources["EditorFontSize"] = Settings.EditorFontSize;
            }

            ShowTransientStatus("Profile switch cancelled - settings changes were not applied.");
            return;
        }

        await ApplySettingsAsync(result.Value.Settings, result.Value.ActiveProfile, result.Value.Profiles);
    }

    /// <summary>Applies updated settings (theme, font, defaults, power profile,
    /// profile list) and persists them. Passing <paramref name="profiles"/> makes
    /// the profile list and its active selection authoritative (settings dialog);
    /// omitting it keeps the legacy two-argument behavior for callers that only
    /// update settings or switch to a non-null profile.</summary>
    public void ApplySettings(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles = null)
    {
        bool profileChanged = ApplySettingsState(updated, activeProfile, profiles);
        if (profileChanged)
        {
            if (activeProfile != null)
            {
                ActivateProfile(activeProfile);
            }
            else
            {
                ClearActiveProfile();
            }

            return;
        }

        RefreshRowsAfterSettings(activeProfile);
    }

    private async Task ApplySettingsAsync(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles = null)
    {
        bool profileChanged = ApplySettingsState(updated, activeProfile, profiles);
        if (profileChanged)
        {
            if (activeProfile != null)
            {
                await ActivateProfileAsync(activeProfile);
            }
            else
            {
                ClearActiveProfile();
            }

            return;
        }

        await StopRowChecksAsync();
        UpdateProfileSettings(activeProfile);
        // The power weights, game or game folder may differ, which can affect every row.
        foreach (var row in _allRows)
        {
            row.NeedsColumns = row.NeedsChecks = _templateService.FindForFile(row.Entry.File.EntryPath) != null;
        }

        StartRowChecks();
        UpdateStatus();
    }

    private bool ApplySettingsState(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles)
    {
        bool profilesProvided = profiles != null;
        if (profilesProvided)
        {
            Profiles.Clear();
            foreach (var profile in profiles!)
            {
                Profiles.Add(profile);
            }
        }

        bool sameActiveId = activeProfile != null &&
                            _activeProfile != null &&
                            activeProfile.Id == _activeProfile.Settings.Id;
        bool profileChanged = profilesProvided
            ? !sameActiveId
            : activeProfile != null && !sameActiveId;

        if (profilesProvided || activeProfile != null)
        {
            updated.LastProfileId = activeProfile?.Id;
            if (activeProfile != null)
            {
                activeProfile.LastUsedUtc = DateTime.UtcNow;
            }
        }

        Settings = updated;
        NormalizePowerProfile();
        SaveSettings();
        if (profilesProvided)
        {
            SaveProfiles();
        }

        if (Application.Current != null)
        {
            ThemeManager.Apply(Application.Current, Settings.Theme);
            Application.Current.Resources["EditorFontSize"] = Settings.EditorFontSize;
        }

        return profileChanged;
    }

    private void ClearActiveProfile()
    {
        _rowGeneration++;
        _formGeneration++;
        _activeProfile = null;
        SelectedRow = null;
        IsFormLoading = false;
        RebuildRows();
    }

    private void RefreshRowsAfterSettings(ProfileSettings? activeProfile)
    {
        CancelRowChecks();
        UpdateProfileSettings(activeProfile);
        // M11: the power profile may have changed without a profile switch;
        // recompute the grid's Power column for every row (visible or not).
        var resolveImage = _activeProfile?.Textures.CreateScanProbe();
        foreach (var row in _allRows)
        {
            row.RefreshTemplateColumns(_templateService, ActiveEnums, Power, resolveImage);
        }

        UpdateStatus();
    }

    /// <summary>Same profile, edited metadata (name/kind/folder): keep its loaded
    /// files and pending edits, but point it at the updated settings.</summary>
    private void UpdateProfileSettings(ProfileSettings? settings)
    {
        if (settings != null && _activeProfile != null && !ReferenceEquals(settings, _activeProfile.Settings))
        {
            _activeProfile.UpdateSettings(settings);
            // The profile may now be for another game, which reads other fields.
            RefreshReferences();
        }
    }

    private void SaveSettings()
    {
        if (!_settingsSaver(Settings))
        {
            ShowTransientStatus("Warning: could not save settings.json - settings last for this session only.");
        }
    }
}
