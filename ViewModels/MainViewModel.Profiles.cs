using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>Opens files and folders, and creates, restores and activates profiles.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Creates a profile via the dialog (called from the ribbon).</summary>
    private async Task NewProfileAsync()
    {
        var settings = await InteractionHelper.ShowProfileDialogAsync(
            null, Settings.DefaultRootFolder, Settings.ParsedDefaultGameKind);
        if (settings == null)
        {
            return;
        }

        if (!await ConfirmProfileSwitchAsync())
        {
            return;
        }

        Profiles.Add(settings);
        SaveProfiles();

        await ActivateProfileAsync(settings);
    }

    private bool SaveProfiles()
    {
        if (_profileSaver(Profiles.ToList()))
        {
            return true;
        }

        ShowTransientStatus("Warning: could not save profiles.json - profile changes last for this session only.");
        return false;
    }

    private async Task OpenPk3sAsync()
    {
        if (IsBusy || !await EnsureProfileAsync()) return;
        if (await InteractionHelper.OpenPk3FilesAsync() is { } paths)
        {
            await OpenPathsAsync(paths, []);
        }
    }

    private async Task OpenFilesAsync()
    {
        if (IsBusy || !await EnsureProfileAsync()) return;
        if (await InteractionHelper.OpenFilesAsync() is { } paths)
        {
            await OpenPathsAsync([], paths);
        }
    }

    internal AssetBrowserViewModel CreateAssetBrowser(AssetSource? initial = null)
    {
        CommitPendingEditorEdits();
        return new AssetBrowserViewModel(_activeProfile, initial, _templateService, CountErrors, _confirm,
            CompareChanges, file => _allRows.Any(r => ReferenceEquals(r.Entry.File, file)));
    }

    /// <summary>Raised after <see cref="OpenAssetAsync"/> so that the view shows the right tab.</summary>
    public event Action<AssetTarget>? AssetOpened;

    /// <summary>Shows what the asset browser was asked to open. It selects exactly that file, even a shadowed copy.</summary>
    public async Task OpenAssetAsync(AssetTarget target)
    {
        if (target.File is { } file)
        {
            // A file with several definitions keeps the one already selected.
            var row = SelectedRow?.Entry.File == file ? SelectedRow
                : _allRows.FirstOrDefault(r => ReferenceEquals(r.Entry.File, file));
            if (row == null || !await OpenEntryAsync(row)) return;
        }
        else if (target.ModelPath is { } path) SelectionPreview.OpenModel(path);
        else return;
        AssetOpened?.Invoke(target);
    }

    internal GlossaryViewModel CreateGlossary(GlossaryTarget? target = null) => new(_templateService, ActiveEnums, target);

    private async Task OpenFolderAsync()
    {
        if (IsBusy || !await EnsureProfileAsync()) return;
        string? folder = await InteractionHelper.PickFolderAsync("Open folder of text files and maps");
        if (folder == null) return;

        var profile = _activeProfile;
        IsBusy = true;
        IReadOnlyList<string> paths;
        try
        {
            paths = await Task.Run(() => FileService.EnumerateLooseTextFiles(folder));
        }
        finally
        {
            IsBusy = false;
        }

        if (!ReferenceEquals(profile, _activeProfile)) return;
        if (paths.Count == 0)
        {
            StatusText = $"No text or map files found in {folder}";
            Announce(StatusText);
            return;
        }
        await OpenPathsAsync([], paths);
    }

    public async Task OpenPathsAsync(IEnumerable<string> archives, IEnumerable<string> looseFiles)
    {
        if (IsBusy || _activeProfile is not { } profile) return;

        var pk3Paths = ProfileSettings.UniquePaths(archives).ToList();
        var loosePaths = ProfileSettings.UniquePaths(looseFiles).ToList();
        var sources = pk3Paths.Concat(loosePaths).ToHashSet(ProfileSettings.PathComparer);
        if (sources.Count == 0) return;

        CommitPendingEditorEdits();
        IsBusy = true;
        try
        {
            var dirty = profile.Files.Where(file => file.HasPendingEdits &&
                (file.SourcePk3Path ?? file.LoosePath) is string path && sources.Contains(path)).ToList();
            if (dirty.Count > 0)
            {
                string names = string.Join("\n", dirty.Take(5).Select(file => file.SourceLocation));
                if (dirty.Count > 5) names += $"\n... and {dirty.Count - 5} more";
                if (!await _confirm("Unsaved changes",
                    $"Reloading will discard unsaved changes in {dirty.Count} file{(dirty.Count == 1 ? "" : "s")}:\n{names}\n\nDiscard changes and reload?") ||
                    !ReferenceEquals(profile, _activeProfile))
                {
                    return;
                }
            }

            var loadedArchives = new List<string>();
            var loadedLoose = new List<string>();
            await StopRowChecksAsync();
            var failures = await Task.Run(() =>
                _loader.LoadPaths(profile, pk3Paths, loosePaths, loadedArchives, loadedLoose));
            if (!ReferenceEquals(profile, _activeProfile)) return;

            if (loadedArchives.Count > 0 || loadedLoose.Count > 0)
            {
                profile.Settings.Pk3Paths.AddRange(loadedArchives);
                profile.Settings.LoosePaths.AddRange(loadedLoose);
                profile.Settings.NormalizePaths();
                SaveProfiles();
            }

            await ReplaceRowsAsync(_allRows, assetsChanged: true);
            if (loadedLoose.LastOrDefault(AssetIndex.IsPreviewModel) is { } model)
            {
                SelectionPreview.OpenModel(Path.GetFileName(model));
            }
            if (failures.Count > 0)
            {
                ShowTransientStatus($"Failed to open {failures.Count} item(s): {string.Join("; ", failures)}");
            }
        }
        finally
        {
            // Loading stopped the checks; an unexpected error must not leave rows unchecked.
            if (!IsCheckingRows) StartRowChecks();
            IsBusy = false;
        }
    }

    private async Task<bool> EnsureProfileAsync()
    {
        if (_activeProfile != null)
        {
            return true;
        }

        await NewProfileAsync();
        return _activeProfile != null;
    }

    public void SetActiveProfile(GameProfile profile)
    {
        profile.Assets.Catalog = _templateService.Categories;
        _activeProfile = profile;
        UnhookUndoHistory();
        ClearBatchUndo();
        SelectedRow = null;
        RebuildRows();
    }

    /// <summary>Picks the profile to restore at startup: the remembered
    /// LastProfileId when it still exists, otherwise the most recently
    /// activated profile, otherwise the last stored profile so a previous run
    /// always re-opens even if settings.json lost its pointer.</summary>
    private ProfileSettings? ResolveStartupProfile()
    {
        if (Settings.LastProfileId is Guid lastId)
        {
            var remembered = Profiles.FirstOrDefault(p => p.Id == lastId);
            if (remembered != null)
            {
                return remembered;
            }
        }

        var mostRecent = Profiles
            .Where(p => p.LastUsedUtc.HasValue)
            .OrderByDescending(p => p.LastUsedUtc!.Value)
            .FirstOrDefault();
        if (mostRecent != null)
        {
            return mostRecent;
        }

        return Profiles.Count > 0 ? Profiles[^1] : null;
    }

    private void RememberActiveProfile(ProfileSettings settings)
    {
        settings.LastUsedUtc = DateTime.UtcNow;
        if (Settings.LastProfileId == settings.Id)
        {
            return;
        }

        Settings.LastProfileId = settings.Id;
        SaveSettings();
        SaveProfiles();
    }

    /// <summary>Makes a stored profile active, loads its saved pk3/loose paths,
    /// and remembers it (M5). Synchronous helper used by tests and callers that
    /// already have an empty profile; UI flows use ActivateProfileAsync.</summary>
    public void ActivateProfile(ProfileSettings settings)
    {
        var profile = new GameProfile(settings);
        var failures = _loader.LoadSavedPaths(profile);
        SetActiveProfile(profile);
        RememberActiveProfile(settings);

        if (failures.Count > 0)
        {
            ShowTransientStatus($"Failed to load {failures.Count} item(s): {string.Join("; ", failures)}");
        }
    }

    /// <summary>Loads saved profile paths off the UI thread, then rebuilds rows
    /// and the form asynchronously.</summary>
    public async Task ActivateProfileAsync(ProfileSettings settings)
    {
        if (ReferenceEquals(settings, _activeProfile?.Settings) && _activeProfile.Files.Count > 0)
        {
            await OpenPathsAsync(settings.Pk3Paths, settings.LoosePaths);
            return;
        }

        var profile = new GameProfile(settings);
        profile.Assets.Catalog = _templateService.Categories;
        _activeProfile = profile;
        UnhookUndoHistory();
        ClearBatchUndo();
        SelectedRow = null;
        IsFormLoading = false;
        IsBusy = true;
        try
        {
            // Show the new profile shell immediately and drop the previous
            // profile's grid (its unsaved state was confirmed by the caller).
            RebuildRows();
            RememberActiveProfile(settings);

            var failures = await Task.Run(() => _loader.LoadSavedPaths(profile));
            if (!ReferenceEquals(profile, _activeProfile))
            {
                return;
            }

            await ReplaceRowsAsync(null, assetsChanged: true);
            if (failures.Count > 0)
            {
                ShowTransientStatus($"Failed to load {failures.Count} item(s): {string.Join("; ", failures)}");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool _startupInitialized;
    private readonly string _storeProblems;

    /// <summary>Called once by the app after the window opens: loads the saved
    /// pk3/loose paths of the auto-activated last profile in the background.</summary>
    public async Task InitializeAsync()
    {
        if (_startupInitialized)
        {
            return;
        }

        _startupInitialized = true;
        if (_storeProblems.Length > 0)
        {
            await _notify("Settings could not be read", _storeProblems);
        }

        if (_templateService.LoadProblems is { Count: > 0 } problems)
        {
            const int shown = 8;
            string more = problems.Count > shown ? $"\n\n...and {problems.Count - shown} more." : string.Empty;
            await _notify(
                "Templates could not be loaded",
                "Some template data was skipped. Forms, suggestions, categories or checks may be missing. " +
                "Correct the files or reinstall JediEdit, then restart.\n\n" +
                string.Join("\n\n", problems.Take(shown)) + more);
        }

        var profile = _activeProfile;
        if (profile == null || profile.Files.Count > 0)
        {
            return;
        }

        var settings = profile.Settings;
        bool hasPaths = settings.Pk3Paths.Count > 0 || settings.LoosePaths.Count > 0;
        if (!hasPaths)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var failures = await Task.Run(() => _loader.LoadSavedPaths(profile));
            if (!ReferenceEquals(profile, _activeProfile))
            {
                return;
            }

            await ReplaceRowsAsync(null, assetsChanged: true);
            if (failures.Count > 0)
            {
                ShowTransientStatus($"Failed to load {failures.Count} item(s): {string.Join("; ", failures)}");
            }
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(profile, _activeProfile))
            {
                ShowTransientStatus($"Error loading profile: {ex.Message}");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }
}
