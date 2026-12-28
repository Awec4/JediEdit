using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

/// <summary>
/// Checks, prompts and writes for Save and Overwrite. Both return the status message to
/// show, or null when nothing was written. Callers commit pending edits first.
/// </summary>
internal sealed class SaveCoordinator(
    TemplateService templates,
    Func<string, string, Task<bool>> confirm,
    Func<string, string, Task> notify,
    Func<string, string, bool, Task<string?>> pickSaveTarget,
    Func<GameFile, int> countErrors,
    Func<Func<Task>, bool, Task> runSave,
    Func<Task> refreshRows)
{
    private readonly SaveService _saveService = new();

    /// <summary>Saves a loose file as a copy, or a pk3 file into a new pk3 together with
    /// every other edited file from the same archive.</summary>
    public async Task<string?> SaveAsync(GameFile file, IEnumerable<GameFile> profileFiles)
    {
        List<GameFile> filesToWrite = file.LoosePath != null
            ? [file]
            : profileFiles
                .Where(f => f.SourcePk3Path != null && ProfileSettings.PathComparer.Equals(f.SourcePk3Path, file.SourcePk3Path) &&
                            (f.HasPendingEdits || ReferenceEquals(f, file)))
                .ToList();
        if (await RefuseUnsafeFilesAsync(filesToWrite))
        {
            return null;
        }

        if (!await ConfirmErrorsAsync(filesToWrite))
        {
            return null;
        }

        return file.LoosePath != null
            ? await SaveLooseCopyAsync(file)
            : await SaveNewPk3Async(file, filesToWrite);
    }

    public async Task<string?> OverwriteAsync(GameFile file)
    {
        if (file.LoosePath == null)
        {
            await notify(
                "Overwrite",
                "Only loose files can be overwritten in place. Pk3-sourced files are always saved into a new pk3.");
            return null;
        }

        return await RefuseUnsafeFilesAsync([file]) ? null : await ConfirmAndOverwriteAsync(file);
    }

    private async Task<string?> SaveLooseCopyAsync(GameFile file)
    {
        // Loose files: "Save as copy" is the default flow (feature 12).
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        string? target = await pickSaveTarget("Save as copy", $"{stem}_edited{file.Extension}", false);
        if (target == null)
        {
            return null;
        }

        if (SaveService.IsOriginalPath(file, target))
        {
            return await ConfirmAndOverwriteAsync(file);
        }

        byte[] bytes = file.ToBytes();
        return await WriteAsync(target, () => SaveService.WriteBytesAtomically(target, bytes))
            ? $"Saved copy: {target}"
            : null;
    }

    internal async Task<string?> ExportPackageAsync(PackageBundle preview)
    {
        if (await RefuseUnsafeFilesAsync(preview.TextFiles) || !await ConfirmErrorsAsync(preview.TextFiles))
            return null;
        string stem = Path.GetFileNameWithoutExtension(preview.TextFiles[0].FileName);
        string? target = await pickSaveTarget("Export PK3", $"{stem}.pk3", true);
        if (target == null) return null;
        if (!target.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)) target += ".pk3";
        return await WriteAsync(target, () => preview.Save(target)) ? $"Exported new pk3: {target}" : null;
    }

    private async Task<string?> SaveNewPk3Async(GameFile file, IReadOnlyList<GameFile> filesToWrite)
    {
        string sourceName = Path.GetFileNameWithoutExtension(file.SourcePk3Path!);
        string? target = await pickSaveTarget("Save into new pk3", $"{sourceName}_edited.pk3", true);
        if (target == null)
        {
            return null;
        }

        return await WriteAsync(target, SaveService.PrepareNewPk3(file.SourcePk3Path!, target, filesToWrite))
            ? $"Saved new pk3: {target}"
            : null;
    }

    private async Task<string?> ConfirmAndOverwriteAsync(GameFile file)
    {
        string question = await Task.Run(() => _saveService.CheckOriginal(file)) switch
        {
            OriginalFileState.Changed =>
                "Another program changed this file after JediEdit loaded it. Overwriting discards those changes. Overwrite anyway?",
            OriginalFileState.Missing =>
                "The original file no longer exists. It was moved or deleted after JediEdit loaded it. Overwriting creates it again. Continue?",
            OriginalFileState.Unreadable =>
                "The original file could not be read, so JediEdit cannot tell whether another program changed it. Overwrite anyway?",
            _ => "Overwrite the original file?"
        };
        if (!await confirm("Overwrite original", $"{question}\n\n{file.LoosePath}"))
        {
            return null;
        }

        // This changes the file's baseline, so nothing may edit it until the rows are refreshed.
        return await WriteAsync(file.LoosePath!, () => _saveService.OverwriteLoose(file), refreshRows)
            ? $"Overwritten: {file.LoosePath}"
            : null;
    }

    /// <summary>Writes in the background and reports a failure. The panes are locked only
    /// when <paramref name="afterwards"/> has to run: locking them drops the keyboard focus.</summary>
    private async Task<bool> WriteAsync(string target, Action write, Func<Task>? afterwards = null)
    {
        bool written = false;
        await runSave(async () =>
        {
            try
            {
                await Task.Run(write);
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException
                                           or UnauthorizedAccessException)
            {
                await notify("Save failed", $"Could not save {target}.\n\n{ex.Message}");
                return;
            }

            written = true;
            if (afterwards != null) await afterwards();
        }, afterwards != null);
        return written;
    }

    /// <summary>Save-time gate (M9): asks before writing files that still have hard diagnostics.</summary>
    private async Task<bool> ConfirmErrorsAsync(IReadOnlyList<GameFile> files)
    {
        var errors = files.Select(f => (File: f, Count: countErrors(f))).Where(f => f.Count > 0).ToList();
        if (errors.Count == 0)
        {
            return true;
        }

        if (files.Count == 1)
        {
            return await confirm(
                "File has errors",
                $"The file has {errors[0].Count} validation error(s) (see the Diagnostics tab). Save anyway?");
        }

        return await confirm(
            "Files have errors",
            "Validation errors in the files going into the pk3:\n\n" +
            SavePreflight.FormatErrorCounts(errors) +
            "\n\nSelect a file to see them in the Diagnostics tab. Save anyway?");
    }

    /// <summary>Refuses a save when any file it writes would crash the game or lose characters.</summary>
    private async Task<bool> RefuseUnsafeFilesAsync(IReadOnlyList<GameFile> files)
    {
        var problems = SavePreflight.FindBlockingProblems(files, templates);
        if (problems.Count == 0)
        {
            return false;
        }

        await notify("Cannot save", SavePreflight.FormatBlockingProblems(problems));
        return true;
    }

    /// <summary>One representative file per physical source for Save All: pk3 files are
    /// grouped by the profile path comparer (case-sensitive on case-sensitive volumes, so
    /// Mods/A.pk3 and Mods/a.pk3 stay separate), and every loose file is its own prompt.
    /// Virtual game-name matching elsewhere stays case-insensitive.</summary>
    internal static IReadOnlyList<GameFile> SaveRepresentatives(IEnumerable<GameFile> dirtyFiles)
    {
        var representatives = new List<GameFile>();
        var pk3Sources = new HashSet<string>(ProfileSettings.PathComparer);
        foreach (var file in dirtyFiles)
        {
            if (file.SourcePk3Path is { } source)
            {
                if (pk3Sources.Add(source)) representatives.Add(file);
            }
            else
            {
                representatives.Add(file);
            }
        }

        return representatives;
    }
}
