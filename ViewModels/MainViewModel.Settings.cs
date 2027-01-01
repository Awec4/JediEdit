using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using ReactiveUI;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

/// <summary>Applies and stores the application settings.</summary>
public sealed partial class MainViewModel
{
    private readonly Func<AppSettings, string?> _applyAppearance;

    private static string? ApplyAppearance(AppSettings settings)
    {
        if (Application.Current is not { } app) return null;
        var error = ThemeManager.Apply(app, settings.Theme, settings.ReduceDecoration);
        app.Resources["EditorFontSize"] = settings.EditorFontSize;
        return error;
    }

    private void RestoreAppearance(string message)
    {
        var error = _applyAppearance(Settings);
        ShowTransientStatus(error == null ? message : $"{message} {error}");
    }

    private async Task OpenSettingsAsync()
    {
        // An unresolved weapon still has useful source information for Balance.
        var entry = _selectedRow?.Entry;
        var selected = entry != null && !entry.File.IsUnavailable &&
            (entry.Extension == ".wpn" || PowerEstimate.Estimate(entry, Settings) != null)
            ? entry : null;
        var result = await InteractionHelper.ShowSettingsDialogAsync(
            Settings, Profiles, _activeProfile?.Settings, selected?.File.Document, ShowTransientStatus,
            entry?.Extension, selected?.ResolveBlock(), _activeProfile?.Assets, selected?.Weapons);
        if (result == null)
        {
            return;
        }

        await AcceptSettingsAsync(result.Value.Settings, result.Value.ActiveProfile, result.Value.Profiles);
    }

    internal async Task AcceptSettingsAsync(AppSettings updated, ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings> profiles)
    {
        bool switchingProfile = activeProfile?.Id != _activeProfile?.Settings.Id;
        if (switchingProfile && !await ConfirmProfileSwitchAsync())
        {
            RestoreAppearance("Profile switch cancelled - settings changes were not applied.");
            return;
        }

        await ApplySettingsAsync(updated, activeProfile, profiles);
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
        if (!TryApplySettingsState(updated, activeProfile, profiles, out bool profileChanged)) return;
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
        if (!TryApplySettingsState(updated, activeProfile, profiles, out bool profileChanged)) return;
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
            row.NeedsColumns = row.NeedsChecks = _templateService.FindForFile(row.Entry.File.EntryPath, _activeProfile?.Kind) != null;
        }

