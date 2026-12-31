using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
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
    Func<Task> refreshRows,
    Func<ArchiveSaveSession>? beginArchiveSave = null,
    Action<ArchiveSaveSession, bool>? endArchiveSave = null,
    Action<string?>? rememberExportFolder = null)
{
    private readonly SaveService _saveService = new();

    /// <summary>Saves a loose file as a copy, or a pk3 file into a new pk3 together with
    /// every other edited file from the same archive.</summary>
    public async Task<string?> SaveAsync(GameFile file, IEnumerable<GameFile> profileFiles, string? destination = null)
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
            ? await SaveLooseCopyAsync(file, destination)
            : await SaveNewPk3Async(file, filesToWrite.Where(f => f.HasPendingEdits).ToList(), destination);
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

    internal Task<string?> PickClassTargetAsync(GameFile source) =>
        pickSaveTarget("Create new class", $"{Path.GetFileNameWithoutExtension(source.FileName)}_copy.mbch", false);

    internal async Task<bool> WriteNewClassAsync(GameFile copy)
    {
        if (await RefuseUnsafeFilesAsync([copy]) || !await ConfirmErrorsAsync([copy])) return false;

        string target = copy.LoosePath!;
        byte[] bytes = copy.ToBytes();
        return await WriteAsync(target, (_, _) => () =>
            SaveService.WriteAtomically(target, false, temp => File.WriteAllBytes(temp, bytes)), lockPanes: true);
    }

    private async Task<string?> SaveLooseCopyAsync(GameFile file, string? destination)
    {
        // Loose files: "Save as copy" is the default flow (feature 12).
        string stem = Path.GetFileNameWithoutExtension(file.FileName);
        string? target = destination ?? await pickSaveTarget("Save as copy", $"{stem}_edited{file.Extension}", false);
        if (target == null)
        {
            return null;
        }

        if (SaveService.IsOriginalPath(file, target))
        {
            if (destination != null) return null;
            return await ConfirmAndOverwriteAsync(file);
        }

        byte[] bytes = file.ToBytes();
        return await WriteAsync(target, (_, _) => () => SaveService.WriteNewCopy(target, bytes))
            ? $"Saved copy: {target}"
            : null;
    }

    internal async Task<string?> OverwriteSelectionAsync(IReadOnlyList<GameFile> files)
    {
        if (files.Any(f => f.LoosePath == null) || await RefuseUnsafeFilesAsync(files)) return null;
        int written = 0;
        foreach (var file in files)
        {
            if (await ConfirmAndOverwriteAsync(file) == null) break;
            written++;
        }
        return written == 0 ? null : $"Overwritten {written} of {files.Count} files.";
    }

    internal async Task<string?> ExportFolderAsync(PackageBundle preview, string? destination = null)
    {
        if (await RefuseUnsafeFilesAsync(preview.TextFiles) || !await ConfirmErrorsAsync(preview.TextFiles))
            return null;
        string? folder = destination ?? await InteractionHelper.PickFolderAsync("Export loose files into folder");
        if (folder == null) return null;
        return await WriteAsync(folder, (_, _) => () => preview.SaveFolder(folder), exportFolder: folder)
            ? $"Exported {preview.Members.Count} loose file(s) to {folder}" : null;
    }

    internal async Task<string?> ExportPackageAsync(PackageBundle preview, string? destination = null, PackageMerge? merge = null)
    {
        if (await RefuseUnsafeFilesAsync(preview.TextFiles) || !await ConfirmErrorsAsync(preview.TextFiles))
            return null;
        string stem = Path.GetFileNameWithoutExtension(preview.TextFiles[0].FileName);
        string? target = destination ?? await pickSaveTarget("Export PK3", $"{stem}.pk3", true);
        if (target == null) return null;
        if (!target.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)) target += ".pk3";
        return await WriteAsync(target, (token, progress) => () =>
        {
            if (merge == null) preview.Save(target, token, progress);
            else preview.SaveMerged(merge, target, token, progress);
        },
            archiveSave: true) ? $"Exported new pk3: {target}" : null;
    }

    /// <summary>Writes the archive of <paramref name="file"/> with <paramref name="edits"/> applied.
    /// The selected file is not an edit unless it was changed: like every other clean member it
    /// is copied from the archive.</summary>
    private async Task<string?> SaveNewPk3Async(GameFile file, IReadOnlyList<GameFile> edits, string? destination)
    {
        // External changes since load: an edited member that changed on disk is refused
        // (saving would silently merge old edits over new content); a change elsewhere in
        // the archive is offered for explicit acceptance, because the new pk3 copies the
        // current on-disk members. The write verifies that the archive is still the one checked here.
        // Synchronous, like the error scan above: it only reads the edited members, and
        // staying synchronous lets the save reach its background write (and "Saving"
        // status) without an extra yield.
        var report = SaveService.CheckSource(file.SourcePk3Path!, edits, file.SourceStamp);
        if (report.Error != null)
        {
            await notify(
                "Cannot save",
                $"The source archive could not be read, so JediEdit cannot tell whether it changed.\n\n{report.Error}\n\n{file.SourcePk3Path}\n\nNothing was saved.");
            return null;
        }

        if (report.ChangedEdits.Count > 0)
        {
            await notify(
                "Cannot save",
                $"{Path.GetFileName(file.SourcePk3Path!)} changed on disk since it was loaded:\n\n" +
                string.Join("\n", report.ChangedEdits.Select(f => $"- {f.EntryPath}")) +
                "\n\nReload the archive to see the current contents, then reapply your edits. Nothing was saved; your edits are still in the editor.");
            return null;
        }

        if (report.ChangedSinceLoad &&
            !await confirm(
                "Save anyway",
                $"{Path.GetFileName(file.SourcePk3Path!)} changed on disk since JediEdit loaded it. The files you edited are unchanged there, but other contents differ. The new pk3 will include the current on-disk contents.\n\n{file.SourcePk3Path}"))
        {
            return null;
        }

        string sourceName = Path.GetFileNameWithoutExtension(file.SourcePk3Path!);
        string? target = destination ?? await pickSaveTarget("Save into new pk3", $"{sourceName}_edited.pk3", true);
        if (target == null)
        {
            return null;
        }

        return await WriteAsync(target,
            (token, progress) => SaveService.PrepareNewPk3(file.SourcePk3Path!, target, edits, report.Stamp, token, progress),
            archiveSave: true)
            ? $"Saved new pk3: {target}"
            : null;
    }

    private async Task<string?> ConfirmAndOverwriteAsync(GameFile file)
    {
        // What is seen here is the confirmed baseline: the write verifies that the file is
        // still in that state with the same bytes, so a change made while the dialog was up is
        // refused (and can be retried) instead of silently discarded.
        var original = await Task.Run(() => _saveService.ReadOriginal(file));
        string question = original.State switch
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
        return await WriteAsync(file.LoosePath!, (_, _) => () => _saveService.OverwriteLoose(file, original), refreshRows, overwrite: true)
            ? $"Overwritten: {file.LoosePath}"
            : null;
    }

    /// <summary>Writes in the background and reports a failure. The panes are locked only
    /// when <paramref name="afterwards"/> has to run: locking them drops the keyboard focus.
    /// An archive write (<paramref name="archiveSave"/>) runs in a cancellable session with
    /// progress; canceling discards the temp archive, keeps every edit and reports through
    /// <c>endArchiveSave</c> instead of a failure dialog.</summary>
    private async Task<bool> WriteAsync(string target,
        Func<CancellationToken, IProgress<ArchiveProgress>?, Action> prepare,
        Func<Task>? afterwards = null, bool archiveSave = false, bool lockPanes = false,
        string? exportFolder = null, bool overwrite = false)
    {
        bool written = false;
        bool canceled = false;
        var session = archiveSave ? beginArchiveSave?.Invoke() : null;
        var token = session?.Token ?? default;
        try
        {
            var write = prepare(token, session);
            await runSave(async () =>
            {
                try
                {
                    await Task.Run(write, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    canceled = true;
                    return;
                }
                catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException
                                               or UnauthorizedAccessException)
                {
                    await notify("Save failed", $"Could not save {target}.\n\n{ex.Message}");
                    return;
                }

                written = true;
                if (afterwards != null) await afterwards();
            }, lockPanes || afterwards != null);
        }
        finally
        {
            if (session != null) endArchiveSave?.Invoke(session, canceled);
        }

        if (written && !overwrite) rememberExportFolder?.Invoke(exportFolder ?? Path.GetDirectoryName(target));
        return written;
    }

    /// <summary>Save-time gate (M9): asks before writing files that still have hard diagnostics.</summary>
    internal async Task<bool> ConfirmRosterAsync(IReadOnlyList<GameFile> files) =>
        !await RefuseUnsafeFilesAsync(files) && await ConfirmErrorsAsync(files);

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
                "Save anyway",
                $"The file has {errors[0].Count} validation error(s) (see the Diagnostics tab).");
        }

        return await confirm(
            "Save anyway",
            "Validation errors in the selected files:\n\n" +
            SavePreflight.FormatErrorCounts(errors) +
            "\n\nSelect a file to see them in the Diagnostics tab.");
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
