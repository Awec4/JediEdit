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
    Func<Func<Task>, Task> runBusy,
    Func<Task> refreshRows)
{
    private readonly SaveService _saveService = new();

    /// <summary>Saves a loose file as a copy, or a pk3 file into a new pk3 together with
    /// every other edited file from the same archive.</summary>
    public async Task<string?> SaveAsync(GameFile file, IEnumerable<GameFile> profileFiles, int errorCount)
    {
        List<GameFile> filesToWrite = file.LoosePath != null
            ? [file]
            : profileFiles
                .Where(f => string.Equals(f.SourcePk3Path, file.SourcePk3Path, StringComparison.OrdinalIgnoreCase) &&
                            (f.HasPendingEdits || ReferenceEquals(f, file)))
                .ToList();
        if (await RefuseUnsafeFilesAsync(filesToWrite))
        {
            return null;
        }

        // Save-time gate (M9): warn when the file still has hard diagnostics.
        if (errorCount > 0 &&
            !await confirm(
                "File has errors",
                $"The file has {errorCount} validation error(s) (see the Diagnostics tab). Save anyway?"))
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

        _saveService.SaveLooseAsCopy(file, target);
        return $"Saved copy: {target}";
    }

    private async Task<string?> SaveNewPk3Async(GameFile file, IReadOnlyList<GameFile> filesToWrite)
    {
        string sourceName = Path.GetFileNameWithoutExtension(file.SourcePk3Path!);
        string? target = await pickSaveTarget("Save into new pk3", $"{sourceName}_edited.pk3", true);
        if (target == null)
        {
            return null;
        }

        try
        {
            _saveService.SaveToNewPk3(file.SourcePk3Path!, target, filesToWrite);
            return $"Saved new pk3: {target}";
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException)
        {
            await notify("Save failed", ex.Message);
            return null;
        }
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

        // Stay busy until the rows are refreshed or the failure is dismissed.
        bool written = false;
        await runBusy(async () =>
        {
            try
            {
                await Task.Run(() => _saveService.OverwriteLoose(file));
                await refreshRows();
                written = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await notify("Save failed", ex.Message);
            }
        });
        return written ? $"Overwritten: {file.LoosePath}" : null;
    }

    /// <summary>Refuses a save when any file it writes would crash the game or lose characters.</summary>
    private async Task<bool> RefuseUnsafeFilesAsync(IReadOnlyList<GameFile> files)
    {
        const int shown = 8;
        var problems = files
            .Select(f => (File: f, Template: templates.FindForFile(f.EntryPath)))
            .Where(f => f.Template != null)
            .SelectMany(f => LoadErrorCheck.Find(f.File.Document, f.Template!)
                .Select(i => $"{f.File.FileName} - {i.Field}: {i.Message}"))
            .Concat(files.Select(f => (File: f, Problem: f.UnsupportedCharacter()))
                .Where(f => f.Problem != null)
                .Select(f => $"{f.File.FileName} - {f.Problem}"))
            .ToList();
        if (problems.Count == 0)
        {
            return false;
        }

        string more = problems.Count > shown ? $"\n\n...and {problems.Count - shown} more." : string.Empty;
        await notify(
            "Cannot save",
            "Fix these problems first. Nothing was saved.\n\n" + string.Join("\n\n", problems.Take(shown)) + more);
        return true;
    }
}