        // The checks refresh the whole-profile list; the selected file is not part of them.
        RefreshDiagnostics();
        StartRowChecks();
        UpdateStatus();
    }

    private bool TryApplySettingsState(
        AppSettings updated,
        ProfileSettings? activeProfile,
        IReadOnlyList<ProfileSettings>? profiles,
        out bool profileChanged)
    {
        if (_applyAppearance(updated) is { } error)
        {
            profileChanged = false;
            RestoreAppearance($"Settings were not applied. {error}");
            return false;
        }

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
        profileChanged = profilesProvided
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
        Form?.UpdatePower(Settings.ForFormat(Form.PresetTemplate.Format));
        this.RaisePropertyChanged(nameof(EntryThemes));
        NormalizeGridColumnWidths();
        SaveSettings();
        if (profilesProvided)
        {
            SaveProfiles();
        }

        return true;
    }

    private void ClearActiveProfile()
    {
        _rowGeneration++;
        _formGeneration++;
        _activeProfile = null;
        _ = StartSuggestionScan();
        ClearBatchUndo();
        SelectedRow = null;
        IsFormLoading = false;
        RebuildRows();
    }

    private void RefreshRowsAfterSettings(ProfileSettings? activeProfile)
    {
        CancelRowChecks();
        UpdateProfileSettings(activeProfile);
        ScheduleSimilarityScan();
        // M11: the power profile may have changed without a profile switch;
        // recompute the grid's Power column for every row (visible or not).
        var resolveImage = _activeProfile?.Textures.CreateScanProbe();
        foreach (var row in _allRows)
        {
            row.RefreshTemplateColumns(_templateService, ActiveEnums, Settings.ForFormat(row.Extension), resolveImage);
        }

        // The game may have changed, and with it the issues of both diagnostics lists.
        foreach (var row in _allRows) row.RefreshLinkedIssues();
        RefreshDiagnostics();
        UpdateStatus();
    }

    /// <summary>Same profile, edited metadata (name/kind/folder): keep its loaded
    /// files and pending edits, but point it at the updated settings.</summary>
    private void UpdateProfileSettings(ProfileSettings? settings)
    {
        if (settings != null && _activeProfile != null && !ReferenceEquals(settings, _activeProfile.Settings))
        {
            var old = _activeProfile.Settings;
            _activeProfile.UpdateSettings(settings);
            if (old.SuggestGameAssets != settings.SuggestGameAssets || old.GameDirectory != settings.GameDirectory)
                _ = StartSuggestionScan();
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

    internal void SetColumnLayout(string tab, GridColumnLayout? layout)
    {
        if (ActiveProfileSettings is not { } profile) return;
        if (layout == null) profile.ColumnLayouts.Remove(tab);
        else profile.ColumnLayouts[tab] = layout;
        SaveProfiles();
    }

    /// <summary>The resized width stored for one grid column under one file
    /// type (EDIT-01), or null when the column was never resized and its
    /// measured width applies.</summary>
    public double? GridColumnWidth(string fileTypeId, string columnId)
    {
        if (Settings.GridColumnWidths != null &&
            Settings.GridColumnWidths.TryGetValue(fileTypeId, out var byColumn) &&
            byColumn != null &&
            byColumn.TryGetValue(columnId, out double width) &&
            IsUsableColumnWidth(width))
        {
            return width;
        }

        return null;
    }

    /// <summary>Stores resized grid column widths (EDIT-01) and saves the
    /// settings once for the whole batch. Invalid widths are dropped.</summary>
    public void SetGridColumnWidths(
        IEnumerable<(string FileTypeId, string ColumnId, double Width)> widths)
    {
        Settings.GridColumnWidths ??= new Dictionary<string, Dictionary<string, double>>(
            StringComparer.OrdinalIgnoreCase);
        bool changed = false;
        foreach (var (fileTypeId, columnId, width) in widths)
        {
            if (string.IsNullOrEmpty(fileTypeId) || string.IsNullOrEmpty(columnId) ||
                !IsUsableColumnWidth(width))
            {
                continue;
            }

            if (!Settings.GridColumnWidths.TryGetValue(fileTypeId, out var byColumn) || byColumn == null)
            {
                byColumn = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                Settings.GridColumnWidths[fileTypeId] = byColumn;
            }

            double clamped = Math.Clamp(width, MinColumnWidth, MaxColumnWidth);
            if (!byColumn.TryGetValue(columnId, out double existing) || existing != clamped)
            {
                byColumn[columnId] = clamped;
                changed = true;
            }
        }

        if (changed)
        {
            SaveSettings();
        }
    }

    internal const double MinColumnWidth = 20;
    internal const double MaxColumnWidth = 10000;

    private static bool IsUsableColumnWidth(double width) =>
        width > 0 && double.IsFinite(width);

    /// <summary>Rebuilds the persisted column widths with case-insensitive keys
    /// and drops unusable entries; deserialization loses the comparers.</summary>
    private void NormalizeGridColumnWidths()
    {
        var normalized = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);
        if (Settings.GridColumnWidths != null)
        {
            foreach (var (fileTypeId, byColumn) in Settings.GridColumnWidths)
            {
                if (string.IsNullOrEmpty(fileTypeId) || byColumn == null)
                {
                    continue;
                }

                var columns = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var (columnId, width) in byColumn)
                {
                    if (!string.IsNullOrEmpty(columnId) && IsUsableColumnWidth(width))
                    {
                        columns[columnId] = Math.Clamp(width, MinColumnWidth, MaxColumnWidth);
                    }
                }

                if (columns.Count > 0)
                {
                    normalized[fileTypeId] = columns;
                }
            }
        }

        Settings.GridColumnWidths = normalized;
    }
}
