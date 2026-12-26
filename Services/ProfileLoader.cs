using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;

namespace JediEdit.Services;

/// <summary>Reads pk3 and loose files into a profile. One unreadable source does not stop the others.</summary>
internal sealed class ProfileLoader
{
    private readonly FileService _fileService = new();

    /// <summary>Loads the paths stored in the profile and returns what failed.</summary>
    public List<string> LoadSavedPaths(GameProfile profile) =>
        LoadPaths(profile, profile.Settings.Pk3Paths, profile.Settings.LoosePaths);

    /// <summary>Loads the given paths and returns what failed. The optional lists receive the
    /// paths that were loaded.</summary>
    public List<string> LoadPaths(GameProfile profile, IEnumerable<string> archives,
        IEnumerable<string> looseFiles, List<string>? loadedArchives = null, List<string>? loadedLoose = null)
    {
        var failures = new List<string>();
        profile.InstallTogether(() => LoadPathsCore(
            profile, archives, looseFiles, failures, loadedArchives, loadedLoose));
        return failures;
    }

    private void LoadPathsCore(GameProfile profile, IEnumerable<string> archives, IEnumerable<string> looseFiles,
        List<string> failures, List<string>? loadedArchives, List<string>? loadedLoose)
    {
        foreach (string path in archives)
        {
            try
            {
                _fileService.LoadPk3(profile, path);
                loadedArchives?.Add(path);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failures.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }

        var loosePaths = new List<string>();
        foreach (string path in looseFiles)
        {
            if (!File.Exists(path))
            {
                failures.Add($"{Path.GetFileName(path)}: file not found");
                continue;
            }

            loosePaths.Add(path);
        }

        if (loosePaths.Count > 0)
        {
            try
            {
                var loaded = _fileService.LoadLooseFiles(profile, loosePaths, failures);
                loadedLoose?.AddRange(loaded.Select(file => file.LoosePath!));
                loadedLoose?.AddRange(loosePaths.Where(p => AssetIndex.IsPreviewModel(p) ||
                    p.EndsWith(".skin", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failures.Add($"Loose files: {ex.Message}");
            }
        }
    }
}
