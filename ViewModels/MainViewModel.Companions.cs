using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed partial class MainViewModel
{
    private async Task OpenOrCreateCompanionAsync(EntryFormViewModel form)
    {
        if (IsBusy || Form != form || !form.ShowCompanion || _activeProfile is not { } profile ||
            SelectedRow is not { } row) return;
        try
        {
            CommitPendingEditorEdits();
            if (form.CompanionTarget is { } target)
            {
                var match = _allRows.FirstOrDefault(r => r.Entry.File == target.File &&
                    r.Entry.BlockIndex == target.BlockIndex);
                if (match == null || !await OpenEntryAsync(match))
                    ShowTransientStatus("The associated entry could not be opened.");
                return;
            }

            if (row.Extension is not (".veh" or ".wpn")) return;
            var companion = CompanionFile.Create(row.Entry, profile, ActiveEnums);
            int revision = row.Entry.File.Revision;
            string extension = Path.GetExtension(companion.FileName);
            string title = $"Create {extension} (recommended folder: {companion.Folder})";
            string? path = _pickSaveTarget != null
                ? await _pickSaveTarget(title, companion.FileName, false)
                : await InteractionHelper.SaveFileAsync(title, companion.FileName, false,
                    folder: companion.SuggestedFolder(row.Entry.File));
            if (path == null || IsBusy || profile != _activeProfile || row != SelectedRow ||
                revision != row.Entry.File.Revision) return;
            // Windows can resolve a device name to a path without its extension.
            if (CompanionFile.ReservedFileName(Path.GetFileName(path)))
                throw new InvalidOperationException("That filename is reserved on Windows. Choose a different filename.");
            path = Path.GetFullPath(path);
            if (!extension.Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Choose a file with the {extension} extension.");
            if (profile.Files.Any(f => ProfileSettings.PathComparer.Equals(f.LoosePath, path)))
                throw new InvalidOperationException("That path is already loaded. Choose a different destination.");

            SaveService.WriteNewCopy(path, Encoding.UTF8.GetBytes(companion.Text));
            await OpenPathsAsync([], [path]);
            if (profile == _activeProfile && profile.Files.FirstOrDefault(f =>
                ProfileSettings.PathComparer.Equals(f.LoosePath, path)) is { } file)
                await OpenFileInFormAsync(file);
        }
        catch (Exception ex)
        {
            ShowTransientStatus(ex.Message);
        }
    }
}
